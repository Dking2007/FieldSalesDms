namespace FieldSalesDms.Web.Services;

/// <summary>Một lần nhập của một chuyên viên × sản phẩm: dòng phiếu nhận, hoặc điều chỉnh tăng (BR-215).</summary>
public sealed record FifoIn(string LotKey, DateTime AtUtc, int Qty);

/// <summary>Một lần lấy ra: dòng phiếu bán, hoặc điều chỉnh giảm.</summary>
public sealed record FifoOut(string UseKey, DateTime AtUtc, int Qty);

/// <summary>Một phần của lần lấy ra gắn vào một lần nhập. UseKey null là phần đã bán trước kỳ; LotKey null là phần chưa có lần nhập nào bù.</summary>
public sealed record FifoTake(string? UseKey, string? LotKey, int Qty);

/// <summary>Left: phần chưa gắn của từng lần nhập, chính là hàng còn trên tay (BR-21). Debt: số bao đã bán mà chưa có lần nhập nào bù.</summary>
public sealed record FifoResult(IReadOnlyList<FifoTake> Takes, IReadOnlyDictionary<string, int> Left, int Debt);

/// <summary>
/// Nhập trước bán trước, riêng từng chuyên viên × sản phẩm (BR-215). Đây là cách tính, không theo dõi từng bao: bao hàng không có mã riêng.
/// Tính lại mỗi lần đọc từ chứng từ chưa xóa, nên phiếu sửa hoặc hủy thì số tự đổi từ lần nhập bị ảnh hưởng trở đi.
/// <list type="bullet">
/// <item>Mỗi lần lấy ra trừ vào lần nhập cũ nhất còn hàng; một phiếu có thể lấy từ nhiều lần nhập.</item>
/// <item>Lúc lấy ra mà không còn lần nhập nào (phiếu nhận ghi sau phiếu bán), phần thiếu chờ và được bù bằng lần nhập kế tiếp.</item>
/// <item>consumedBefore: tổng đã lấy ra trước kỳ đang xem. Coi như một lần lấy ra trước mọi thứ: nó ăn vào các lần nhập cũ nhất, cho ra đúng kết quả
/// như khi tính lại từ đầu, vì phần đã lấy ra luôn là phần đầu của dãy lần nhập theo thời gian.</item>
/// </list>
/// Cùng một lúc thì nhập tính trước lấy ra.
/// </summary>
public static class Fifo
{
    public static FifoResult Allocate(IEnumerable<FifoIn> lots, IEnumerable<FifoOut> outs, int consumedBefore = 0)
    {
        var events = lots.Where(l => l.Qty > 0).Select(l => (l.AtUtc, Order: 0, In: (FifoIn?)l, Out: (FifoOut?)null))
            .Concat(outs.Where(o => o.Qty > 0).Select(o => (o.AtUtc, Order: 1, In: (FifoIn?)null, Out: (FifoOut?)o)))
            .OrderBy(e => e.AtUtc).ThenBy(e => e.Order).ToList();

        var takes = new List<FifoTake>();
        var left = new Dictionary<string, int>();
        var open = new LinkedList<string>();               // lần nhập còn hàng, cũ nhất ở đầu
        var waiting = new LinkedList<(string? Use, int Qty)>(); // phần lấy ra chưa có lần nhập bù, cũ nhất ở đầu
        if (consumedBefore > 0) waiting.AddLast((null, consumedBefore));

        foreach (var e in events)
        {
            if (e.In is { } lot)
            {
                left[lot.LotKey] = lot.Qty;
                while (waiting.First is { } w && left[lot.LotKey] > 0)
                {
                    var q = Math.Min(w.Value.Qty, left[lot.LotKey]);
                    takes.Add(new(w.Value.Use, lot.LotKey, q));
                    left[lot.LotKey] -= q;
                    if (q == w.Value.Qty) waiting.RemoveFirst(); else w.Value = (w.Value.Use, w.Value.Qty - q);
                }
                if (left[lot.LotKey] > 0) open.AddLast(lot.LotKey);
                continue;
            }
            var use = e.Out!;
            var need = use.Qty;
            while (need > 0 && open.First is { } head)
            {
                var q = Math.Min(need, left[head.Value]);
                takes.Add(new(use.UseKey, head.Value, q));
                left[head.Value] -= q;
                need -= q;
                if (left[head.Value] == 0) open.RemoveFirst();
            }
            if (need > 0) waiting.AddLast((use.UseKey, need));
        }
        foreach (var (use, qty) in waiting.Where(w => w.Use is not null)) takes.Add(new(use, null, qty));
        return new(takes, left, waiting.Sum(w => w.Qty));
    }
}
