using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Vòng đời phiên tháng (BR-171, 172, 177, 178). Năm 2041–2043, mỗi test tháng riêng.</summary>
[Collection(nameof(AppCollection))]
public class MonthSessionLifecycleTests(AppFixture app)
{
    [Fact]
    public void BR171_session_of_business_date()
    {
        Assert.Equal((2026, 12), MonthSessionService.SessionOf(new DateOnly(2026, 12, 1)));
        Assert.Equal((2026, 11), MonthSessionService.SessionOf(new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public async Task BR172_session_opens_at_midnight_vn_not_utc()
    {
        await app.AddSessionAsync(2041, 11, SessionStatus.Open);
        await app.AddSessionAsync(2041, 12, SessionStatus.Preparing, publishedAtUtc: Vn(2041, 11, 28));
        using (app.Clock.Freeze(new DateTime(2041, 11, 30, 16, 59, 59, DateTimeKind.Utc)))
        {
            await app.EnsureAsync();
            Assert.Equal(SessionStatus.Preparing, (await app.SessionAsync(2041, 12))!.Status);
            Assert.Equal(SessionStatus.Open, (await app.SessionAsync(2041, 11))!.Status);
        }
        using (app.Clock.Freeze(new DateTime(2041, 11, 30, 17, 0, 0, DateTimeKind.Utc)))
        {
            var cur = await app.EnsureAsync();
            Assert.Equal((2041, 12, SessionStatus.Open), (cur.Year, cur.Month, cur.Status));
            Assert.Equal(new DateTime(2041, 11, 30, 17, 0, 0, DateTimeKind.Utc), (await app.SessionAsync(2041, 12))!.OpenedAtUtc);
            Assert.Equal(SessionStatus.Closing, (await app.SessionAsync(2041, 11))!.Status);
        }
    }

    [Fact]
    public async Task BR172_missed_job_is_caught_up_on_first_request()
    {
        await app.AddSessionAsync(2041, 9, SessionStatus.Open);
        await app.AddSessionAsync(2041, 10, SessionStatus.Preparing, publishedAtUtc: Vn(2041, 9, 25));
        using var _ = app.Clock.Freeze(new DateTime(2041, 10, 2, 3, 0, 0, DateTimeKind.Utc));
        await app.EnsureAsync();
        Assert.Equal(SessionStatus.Open, (await app.SessionAsync(2041, 10))!.Status);
        Assert.Equal(SessionStatus.Closing, (await app.SessionAsync(2041, 9))!.Status);
    }

    [Fact]
    public async Task BR171_month_without_prepared_session_is_auto_opened()
    {
        using var _ = app.Clock.Freeze(Vn(2041, 7, 3));
        await app.EnsureAsync();
        var s = (await app.SessionAsync(2041, 7))!;
        Assert.Equal(SessionStatus.Open, s.Status);
        Assert.Empty(s.Directives);
        Assert.Null(s.OpenedById);
        Assert.NotNull(s.PublishedAtUtc);
    }

    [Fact]
    public async Task BR178_next_session_can_be_preparing_while_current_closing()
    {
        await app.AddSessionAsync(2042, 3, SessionStatus.Open);
        using var _ = app.Clock.Freeze(Vn(2042, 4, 3));
        var next = await app.AsAsync<MonthSessionService, MonthSession>(Admin, (svc, s) => svc.CreateNextAsync(s));
        Assert.Equal((2042, 5, SessionStatus.Preparing), (next.Year, next.Month, next.Status));
        Assert.Equal(SessionStatus.Closing, (await app.SessionAsync(2042, 3))!.Status);
        Assert.Equal(SessionStatus.Open, (await app.SessionAsync(2042, 4))!.Status);
        // gọi lại trả đúng phiên đã có
        var again = await app.AsAsync<MonthSessionService, MonthSession>(Admin, (svc, s) => svc.CreateNextAsync(s));
        Assert.Equal(next.Id, again.Id);
    }

    [Fact]
    public async Task BR172_publish_after_day1_opens_immediately()
    {
        var id = await app.AddSessionAsync(2042, 8, SessionStatus.Preparing);
        using var _ = app.Clock.Freeze(Vn(2042, 8, 5));
        Assert.Null(await app.AsAsync<MonthSessionService, string?>(Admin, (svc, s) => svc.PublishAsync(s, id)));
        var s = (await app.SessionAsync(2042, 8))!;
        Assert.Equal(SessionStatus.Open, s.Status);
        Assert.NotNull(s.PublishedAtUtc);
        Assert.Equal(await app.UserIdAsync(Admin), s.OpenedById);
    }

    [Fact]
    public async Task BR172_publish_before_day1_stays_preparing()
    {
        var id = await app.AddSessionAsync(2042, 9, SessionStatus.Preparing);
        using var _ = app.Clock.Freeze(Vn(2042, 8, 28));
        Assert.Null(await app.AsAsync<MonthSessionService, string?>(Admin, (svc, s) => svc.PublishAsync(s, id)));
        var s = (await app.SessionAsync(2042, 9))!;
        Assert.Equal(SessionStatus.Preparing, s.Status);
        Assert.NotNull(s.PublishedAtUtc);
    }

    [Fact]
    public async Task BR172_only_admin_can_create_or_publish()
    {
        var id = await app.AddSessionAsync(2043, 1, SessionStatus.Preparing);
        using var _ = app.Clock.Freeze(Vn(2042, 11, 10));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.AsAsync<MonthSessionService, MonthSession>(Supervisor, (svc, s) => svc.CreateNextAsync(s)));
        Assert.Null(await app.SessionAsync(2042, 12));
        Assert.Equal(MonthSessionService.CannotManage, await app.AsAsync<MonthSessionService, string?>(Analyst, (svc, s) => svc.PublishAsync(s, id)));
        Assert.Null((await app.SessionAsync(2043, 1))!.PublishedAtUtc);
    }

    [Fact]
    public async Task BR171_concurrent_ensure_creates_single_session()
    {
        using var _ = app.Clock.Freeze(Vn(2043, 3, 10));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => app.EnsureAsync()));
        Assert.Equal(1, await app.Db(db => Task.FromResult(db.MonthSessions.Count(s => s.Year == 2043 && s.Month == 3))));
    }

    [Fact]
    public async Task BR177_closed_session_never_reopened_by_ensure()
    {
        await app.AddSessionAsync(2043, 5, SessionStatus.Closed);
        using var _ = app.Clock.Freeze(Vn(2043, 5, 20));
        var cur = await app.EnsureAsync();
        Assert.Equal(SessionStatus.Closed, cur.Status);
        Assert.Equal(SessionStatus.Closed, (await app.SessionAsync(2043, 5))!.Status);
    }
}
