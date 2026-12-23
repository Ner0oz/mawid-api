using Microsoft.AspNetCore.HttpOverrides;

namespace Mawid.Api.Common;

public static class ProxySetup
{
    /// <summary>
    /// Behind a hosting proxy every connection comes from the proxy, so rate limits would treat all users as one.
    /// Set Proxy:ClientIpHeader to a header that the proxy always overwrites. Never use one that callers can set.
    /// </summary>
    public static void UseClientIpFromProxy(this WebApplication app)
    {
        if (app.Configuration["Proxy:ClientIpHeader"] is not { Length: > 0 } header)
        {
            return;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardedForHeaderName = header,
        };
        // The host's proxy addresses aren't published, and the app can only be reached through them.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        app.UseForwardedHeaders(options);
    }
}
