using Sklad.Security;
using Xunit;

namespace Sklad.Tests;

public class IpAddressRulesTests
{
    [Theory]
    [InlineData("192.168.1.20")]
    [InlineData("10.0.0.5")]
    [InlineData("127.0.0.1")]
    [InlineData(" 10.0.0.7 ")]
    [InlineData("0.0.0.0")]
    public void Accepts_valid_ipv4(string value)
    {
        Assert.True(IpAddressRules.TryParseIpv4(value, out var address));
        Assert.Equal("InterNetwork", address.AddressFamily.ToString());
    }

    [Theory]
    [InlineData("10.0.0.256")]
    [InlineData("abc")]
    [InlineData("::1")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    [InlineData("10.0.0")]
    [InlineData("10.0.0.1.5")]
    [InlineData("010.0.0.1")]
    [InlineData("10.0.0.-1")]
    public void Rejects_invalid_ipv4(string? value)
    {
        Assert.False(IpAddressRules.TryParseIpv4(value, out _));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(24, true)]
    [InlineData(8760, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(8761, false)]
    public void Validates_hours(int hours, bool expected)
    {
        Assert.Equal(expected, IpAddressRules.IsValidHours(hours));
    }

    [Fact]
    public void Empty_hours_use_client_default()
    {
        Assert.True(IpAddressRules.TryResolveHours(null, required: false, fallback: 24, out var value));
        Assert.Equal(24, value);
    }

    [Fact]
    public void Empty_hours_fail_when_required()
    {
        Assert.False(IpAddressRules.TryResolveHours(null, required: true, fallback: 0, out _));
    }

    [Fact]
    public void Zero_hours_are_rejected()
    {
        Assert.False(IpAddressRules.TryResolveHours(0, required: false, fallback: 24, out _));
    }

    [Fact]
    public void Admin_without_hours_gets_no_expiry()
    {
        Assert.True(IpAddressRules.TryResolveHours(null, required: false, fallback: 0, out var value));
        Assert.Equal(0, value);
    }
}
