using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M4;

public class PhotoHashTests
{
    [Fact]
    public void BR161_hamming_distance_counts_differing_bits()
    {
        Assert.Equal(1, PhotoService.HammingDistance(0x0F0F0F0F0F0F0F0F, 0x0F0F0F0F0F0F0F1F));
        Assert.Equal(8, PhotoService.HammingDistance(0x0F0F0F0F0F0F0F0F, 0x0F0F0F0F0F0F0FF0));
        Assert.Equal(64, PhotoService.HammingDistance(0, -1));
    }
}

[Collection(nameof(AppCollection))]
public class M4PhotoTests(AppFixture app)
{
    [Fact]
    public async Task BR161_upload_keeps_taken_at_gps_and_hash()
    {
        var rep = await app.NewRepAsync();
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var taken = new DateTime(2026, 12, 16, 2, 58, 0, DateTimeKind.Utc);
        var r = await api.UploadPhotoAsync(TestImages.Jpeg(1600, 1200), PhotoKind.VisitCheckIn, taken, 21.0, 105.0, 0x0F0F0F0F0F0F0F0F, thumb: TestImages.Jpeg(320, 240));
        var id = await TestHttp.PhotoIdAsync(r);

        var p = await app.Db(db => db.Photos.SingleAsync(x => x.Id == id));
        Assert.Equal(0x0F0F0F0F0F0F0F0F, p.Hash);
        Assert.Equal(taken, p.TakenAtUtc);
        Assert.Equal((21.0, 105.0), (p.Lat, p.Lng));
        Assert.False(p.IsFallback);
        Assert.Equal(PhotoKind.VisitCheckIn, p.Kind);
        Assert.NotNull(p.ThumbRelativePath);
        Assert.True(File.Exists(Path.Combine(app.UploadsPath, p.ThumbRelativePath!)));
    }

    [Fact]
    public async Task BR161_high_bit_hash_round_trips()
    {
        var rep = await app.NewRepAsync();
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var id = await TestHttp.PhotoIdAsync(await api.UploadPhotoAsync(TestImages.Jpeg(800, 600), PhotoKind.VisitCheckIn, M4Data.Now, null, null, 0xF0F0F0F0F0F0F0F0, fallback: true));
        var p = await app.Db(db => db.Photos.SingleAsync(x => x.Id == id));
        Assert.Equal(unchecked((long)0xF0F0F0F0F0F0F0F0), p.Hash);
        Assert.True(p.IsFallback);
        Assert.Null(p.ThumbRelativePath);
    }

    [Fact]
    public async Task BR53_visit_photo_thumb_of_other_rep_returns_404()
    {
        var (a, b) = (await app.NewRepAsync(), await app.NewRepAsync());
        var apiA = await FieldApiClient.LoginAsync(app, a.UserName!);
        var id = await TestHttp.PhotoIdAsync(await apiA.UploadPhotoAsync(TestImages.Jpeg(1600, 1200), PhotoKind.VisitCheckIn, M4Data.Now, 21, 105, 1, thumb: TestImages.Jpeg(320, 240)));

        var rb = await (await app.ClientAsync(b.UserName!)).GetAsync($"/photos/{id}/thumb");
        Assert.Equal(HttpStatusCode.NotFound, rb.StatusCode);
        var ra = await apiA.Http.GetAsync($"/photos/{id}/thumb");
        Assert.Equal(HttpStatusCode.OK, ra.StatusCode);
        Assert.Equal("image/jpeg", ra.Content.Headers.ContentType!.MediaType);
        Assert.Equal(TestImages.Jpeg(320, 240).Length, (await ra.Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task BR40_signature_upload_accepts_png_only()
    {
        var rep = await app.NewRepAsync();
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        var s = await sp.GetRequiredService<ScopeService>().CurrentAsync();
        var photos = sp.GetRequiredService<PhotoService>();

        Assert.Equal("Chữ ký không hợp lệ, hãy ký lại.", (await photos.SaveSignatureAsync(s, TestImages.Jpeg(600, 200))).Error);
        var ok = await photos.SaveSignatureAsync(s, TestImages.Png(600, 200));
        Assert.True(ok.Ok);
        Assert.Equal(PhotoKind.Signature, ok.Value!.Kind);

        // Chữ ký không tính vào giới hạn ảnh trong ngày (BR-206)
        var settings = sp.GetRequiredService<SettingService>();
        var old = await settings.GetAsync("DailyPhotoLimit");
        try
        {
            Assert.Null(await settings.UpdateAsync("DailyPhotoLimit", "1", null, isAdmin: true));
            Assert.True((await photos.SaveAsync(s, PhotoKind.VisitCheckIn, new MemoryStream(TestImages.Jpeg(800, 600)), TestImages.Jpeg(800, 600).Length)).Ok);
        }
        finally { await settings.UpdateAsync("DailyPhotoLimit", old!, null, isAdmin: true); }
    }

    [Fact]
    public async Task BR161_recent_hashes_cover_30_days_of_own_visit_photos()
    {
        var (rep, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        var s = await sp.GetRequiredService<ScopeService>().CurrentAsync();
        var photos = sp.GetRequiredService<PhotoService>();
        var img = TestImages.Jpeg(800, 600);
        using (app.Clock.Freeze(M4Data.Now.AddDays(-40)))
            await photos.SaveAsync(s, PhotoKind.VisitCheckIn, new MemoryStream(img), img.Length, null, new PhotoMeta(M4Data.Now.AddDays(-40), null, null, 11, false));
        using var _ = app.Clock.Freeze(M4Data.Now);
        var recent = (await photos.SaveAsync(s, PhotoKind.VisitCheckIn, new MemoryStream(img), img.Length, null, new PhotoMeta(M4Data.Now, null, null, 22, false))).Value!;
        await photos.SaveAsync(s, PhotoKind.ReceiptDocument, new MemoryStream(img), img.Length, null, new PhotoMeta(M4Data.Now, null, null, 33, false));

        Assert.Equal(new[] { 22L }, await photos.RecentHashesAsync(rep.Id, 30));
        Assert.Empty(await photos.RecentHashesAsync(rep.Id, 30, exceptPhotoId: recent.Id));
        Assert.Empty(await photos.RecentHashesAsync(other.Id, 30));
    }
}
