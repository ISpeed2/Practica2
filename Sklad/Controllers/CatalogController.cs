using Microsoft.AspNetCore.Mvc;
using Npgsql;
using System.Globalization;
using System.Text;

namespace Sklad.Controllers;

public class CatalogController(NpgsqlDataSource database) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? q, string? category, CancellationToken token)
    {
        var search = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        var selected = string.IsNullOrWhiteSpace(category) ? null : category.Trim();

        var categories = new List<string>();
        await using (var command = database.CreateCommand(
            "SELECT DISTINCT category FROM products ORDER BY category"))
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            while (await reader.ReadAsync(token))
                categories.Add(reader.GetString(0));
        }

        long total;
        await using (var command = database.CreateCommand("SELECT count(*) FROM products"))
            total = (long)(await command.ExecuteScalarAsync(token))!;

        var sql = new StringBuilder(
            "SELECT p.id, p.sku, p.name, p.category, p.unit, p.stock, p.price " +
            "FROM products p WHERE TRUE");
        var pattern = search is null ? null : $"%{EscapeLike(search.ToLowerInvariant())}%";
        if (pattern is not null)
            sql.Append($" AND {FoldedName} LIKE @pattern ESCAPE '\\'");
        if (selected is not null)
            sql.Append(" AND p.category = @category");
        sql.Append(" ORDER BY p.name, p.id");

        var items = new List<CatalogItem>();
        await using (var command = database.CreateCommand(sql.ToString()))
        {
            if (pattern is not null)
                command.Parameters.AddWithValue("pattern", pattern);
            if (selected is not null)
                command.Parameters.AddWithValue("category", selected);

            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                items.Add(new CatalogItem(
                    reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                    reader.GetString(3), reader.GetString(4), reader.GetInt32(5),
                    reader.GetDecimal(6)));
        }

        return View(new CatalogPage(search, selected, categories, items, total));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken token)
    {
        await using var command = database.CreateCommand("""
            SELECT p.id, p.sku, p.name, p.category, p.unit, p.stock, p.price,
                   p.last_delivery, s.name
            FROM products p
            JOIN suppliers s ON s.id = p.supplier_id
            WHERE p.id = @id
            """);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
            return NotFound();

        return View(new ProductCard(
            reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
            reader.GetString(4), reader.GetInt32(5), reader.GetDecimal(6),
            reader.GetFieldValue<DateOnly>(7), reader.GetString(8)));
    }

    // База из start.ps1 создаётся с --locale=C, а в C-локали Postgres lower() и ILIKE
    // не переводят кириллицу в нижний регистр. Поэтому регистр приводим явно, без
    // зависимости от локали и без расширений вроде citext или ICU-коллаций.
    private const string FoldedName =
        "translate(lower(p.name), " +
        "'АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ', " +
        "'абвгдеёжзийклмнопрстуфхцчшщъыьэюя')";

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

public record CatalogPage(
    string? Query,
    string? Category,
    IReadOnlyList<string> Categories,
    IReadOnlyList<CatalogItem> Items,
    long TotalProducts);

public record CatalogItem(
    int Id,
    string Sku,
    string Name,
    string Category,
    string Unit,
    int Stock,
    decimal Price)
{
    public bool OutOfStock => Stock == 0;
    public bool LowStock => Stock is > 0 and <= 3;
    public string PriceText => Display.Money(Price);
}

public record ProductCard(
    int Id,
    string Sku,
    string Name,
    string Category,
    string Unit,
    int Stock,
    decimal Price,
    DateOnly LastDelivery,
    string Supplier)
{
    public bool OutOfStock => Stock == 0;
    public string PriceText => Display.Money(Price);
    public string LastDeliveryText => LastDelivery.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}

internal static class Display
{
    private static readonly NumberFormatInfo Russian = NumberFormatInfo.GetInstance(
        CultureInfo.GetCultureInfo("ru-RU"));

    public static string Money(decimal value) => value.ToString("N2", Russian) + " ₽";
}
