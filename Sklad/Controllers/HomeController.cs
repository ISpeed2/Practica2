using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace Sklad.Controllers;

public class HomeController(NpgsqlDataSource database) : Controller
{
    public async Task<IActionResult> Index(CancellationToken token)
    {
        await using var query = database.CreateCommand(
            "SELECT (SELECT count(*) FROM products), (SELECT count(*) FROM suppliers)");
        await using var row = await query.ExecuteReaderAsync(token);
        await row.ReadAsync(token);
        return View(new WarehouseSummary(row.GetInt64(0), row.GetInt64(1)));
    }
}

public record WarehouseSummary(long Products, long Suppliers);
