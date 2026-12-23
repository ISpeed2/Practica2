using System.Net;

namespace Sklad.Security;

public sealed class AccessMiddleware(
    RequestDelegate next,
    AccessRepository access,
    AuditRepository audit,
    ILogger<AccessMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (IsStaticAsset(context.Request.Path))
        {
            await next(context);
            return;
        }

        var ip = context.Connection.RemoteIpAddress;
        context.Items["SkladIp"] = ip?.ToString() ?? "0.0.0.0";

        AccessState state;
        try
        {
            state = await access.FindAsync(ip, context.RequestAborted);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Access lookup failed for {Ip}", ip);
            state = new AccessState(AccessRole.None, null);
        }

        var expired = state.IsExpired(DateTime.UtcNow);
        context.Items["SkladRole"] = RoleName(state.Role, expired);

        var decision = AccessPolicy.Decide(
            state.Role, expired, context.Request.Method, context.Request.Path.Value ?? "/");

        if (decision == AccessDecision.RedirectToCatalog)
        {
            context.Items["AuditResult"] = "redirect";
            context.Response.Redirect("/Catalog");
            await WriteAuditAsync(context, ip, $"{context.Request.Method} {context.Request.Path}");
            return;
        }

        if (decision == AccessDecision.Forbid)
        {
            context.Items["AuditResult"] = "denied";
            context.Response.StatusCode = StatusCodes.Status403Forbidden;

            var original = context.Request.Path;
            context.Request.Path = "/Error/Forbidden";
            try
            {
                await next(context);
            }
            finally
            {
                context.Request.Path = original;
            }

            await WriteAuditAsync(context, ip, $"{context.Request.Method} {context.Request.Path}");
            return;
        }

        try
        {
            await next(context);
        }
        finally
        {
            await WriteAuditAsync(context, ip, null);
        }
    }

    private async Task WriteAuditAsync(HttpContext context, IPAddress? ip, string? fallbackAction)
    {
        try
        {
            var action = context.Items["AuditAction"] as string
                         ?? fallbackAction
                         ?? $"{context.Request.Method} {context.Request.Path}";
            var result = context.Items["AuditResult"] as string
                         ?? AuditResults.FromStatus(context.Response.StatusCode);

            await audit.WriteAsync(ip ?? IPAddress.None, action, result, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Audit write failed for {Path}", context.Request.Path);
        }
    }

    private static string RoleName(AccessRole role, bool expired) => expired
        ? "expired"
        : role switch
        {
            AccessRole.Admin => "admin",
            AccessRole.Client => "client",
            AccessRole.Denied => "denied",
            _ => "none"
        };

    private static bool IsStaticAsset(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase)
               || value.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
               || value.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
               || value.StartsWith("/Sklad.styles.css", StringComparison.OrdinalIgnoreCase)
               || value.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase);
    }
}
