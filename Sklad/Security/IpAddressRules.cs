using System.Net;
using System.Net.Sockets;

namespace Sklad.Security;

public static class IpAddressRules
{
    public const int DefaultClientHours = 24;
    public const int MinHours = 1;
    public const int MaxHours = 24 * 365;

    public static bool TryParseIpv4(string? value, out IPAddress address)
    {
        address = IPAddress.None;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var parts = value.Trim().Split('.');
        if (parts.Length != 4)
            return false;

        var bytes = new byte[4];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length is 0 or > 3)
                return false;
            if (part.Length > 1 && part[0] == '0')
                return false;
            if (!int.TryParse(part, out var octet) || octet is < 0 or > 255)
                return false;
            bytes[i] = (byte)octet;
        }

        address = new IPAddress(bytes);
        return address.AddressFamily == AddressFamily.InterNetwork;
    }

    public static bool IsValidHours(int hours) => hours is >= MinHours and <= MaxHours;

    public static bool TryResolveHours(int? hours, bool required, int fallback, out int value)
    {
        value = fallback;
        if (hours is null)
            return !required;

        if (!IsValidHours(hours.Value))
            return false;

        value = hours.Value;
        return true;
    }
}
