using Microsoft.AspNetCore.Mvc;
using Sklad.Data;
using System.Net;

namespace Sklad.Controllers;

public class ImportController(ImportStore store, ILogger<ImportController> log) : Controller
{
    private bool Local => HttpContext.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);

    [HttpGet]
    public async Task<IActionResult> Index(long? id)
    {
        if (!Local) return StatusCode(403);
        var report = await store.Get(id);
        return id.HasValue && report == null ? NotFound() : View(report);
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(6000000)]
    public async Task<IActionResult> Upload(IFormFile? file)
    {
        if (!Local) return StatusCode(403);
        IActionResult Error(string message)
        {
            TempData["Error"] = message;
            return RedirectToAction("Index");
        }
        if (file is null || file.Length is 0 or > 5242880 ||
            !file.FileName.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase))
            return Error("Выберите непустой файл .xlsx до 5 МБ.");
        ExcelReader data;
        try
        {
            using var stream = file.OpenReadStream();
            data = ExcelReader.Read(stream, DateOnly.FromDateTime(DateTime.Today));
        }
        catch (InvalidDataException ex) { return Error(ex.Message); }
        catch (Exception ex)
        {
            log.LogWarning(ex,"Invalid workbook");
            return Error("Не удалось прочитать книгу. Проверьте формат Excel.");
        }
        try { return RedirectToAction("Index",new { id = await store.Save(data) }); }
        catch (Npgsql.NpgsqlException ex)
        {
            log.LogError(ex,"Import failed");
            return Error("Не удалось сохранить данные. Проверьте ИНН и названия поставщиков.");
        }
    }
}
