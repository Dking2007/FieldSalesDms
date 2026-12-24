using System.Text;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Jobs;

/// <summary>Hàm thuần của bộ chạy job: ngày nào đến hạn, khóa advisory của từng job.</summary>
public static class JobSchedule
{
    /// <summary>
    /// Ngày d đến hạn khi localNow ≥ d + runAt, d ∈ [hôm nay − catchUpDays, hôm nay], chưa Finished, không đang chạy,
    /// số lần thử &lt; maxAttempts. Trả theo thứ tự tăng dần (cũ trước).
    /// </summary>
    public static IReadOnlyList<DateOnly> DueDates(DateTime localNow, TimeOnly runAt, int catchUpDays,
        IReadOnlyDictionary<DateOnly, (JobRunStatus Status, int Attempts)> runs, int maxAttempts)
    {
        var today = DateOnly.FromDateTime(localNow);
        var due = new List<DateOnly>();
        for (var d = today.AddDays(-catchUpDays); d <= today; d = d.AddDays(1))
        {
            if (localNow < d.ToDateTime(runAt)) continue;
            if (runs.TryGetValue(d, out var r) && (r.Status is JobRunStatus.Finished or JobRunStatus.Running || r.Attempts >= maxAttempts)) continue;
            due.Add(d);
        }
        return due;
    }

    /// <summary>FNV-1a 64 bit của tên job. Không dùng string.GetHashCode vì đổi theo tiến trình.</summary>
    public static long LockKey(string jobName)
    {
        unchecked
        {
            var h = 0xcbf29ce484222325UL;
            foreach (var b in Encoding.UTF8.GetBytes(jobName)) h = (h ^ b) * 0x100000001b3UL;
            return (long)h;
        }
    }
}
