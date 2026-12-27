using System.Net;
using System.Net.Sockets;

namespace WebFlux.Services;

/// <summary>
/// Where the HTTP client may connect, and how a request that met a limit is recognised.
/// </summary>
internal static class HttpLimits
{
    /// <summary>The name of the HTTP client WebFlux registers.</summary>
    public const string ClientName = "IHttpClientService";

    // IANA special-purpose IPv4 blocks that are not globally reachable, multicast and the reserved class E.
    private static readonly IPNetwork[] ReservedV4 =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12",
            "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15",
            "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
        }.Select(IPNetwork.Parse),
    ];

    // Global unicast IPv6 is 2000::/3; inside it, IETF protocol assignments (Teredo among them), documentation and 6to4,
    // which carries an IPv4 address of its own.
    private static readonly IPNetwork GlobalV6 = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] ReservedV6 =
        [.. new[] { "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20" }.Select(IPNetwork.Parse)];

    // NAT64: what an IPv6-only network resolves an IPv4 host to. The IPv4 address in the last four bytes decides.
    private static readonly IPNetwork Nat64 = IPNetwork.Parse("64:ff9b::/96");

    /// <summary>Makes a handler connect to public addresses only.</summary>
    public static void RequirePublicAddresses(HttpMessageHandler handler)
    {
        if (handler is not SocketsHttpHandler sockets)
        {
            throw new InvalidOperationException(
                $"PublicAddressesOnly needs a SocketsHttpHandler to check connections in; the HTTP client has a {handler.GetType().Name}.");
        }

        sockets.UseProxy = false;
        sockets.ConnectCallback = ConnectAsync;
    }

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);

        // The addresses checked are the ones connected to: resolving again would let the answer change in between.
        var allowed = Array.FindAll(addresses, IsPublic);
        if (allowed.Length == 0)
            throw new BlockedAddressException($"{host} has no public address, and only public addresses are allowed.");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Whether an address is a globally reachable unicast address.</summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        else if (Nat64.Contains(address))
            address = new IPAddress(address.GetAddressBytes().AsSpan(12));

        return address.AddressFamily == AddressFamily.InterNetwork
            ? !ReservedV4.Any(network => network.Contains(address))
            : GlobalV6.Contains(address) && !ReservedV6.Any(network => network.Contains(address));
    }

    /// <summary>Whether a request ended at one of the limits, which a second attempt cannot change.</summary>
    public static bool IsRefusal(Exception exception) => IsBlockedAddress(exception) || IsTooLarge(exception);

    /// <summary>Whether a request was refused because its host has no public address.</summary>
    public static bool IsBlockedAddress(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is BlockedAddressException)
                return true;
        }

        return false;
    }

    /// <summary>Whether a response was larger than the client accepts.</summary>
    public static bool IsTooLarge(Exception? exception) =>
        exception is HttpRequestException { HttpRequestError: HttpRequestError.ConfigurationLimitExceeded };

    private sealed class BlockedAddressException(string message) : IOException(message);
}
