using Npgsql;

namespace Sklad.Data;

public record Report(long Id, int Accepted, int Suppliers, List<Issue> Errors);

public class ImportStore(NpgsqlDataSource db)
{
    public async Task<long> Save(ExcelReader data)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        async Task<object?> Run(string sql, params object[] values)
        {
            await using var cmd = new NpgsqlCommand(sql, connection, tx);
            foreach (var value in values) cmd.Parameters.Add(new NpgsqlParameter { Value = value });
            return await cmd.ExecuteScalarAsync();
        }

        var ids = new Dictionary<string,int>();
        foreach (var s in data.Suppliers.Values)
        {
            var id = await Run("""
                INSERT INTO suppliers(inn,name,city,phone,rating) VALUES ($1,$2,$3,$4,$5)
                ON CONFLICT (inn) DO UPDATE SET name=excluded.name, city=excluded.city,
                    phone=excluded.phone, rating=excluded.rating RETURNING id
                """,s.Inn,s.Name,s.City,s.Phone,s.Rating);
            ids.Add(s.Name,(int)id!);
        }
        int accepted = 0;
        foreach (var p in data.Products)
        {
            // Повторная загрузка не должна перезаписать остатки после бронирования.
            var id = await Run("""
                INSERT INTO products(sku,name,category,unit,stock,price,supplier_id,last_delivery)
                VALUES ($1,$2,$3,$4,$5,$6,$7,$8) ON CONFLICT (sku) DO NOTHING RETURNING id
                """,p.Sku,p.Name,p.Category,p.Unit,p.Stock,p.Price,ids[p.Supplier],p.Delivery);
            if (id == null) data.Errors.Add(new("Товары",p.Row,p.Sku + ": уже есть в базе"));
            else accepted++;
        }
        var batch = (long)(await Run("""
            INSERT INTO imports(accepted,rejected,supplier_count) VALUES ($1,$2,$3) RETURNING id
            """,accepted,data.Errors.Count,ids.Count))!;
        foreach (var e in data.Errors)
            await Run("INSERT INTO import_errors(import_id,sheet,row_number,reason) VALUES ($1,$2,$3,$4)",
                batch,e.Sheet,e.Row,e.Reason);
        await tx.CommitAsync();
        return batch;
    }

    public async Task<Report?> Get(long? id)
    {
        await using var cmd = db.CreateCommand("""
            SELECT i.id,i.accepted,i.supplier_count,e.sheet,e.row_number,e.reason
            FROM (SELECT * FROM imports WHERE id=coalesce($1,(SELECT max(id) FROM imports))) i
            LEFT JOIN import_errors e ON i.id=e.import_id ORDER BY e.sheet,e.row_number
            """);
        cmd.Parameters.Add(new NpgsqlParameter<long?> { TypedValue = id });
        await using var reader = await cmd.ExecuteReaderAsync();
        Report? report = null;
        while (await reader.ReadAsync())
        {
            report ??= new(reader.GetInt64(0),reader.GetInt32(1),reader.GetInt32(2),[]);
            if (!reader.IsDBNull(3)) report.Errors.Add(new(reader.GetString(3),reader.GetInt32(4),reader.GetString(5)));
        }
        return report;
    }
}
