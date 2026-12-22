namespace BaiTapLon.Services;

public record DeXuatThucHienAi(string Label, string Command);

public record TinNhanChatAi(
    string Role,
    string Content,
    DateTime Timestamp,
    string? ModelUsed,
    List<AgentToolTrace> Traces,
    DeXuatThucHienAi? SuggestedAction = null,
    bool ActionExecuted = false);

public class PhienChatAi
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public int TermId { get; set; }
    public string AcademicYear { get; set; } = string.Empty;
    public int VersionId { get; set; }
    public string VersionName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool AiTitled { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<TinNhanChatAi> Messages { get; set; } = new();
}

public class DichVuLichSuChatAi(ApiClient api)
{
    public event Action? KhiThayDoi;

    public async Task<string> LuuTinNhanAsync(
        string? sessionId,
        int userId,
        string userName,
        int termId,
        string academicYear,
        int versionId,
        string versionName,
        TinNhanChatAi msg)
    {
        var (ok, root, _) = await api.PostRawAsync("api/ai/history/messages", new
        {
            SessionId = sessionId,
            TermId = termId,
            AcademicYear = academicYear,
            VersionId = versionId,
            VersionName = versionName,
            Message = msg
        });
        var sid = sessionId ?? "";
        if (ok && root is not null && root.Value.TryGetProperty("sessionId", out var p))
            sid = p.GetString() ?? sid;
        KhiThayDoi?.Invoke();
        return sid;
    }

    public async Task CapNhatTieuDeAsync(string sessionId, string tieuDe, bool aiTitled = true)
    {
        await api.PutKetQuaAsync($"api/ai/history/{Uri.EscapeDataString(sessionId)}/title", new { Title = tieuDe, AiTitled = aiTitled });
        KhiThayDoi?.Invoke();
    }

    public async Task DanhDauDaThucHienAsync(string sessionId, DateTime msgTimestamp)
    {
        await api.PostKetQuaAsync($"api/ai/history/{Uri.EscapeDataString(sessionId)}/action-executed", new { MsgTimestamp = msgTimestamp });
        KhiThayDoi?.Invoke();
    }

    public async Task<List<PhienChatAi>> LayTatCaAsync()
        => await api.GetAsync<List<PhienChatAi>>("api/ai/history") ?? new();

    public async Task<List<PhienChatAi>> TimKiemAsync(string? tuKhoa = null, int? termId = null, DateTime? tuNgay = null, DateTime? denNgay = null)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(tuKhoa)) qs.Add($"q={Uri.EscapeDataString(tuKhoa)}");
        if (termId.HasValue && termId.Value > 0) qs.Add($"termId={termId.Value}");
        if (tuNgay.HasValue) qs.Add($"from={tuNgay.Value:O}");
        if (denNgay.HasValue) qs.Add($"to={denNgay.Value:O}");
        var url = qs.Count == 0 ? "api/ai/history" : $"api/ai/history?{string.Join("&", qs)}";
        return await api.GetAsync<List<PhienChatAi>>(url) ?? new();
    }

    public Task<PhienChatAi?> LayTheoIdAsync(string sessionId)
        => api.GetAsync<PhienChatAi>($"api/ai/history/{Uri.EscapeDataString(sessionId)}");

    public async Task<bool> XoaPhienAsync(string sessionId)
    {
        var res = await api.DeleteKetQuaAsync($"api/ai/history/{Uri.EscapeDataString(sessionId)}");
        KhiThayDoi?.Invoke();
        return res.ThanhCong;
    }

    public async Task XoaTatCaAsync()
    {
        await api.DeleteKetQuaAsync("api/ai/history");
        KhiThayDoi?.Invoke();
    }
}
