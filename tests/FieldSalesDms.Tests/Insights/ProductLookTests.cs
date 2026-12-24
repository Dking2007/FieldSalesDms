using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Tests.Insights;

public class ProductLookTests
{
    [Theory]
    [InlineData("Sản phẩm A")]
    [InlineData("Sản phẩm B")]
    [InlineData("Sản phẩm C")]
    [InlineData("Sản phẩm D")]
    public void Main_products_keep_one_colour_whatever_the_index(string name) =>
        Assert.Equal(ProductLook.Color(name, 0), ProductLook.Color(name, 5));
}
