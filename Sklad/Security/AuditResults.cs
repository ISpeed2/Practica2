namespace Sklad.Security;

public static class AuditResults
{
    public const string Allowed = "allowed";
    public const string Denied = "denied";
    public const string Redirect = "redirect";
    public const string Error = "error";

    public static string FromStatus(int statusCode) => statusCode switch
    {
        >= 500 => Error,
        StatusCodes.Status403Forbidden => Denied,
        >= 400 => Error,
        _ => Allowed
    };
}
