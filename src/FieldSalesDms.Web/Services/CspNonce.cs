using System.Security.Cryptography;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace FieldSalesDms.Web.Services;

/// <summary>Số dùng một lần cho Content-Security-Policy, mỗi yêu cầu một giá trị (16 byte ngẫu nhiên, viết bằng chữ hex thường: không bị mã hóa khi in vào thuộc tính HTML và không trùng các mã viết hoa trên trang).</summary>
public sealed class CspNonce
{
    public string Value { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}

/// <summary>
/// Gắn nonce của yêu cầu vào mọi thẻ &lt;script&gt; viết trong Razor. Chữ xuất bằng Html.Raw không qua tag helper
/// nên thẻ script bị chèn vào dữ liệu không bao giờ có nonce và trình duyệt không chạy.
/// </summary>
[HtmlTargetElement("script")]
public sealed class ScriptNonceTagHelper(CspNonce nonce) : TagHelper
{
    public override int Order => int.MaxValue;
    public override void Process(TagHelperContext context, TagHelperOutput output) => output.Attributes.SetAttribute("nonce", nonce.Value);
}
