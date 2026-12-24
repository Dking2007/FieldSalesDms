using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Tests.M4;

/// <summary>Gọi API /field/api như outbox.js: đăng nhập, mã chống giả mạo ở header RequestVerificationToken, JSON camelCase, enum dạng chữ.</summary>
public sealed class FieldApiClient(HttpClient http, string token)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public HttpClient Http => http;

    public static async Task<FieldApiClient> LoginAsync(AppFixture app, string phone)
    {
        var c = await app.ClientAsync(phone);
        return new(c, await TestHttp.TokenAsync(c, "/field"));
    }

    public Task<HttpResponseMessage> PostJsonAsync(string url, object body, bool withToken = true)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, body.GetType(), options: Json) };
        if (withToken) req.Headers.Add("RequestVerificationToken", token);
        return http.SendAsync(req);
    }

    public static async Task<JsonElement> ReadAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>())!;

    /// <summary>Gửi ảnh như photo.js của M4: ảnh lớn, ảnh nhỏ và meta (giờ chụp, GPS, dHash dạng 16 chữ số hex, chụp dự phòng).</summary>
    public async Task<HttpResponseMessage> UploadPhotoAsync(byte[] jpeg, PhotoKind kind, DateTime takenAtUtc, double? lat, double? lng, ulong? dHash, bool fallback = false, byte[]? thumb = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(jpeg);
        file.Headers.ContentType = new("image/jpeg");
        form.Add(file, "file", "anh.jpg");
        if (thumb is not null)
        {
            var t = new ByteArrayContent(thumb);
            t.Headers.ContentType = new("image/jpeg");
            form.Add(t, "thumb", "nho.jpg");
        }
        form.Add(new StringContent(JsonSerializer.Serialize(new { takenAt = takenAtUtc, lat, lng, dHash = dHash?.ToString("x16"), fallback }, Json)), "meta");
        var req = new HttpRequestMessage(HttpMethod.Post, $"/field/photos?kind={kind}") { Content = form };
        req.Headers.Add("RequestVerificationToken", token);
        return await http.SendAsync(req);
    }
}
