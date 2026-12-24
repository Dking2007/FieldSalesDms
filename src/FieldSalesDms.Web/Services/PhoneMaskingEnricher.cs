using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Log không chứa số điện thoại đầy đủ hay mật khẩu (security.md, M8 Review Focus 5).
/// Mọi thuộc tính dạng chữ (kể cả lồng trong đối tượng, danh sách) có số điện thoại Việt Nam thì chỉ giữ 2 số đầu và 2 số cuối: 0912000004 → 09******04.
/// Thuộc tính có tên chứa "password", "secret", "token" hoặc "code" (mã hai lớp) bị thay bằng ***.
/// Chữ viết thẳng trong mẫu câu log (không qua thuộc tính) không che được: luôn log số điện thoại bằng thuộc tính, ví dụ <c>{Phone}</c>.
/// </summary>
public sealed partial class PhoneMaskingEnricher : ILogEventEnricher
{
    [GeneratedRegex(@"(?<!\d)(?:\+84|84|0)\d{9,10}(?!\d)")]
    private static partial Regex Phone();

    private static readonly string[] Secret = ["password", "secret", "token", "passphrase"];

    public static string Mask(string s) => Phone().Replace(s, m => m.Value[..2] + new string('*', m.Value.Length - 4) + m.Value[^2..]);

    private static bool IsSecret(string name) =>
        Secret.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase)) || name.Equals("Code", StringComparison.OrdinalIgnoreCase);

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var (name, value) in logEvent.Properties.ToList())
        {
            var clean = IsSecret(name) ? new ScalarValue("***") : Clean(value);
            if (!ReferenceEquals(clean, value)) logEvent.AddOrUpdateProperty(new LogEventProperty(name, clean));
        }
    }

    /// <summary>Trả lại đúng đối tượng cũ khi không có gì phải che, để khỏi tạo lại.</summary>
    private static LogEventPropertyValue Clean(LogEventPropertyValue v)
    {
        switch (v)
        {
            case ScalarValue { Value: string s }:
                var m = Mask(s);
                return m == s ? v : new ScalarValue(m);
            case StructureValue st:
                var props = st.Properties.Select(p => new LogEventProperty(p.Name, IsSecret(p.Name) ? new ScalarValue("***") : Clean(p.Value))).ToList();
                return props.Zip(st.Properties).All(x => ReferenceEquals(x.First.Value, x.Second.Value)) ? v : new StructureValue(props, st.TypeTag);
            case SequenceValue seq:
                var items = seq.Elements.Select(Clean).ToList();
                return items.Zip(seq.Elements).All(x => ReferenceEquals(x.First, x.Second)) ? v : new SequenceValue(items);
            case DictionaryValue d:
                var pairs = d.Elements.Select(e => new KeyValuePair<ScalarValue, LogEventPropertyValue>(e.Key, Clean(e.Value))).ToList();
                return pairs.Zip(d.Elements).All(x => ReferenceEquals(x.First.Value, x.Second.Value)) ? v : new DictionaryValue(pairs);
            default:
                return v;
        }
    }
}
