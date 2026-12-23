using Sklad.Security;
using Xunit;

namespace Sklad.Tests;

public class AccessPolicyTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/Access")]
    [InlineData("/Audit")]
    [InlineData("/Import")]
    [InlineData("/Catalog")]
    public void Admin_is_allowed_everywhere(string path)
    {
        Assert.Equal(AccessDecision.Allow,
            AccessPolicy.Decide(AccessRole.Admin, false, "GET", path));
    }

    [Theory]
    [InlineData("/Catalog")]
    [InlineData("/Catalog/Details/1")]
    [InlineData("/catalog/details/1")]
    public void Client_reads_catalog(string path)
    {
        Assert.Equal(AccessDecision.Allow,
            AccessPolicy.Decide(AccessRole.Client, false, "GET", path));
    }

    [Fact]
    public void Client_posts_reservation()
    {
        Assert.Equal(AccessDecision.Allow,
            AccessPolicy.Decide(AccessRole.Client, false, "POST", "/Reservations/Create"));
    }

    [Fact]
    public void Client_cannot_get_reservation_endpoint()
    {
        Assert.Equal(AccessDecision.Forbid,
            AccessPolicy.Decide(AccessRole.Client, false, "GET", "/Reservations/Create"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/home")]
    [InlineData("/Home/Index")]
    public void Client_is_redirected_from_home(string path)
    {
        Assert.Equal(AccessDecision.RedirectToCatalog,
            AccessPolicy.Decide(AccessRole.Client, false, "GET", path));
    }

    [Theory]
    [InlineData("/Access")]
    [InlineData("/Audit")]
    [InlineData("/Import")]
    [InlineData("/Stock/Receive")]
    [InlineData("/Products/Create")]
    public void Client_cannot_open_admin_pages(string path)
    {
        Assert.Equal(AccessDecision.Forbid,
            AccessPolicy.Decide(AccessRole.Client, false, "GET", path));
    }

    [Theory]
    [InlineData(AccessRole.None)]
    [InlineData(AccessRole.Denied)]
    public void Unknown_or_denied_is_forbidden(AccessRole role)
    {
        Assert.Equal(AccessDecision.Forbid,
            AccessPolicy.Decide(role, false, "GET", "/Catalog"));
    }

    [Fact]
    public void Expired_admin_is_forbidden()
    {
        Assert.Equal(AccessDecision.Forbid,
            AccessPolicy.Decide(AccessRole.Admin, true, "GET", "/Access"));
    }

    [Theory]
    [InlineData(AccessRole.Admin, false, 1, false)]
    [InlineData(AccessRole.Admin, false, 2, true)]
    [InlineData(AccessRole.Admin, true, 1, true)]
    [InlineData(AccessRole.Client, false, 1, true)]
    [InlineData(AccessRole.Denied, false, 0, true)]
    public void Last_admin_cannot_be_revoked(
        AccessRole role, bool expired, long admins, bool expected)
    {
        Assert.Equal(expected, AccessPolicy.CanRevoke(role, expired, admins));
    }

    [Theory]
    [InlineData(200, "allowed")]
    [InlineData(302, "allowed")]
    [InlineData(403, "denied")]
    [InlineData(404, "error")]
    [InlineData(500, "error")]
    public void Audit_result_follows_status(int status, string expected)
    {
        Assert.Equal(expected, AuditResults.FromStatus(status));
    }
}
