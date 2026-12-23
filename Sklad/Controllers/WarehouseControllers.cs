using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Sklad.Data;

namespace Sklad.Controllers;

[AutoValidateAntiforgeryToken]
public abstract class WarehouseController : Controller
{
    protected bool IsAdmin => HttpContext.Items["SkladRole"] as string == "admin";
    protected static decimal Price(string? value) =>
        decimal.TryParse(value?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var price) ? price : 0;

    protected async Task<IActionResult> Apply(string action, Func<Task<bool>> operation,
        string failure, int? reservationProduct = null)
    {
        if (reservationProduct == null && !IsAdmin) return StatusCode(403);
        bool success = false;
        try
        {
            if (ModelState.IsValid) success = await operation();
            else failure = "Проверьте обязательные поля и формат значений.";
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        {
            failure = "Этот артикул уже существует.";
        }
        catch (PostgresException ex) when (ex.SqlState == "23503")
        {
            failure = "Проверьте поставщика. Товар с бронями удалить нельзя.";
        }
        var result = success ? "Готово: " + action : failure;
        HttpContext.Items["AuditAction"] = success ? action : $"{action}: {failure}";
        HttpContext.Items["AuditResult"] = success ? "allowed" : "error";
        TempData[success ? "Success" : "Error"] = result;
        if (reservationProduct is int id)
            return RedirectToAction("Details", "Catalog", new { id });
        return RedirectToAction("Index", "Products");
    }
}

public class ReservationsController(Warehouse store) : WarehouseController
{
    [HttpPost]
    public async Task<IActionResult> Create(int productId, int quantity)
    {
        var ip = HttpContext.Connection.RemoteIpAddress;
        if (ip == null) return StatusCode(403);
        if (productId <= 0) return BadRequest();
        return await Apply($"Бронь № товара {productId}, количество {quantity}",
            () => store.Reserve(productId, quantity, ip),
            "Проверьте количество: недостаточно остатка или товар недоступен.", productId);
    }
}

public class StockController(Warehouse store) : WarehouseController
{
    [HttpPost]
    public Task<IActionResult> Receive(int productId, int quantity) =>
        Apply($"Приёмка товара №{productId}: {quantity}", () => store.Receive(productId, quantity),
            "Проверьте товар и количество поставки.");

    [HttpPost]
    public Task<IActionResult> WriteOff(int productId, int quantity) =>
        Apply($"Списание товара №{productId}: {quantity}", () => store.WriteOff(productId, quantity),
            "Проверьте количество и доступный остаток.");

    [HttpPost]
    public Task<IActionResult> ChangePrice(int productId, string price) =>
        Apply($"Цена товара №{productId}: {Price(price)} ₽", () => store.ChangePrice(productId, Price(price)),
            "Проверьте товар и цену: больше нуля, не более двух знаков после запятой.");
}

public record AdminProduct(int Id, ProductInput Data, int Stock, decimal Price);
public record AdminPage(List<AdminProduct> Products, Dictionary<int,string> Suppliers);

public class ProductsController(Warehouse store, NpgsqlDataSource db) : WarehouseController
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        if (!IsAdmin) return StatusCode(403);
        var model = new AdminPage([], []);
        await using var cmd = db.CreateCommand("""
            SELECT id,name FROM suppliers ORDER BY name;
            SELECT id,sku,name,category,unit,supplier_id,last_delivery,stock,price FROM products ORDER BY name
            """);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) model.Suppliers.Add(r.GetInt32(0), r.GetString(1));
        await r.NextResultAsync();
        while (await r.ReadAsync())
            model.Products.Add(new(r.GetInt32(0), new(r.GetString(1),r.GetString(2),r.GetString(3),
                r.GetString(4),r.GetInt32(5),r.GetFieldValue<DateOnly>(6)),r.GetInt32(7),r.GetDecimal(8)));
        return View(model);
    }

    [HttpPost]
    public Task<IActionResult> Create([Bind(Prefix="")] ProductInput product, int? stock, string price) =>
        Apply($"Создание товара {product.Sku}", () => store.Create(product, stock ?? -1, Price(price)),
            "Проверьте артикул ART-####, дату, остаток, цену и поставщика.");

    [HttpPost]
    public Task<IActionResult> Edit(int id, [Bind(Prefix="")] ProductInput product) =>
        Apply($"Изменение товара №{id}", () => store.Edit(id, product), "Проверьте товар, артикул и дату.");

    [HttpPost]
    public Task<IActionResult> Delete(int id) =>
        Apply($"Удаление товара №{id}", () => store.Delete(id), "Товар не найден.");
}
