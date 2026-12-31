using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = Microsoft.AspNetCore.HttpOverrides.IPNetwork;

namespace SocialBackEnd.Presentation.Extensions;

public static class ProxyExtensions
{
    /// <summary>
    /// Behind a reverse proxy, takes the visitor's address and scheme from its headers. Only the proxies listed in
    /// "ReverseProxy:Known" (addresses or networks) are believed: anyone else could write a false address into the header and
    /// so avoid the request limit. An empty list means there is no proxy.
    /// </summary>
    public static IApplicationBuilder UseKnownProxies(this IApplicationBuilder app, IConfiguration configuration)
    {
        var known = configuration.GetSection("ReverseProxy:Known").Get<string[]>() ?? [];
        if (known.Length == 0) return app;

        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
        // The defaults trust the local machine.
        options.KnownProxies.Clear();
        options.KnownNetworks.Clear();
        foreach (var entry in known)
        {
            if (entry.Contains('/')) options.KnownNetworks.Add(IPNetwork.Parse(entry));
            else options.KnownProxies.Add(IPAddress.Parse(entry));
        }

        return app.UseForwardedHeaders(options);
    }
}
