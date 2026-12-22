using System.Text.Json;

namespace BaiTapLon.Services;

public record AgentToolTrace(string ToolName, string Summary, bool IsWrite, bool Success, string ServerName = "ql-daotao-mcp");

public record McpContext(int TermId, int VersionId, int UserId);
public record McpToolDefinition(string Name, string Description, object InputSchema, bool IsWrite, string ServerName = "ql-daotao-mcp");
public record McpResourceDefinition(string Uri, string Name, string Description, string MimeType = "text/plain");
public record McpCallResult(bool Ok, string JsonContent, string Summary, bool IsWrite);
public record McpServerConfig(string Name, string Url, bool Enabled = true, string? BearerToken = null);

public record KetQuaAgent(
    string Reply,
    string ModelUsed,
    List<AgentToolTrace> Traces,
    List<string> Warnings,
    bool DataMutated,
    string? Error = null,
    DeXuatThucHienAi? SuggestedAction = null,
    int ResolvedTermId = 0,
    string ResolvedYear = "",
    int ResolvedVersionId = 0,
    string ResolvedVersionName = "");

public class DichVuTroLyAgent(ApiClient api)
{
    private sealed class AiStatusDto
    {
        public bool Ok { get; set; }
        public List<string> Models { get; set; } = new();
        public string Selected { get; set; } = "";
        public string Status { get; set; } = "";
    }

    private sealed class McpStatusDto
    {
        public List<McpToolDefinition> Tools { get; set; } = new();
        public List<McpResourceDefinition> Resources { get; set; } = new();
        public List<McpServerConfig> ExternalServers { get; set; } = new();
    }

    public async Task<(bool Ok, List<string> Models, string SelectedModel, string Status)> KiemTraKetNoiAsync()
    {
        var dto = await api.GetAsync<AiStatusDto>("api/ai/status");
        return dto is null
            ? (false, new(), "", "Không kết nối được tới API Trợ lý AI.")
            : (dto.Ok, dto.Models, dto.Selected, dto.Status);
    }

    public async Task<(List<McpToolDefinition> Tools, IReadOnlyList<McpResourceDefinition> Resources, List<McpServerConfig> ExternalServers)> LayTrangThaiMcpAsync(McpContext ctx)
    {
        var dto = await api.GetAsync<McpStatusDto>($"api/ai/mcp/status?termId={ctx.TermId}&versionId={ctx.VersionId}");
        return dto is null
            ? (new(), Array.Empty<McpResourceDefinition>(), new())
            : (dto.Tools, dto.Resources, dto.ExternalServers);
    }

    public async Task<KetQuaAgent> XuLyYeuCauAsync(
        int termId,
        int versionId,
        int userId,
        List<(string Role, string Content)> history,
        bool thucThiTuDong = false)
    {
        var res = await api.PostAsync<object, KetQuaAgent>("api/ai/agent", new
        {
            TermId = termId,
            VersionId = versionId,
            History = history.Select(h => new { h.Role, h.Content }).ToList(),
            ExecuteImmediately = thucThiTuDong
        });
        return res ?? new KetQuaAgent("", "", new(), new(), false, "Không nhận được phản hồi từ AI Agent API.");
    }

    public async Task<string> TaoLoiHuongDanBuocTiepAsync(ThongBaoBuocAi tb)
    {
        var (ok, root, _) = await api.PostRawAsync("api/ai/coach", tb);
        if (ok && root is not null && root.Value.TryGetProperty("message", out var msg))
            return msg.GetString() ?? tb.ChiTiet;
        return tb.ChiTiet;
    }

    public async Task<string> TaoTieuDeHoiThoaiAsync(string cauHoi, string traLoi)
    {
        var (ok, root, _) = await api.PostRawAsync("api/ai/title", new { Question = cauHoi, Answer = traLoi });
        if (ok && root is not null && root.Value.TryGetProperty("title", out var t))
            return t.GetString() ?? cauHoi;
        return cauHoi.Length > 48 ? cauHoi[..48] + "..." : cauHoi;
    }
}
