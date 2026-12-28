namespace WebFlux.Services;

/// <summary>
/// Keeps an HTTP client of your own to public internet addresses, with the check
/// <c>WebFluxConfiguration.Http.PublicAddressesOnly</c> gives the client WebFlux registers.
/// </summary>
public static class PublicAddresses
{
    /// <summary>
    /// Makes a handler refuse loopback, private, link-local (cloud metadata) and other reserved addresses at the moment of
    /// the connection, so a DNS name that resolves to one and a redirect to one are refused too. It sets the handler's
    /// <see cref="SocketsHttpHandler.ConnectCallback"/> and turns its proxy off: behind a proxy the address is not known.
    /// </summary>
    /// <param name="handler">The handler, before its first request.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The handler has already sent a request.</exception>
    public static void Require(SocketsHttpHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        HttpLimits.RequirePublicAddresses(handler);
    }

    /// <summary>Whether a request failed because its host has no public address. Trying again does not change that.</summary>
    /// <param name="exception">What the request threw; the exceptions inside it are looked at too.</param>
    public static bool IsRefusal(Exception? exception) => HttpLimits.IsBlockedAddress(exception);
}
