using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using FieldSalesDms.Tests.M4;
using Xunit.Abstractions;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.Perf;

/// <summary>
/// Thử tải "gửi phiếu dồn" (operations-security §1.3, §6) không cần k6: nhiều chuyên viên ảo cùng gửi phiếu đơn qua /field/api/visits
/// như outbox.js, đo thời gian từng yêu cầu. Chạy trong tiến trình (TestServer + PostgreSQL của bộ test), không qua mạng và HTTPS,
/// nên đo phần ứng dụng và CSDL; thử trên máy chủ thật làm theo runbook.md "Thử tải".
/// Chạy: <c>FIELDSALES_PERF=1 dotnet test --filter "FullyQualifiedName~VisitBurstLoadTests"</c>;
/// đổi quy mô bằng FIELDSALES_LOAD_REPS (mặc định 30, đúng số chuyên viên hiện nay; 300 là quy mô gấp 10) và FIELDSALES_LOAD_VISITS (phiếu mỗi người, mặc định 10).
/// Mục tiêu: không lỗi, 95% yêu cầu dưới 500 ms.
/// </summary>
[Collection(nameof(AppCollection))]
[Trait("Category", "Perf")]
public class VisitBurstLoadTests(AppFixture app, ITestOutputHelper output)
{
    private static int Env(string name, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(name), out var v) && v > 0 ? v : fallback;

    [PerfFact]
    public async Task Load_visit_burst_has_no_errors_and_p95_under_500ms()
    {
        var reps = Env("FIELDSALES_LOAD_REPS", 30);
        var perRep = Env("FIELDSALES_LOAD_VISITS", 10);
        var product = await app.NewProductAsync("Tải thử");
        var team = new List<(FieldApiClient Api, int Outlet, List<Guid> Photos)>();
        for (var i = 0; i < reps; i++)
        {
            var rep = await app.NewRepAsync();
            var outlet = await app.NewOutletAtAsync(rep.Id);
            using (app.Clock.Freeze(Now.AddHours(-2))) await app.ReceiveAsync(rep, product.Id, perRep * 2);
            var photos = new List<Guid>();
            for (var k = 0; k <= perRep; k++) photos.Add(await app.VisitPhotoAsync(rep.Id));
            team.Add((await FieldApiClient.LoginAsync(app, rep.UserName!), outlet, photos));
        }

        using var _ = app.Clock.Freeze(Now);
        // Một phiếu mỗi người, không tính giờ: bỏ thời gian khởi động (JIT, mở kết nối CSDL) khỏi kết quả
        foreach (var m in team) Assert.Equal(HttpStatusCode.OK, (await m.Api.PostJsonAsync("/field/api/visits", Sold(m.Outlet, m.Photos[^1], (product.Id, 1)))).StatusCode);
        var times = new ConcurrentBag<double>();
        var errors = new ConcurrentBag<string>();
        var total = Stopwatch.StartNew();
        await Task.WhenAll(team.Select(m => Task.Run(async () =>
        {
            foreach (var photo in m.Photos.SkipLast(1))
            {
                var sw = Stopwatch.StartNew();
                var r = await m.Api.PostJsonAsync("/field/api/visits", Sold(m.Outlet, photo, (product.Id, 1)));
                times.Add(sw.Elapsed.TotalMilliseconds);
                if (r.StatusCode != HttpStatusCode.OK) errors.Add($"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
            }
        })));
        total.Stop();

        var sorted = times.Order().ToArray();
        double P(double q) => sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(q * sorted.Length) - 1)];
        output.WriteLine($"{reps} chuyên viên × {perRep} phiếu = {sorted.Length} yêu cầu trong {total.Elapsed.TotalSeconds:F1} s " +
                         $"({sorted.Length / total.Elapsed.TotalSeconds:F0}/s); trung vị {P(0.5):F0} ms, 95% {P(0.95):F0} ms, chậm nhất {sorted[^1]:F0} ms; lỗi {errors.Count}");
        Assert.Empty(errors);
        Assert.True(P(0.95) < 500, $"95% yêu cầu mất {P(0.95):F0} ms");
    }
}
