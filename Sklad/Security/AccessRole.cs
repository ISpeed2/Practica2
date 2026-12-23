namespace Sklad.Security;

public enum AccessRole
{
    None,
    Admin,
    Client,
    Denied
}

public enum AccessDecision
{
    Allow,
    RedirectToCatalog,
    Forbid
}

public readonly record struct AccessState(AccessRole Role, DateTime? ExpiresAtUtc)
{
    public bool IsExpired(DateTime nowUtc) => ExpiresAtUtc is { } expires && expires <= nowUtc;
}

public sealed class AccessOptions
{
    public string? BootstrapAdminIp { get; set; } = "127.0.0.1";

    public int SessionMinutes { get; set; } = 30;

    public string[] TrustedProxies { get; set; } =
    [
        "127.0.0.1",
        "::1",
        "10.0.0.0/8",
        "172.16.0.0/12",
        "192.168.0.0/16"
    ];
}
