using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("0912 345 678", "0912345678")]
    [InlineData("+84 912 345 678", "0912345678")]
    [InlineData("84912345678", "0912345678")]
    [InlineData("0912.345.678", "0912345678")]
    public void Normalizes_vietnamese_mobile_numbers(string input, string expected) => Assert.Equal(expected, PhoneNumber.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1912345678")]
    public void Rejects_invalid_numbers(string input) => Assert.Null(PhoneNumber.Normalize(input));
}

public class PasswordRulesTests
{
    private static readonly AppUser User = new() { UserName = "0912345678" };

    private static async Task<bool> Ok(string pw) => (await new PasswordRules().ValidateAsync(null!, User, pw)).Succeeded;

    [Theory]
    [InlineData("12345678")]
    [InlineData("Password")]
    [InlineData("matkhau 123")]
    public async Task BR210_rejects_common_passwords(string pw) => Assert.False(await Ok(pw));

    [Theory]
    [InlineData("0912345678")]
    [InlineData("ab0912345678")]
    [InlineData("912345678xyz")]
    public async Task BR210_rejects_password_containing_phone(string pw) => Assert.False(await Ok(pw));

    [Fact]
    public async Task BR210_accepts_passphrase_with_spaces_and_no_special_chars() => Assert.True(await Ok("chè thái nguyên ngon"));
}

public class ClockTests
{
    [Fact]
    public void Business_date_uses_vietnam_time()
    {
        var c = new SystemClock();
        Assert.Equal(new DateOnly(2026, 12, 16), c.BusinessDate(new DateTime(2026, 12, 15, 17, 30, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2026, 12, 15), c.BusinessDate(new DateTime(2026, 12, 15, 16, 59, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void FromLocal_converts_vietnam_time_to_utc()
    {
        var utc = new SystemClock().FromLocal(new DateTime(2026, 12, 16, 8, 30, 0));
        Assert.Equal(new DateTime(2026, 12, 16, 1, 30, 0, DateTimeKind.Utc), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(utc, new FakeClock().FromLocal(new DateTime(2026, 12, 16, 8, 30, 0)));
    }

    [Fact]
    public void FakeClock_business_date_rolls_at_vn_midnight()
    {
        var c = new FakeClock();
        using (c.Freeze(new DateTime(2026, 12, 16, 16, 59, 0, DateTimeKind.Utc))) Assert.Equal(new DateOnly(2026, 12, 16), c.BusinessDate(c.UtcNow));
        using (c.Freeze(new DateTime(2026, 12, 16, 17, 0, 0, DateTimeKind.Utc))) Assert.Equal(new DateOnly(2026, 12, 17), c.BusinessDate(c.UtcNow));
    }
}
