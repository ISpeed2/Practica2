using Npgsql;
using NpgsqlTypes;
using System.Net;

namespace Sklad.Security;

public sealed class AccessRepository(NpgsqlDataSource database)
{
    public async Task<AccessState> FindAsync(IPAddress? ip, CancellationToken token)
    {
        if (ip is null)
            return new AccessState(AccessRole.None, null);

        await using var command = database.CreateCommand(
            "SELECT role, expires_at FROM ip_access WHERE ip = @ip");
        command.Parameters.AddWithValue("ip", ip);

        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
            return new AccessState(AccessRole.None, null);

        var role = ParseRole(reader.GetString(0));
        var expires = reader.IsDBNull(1)
            ? (DateTime?)null
            : DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc);
        return new AccessState(role, expires);
    }

    public async Task<IReadOnlyList<AccessEntry>> ListAsync(CancellationToken token)
    {
        await using var command = database.CreateCommand("""
            SELECT ip::text, role, device, comment, expires_at
            FROM ip_access
            ORDER BY CASE role WHEN 'admin' THEN 0 WHEN 'client' THEN 1 ELSE 2 END, ip
            """);

        var entries = new List<AccessEntry>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            entries.Add(new AccessEntry(
                reader.GetString(0),
                ParseRole(reader.GetString(1)),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc)));
        }

        return entries;
    }

    public async Task<bool> CreateAsync(
        IPAddress ip, AccessRole role, string? device, string? comment, DateTime? expiresAtUtc,
        CancellationToken token)
    {
        await using var command = database.CreateCommand("""
            INSERT INTO ip_access (ip, role, device, comment, expires_at)
            VALUES (@ip, @role, @device, @comment, @expires_at)
            ON CONFLICT (ip) DO NOTHING
            """);
        command.Parameters.AddWithValue("ip", ip);
        command.Parameters.AddWithValue("role", RoleName(role));
        command.Parameters.AddWithValue("device", NpgsqlDbType.Text, (object?)device ?? DBNull.Value);
        command.Parameters.AddWithValue("comment", NpgsqlDbType.Text, (object?)comment ?? DBNull.Value);
        command.Parameters.AddWithValue("expires_at", NpgsqlDbType.TimestampTz, (object?)expiresAtUtc ?? DBNull.Value);

        return await command.ExecuteNonQueryAsync(token) > 0;
    }

    public async Task<DateTime?> ExtendAsync(IPAddress ip, int hours, CancellationToken token)
    {
        await using var command = database.CreateCommand("""
            UPDATE ip_access
            SET expires_at = GREATEST(COALESCE(expires_at, now()), now()) + make_interval(hours => @hours)
            WHERE ip = @ip
            RETURNING expires_at
            """);
        command.Parameters.AddWithValue("ip", ip);
        command.Parameters.AddWithValue("hours", hours);

        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
            return null;

        return DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc);
    }

    public async Task<bool> DeleteAsync(IPAddress ip, CancellationToken token)
    {
        await using var command = database.CreateCommand("DELETE FROM ip_access WHERE ip = @ip");
        command.Parameters.AddWithValue("ip", ip);
        return await command.ExecuteNonQueryAsync(token) > 0;
    }

    public async Task<long> CountActiveAdminsAsync(CancellationToken token)
    {
        await using var command = database.CreateCommand(
            "SELECT count(*) FROM ip_access WHERE role = 'admin' AND (expires_at IS NULL OR expires_at > now())");
        return (long)(await command.ExecuteScalarAsync(token))!;
    }

    public async Task<IReadOnlyList<AccessSession>> ActiveSessionsAsync(TimeSpan window, CancellationToken token)
    {
        await using var command = database.CreateCommand("""
            SELECT ip::text, max(created_at) AS last_seen, count(*) AS hits
            FROM audit_log
            WHERE created_at > now() - @window
            GROUP BY ip
            ORDER BY last_seen DESC
            LIMIT 50
            """);
        command.Parameters.AddWithValue("window", window);

        var sessions = new List<AccessSession>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            sessions.Add(new AccessSession(
                reader.GetString(0),
                DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc),
                reader.GetInt64(2)));
        }

        return sessions;
    }

    public async Task<bool> EnsureBootstrapAsync(string? bootstrapIp, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(bootstrapIp))
            return false;
        if (!IpAddressRules.TryParseIpv4(bootstrapIp, out var ip))
            return false;
        if (await CountActiveAdminsAsync(token) > 0)
            return false;

        return await CreateAsync(ip, AccessRole.Admin, "bootstrap", "Автоматически при первом запуске", null, token);
    }

    public static AccessRole ParseRole(string value) => value switch
    {
        "admin" => AccessRole.Admin,
        "client" => AccessRole.Client,
        "denied" => AccessRole.Denied,
        _ => AccessRole.None
    };

    public static string RoleName(AccessRole role) => role switch
    {
        AccessRole.Admin => "admin",
        AccessRole.Client => "client",
        AccessRole.Denied => "denied",
        _ => "denied"
    };
}

public record AccessEntry(
    string Ip,
    AccessRole Role,
    string? Device,
    string? Comment,
    DateTime? ExpiresAtUtc)
{
    public bool IsExpired => ExpiresAtUtc is { } expires && expires <= DateTime.UtcNow;

    public string ExpiresText => ExpiresAtUtc is { } expires
        ? expires.ToLocalTime().ToString("dd.MM.yyyy HH:mm")
        : "бессрочно";

    public string RoleText => Role switch
    {
        AccessRole.Admin => "администратор",
        AccessRole.Client => "клиент",
        AccessRole.Denied => "запрещён",
        _ => "нет доступа"
    };
}

public record AccessSession(string Ip, DateTime LastSeenUtc, long Hits)
{
    public string LastSeenText => LastSeenUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");
}
