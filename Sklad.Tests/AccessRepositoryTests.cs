using Npgsql;
using Sklad.Security;
using System.Net;
using Xunit;

namespace Sklad.Tests;

public class AccessRepositoryTests
{
    private static readonly object Gate = new();
    private static bool _schemaApplied;

    private static NpgsqlDataSource? CreateDatabase()
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Sklad");
        if (string.IsNullOrWhiteSpace(connection))
            return null;

        var dataSource = NpgsqlDataSource.Create(connection);
        lock (Gate)
        {
            if (!_schemaApplied)
            {
                var schema = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema.sql"));
                using var command = dataSource.CreateCommand(schema);
                command.ExecuteNonQuery();
                _schemaApplied = true;
            }
        }

        return dataSource;
    }

    [SkippableFact]
    public async Task Grant_and_find_roundtrip()
    {
        await using var database = CreateDatabase();
        Skip.If(database is null, "Не задана переменная ConnectionStrings__Sklad");

        var repository = new Security.AccessRepository(database!);
        var ip = IPAddress.Parse("10.99.0.1");
        await repository.DeleteAsync(ip, CancellationToken.None);

        var expires = DateTime.UtcNow.AddHours(2);
        Assert.True(await repository.CreateAsync(
            ip, AccessRole.Client, "тест", "integration", expires, CancellationToken.None));

        var state = await repository.FindAsync(ip, CancellationToken.None);
        Assert.Equal(AccessRole.Client, state.Role);
        Assert.Contains(await repository.ListAsync(CancellationToken.None), entry => entry.Ip == ip.ToString());
        Assert.NotNull(state.ExpiresAtUtc);
        Assert.True(Math.Abs((state.ExpiresAtUtc!.Value - expires).TotalSeconds) < 2);

        Assert.False(await repository.CreateAsync(
            ip, AccessRole.Client, null, null, null, CancellationToken.None));

        await repository.DeleteAsync(ip, CancellationToken.None);
    }

    [SkippableFact]
    public async Task Extend_moves_expiry_forward()
    {
        await using var database = CreateDatabase();
        Skip.If(database is null, "Не задана переменная ConnectionStrings__Sklad");

        var repository = new Security.AccessRepository(database!);
        var ip = IPAddress.Parse("10.99.0.2");
        await repository.DeleteAsync(ip, CancellationToken.None);

        var start = DateTime.UtcNow.AddHours(1);
        await repository.CreateAsync(ip, AccessRole.Client, null, null, start, CancellationToken.None);

        var extended = await repository.ExtendAsync(ip, 5, CancellationToken.None);
        Assert.NotNull(extended);
        Assert.True(Math.Abs((extended!.Value - start.AddHours(5)).TotalMinutes) < 1);

        await repository.DeleteAsync(ip, CancellationToken.None);
    }

    [SkippableFact]
    public async Task Expired_entry_is_reported_as_expired()
    {
        await using var database = CreateDatabase();
        Skip.If(database is null, "Не задана переменная ConnectionStrings__Sklad");

        var repository = new Security.AccessRepository(database!);
        var ip = IPAddress.Parse("10.99.0.3");
        await repository.DeleteAsync(ip, CancellationToken.None);

        await repository.CreateAsync(
            ip, AccessRole.Client, null, null, DateTime.UtcNow.AddMinutes(-5), CancellationToken.None);

        var state = await repository.FindAsync(ip, CancellationToken.None);
        Assert.Equal(AccessRole.Client, state.Role);
        Assert.True(state.IsExpired(DateTime.UtcNow));

        await repository.DeleteAsync(ip, CancellationToken.None);
    }

    [SkippableFact]
    public async Task Active_admins_are_counted()
    {
        await using var database = CreateDatabase();
        Skip.If(database is null, "Не задана переменная ConnectionStrings__Sklad");

        var repository = new Security.AccessRepository(database!);
        var first = IPAddress.Parse("10.99.0.4");
        var second = IPAddress.Parse("10.99.0.5");
        await repository.DeleteAsync(first, CancellationToken.None);
        await repository.DeleteAsync(second, CancellationToken.None);

        var before = await repository.CountActiveAdminsAsync(CancellationToken.None);
        await repository.CreateAsync(first, AccessRole.Admin, null, null, null, CancellationToken.None);
        await repository.CreateAsync(second, AccessRole.Admin, null, null,
            DateTime.UtcNow.AddMinutes(-1), CancellationToken.None);

        Assert.Equal(before + 1, await repository.CountActiveAdminsAsync(CancellationToken.None));

        await repository.DeleteAsync(first, CancellationToken.None);
        await repository.DeleteAsync(second, CancellationToken.None);
    }

    [SkippableFact]
    public async Task Audit_rows_are_written_and_filtered()
    {
        await using var database = CreateDatabase();
        Skip.If(database is null, "Не задана переменная ConnectionStrings__Sklad");

        var audit = new AuditRepository(database!);
        var ip = IPAddress.Parse("10.99.0.6");
        var token = "test-" + Guid.NewGuid().ToString("N")[..8];

        await audit.WriteAsync(ip, "POST /Stock/WriteOff product=1 qty=2", token, CancellationToken.None);
        await audit.WriteAsync(ip, "GET /Access", "allowed", CancellationToken.None);

        var page = await audit.ListAsync("10.99.0.6", token, 0, 50, CancellationToken.None);
        Assert.NotEmpty(page.Items);
        Assert.All(page.Items, entry => Assert.Contains(token, entry.Result));
        Assert.Contains(page.Items, entry => entry.Action.Contains("qty=2"));

        await using var cleanup = database!.CreateCommand("DELETE FROM audit_log WHERE ip = @ip");
        cleanup.Parameters.AddWithValue("ip", ip);
        await cleanup.ExecuteNonQueryAsync();
    }
}
