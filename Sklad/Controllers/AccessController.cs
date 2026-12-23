using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Sklad.Security;

namespace Sklad.Controllers;

public class AccessController(AccessRepository access, IOptions<AccessOptions> options) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var minutes = Math.Max(1, options.Value.SessionMinutes);
        var entries = await access.ListAsync(token);
        var sessions = await access.ActiveSessionsAsync(TimeSpan.FromMinutes(minutes), token);
        return View(new AccessPage(entries, sessions, minutes));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Grant(
        string? ip, string? role, string? device, string? comment, int? hours,
        CancellationToken token)
    {
        if (!IpAddressRules.TryParseIpv4(ip, out var address))
            return Fail("Адрес должен быть IPv4, например 192.168.1.20.");

        var parsedRole = AccessRepository.ParseRole(role ?? string.Empty);
        if (parsedRole == AccessRole.None)
            return Fail("Выберите роль: администратор, клиент или запрет.");

        var fallback = parsedRole == AccessRole.Admin ? 0 : IpAddressRules.DefaultClientHours;
        if (!IpAddressRules.TryResolveHours(hours, required: false, fallback, out var hoursValue))
            return Fail($"Срок задаётся целым числом часов от {IpAddressRules.MinHours} до {IpAddressRules.MaxHours}.");

        var expires = hoursValue == 0 ? (DateTime?)null : DateTime.UtcNow.AddHours(hoursValue);
        var created = await access.CreateAsync(address, parsedRole, Clean(device), Clean(comment), expires, token);
        if (!created)
            return Fail($"Адрес {address} уже есть в списке.");

        TempData["Success"] = $"Доступ для {address} выдан.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Extend(string? ip, int? hours, CancellationToken token)
    {
        if (!IpAddressRules.TryParseIpv4(ip, out var address))
            return Fail("Адрес должен быть IPv4.");

        if (!IpAddressRules.TryResolveHours(hours, required: true, 0, out var hoursValue) || hoursValue == 0)
            return Fail($"Укажите срок продления от {IpAddressRules.MinHours} до {IpAddressRules.MaxHours} часов.");

        var expires = await access.ExtendAsync(address, hoursValue, token);
        if (expires is null)
            return Fail($"Адреса {address} нет в списке.");

        TempData["Success"] =
            $"Доступ для {address} продлён до {expires.Value.ToLocalTime():dd.MM.yyyy HH:mm}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(string? ip, CancellationToken token)
    {
        if (!IpAddressRules.TryParseIpv4(ip, out var address))
            return Fail("Адрес должен быть IPv4.");

        var state = await access.FindAsync(address, token);
        if (state.Role == AccessRole.None)
            return Fail($"Адреса {address} нет в списке.");

        if (!AccessPolicy.CanRevoke(state.Role, state.IsExpired(DateTime.UtcNow),
                await access.CountActiveAdminsAsync(token)))
            return Fail("Нельзя отозвать последнего администратора.");

        await access.DeleteAsync(address, token);
        TempData["Success"] = $"Доступ для {address} отозван.";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public record AccessPage(
    IReadOnlyList<AccessEntry> Entries,
    IReadOnlyList<AccessSession> Sessions,
    int SessionMinutes)
{
    public IReadOnlyDictionary<string, AccessSession> SessionsByIp =>
        Sessions.ToDictionary(session => session.Ip, session => session);
}
