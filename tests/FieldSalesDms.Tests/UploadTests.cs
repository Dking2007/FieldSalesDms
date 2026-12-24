using System.Net;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class UploadTests(AppFixture app)
{
    private UploadService Uploads(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<UploadService>();

    [Fact]
    public async Task Upload_rejects_non_image_oversize_and_traversal()
    {
        using var scope = app.Factory.Services.CreateScope();
        var svc = Uploads(scope);
        await Assert.ThrowsAsync<ArgumentException>(() => svc.SaveImageAsync(new MemoryStream("hello"u8.ToArray()), "products"));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.SaveImageAsync(new MemoryStream([.. ProductTests.Png, .. new byte[5 * 1024 * 1024]]), "products"));
        Assert.Null(svc.Resolve("../appsettings.json"));
        Assert.Null(svc.Resolve("C:/Windows/win.ini"));
        var c = await app.ClientAsync("0912000004");
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/uploads/..%2Fappsettings.json")).StatusCode);
    }

    [Fact]
    public async Task Upload_requires_login_and_serves_saved_image()
    {
        using var scope = app.Factory.Services.CreateScope();
        var path = await Uploads(scope).SaveImageAsync(new MemoryStream(ProductTests.Png), "products");
        var r = await app.Client().GetAsync("/uploads/" + path);
        Assert.StartsWith("/account/login", r.Headers.Location!.PathAndQuery);
        var ok = await (await app.ClientAsync("0912000004")).GetAsync("/uploads/" + path);
        Assert.Equal("image/png", ok.Content.Headers.ContentType!.MediaType);
        Assert.Equal(ProductTests.Png, await ok.Content.ReadAsByteArrayAsync());
    }
}
