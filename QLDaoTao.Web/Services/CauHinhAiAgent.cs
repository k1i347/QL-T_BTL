namespace BaiTapLon.Services;

public class CauHinhAiAgent(ApiClient api)
{
    private sealed class ConfigDto
    {
        public string BaseUrl { get; set; } = "http://127.0.0.1:11434";
        public string Model { get; set; } = "ql-daotao-agent";
        public int TimeoutSeconds { get; set; } = 180;
    }

    public event Action? KhiThayDoi;

    public string BaseUrl { get; private set; } = "http://127.0.0.1:11434";
    public string Model { get; private set; } = "ql-daotao-agent";
    public int TimeoutSeconds { get; private set; } = 180;

    public async Task TaiCauHinhAsync()
    {
        var dto = await api.GetAsync<ConfigDto>("api/ai/config");
        if (dto is not null)
        {
            BaseUrl = dto.BaseUrl;
            Model = dto.Model;
            TimeoutSeconds = dto.TimeoutSeconds;
        }
    }

    public async Task<(bool Ok, string Message)> CapNhatAsync(string baseUrl, string? model = null)
    {
        var res = await api.PutKetQuaAsync("api/ai/config", new { BaseUrl = baseUrl, Model = model });
        if (res.ThanhCong)
        {
            await TaiCauHinhAsync();
            KhiThayDoi?.Invoke();
        }
        return (res.ThanhCong, res.ThongBao);
    }
}
