using Microsoft.AspNetCore.Mvc;
using Sklad.Security;

namespace Sklad.Controllers;

public class AuditController(AuditRepository audit) : Controller
{
    private const int PageSize = 100;

    [HttpGet]
    public async Task<IActionResult> Index(
        string? ip, string? result, int skip, CancellationToken token)
    {
        ip = string.IsNullOrWhiteSpace(ip) ? null : ip.Trim();
        result = string.IsNullOrWhiteSpace(result) ? null : result.Trim();

        if (ip is not null && !IpAddressRules.TryParseIpv4(ip, out _))
        {
            TempData["Error"] = $"{ip} не похож на IPv4, фильтр по адресу сброшен.";
            ip = null;
        }

        var page = await audit.ListAsync(ip, result, Math.Max(0, skip), PageSize, token);
        return View(page);
    }
}
