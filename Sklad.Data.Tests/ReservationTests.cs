using System.Net;
using Npgsql;
using Sklad.Data;

namespace Sklad.Data.Tests;

public class ReservationTests
{
    public sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SKLAD_TEST_DB")))
                Skip = "Set SKLAD_TEST_DB to a PostgreSQL test connection string.";
        }
    }

    [PostgreSqlFact]
    [Trait("Category", "Integration")]
    public async Task OnlyOneClientCanReserveLastItem()
    {
        var schema = "test_" + Guid.NewGuid().ToString("N");
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SKLAD_TEST_DB"))
            { SearchPath = schema, Pooling = false };
        await using var db = NpgsqlDataSource.Create(settings.ConnectionString);
        async Task Run(string sql)
        {
            await using var cmd = db.CreateCommand(sql);
            await cmd.ExecuteNonQueryAsync();
        }
        await Run($"CREATE SCHEMA {schema}");
        try
        {
            await Run(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
            await Run("""
                INSERT INTO suppliers(inn,name,rating) VALUES ('123','test',5);
                INSERT INTO products(sku,name,category,unit,stock,price,supplier_id,last_delivery)
                VALUES ('ART-1001','test','test','pcs',1,10,1,CURRENT_DATE);
                """);
            var store = new Warehouse(db);
            var results = await Task.WhenAll(
                store.Reserve(1,1,IPAddress.Parse("192.0.2.1")),
                store.Reserve(1,1,IPAddress.Parse("192.0.2.2")));
            Assert.Single(results, success => success);
            Assert.False(await store.Reserve(1,1,IPAddress.Loopback));
            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                Run("INSERT INTO reservations(product_id,client_ip,quantity) VALUES (1,'127.0.0.1',1)"));
            Assert.Equal("P1001", error.SqlState);
            await using var check = db.CreateCommand(
                "SELECT stock=0 AND (SELECT count(*) FROM reservations)=1 FROM products WHERE id=1");
            Assert.Equal(true, await check.ExecuteScalarAsync());
        }
        finally { await Run($"DROP SCHEMA {schema} CASCADE"); }
    }
}
