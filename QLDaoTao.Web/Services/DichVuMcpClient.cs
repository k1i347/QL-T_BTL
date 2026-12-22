namespace BaiTapLon.Services;

public class DichVuMcpClient(ApiClient api)
{
    public async Task<List<McpServerConfig>> LayDanhSachMayChuAsync()
        => await api.GetAsync<List<McpServerConfig>>("api/ai/mcp/servers") ?? new();

    public async Task<(bool Ok, string Message)> LuuMayChuAsync(McpServerConfig cfg)
    {
        var res = await api.PostKetQuaAsync("api/ai/mcp/servers", cfg);
        return (res.ThanhCong, res.ThongBao);
    }

    public Task XoaMayChuAsync(string name)
        => api.DeleteKetQuaAsync($"api/ai/mcp/servers/{Uri.EscapeDataString(name)}");
}
