using System.Text.Json;

namespace BaiTapLon.Services;

/// <summary>
/// Lưu và cung cấp URL kết nối Ollama (máy cục bộ hoặc Google Colab Tunnel) và tên model đang chọn.
/// </summary>
public class CauHinhAiAgent
{
    private readonly string _tepLuu;
    private readonly object _khoa = new();
    private string _baseUrl;
    private string _model;
    private DateTime _lanDocTepUtc;

    public event Action? KhiThayDoi;

    public string BaseUrl
    {
        get
        {
            lock (_khoa)
            {
                DocLaiNeuThayDoi();
                return _baseUrl;
            }
        }
    }

    public string Model
    {
        get
        {
            lock (_khoa)
            {
                DocLaiNeuThayDoi();
                return _model;
            }
        }
    }

    public int TimeoutSeconds { get; }

    public CauHinhAiAgent(IConfiguration config, IWebHostEnvironment env)
    {
        _tepLuu = Path.Combine(env.ContentRootPath, "ollama-endpoint.json");
        _baseUrl = ChuanHoaUrl(config["Ollama:BaseUrl"]) ?? "http://127.0.0.1:11434";
        _model = string.IsNullOrWhiteSpace(config["Ollama:Model"]) ? "ql-daotao-agent" : config["Ollama:Model"]!.Trim();
        TimeoutSeconds = int.TryParse(config["Ollama:TimeoutSeconds"], out var sec) && sec >= 30 ? sec : 180;

        DocLaiNeuThayDoi();
    }

    private void DocLaiNeuThayDoi()
    {
        try
        {
            if (!File.Exists(_tepLuu)) return;
            var modifiedUtc = File.GetLastWriteTimeUtc(_tepLuu);
            if (modifiedUtc == _lanDocTepUtc) return;

            using var doc = JsonDocument.Parse(File.ReadAllText(_tepLuu));
            if (doc.RootElement.TryGetProperty("BaseUrl", out var u) && ChuanHoaUrl(u.GetString()) is string valid)
                _baseUrl = valid;
            if (doc.RootElement.TryGetProperty("Model", out var m) && !string.IsNullOrWhiteSpace(m.GetString()))
                _model = m.GetString()!.Trim();
            _lanDocTepUtc = modifiedUtc;
        }
        catch { }
    }

    public (bool Ok, string Message) CapNhat(string baseUrl, string? model = null)
    {
        var url = ChuanHoaUrl(baseUrl);
        if (url is null)
            return (false, "URL không hợp lệ. Phải bắt đầu bằng http:// hoặc https://");

        if (Uri.TryCreate(url, UriKind.Absolute, out var parsed) &&
            (parsed.Host.Contains("colab.research.google.com", StringComparison.OrdinalIgnoreCase) ||
             parsed.Host.Contains("drive.google.com", StringComparison.OrdinalIgnoreCase)))
        {
            return (false, "Đây là link trang Notebook Colab, không phải URL Ollama Tunnel. Hãy chạy Cell 4 trên Colab rồi copy URL dạng https://xxxx.trycloudflare.com dán vào đây.");
        }

        lock (_khoa)
        {
            _baseUrl = url;
            if (!string.IsNullOrWhiteSpace(model))
                _model = model.Trim();

            var payload = JsonSerializer.Serialize(new { BaseUrl = _baseUrl, Model = _model }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_tepLuu, payload);
            _lanDocTepUtc = File.GetLastWriteTimeUtc(_tepLuu);
        }

        KhiThayDoi?.Invoke();
        return (true, $"Đã lưu kết nối tới {url} (Model ưu tiên: {_model}).");
    }

    private static string? ChuanHoaUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim().TrimEnd('/');
        return DichVuMcpClient.LaUrlAnToan(trimmed, choPhepLoopback: true)
            ? trimmed
            : null;
    }
}
