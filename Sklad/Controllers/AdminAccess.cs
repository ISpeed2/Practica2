using System.Net;

namespace Sklad.Controllers;

internal static class AdminAccess
{
    public static bool Allowed(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip is null) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var config = context.RequestServices.GetRequiredService<IConfiguration>();
        return IPAddress.IsLoopback(ip) ||
            (IPAddress.TryParse(config["AdminIp"], out var admin) && ip.Equals(admin));
    }
}
