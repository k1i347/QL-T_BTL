using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BaiTapLon.Models;
using Microsoft.AspNetCore.Components.Authorization;

namespace BaiTapLon.Services;

public record ApiReadResult<T>(bool ThanhCong, T? DuLieu, string ThongBaoLoi = "", int? StatusCode = null)
{
    public static ApiReadResult<T> Ok(T? data, int statusCode = 200) => new(true, data, "", statusCode);
    public static ApiReadResult<T> Loi(string error, int? statusCode = null) => new(false, default, error, statusCode);
}

/// <summary>
/// HTTP Client tập trung của QLDaoTao.Web gọi sang QLDaoTao.Api kèm JWT Bearer token từ phiên đăng nhập.
/// </summary>
public class ApiClient(
    IHttpClientFactory httpFactory,
    AuthenticationStateProvider authStateProvider,
    IHttpContextAccessor httpContextAccessor)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public event Action? OnUnauthorized;

    private async Task<string?> GetJwtTokenAsync()
    {
        try
        {
            var state = await authStateProvider.GetAuthenticationStateAsync();
            var claimToken = state.User.FindFirstValue("JwtToken");
            if (!string.IsNullOrWhiteSpace(claimToken))
                return claimToken;
        }
        catch { }

        return httpContextAccessor.HttpContext?.User.FindFirstValue("JwtToken");
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        var client = httpFactory.CreateClient("QLDaoTaoApi");
        var token = await GetJwtTokenAsync();
        if (!string.IsNullOrWhiteSpace(token))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<ApiReadResult<T>> TryGetAsync<T>(string path)
    {
        try
        {
            using var client = await CreateClientAsync();
            using var resp = await client.GetAsync(path);
            var statusCode = (int)resp.StatusCode;
            if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                OnUnauthorized?.Invoke();
                return ApiReadResult<T>.Loi("Phiên đăng nhập đã hết hạn hoặc không có quyền truy cập.", statusCode);
            }
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                return ApiReadResult<T>.Loi(ExtractError(text, $"Lỗi HTTP {statusCode}: {resp.ReasonPhrase}"), statusCode);
            if (string.IsNullOrWhiteSpace(text))
                return ApiReadResult<T>.Ok(default, statusCode);
            var data = JsonSerializer.Deserialize<T>(text, JsonOptions);
            return ApiReadResult<T>.Ok(data, statusCode);
        }
        catch (HttpRequestException ex)
        {
            return ApiReadResult<T>.Loi($"Mất kết nối tới máy chủ API: {ex.Message}");
        }
        catch (TaskCanceledException)
        {
            return ApiReadResult<T>.Loi("Yêu cầu quá thời gian chờ phản hồi từ máy chủ API.");
        }
        catch (JsonException)
        {
            return ApiReadResult<T>.Loi("Dữ liệu phản hồi từ máy chủ API không hợp lệ.");
        }
    }

    public async Task<T?> GetAsync<T>(string path)
    {
        var res = await TryGetAsync<T>(path);
        return res.ThanhCong ? res.DuLieu : default;
    }

    public async Task<TRes?> PostAsync<TReq, TRes>(string path, TReq body)
    {
        using var client = await CreateClientAsync();
        var content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync(path, content);
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            OnUnauthorized?.Invoke();
            return default;
        }
        if (!resp.IsSuccessStatusCode) return default;
        var text = await resp.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;
        try { return JsonSerializer.Deserialize<TRes>(text, JsonOptions); }
        catch (JsonException) { return default; }
    }

    public async Task<TRes?> PutAsync<TReq, TRes>(string path, TReq body)
    {
        using var client = await CreateClientAsync();
        var content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await client.PutAsync(path, content);
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            OnUnauthorized?.Invoke();
            return default;
        }
        if (!resp.IsSuccessStatusCode) return default;
        var text = await resp.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;
        try { return JsonSerializer.Deserialize<TRes>(text, JsonOptions); }
        catch (JsonException) { return default; }
    }

    public async Task<KetQuaXuLy> PostKetQuaAsync<TReq>(string path, TReq body)
    {
        using var client = await CreateClientAsync();
        var content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync(path, content);
        return await ParseKetQuaAsync(resp);
    }

    public async Task<KetQuaXuLy> PostEmptyKetQuaAsync(string path)
    {
        using var client = await CreateClientAsync();
        using var resp = await client.PostAsync(path, null);
        return await ParseKetQuaAsync(resp);
    }

    public async Task<KetQuaXuLy> PutKetQuaAsync<TReq>(string path, TReq body)
    {
        using var client = await CreateClientAsync();
        var content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await client.PutAsync(path, content);
        return await ParseKetQuaAsync(resp);
    }

    public async Task<KetQuaXuLy> DeleteKetQuaAsync(string path)
    {
        using var client = await CreateClientAsync();
        using var resp = await client.DeleteAsync(path);
        return await ParseKetQuaAsync(resp);
    }

    public async Task<KetQuaXuLy> PostMultipartKetQuaAsync(string path, MultipartFormDataContent form)
    {
        using var client = await CreateClientAsync();
        using var resp = await client.PostAsync(path, form);
        return await ParseKetQuaAsync(resp);
    }

    public async Task<TRes?> PostMultipartAsync<TRes>(string path, MultipartFormDataContent form)
    {
        using var client = await CreateClientAsync();
        using var resp = await client.PostAsync(path, form);
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            OnUnauthorized?.Invoke();
            return default;
        }
        if (!resp.IsSuccessStatusCode) return default;
        var text = await resp.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;
        try { return JsonSerializer.Deserialize<TRes>(text, JsonOptions); }
        catch (JsonException) { return default; }
    }

    public async Task<(bool Ok, JsonElement? Root, string Error)> PostRawAsync<TReq>(string path, TReq body)
    {
        using var client = await CreateClientAsync();
        var content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync(path, content);
        var text = await resp.Content.ReadAsStringAsync();
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            OnUnauthorized?.Invoke();
        JsonElement? parsed = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                parsed = doc.RootElement.Clone();
            }
            catch { }
        }
        if (!resp.IsSuccessStatusCode)
            return (false, parsed, ExtractError(text, resp.ReasonPhrase));
        return (true, parsed, "");
    }

    public static async Task<KetQuaXuLy> ParseKetQuaAsync(HttpResponseMessage resp)
    {
        var text = await resp.Content.ReadAsStringAsync();
        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.TryGetProperty("thanhCong", out var okProp) || root.TryGetProperty("ThanhCong", out okProp))
                {
                    var ok = okProp.GetBoolean();
                    var msg = root.TryGetProperty("thongBao", out var mProp) ? mProp.GetString()
                        : root.TryGetProperty("ThongBao", out mProp) ? mProp.GetString()
                        : null;
                    return new KetQuaXuLy(ok, msg ?? (ok ? "Thao tác thành công." : "Thao tác thất bại."));
                }
                if (root.TryGetProperty("ok", out var ok2))
                {
                    var ok = ok2.GetBoolean();
                    var msg = root.TryGetProperty("message", out var m2) ? m2.GetString() : null;
                    return new KetQuaXuLy(ok, msg ?? (ok ? "Thao tác thành công." : "Thao tác thất bại."));
                }
                if (root.TryGetProperty("error", out var errProp))
                    return KetQuaXuLy.Loi(errProp.GetString() ?? "Lỗi gọi API.");
                var validationMsg = TryReadValidationErrors(root);
                if (!string.IsNullOrWhiteSpace(validationMsg))
                    return KetQuaXuLy.Loi(validationMsg);
                if (root.TryGetProperty("message", out var msgProp))
                    return new KetQuaXuLy(resp.IsSuccessStatusCode, msgProp.GetString() ?? "Hoàn tất.");
            }
            catch { }
        }
        return resp.IsSuccessStatusCode
            ? KetQuaXuLy.Ok()
            : KetQuaXuLy.Loi($"Lỗi API ({(int)resp.StatusCode}): {resp.ReasonPhrase}");
    }

    private static string ExtractError(string text, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("thongBao", out var p) || doc.RootElement.TryGetProperty("ThongBao", out p)
                    || doc.RootElement.TryGetProperty("error", out p) || doc.RootElement.TryGetProperty("message", out p))
                    return p.GetString() ?? fallback ?? "Lỗi gọi API.";
                var validationMsg = TryReadValidationErrors(doc.RootElement);
                if (!string.IsNullOrWhiteSpace(validationMsg))
                    return validationMsg;
            }
            catch { }
        }
        return fallback ?? "Lỗi gọi API.";
    }

    private static string? TryReadValidationErrors(JsonElement root)
    {
        if (root.TryGetProperty("errors", out var errorsProp) && errorsProp.ValueKind == JsonValueKind.Object)
        {
            var msgs = new List<string>();
            foreach (var field in errorsProp.EnumerateObject())
            {
                if (field.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in field.Value.EnumerateArray())
                    {
                        var s = item.GetString();
                        if (!string.IsNullOrWhiteSpace(s)) msgs.Add(s);
                    }
                }
            }
            if (msgs.Count > 0) return string.Join(" ", msgs);
        }
        return root.TryGetProperty("title", out var titleProp) ? titleProp.GetString() : null;
    }
}
