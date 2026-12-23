namespace Sklad.Security;

public static class AccessPolicy
{
    public static bool CanRevoke(AccessRole role, bool expired, long activeAdmins) =>
        !(role == AccessRole.Admin && !expired && activeAdmins <= 1);

    public static AccessDecision Decide(AccessRole role, bool expired, string method, string path)
    {
        if (expired)
            return AccessDecision.Forbid;

        return role switch
        {
            AccessRole.Admin => AccessDecision.Allow,
            AccessRole.Client => DecideForClient(method, path),
            _ => AccessDecision.Forbid
        };
    }

    private static AccessDecision DecideForClient(string method, string path)
    {
        var normalized = path.TrimEnd('/').ToLowerInvariant();

        if (normalized.Length == 0)
            return method.Equals("GET", StringComparison.OrdinalIgnoreCase)
                ? AccessDecision.RedirectToCatalog
                : AccessDecision.Forbid;

        if (normalized == "/home" || normalized == "/home/index")
            return method.Equals("GET", StringComparison.OrdinalIgnoreCase)
                ? AccessDecision.RedirectToCatalog
                : AccessDecision.Forbid;

        if (normalized == "/catalog" || normalized.StartsWith("/catalog/", StringComparison.Ordinal))
            return AccessDecision.Allow;

        if (normalized == "/reservations/create" &&
            method.Equals("POST", StringComparison.OrdinalIgnoreCase))
            return AccessDecision.Allow;

        return AccessDecision.Forbid;
    }
}
