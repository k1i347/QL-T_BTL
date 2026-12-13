using System.Text.Json;

namespace BaiTapLon.Services;

/// <summary>
/// Lưu và cung cấp URL kết nối Ollama (máy cục bộ hoặc Google Colab Tunnel) và tên model đang chọn.
/// </summary>
public class CauHinhAiAgent
{
    private readonly string _tepLuu;
    private readonly object _khoa = new();

    public string BaseUrl { get; private set; }
    public string Model { get; private set; }
    public int TimeoutSeconds { get; }

    public CauHinhAiAgent(IConfiguration config)
    {
        _tepLuu = Path.Combine(Directory.GetCurrentDirectory(), "ollama-endpoint.json");
        BaseUrl = ChuanHoaUrl(config["Ollama:BaseUrl"]) ?? "http://127.0.0.1:11434";
        Model = string.IsNullOrWhiteSpace(config["Ollama:Model"]) ? "ql-daotao-agent" : config["Ollama:Model"]!.Trim();
        TimeoutSeconds = int.TryParse(config["Ollama:TimeoutSeconds"], out var sec) && sec >= 30 ? sec : 180;

        try
        {
            if (File.Exists(_tepLuu))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_tepLuu));
                if (doc.RootElement.TryGetProperty("BaseUrl", out var u) && ChuanHoaUrl(u.GetString()) is string valid)
                    BaseUrl = valid;
                if (doc.RootElement.TryGetProperty("Model", out var m) && !string.IsNullOrWhiteSpace(m.GetString()))
                    Model = m.GetString()!.Trim();
            }
        }
        catch { }
    }

    public (bool Ok, string Message) CapNhat(string baseUrl, string? model = null)
    {
        var url = ChuanHoaUrl(baseUrl);
        if (url is null)
            return (false, "URL không hợp lệ. Phải bắt đầu bằng http:// hoặc https://");

        lock (_khoa)
        {
            BaseUrl = url;
            if (!string.IsNullOrWhiteSpace(model))
                Model = model.Trim();

            var payload = JsonSerializer.Serialize(new { BaseUrl, Model }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_tepLuu, payload);
        }
        return (true, $"Đã lưu kết nối tới {BaseUrl} (Model ưu tiên: {Model}).");
    }

    private static string? ChuanHoaUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim().TrimEnd('/');
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? trimmed
            : null;
    }
}
