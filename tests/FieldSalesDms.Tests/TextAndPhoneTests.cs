using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests;

public class TextAndPhoneTests
{
    [Fact]
    public void BR92_fold_removes_diacritics_and_d()
    {
        Assert.Equal("tap hoa dao nguyen", TextSearch.Fold("Tạp Hóa  ĐÀO Nguyên "));
        Assert.Equal("ung ung", TextSearch.Fold("Ưng Ứng"));
        Assert.Equal("", TextSearch.Fold(null));
    }

    [Fact]
    public void BR92_tokens_add_digits_only_phone()
    {
        Assert.Contains("0912345678", TextSearch.Tokens("0912 345 678"));
        Assert.Contains("0912345678", TextSearch.Tokens("Nhung 0912.345.678"));
        Assert.Equal(["hong", "nhung"], TextSearch.Tokens("Hồng Nhung"));
        Assert.Empty(TextSearch.Tokens("  "));
    }

    [Fact]
    public void BR92_number_in_name_is_not_glued_to_phone()
    {
        // "12" trong tên quán và "345" trong số điện thoại là hai từ riêng
        Assert.DoesNotContain("12345", TextSearch.Tokens("12 Nhung 345"));
    }

    [Fact]
    public void BR92_outlet_search_text_has_name_owner_and_phones() =>
        Assert.Equal("tap hoa hong nhung nguyen thi dao 0912345678 02033000001",
            TextSearch.ForOutlet("Tạp hóa Hồng Nhung", "Nguyễn Thị Đào", "0912 345 678", "0203 3000 001"));

    [Theory]
    [InlineData("01220000943", "0770000943")]
    [InlineData("0162 345 6789", "0323456789")]
    [InlineData("0123.456.7890", "0834567890")]
    [InlineData("+84 1683456789", "0383456789")]
    [InlineData("0199 123 4567", "0591234567")]
    public void BR152_converts_old_mobile_prefix(string input, string expected)
    {
        var f = PhoneNumber.Fix(input);
        Assert.Equal(expected, f.Value);
        Assert.Equal(PhoneFixKind.PrefixChanged, f.Kind);
    }

    [Theory]
    [InlineData("0203 3000 001", "02033000001")]
    [InlineData("024 3825 1234", "02438251234")]
    public void BR152_accepts_landline_starting_02(string input, string expected)
    {
        var f = PhoneNumber.Fix(input);
        Assert.Equal(expected, f.Value);
        Assert.NotEqual(PhoneFixKind.PrefixChanged, f.Kind);
    }

    [Theory]
    [InlineData("09123")]
    [InlineData("0912345678901")]
    [InlineData("1234567890")]
    [InlineData("0112345678")]
    public void BR152_rejects_invalid_numbers(string input)
    {
        var f = PhoneNumber.Fix(input);
        Assert.Null(f.Value);
        Assert.Equal(PhoneFixKind.Invalid, f.Kind);
    }

    [Fact]
    public void BR152_empty_phone_is_not_an_error() => Assert.Equal(new PhoneFix(null, PhoneFixKind.Empty, null), PhoneNumber.Fix(""));

    [Fact]
    public void BR152_fix_reports_what_changed()
    {
        Assert.Equal(new PhoneFix("0770000943", PhoneFixKind.PrefixChanged, "Đổi đầu số cũ 0122 sang 077"), PhoneNumber.Fix("0122.000.0943"));
        Assert.Equal(new PhoneFix("0912345678", PhoneFixKind.Cleaned, "Bỏ dấu chấm, dấu cách trong số điện thoại"), PhoneNumber.Fix("0912.345.678"));
        Assert.Equal(new PhoneFix("0912345678", PhoneFixKind.Ok, null), PhoneNumber.Fix("0912345678"));
    }

    [Fact]
    public void Login_normalize_still_rejects_legacy_11_digit() => Assert.Null(PhoneNumber.Normalize("01220000943"));

    [Fact]
    public void Formats_mobile_and_landline()
    {
        Assert.Equal("0912 345 678", PhoneNumber.Format("0912345678"));
        Assert.Equal("0203 3000 001", PhoneNumber.Format("02033000001"));
    }
}
