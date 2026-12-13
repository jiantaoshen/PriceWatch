using System.Globalization;
using Microsoft.Data.Sqlite;

namespace PriceWatch.Scheduler;

internal sealed class SqliteStore : IDisposable
{
    static SqliteStore() => SQLitePCL.Batteries_V2.Init();

    private readonly SqliteConnection connection;
    private SqliteTransaction? transaction;

    public SqliteStore(string path)
    {
        connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWrite,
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
            results.Add(read(rows));
        return results;
    }

    public T InTransaction<T>(Func<T> work)
    {
        using var active = connection.BeginTransaction();
        transaction = active;
        try
        {
            var result = work();
            active.Commit();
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
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    public void Dispose() => connection.Dispose();
}
