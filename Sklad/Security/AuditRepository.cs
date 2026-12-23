using Npgsql;
using System.Net;
using System.Text;

namespace Sklad.Security;

public sealed class AuditRepository(NpgsqlDataSource database)
{
    public async Task WriteAsync(IPAddress ip, string action, string result, CancellationToken token)
    {
        await using var command = database.CreateCommand(
            "INSERT INTO audit_log (ip, action, result) VALUES (@ip, @action, @result)");
        command.Parameters.AddWithValue("ip", ip);
        command.Parameters.AddWithValue("action", Trim(action, 500));
        command.Parameters.AddWithValue("result", Trim(result, 200));
        await command.ExecuteNonQueryAsync(token);
    }

    public async Task<AuditPage> ListAsync(string? ip, string? result, int skip, int take, CancellationToken token)
    {
        var where = new StringBuilder(" WHERE TRUE");
        if (!string.IsNullOrWhiteSpace(ip))
            where.Append(" AND ip = @ip");
        if (!string.IsNullOrWhiteSpace(result))
            where.Append(" AND result ILIKE @result");

        var sql = new StringBuilder("SELECT id, ip::text, action, result, created_at FROM audit_log")
            .Append(where)
            .Append(" ORDER BY created_at DESC, id DESC LIMIT @take OFFSET @skip");

        var items = new List<AuditEntry>();
        await using (var command = database.CreateCommand(sql.ToString()))
        {
            AddFilters(command, ip, result);
            command.Parameters.AddWithValue("take", take);
            command.Parameters.AddWithValue("skip", skip);

            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                items.Add(new AuditEntry(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc)));
            }
        }

        long total;
        await using (var command = database.CreateCommand("SELECT count(*) FROM audit_log" + where))
        {
            AddFilters(command, ip, result);
            total = (long)(await command.ExecuteScalarAsync(token))!;
        }

        return new AuditPage(items, total, skip, take, ip, result);
    }

    private static void AddFilters(NpgsqlCommand command, string? ip, string? result)
    {
        if (!string.IsNullOrWhiteSpace(ip))
            command.Parameters.AddWithValue("ip", IPAddress.Parse(ip.Trim()));
        if (!string.IsNullOrWhiteSpace(result))
            command.Parameters.AddWithValue("result", $"%{result.Trim()}%");
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];
}

public record AuditEntry(long Id, string Ip, string Action, string Result, DateTime CreatedAtUtc)
{
    public string CreatedText => CreatedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");
}

public record AuditPage(
    IReadOnlyList<AuditEntry> Items,
    long Total,
    int Skip,
    int Take,
    string? Ip,
    string? Result)
{
    public bool HasMore => Skip + Items.Count < Total;
    public int NextSkip => Skip + Take;
}
