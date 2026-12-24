using System.Net;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.M4;

/// <summary>Chuyên viên đề xuất sửa thông tin điểm bán từ phiếu đơn (BR-57).</summary>
[Collection(nameof(AppCollection))]
public class OutletChangeTests(AppFixture app)
{
    [Fact]
    public async Task BR57_change_request_keeps_old_outlet_data()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id, phone: "0912334512");
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var r = await api.PostJsonAsync($"/field/api/outlets/{outlet}/change-request", new Dictionary<string, string?> { ["Phone"] = "0987654321" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var req = await app.Db(db => db.OutletChangeRequests.SingleAsync(x => x.OutletId == outlet));
        Assert.Equal((ChangeRequestStatus.Pending, rep.Id), (req.Status, req.RequestedById));
        var phone = JsonDocument.Parse(req.Changes).RootElement.GetProperty("Phone");
        Assert.Equal(("0912334512", "0987654321"), (phone.GetProperty("Old").GetString(), phone.GetProperty("New").GetString()));
        Assert.Equal("0912334512", await app.Db(db => db.Outlets.Where(o => o.Id == outlet).Select(o => o.Phone).SingleAsync()));
    }

    [Fact]
    public async Task BR97_change_request_rejects_bad_phone()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id, phone: "0912334512");
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var r = await api.PostJsonAsync($"/field/api/outlets/{outlet}/change-request", new Dictionary<string, string?> { ["Phone"] = "12345" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("Số điện thoại phải có 10 số, bắt đầu bằng 0", await TestHttp.ErrorAsync(r));
        Assert.False(await app.Db(db => db.OutletChangeRequests.AnyAsync(x => x.OutletId == outlet)));
    }

    [Fact]
    public async Task BR50_change_request_for_other_reps_outlet_rejected()
    {
        var a = await app.NewRepAsync();
        var b = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(a.Id);
        var api = await FieldApiClient.LoginAsync(app, b.UserName!);
        var r = await api.PostJsonAsync($"/field/api/outlets/{outlet}/change-request", new Dictionary<string, string?> { ["Name"] = "Tên mới hẳn" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.False(await app.Db(db => db.OutletChangeRequests.AnyAsync(x => x.OutletId == outlet)));
    }
}
