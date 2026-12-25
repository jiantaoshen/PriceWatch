using System.Globalization;
using Microsoft.Data.Sqlite;

namespace PriceWatch.Scheduler;

internal sealed class SqliteStore : IDisposable
{
    static SqliteStore() => SQLitePCL.Batteries_V2.Init();

    private readonly SqliteConnection connection;
    private readonly CancellationToken cancellationToken;
    private SqliteTransaction? transaction;

    public SqliteStore(string path, CancellationToken cancellationToken = default, bool readOnly = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.cancellationToken = cancellationToken;
        connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite,
            ForeignKeys = true,
            DefaultTimeout = 15,
            Pooling = false,
        }.ToString());
        try { connection.Open(); }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public void BackupTo(SqliteStore destination)
    {
        cancellationToken.ThrowIfCancellationRequested();
        connection.BackupDatabase(destination.connection);
    }

    public int Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        return command.ExecuteNonQuery();
    }

    public object? Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        var value = command.ExecuteScalar();
        return value is DBNull ? null : value;
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        using var rows = command.ExecuteReader();
        var results = new List<T>();
        while (rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(read(rows));
        }
        return results;
    }

    public List<Dictionary<string, object?>> Rows(string sql, params (string Name, object? Value)[] parameters) =>
        Query(sql, reader =>
        {
            var row = new Dictionary<string, object?>(reader.FieldCount);
            for (var index = 0; index < reader.FieldCount; index++)
                row.Add(reader.GetName(index), reader.IsDBNull(index) ? null : reader.GetValue(index));
            return row;
        }, parameters);

    public Dictionary<string, object?>? Row(string sql, params (string Name, object? Value)[] parameters) =>
        Rows(sql, parameters).FirstOrDefault();

    public void RegisterSearchFunction() =>
        connection.CreateFunction("lowercase", (string? value) => (value ?? "").ToLowerInvariant(), isDeterministic: true);

    public T InTransaction<T>(Func<T> work, Func<T, bool>? shouldCommit = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var active = connection.BeginTransaction();
        transaction = active;
        try
        {
            var result = work();
            var commit = shouldCommit is null || shouldCommit(result);
            cancellationToken.ThrowIfCancellationRequested();
            if (commit)
                active.Commit();
            else
                active.Rollback();
            return result;
        }
        finally
        {
            transaction = null;
        }
    }

    internal static string Now() => DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture);

    private SqliteCommand CreateCommand(string sql, (string Name, object? Value)[] parameters)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    public void Dispose() => connection.Dispose();
}
