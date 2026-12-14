using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace PriceWatch.PlaywrightWorker;

internal sealed class UnsafeNetworkTargetException(string message, Exception? inner = null)
    : Exception(message, inner);

internal sealed partial class PublicNetworkGuard(Func<string, Task<IPAddress[]>>? resolver = null)
{
    private static readonly string[] LocalSuffixes =
        [".localhost", ".local", ".localdomain", ".lan", ".internal", ".home.arpa"];

    private static readonly IPNetwork[] NonPublicIPv4 =
    [
        IPNetwork.Parse("0.0.0.0/8"), IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("100.64.0.0/10"), IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("169.254.0.0/16"), IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.0.0.0/24"), IPNetwork.Parse("192.0.2.0/24"),
        IPNetwork.Parse("192.88.99.0/24"), IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("198.18.0.0/15"), IPNetwork.Parse("198.51.100.0/24"),
        IPNetwork.Parse("203.0.113.0/24"), IPNetwork.Parse("224.0.0.0/3"),
    ];

    private static readonly IPNetwork GlobalUnicastIPv6 = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] NonPublicIPv6 =
    [
        IPNetwork.Parse("2001::/23"), IPNetwork.Parse("2001:db8::/32"),
        IPNetwork.Parse("2002::/16"), IPNetwork.Parse("3fff::/20"),
    ];

    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);
    private readonly Func<string, Task<IPAddress[]>> resolve = resolver ?? (host => Dns.GetHostAddressesAsync(host));
    private readonly ConcurrentDictionary<(string Host, int Port), long> validated = new();
    private readonly ConcurrentDictionary<(string Host, int Port), Lazy<Task>> pending = new();

    public async Task<Uri> ValidateAsync(string url, bool useCache = true)
    {
        var target = ParseTarget(url);
        var host = target.IdnHost.TrimEnd('.');
        if (IPAddress.TryParse(host, out _))
            return target;

        var key = (host, target.Port);
        if (useCache && validated.TryGetValue(key, out var checkedAt) &&
            Stopwatch.GetElapsedTime(checkedAt) < CacheTtl)
            return target;

        var lookup = pending.GetOrAdd(key, _ => new Lazy<Task>(() => ValidateDnsAsync(host)));
        try
        {
            await lookup.Value;
            if (useCache)
                validated[key] = Stopwatch.GetTimestamp();
        }
        catch (UnsafeNetworkTargetException)
        {
            validated.TryRemove(key, out _);
            throw;
        }
        finally
        {
            pending.TryRemove(new KeyValuePair<(string Host, int Port), Lazy<Task>>(key, lookup));
        }
        return target;
    }

    private async Task ValidateDnsAsync(string host)
    {
        IPAddress[] addresses;
        try
        {
            addresses = await resolve(host).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception error) when (error is SocketException or TimeoutException or ArgumentException)
        {
            throw new UnsafeNetworkTargetException("Target hostname could not be safely resolved.", error);
        }
        if (addresses.Length == 0)
            throw new UnsafeNetworkTargetException("Target hostname did not resolve to an address.");
        if (addresses.Any(address => !IsPublic(address)))
            throw new UnsafeNetworkTargetException("Target hostname resolves to a non-public network address.");
    }

    internal static Uri ParseTarget(string url)
    {
        ValidateCharacters(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var target) || target.Scheme is not ("http" or "https"))
            throw new UnsafeNetworkTargetException("Only absolute HTTP and HTTPS targets are allowed.");
        var schemeEnd = url.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0)
            throw new UnsafeNetworkTargetException("Only absolute HTTP and HTTPS targets are allowed.");
        var authorityStart = schemeEnd + 3;
        var authority = url.AsSpan(authorityStart);
        var authorityEnd = authority.IndexOfAny('/', '?', '#');
        if (authorityEnd >= 0)
            authority = authority[..authorityEnd];
        if (authority.Contains('@') || target.UserInfo.Length > 0)
            throw new UnsafeNetworkTargetException("Credentials in target URLs are not allowed.");
        if (!target.IsDefaultPort)
            throw new UnsafeNetworkTargetException("Non-standard target ports are not allowed.");

        var host = target.IdnHost.TrimEnd('.');
        if (host == "localhost" || LocalSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
            throw new UnsafeNetworkTargetException("Local network targets are not allowed.");
        if (IPAddress.TryParse(host, out var ip))
        {
            if (!IsPublic(ip))
                throw new UnsafeNetworkTargetException("Private or non-public IP targets are not allowed.");
        }
        else if (!host.Contains('.') || host.Length > 253 || host.Split('.').Any(label => !DnsLabel().IsMatch(label)))
        {
            throw new UnsafeNetworkTargetException("Target hostname is invalid or has only one label.");
        }
        return target;
    }

    internal static void ValidateCharacters(string url)
    {
        if (string.IsNullOrEmpty(url) || char.IsWhiteSpace(url[0]) || char.IsWhiteSpace(url[^1]) ||
            url.Any(character => character < 0x20 || character is '\u007f' or '\\'))
            throw new UnsafeNetworkTargetException("Target URL contains unsafe characters.");
    }

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => !NonPublicIPv4.Any(network => network.Contains(address)),
            AddressFamily.InterNetworkV6 => address.ScopeId == 0 && GlobalUnicastIPv6.Contains(address)
                && !NonPublicIPv6.Any(network => network.Contains(address)),
            _ => false,
        };
    }

    [GeneratedRegex(@"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DnsLabel();
}
