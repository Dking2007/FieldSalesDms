using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

public class ImageProbeTests
{
    [Fact]
    public void ImageProbe_reads_jpeg_and_png_dimensions()
    {
        Assert.True(ImageProbe.TryRead(TestImages.Jpeg(1600, 1200), out var type, out var w, out var h));
        Assert.Equal(("image/jpeg", 1600, 1200), (type, w, h));
        Assert.True(ImageProbe.TryRead(TestImages.Png(800, 600), out type, out w, out h));
        Assert.Equal(("image/png", 800, 600), (type, w, h));
        Assert.False(ImageProbe.TryRead("GIF89a......"u8, out _, out _, out _));
        Assert.False(ImageProbe.TryRead([0xFF, 0xD8, 0xFF], out _, out _, out _));
    }
}

[Collection(nameof(AppCollection))]
public class PhotoTests(AppFixture app)
{
    private const string Analyst = "0912000003", SupervisorA = "0912000006";

    private async Task<int> PhotoCount(Guid rep)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Photos.CountAsync(p => p.RepId == rep);
    }

    [Fact]
    public async Task BR206_rejects_non_image_bytes()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        var r = await TestHttp.UploadPhotoAsync(c, "<html>"u8.ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("Tệp gửi lên không phải ảnh.", await TestHttp.ErrorAsync(r));
        Assert.Equal(0, await PhotoCount(rep.Id));
    }

    [Fact]
    public async Task BR206_rejects_image_longer_than_2560_px()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        var r = await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(3000, 2000));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("Ảnh quá lớn, cạnh dài tối đa 2560 điểm ảnh.", await TestHttp.ErrorAsync(r));
    }

    [Fact]
    public async Task BR206_daily_photo_limit_blocks_and_logs_once()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        await SetLimit("2");
        try
        {
            var day = new DateTime(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);
            using (app.Clock.Freeze(day))
            {
                for (var i = 0; i < 2; i++) Assert.Equal(HttpStatusCode.OK, (await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200))).StatusCode);
                for (var i = 0; i < 2; i++)
                {
                    var r = await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200));
                    Assert.Equal(HttpStatusCode.TooManyRequests, r.StatusCode);
                    Assert.Contains("đủ 2 ảnh", await TestHttp.ErrorAsync(r));
                }
            }
            using (var scope = app.Factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Equal(1, await db.AuditLogs.CountAsync(l => l.Entity == "DailyPhotoLimit" && l.Key == rep.UserName));
            }
            using (app.Clock.Freeze(day.AddDays(1)))
                Assert.Equal(HttpStatusCode.OK, (await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200))).StatusCode);
            Assert.Equal(3, await PhotoCount(rep.Id));
        }
        finally { await SetLimit("300"); }
    }

    private async Task SetLimit(string value)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Settings.Where(s => s.Key == "DailyPhotoLimit").ExecuteUpdateAsync(x => x.SetProperty(s => s.Value, value));
    }

    [Fact]
    public async Task BR22_photo_is_404_outside_scope_and_BR51_supervisor_of_other_branch_sees_it()
    {
        var repA = await app.NewRepAsync(app.BranchAId);
        var repB = await app.NewRepAsync(app.BranchAId);
        var otherSupervisor = await app.NewSupervisorAsync(app.BranchBId);
        var id = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(await app.ClientAsync(repA.UserName!), TestImages.Jpeg(1600, 1200)));

        async Task<HttpResponseMessage> Get(string phone) => await (await app.ClientAsync(phone)).GetAsync($"/photos/{id}");
        var own = await Get(repA.UserName!);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal("image/jpeg", own.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", own.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(HttpStatusCode.NotFound, (await Get(repB.UserName!)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(SupervisorA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(otherSupervisor.UserName!)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(Analyst)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.ClientAsync(repA.UserName!)).GetAsync($"/photos/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Photos_are_stored_outside_wwwroot()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        var id = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200)));
        string path;
        using (var scope = app.Factory.Services.CreateScope())
            path = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Photos.SingleAsync(p => p.Id == id)).RelativePath;

        Assert.True(File.Exists(Path.Combine(app.UploadsPath, path)));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/uploads/" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/" + path)).StatusCode);
    }
}
