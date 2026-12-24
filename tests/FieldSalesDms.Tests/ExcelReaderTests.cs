using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Import;

namespace FieldSalesDms.Tests;

public class ExcelReaderTests
{
    private static readonly ImportField[] Fields =
    [
        new("Name", "Tên khách hàng", "", "", "tên kh"), new("Phone", "Điện thoại", "", "", "sđt"), new("Address", "Địa chỉ", ""),
        new("Commune", "Phường/Xã", "", "", "xã/phường"), new("Province", "Tỉnh/TP", "", "", "tỉnh/t.phố"), new("Visits", "Số lần chăm sóc", ""),
    ];

    [Fact]
    public void Reader_finds_header_within_20_rows_and_matches_columns_by_name()
    {
        var t = ExcelSheetReader.Read(Xlsx.Of(["CÔNG TY"], [], ["Khu vực: X"], [], ["Điện thoại", "TÊN KH", "Xã / phường", "Tỉnh/TP", "STT"], ["0912", "A", "Vũ Lễ", "Lạng Sơn", 1]), Fields);
        var r = Assert.Single(t.Rows);
        Assert.Equal((6, "0912", "A", "Vũ Lễ"), (r.No, r.Raw["Phone"], r.Raw["Name"], r.Raw["Commune"]));
        Assert.Empty(t.OtherHeaders);
        Assert.Contains("Tên khách hàng", Assert.Throws<ImportFileException>(() => ExcelSheetReader.Read(Xlsx.Of(["Gì đó"], ["x"]), Fields)).Message);
        Assert.Contains("Không mở được file", Assert.Throws<ImportFileException>(() => ExcelSheetReader.Read(new MemoryStream("abc"u8.ToArray()), Fields)).Message);
    }

    [Fact]
    public void Reader_merges_multi_row_header_of_paper_template()
    {
        var t = ExcelSheetReader.Read(Xlsx.Of(s =>
            {
                foreach (var m in new[] { "A1:A3", "B1:B3", "C1:E1", "C2:D2", "E2:E3", "F1:F3", "G1:H1", "G2:G3", "H2:H3" }) s.Range(m).Merge();
            },
            ["STT", "Tên khách hàng", "Nội dung", null, null, "Số lần chăm sóc khách hàng", "Sản lượng bán hàng trong tháng (bao)"],
            [null, null, "Địa chỉ", null, "Điện thoại", null, "Sản phẩm E", "Sản phẩm B"],
            [null, null, "Phường/Xã", "Tỉnh/T.Phố"],
            [1, "Hồng Nhung", "Vũ Lễ", "Lạng Sơn", "0912", 4, 120, 30]), Fields);
        Assert.Equal(["Sản phẩm E", "Sản phẩm B"], t.OtherHeaders);
        var r = Assert.Single(t.Rows).Raw;
        Assert.Equal(("Hồng Nhung", "Vũ Lễ", "Lạng Sơn", "0912", "4", "120"), (r["Name"], r["Commune"], r["Province"], r["Phone"], r["Visits"], r["Sản phẩm E"]));
    }

    [Fact]
    public void Reader_stops_at_tong_cong_or_three_blank_rows()
    {
        object?[] head = ["Tên khách hàng"];
        Assert.Equal(2, ExcelSheetReader.Read(Xlsx.Of(head, ["A"], ["B"], ["Tổng cộng"], ["rác"]), Fields).Rows.Count);
        Assert.Equal(2, ExcelSheetReader.Read(Xlsx.Of(head, ["A"], [], [], ["B"], [], [], [], ["rác"]), Fields).Rows.Count);
    }

    [Fact]
    public void Reader_keeps_leading_zero_for_phone_numbers()
    {
        var rows = ExcelSheetReader.Read(Xlsx.Of(["Tên KH", "SĐT"], ["A", 912345678], ["B", 1220000943L], ["C", "0912.345.678"], ["D", 84912345678L]), Fields).Rows;
        Assert.Equal(["0912345678", "01220000943", "0912.345.678", "84912345678"], rows.Select(r => r.Raw["Phone"]));
    }

    [Theory]
    [InlineData("1.200", 1200)]
    [InlineData("25.000 đ", 25000)]
    [InlineData("", null)]
    [InlineData("1,5", -1)]
    [InlineData("1.5", -1)]
    [InlineData("-3", -1)]
    public void Whole_numbers_are_vietnamese(string text, int? expected) => Assert.Equal(expected, ExcelSheetReader.Whole(text));

    [Fact]
    public void ProductMatcher_exact_alias_and_fuzzy_needs_confirmation()
    {
        Product P(int id, string name, params string[] aliases) => new() { Id = id, Name = name, ShortName = name, Aliases = [.. aliases] };
        var m = new ProductMatcher([P(1, "Nova Slim"), P(2, "Hướng Dương mềm"), P(3, "Hướng Dương đỏ"), P(4, "Sản phẩm A xanh", "Sản phẩm A")]);
        (int?, bool) Match(string h) { var c = m.Match(h); return (c.ProductId, c.Confirmed); }
        Assert.Equal((1, true), Match("nova slim"));
        Assert.Equal((4, true), Match("SẢN PHẨM A"));
        Assert.Equal((1, false), Match("Novagoderslim"));
        Assert.Equal((2, false), Match("Hướng Dương mèn"));
        Assert.Equal((null, false), Match("Hướng Dương"));
        Assert.Equal((null, false), Match("Ghi gì đó"));
    }
}
