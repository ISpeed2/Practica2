using System.Net;
using Npgsql;

namespace Sklad.Data;

public record ProductInput(string Sku, string Name, string Category, string Unit,
    int SupplierId, DateOnly LastDelivery)
{
    public bool Valid => !string.IsNullOrWhiteSpace(Sku) &&
        System.Text.RegularExpressions.Regex.IsMatch(Sku.Trim(), "^ART-[0-9]{4}$") &&
        !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Category) &&
        !string.IsNullOrWhiteSpace(Unit) && SupplierId > 0 && LastDelivery != default &&
        LastDelivery <= DateOnly.FromDateTime(DateTime.Today);
}

public class Warehouse(NpgsqlDataSource db)
{
    public static bool ValidPrice(decimal price) =>
        price > 0 && price < 1000000000000m && decimal.Round(price, 2) == price;

    private async Task<bool> Execute(string sql, params object[] args)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var arg in args) cmd.Parameters.Add(new NpgsqlParameter { Value = arg });
        return await cmd.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> Reserve(int id, int quantity, IPAddress ip)
    {
        if (quantity <= 0) return false;
        try
        {
            // The database trigger owns the stock decrement, including for direct INSERTs.
            return await Execute("INSERT INTO reservations(product_id,quantity,client_ip) VALUES ($1,$2,$3)",
                id, quantity, ip);
        }
        catch (PostgresException ex) when (ex.SqlState == "P1001") { return false; }
    }

    public Task<bool> Receive(int id, int quantity) => Execute("""
        UPDATE products SET stock=stock+$2, last_delivery=CURRENT_DATE
        WHERE id=$1 AND $2>0 AND stock::bigint+$2<=2147483647
        """, id, quantity);

    public Task<bool> WriteOff(int id, int quantity) => Execute("""
        UPDATE products SET stock=stock-$2 WHERE id=$1 AND $2>0 AND stock>=$2
        """, id, quantity);

    public Task<bool> ChangePrice(int id, decimal price) => ValidPrice(price)
        ? Execute("UPDATE products SET price=$2 WHERE id=$1", id, price)
        : Task.FromResult(false);

    public Task<bool> Create(ProductInput p, int stock, decimal price) =>
        p.Valid && stock >= 0 && ValidPrice(price) ? Execute("""
        INSERT INTO products(sku,name,category,unit,supplier_id,last_delivery,stock,price)
        VALUES ($1,$2,$3,$4,$5,$6,$7,$8)
        """, p.Sku.Trim(), p.Name.Trim(), p.Category.Trim(), p.Unit.Trim(), p.SupplierId,
            p.LastDelivery, stock, price) : Task.FromResult(false);

    public Task<bool> Edit(int id, ProductInput p) => p.Valid ? Execute("""
        UPDATE products SET sku=$2,name=$3,category=$4,unit=$5,supplier_id=$6,last_delivery=$7
        WHERE id=$1
        """, id, p.Sku.Trim(), p.Name.Trim(), p.Category.Trim(), p.Unit.Trim(),
            p.SupplierId, p.LastDelivery) : Task.FromResult(false);

    public Task<bool> Delete(int id) => Execute("DELETE FROM products WHERE id=$1", id);
}
