using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using System.Net;

namespace Sklad.Security;

public static class AccessControlExtensions
{
    public static IServiceCollection AddSkladAccess(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AccessOptions>(configuration.GetSection("Access"));
        services.AddSingleton<AccessRepository>();
        services.AddSingleton<AuditRepository>();
        return services;
    }

    public static WebApplication UseSkladAccess(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<AccessOptions>>().Value;
        if (options.TrustedProxies.Length > 0)
            app.UseForwardedHeaders(BuildForwardedHeaders(options));

        var repository = app.Services.GetRequiredService<AccessRepository>();
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Sklad.Access");
        try
        {
            if (repository.EnsureBootstrapAsync(options.BootstrapAdminIp, CancellationToken.None)
                    .GetAwaiter().GetResult())
                logger.LogWarning("Bootstrap admin created for {Ip}", options.BootstrapAdminIp);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Access bootstrap skipped: database is not ready");
        }

        app.UseMiddleware<AccessMiddleware>();
        app.UseRouting();
        return app;
    }

    internal static ForwardedHeadersOptions BuildForwardedHeaders(AccessOptions options)
    {
        var forwarded = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1
        };

        foreach (var entry in options.TrustedProxies)
        {
            var value = entry.Trim();
            if (value.Length == 0)
                continue;

            if (value.Contains('/'))
            {
                var parts = value.Split('/', 2);
                if (IPAddress.TryParse(parts[0], out var network) &&
                    int.TryParse(parts[1], out var prefix))
                    forwarded.KnownIPNetworks.Add(new System.Net.IPNetwork(network, prefix));
            }
            else if (IPAddress.TryParse(value, out var proxy))
            {
                forwarded.KnownProxies.Add(proxy);
            }
        }

        return forwarded;
    }
}
