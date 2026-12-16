using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Common.Hosting;

public static class ForwardedHeadersExtensions
{
    // Proxies in front of the services (the Angular dev server locally, a reverse proxy on a server) use private or loopback addresses.
    private static readonly string[] TrustedNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8", "::1/128"];

    /// <summary>
    /// Restores the real client IP from <c>X-Forwarded-For</c> when the request comes through a trusted proxy
    /// (the Angular dev server or a reverse proxy in front of the services). Without this, every request appears
    /// to come from the proxy and per-client rate limits would be shared by all users.
    /// Only the nearest hop is trusted (ForwardLimit = 1), so a client cannot spoof its address through the header.
    /// </summary>
    public static IServiceCollection AddTrustedProxyForwarding(this IServiceCollection services)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var network in TrustedNetworks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
        return services;
    }

}
