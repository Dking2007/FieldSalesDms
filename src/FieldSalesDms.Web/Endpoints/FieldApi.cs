using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Antiforgery;

namespace FieldSalesDms.Web.Endpoints;

/// <summary>
/// API JSON cho điện thoại (outbox.js gửi phiếu từ hàng đợi, BR-185, BR-199). Cùng cookie đăng nhập, chỉ chuyên viên (policy Field),
/// mọi lời gọi ghi phải có mã chống giả mạo ở header RequestVerificationToken. Lỗi trả {"error": "câu tiếng Việt"}.
/// </summary>
public static class FieldApi
{
    public const string Prefix = "/field/api";

    public static RouteGroupBuilder MapFieldApi(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Prefix).RequireAuthorization("Field").AddEndpointFilter<FieldApiFilter>();

        // Lưu phiếu đơn (BR-199): 200 kèm outcome Created / Duplicate / NeedsFix; 422 khi không lưu được
        g.MapPost("/visits", async (VisitInput input, VisitService visits, ScopeService scope, CancellationToken ct) =>
            VisitJson(await visits.SaveAsync(await scope.CurrentAsync(), input, ct)));

        // Sửa phiếu của mình trước khi chốt ngày, hoặc sửa số phiếu "cần sửa" (BR-56, BR-185): 200 outcome Updated; 422 khi không lưu được
        g.MapPost("/visits/{id:int}", async (int id, VisitInput input, VisitService visits, ScopeService scope, CancellationToken ct) =>
            VisitJson(await visits.UpdateAsync(await scope.CurrentAsync(), id, input, ct)));

        g.MapPut("/visits/{id:int}", async (int id, VisitInput input, VisitService visits, ScopeService scope, CancellationToken ct) =>
            VisitJson(await visits.UpdateAsync(await scope.CurrentAsync(), id, input, ct)));

        // Hủy phiếu của mình trước khi chốt ngày, bắt buộc lý do (BR-56): 404 khi không thấy phiếu, 422 khi không hủy được
        g.MapPost("/visits/{id:int}/cancel", async (int id, CancelInput input, VisitService visits, ScopeService scope) =>
            await visits.CancelAsync(await scope.CurrentAsync(), id, input.Reason) switch
            {
                null => Results.Json(new { ok = true }),
                VisitService.NotFound => Error(VisitService.NotFound, StatusCodes.Status404NotFound),
                var error => Error(error, StatusCodes.Status422UnprocessableEntity),
            });

        // Lấy vị trí phiếu làm vị trí điểm bán chưa có tọa độ (BR-38)
        g.MapPost("/visits/{id:int}/confirm-coords", async (int id, VisitService visits, ScopeService scope) =>
            await visits.ConfirmOutletCoordsAsync(await scope.CurrentAsync(), id) is { } error ? Error(error, StatusCodes.Status422UnprocessableEntity) : Results.Json(new { ok = true }));
        // Phiếu nhận từ hàng đợi (BR-185, BR-199): gửi lại cùng ClientId trả phiếu đã có; giờ nhận là giờ lập trên máy
        g.MapPost("/receipts", async (NewReceipt input, StockService stock, ScopeService scope) =>
        {
            var r = await stock.CreateReceiptAsync(await scope.CurrentAsync(), input);
            if (r.Ok) return Results.Json(new { receiptId = r.Value!.Id });
            var (field, error) = r.Errors.First();
            return Results.Json(new { error, field }, statusCode: StatusCodes.Status422UnprocessableEntity);
        });

        g.MapPost("/receipts/{id:int}/cancel", async (int id, CancelInput input, StockService stock, ScopeService scope) =>
        {
            var r = await stock.CancelReceiptAsync(await scope.CurrentAsync(), id, input.Reason);
            return r.Ok ? Results.Json(new { ok = true })
                : Error(r.Error!, r.Error == StockService.ReceiptNotFound ? StatusCodes.Status404NotFound : StatusCodes.Status422UnprocessableEntity);
        });

        // Điểm bán mới từ hàng đợi (BR-96, 199, 207): 200 kèm outletId (duplicate khi gửi lại); 422 kèm existingOutletId khi trùng số của điểm mình
        g.MapPost("/outlets", async (NewOutletInput input, OutletService outlets, ScopeService scope) =>
        {
            var r = await outlets.CreateByRepAsync(await scope.CurrentAsync(), input);
            return r.Error is null ? Results.Json(new { outletId = r.OutletId, duplicate = r.Duplicate })
                : Results.Json(new { error = r.Error, field = r.Field, existingOutletId = r.ExistingOutletId }, statusCode: StatusCodes.Status422UnprocessableEntity);
        });
        g.MapGet("/outlets/by-phone", async (string? phone, OutletService outlets, ScopeService scope) =>
        {
            var r = await outlets.FindByPhoneAsync(await scope.CurrentAsync(), phone);
            return Results.Json(new { ownOutletId = r.OwnOutletId, ownOutletName = r.OwnOutletName, existsOutsideScope = r.ExistsOutsideScope });
        });

        // Chốt ngày (BR-40, BR-185): máy gửi số phiếu còn chờ gửi để máy chủ chặn lần nữa
        g.MapPost("/day-close", async (DayCloseInput input, DayCloseService dayClose, ScopeService scope) =>
            await dayClose.CloseAsync(await scope.CurrentAsync(), input) is { } error ? Error(error, StatusCodes.Status422UnprocessableEntity) : Results.Json(new { ok = true }));

        // Đề xuất sửa thông tin điểm bán (BR-57): thông tin cũ giữ nguyên tới khi Giám sát duyệt
        g.MapPost("/outlets/{id:int}/change-request", async (int id, Dictionary<string, string?> changes, OutletService outlets, ScopeService scope) =>
            await outlets.ProposeChangeAsync(await scope.CurrentAsync(), id, changes) is { } error
                ? Error(error, StatusCodes.Status422UnprocessableEntity) : Results.Json(new { ok = true, message = "Đã gửi đề xuất, chờ Giám sát duyệt." }));

        // Mở màn Hôm nay (BR-120): ghi điểm vị trí AppOpen nếu có GPS, và ghi giờ phiếu cũ nhất còn chờ gửi trên máy (BR-199)
        g.MapPost("/pings", async (PingInput input, LocationPingService pings, UserPreferenceService prefs, ScopeService scope, IClock clock) =>
        {
            var s = await scope.CurrentAsync();
            var recorded = input.Lat is { } lat && input.Lng is { } lng && await pings.RecordAsync(s.UserId, LocationSource.AppOpen, lat, lng, input.Accuracy, clock.UtcNow);
            if (input.OutboxPending > 0 && input.OutboxOldestAt is { } oldest)
                await prefs.SetAsync(s.UserId, PrefKeys.OutboxOldestPendingAt, DateTime.SpecifyKind(oldest.ToUniversalTime(), DateTimeKind.Utc).ToString("O"));
            else await prefs.RemoveAsync(s.UserId, PrefKeys.OutboxOldestPendingAt);
            return Results.Json(new { recorded });
        });
        return g;
    }

    /// <summary>JSON trả cho outbox.js. Cờ là nhãn tiếng Việt, không lộ tên nội bộ.</summary>
    public static IResult VisitJson(VisitSaveResult r) => r.Outcome == SaveOutcome.Rejected
        ? Results.Json(new { error = r.Error, field = r.Field }, statusCode: StatusCodes.Status422UnprocessableEntity)
        : Results.Json(new
        {
            outcome = r.Outcome.ToString(), visitId = r.VisitId, flags = VisitFlagLabels.List(r.Flags), distanceMeters = r.DistanceMeters,
            suggestOutletCoords = r.SuggestOutletCoords, message = r.Message,
        });

    public static IResult Error(string message, int status = StatusCodes.Status400BadRequest) => Results.Json(new { error = message }, statusCode: status);
}

/// <summary>Kiểm mã chống giả mạo cho lời gọi ghi, và đổi ForbiddenException thành 403 có câu báo.</summary>
public sealed class FieldApiFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method))
        {
            try { await antiforgery.ValidateRequestAsync(http); }
            catch (AntiforgeryValidationException) { return FieldApi.Error("Phiên làm việc đã cũ, hãy mở lại trang.", StatusCodes.Status400BadRequest); }
        }
        try { return await next(context); }
        catch (ForbiddenException e) { return FieldApi.Error(e.Message, StatusCodes.Status403Forbidden); }
    }
}

/// <summary>Body của lệnh hủy phiếu: lý do bắt buộc.</summary>
public sealed record CancelInput(string? Reason);

/// <summary>Body của POST /field/api/pings. OutboxOldestAt: giờ lập của phiếu cũ nhất còn chờ gửi.</summary>
public sealed record PingInput(double? Lat, double? Lng, double? Accuracy, int OutboxPending, DateTime? OutboxOldestAt);
