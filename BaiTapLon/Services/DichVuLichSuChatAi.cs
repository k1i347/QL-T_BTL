using System.Text.Json;
using System.Text.RegularExpressions;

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

public class DichVuLichSuChatAi
{
    private readonly string _tepLuu = Path.Combine(Directory.GetCurrentDirectory(), "ai-chat-history.json");
    private readonly object _khoa = new();
    private List<PhienChatAi> _phien;

    public event Action? KhiThayDoi;

    public DichVuLichSuChatAi()
    {
        _phien = DocTuTep();
    }

    public string LuuTinNhan(
        string? sessionId,
        int userId,
        string userName,
        int termId,
        string academicYear,
        int versionId,
        string versionName,
        TinNhanChatAi tinNhan)
    {
        string resolvedId;
        lock (_khoa)
        {
            var phien = string.IsNullOrWhiteSpace(sessionId)
                ? null
                : _phien.FirstOrDefault(x => x.Id == sessionId);

            if (phien is null)
            {
                phien = new PhienChatAi
                {
                    UserId = userId,
                    UserName = userName,
                    TermId = termId,
                    AcademicYear = academicYear,
                    VersionId = versionId,
                    VersionName = versionName,
                    Title = LamSachTieuDe(tinNhan.Content),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _phien.Insert(0, phien);
            }
            else
            {
                phien.TermId = termId;
                phien.AcademicYear = academicYear;
                phien.VersionId = versionId;
                phien.VersionName = versionName;
                phien.UpdatedAt = DateTime.UtcNow;
            }

            phien.Messages.Add(tinNhan);
            if (_phien.Count > 200)
                _phien = _phien.OrderByDescending(x => x.UpdatedAt).Take(200).ToList();

            GhiXuongTep();
            resolvedId = phien.Id;
        }

        KhiThayDoi?.Invoke();
        return resolvedId;
    }

    public void CapNhatTieuDe(string sessionId, string tieuDe, bool aiTitled = true)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(tieuDe)) return;
        bool changed = false;
        lock (_khoa)
        {
            var phien = _phien.FirstOrDefault(x => x.Id == sessionId);
            if (phien is not null)
            {
                phien.Title = LamSachTieuDe(tieuDe);
                phien.AiTitled = aiTitled;
                GhiXuongTep();
                changed = true;
            }
        }
        if (changed) KhiThayDoi?.Invoke();
    }

    public void DanhDauDaThucHien(string sessionId, DateTime msgTimestamp)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return;
        bool changed = false;
        lock (_khoa)
        {
            var phien = _phien.FirstOrDefault(x => x.Id == sessionId);
            if (phien is not null)
            {
                for (int i = 0; i < phien.Messages.Count; i++)
                {
                    if (phien.Messages[i].Timestamp == msgTimestamp && phien.Messages[i].SuggestedAction is not null)
                    {
                        phien.Messages[i] = phien.Messages[i] with { ActionExecuted = true };
                        changed = true;
                        break;
                    }
                }
                if (changed) GhiXuongTep();
            }
        }
        if (changed) KhiThayDoi?.Invoke();
    }

    public List<PhienChatAi> LayTatCa()
    {
        lock (_khoa)
        {
            return _phien.OrderByDescending(x => x.UpdatedAt).ToList();
        }
    }

    public List<PhienChatAi> TimKiem(string? tuKhoa = null, int? termId = null, DateTime? tuNgay = null, DateTime? denNgay = null)
    {
        lock (_khoa)
        {
            IEnumerable<PhienChatAi> q = _phien;
            if (termId.HasValue && termId.Value > 0)
                q = q.Where(x => x.TermId == termId.Value);
            if (tuNgay.HasValue)
                q = q.Where(x => x.UpdatedAt.ToLocalTime().Date >= tuNgay.Value.Date);
            if (denNgay.HasValue)
                q = q.Where(x => x.UpdatedAt.ToLocalTime().Date <= denNgay.Value.Date);

            if (!string.IsNullOrWhiteSpace(tuKhoa))
            {
                var kw = tuKhoa.Trim();
                q = q.Where(x =>
                    x.Title.Contains(kw, StringComparison.CurrentCultureIgnoreCase) ||
                    x.VersionName.Contains(kw, StringComparison.CurrentCultureIgnoreCase) ||
                    x.Messages.Any(m =>
                        m.Content.Contains(kw, StringComparison.CurrentCultureIgnoreCase) ||
                        m.Traces.Any(t => t.ToolName.Contains(kw, StringComparison.OrdinalIgnoreCase) || t.Summary.Contains(kw, StringComparison.CurrentCultureIgnoreCase))));
            }

            return q.OrderByDescending(x => x.UpdatedAt).ToList();
        }
    }

    public PhienChatAi? LayTheoId(string sessionId)
    {
        lock (_khoa)
        {
            return _phien.FirstOrDefault(x => x.Id == sessionId);
        }
    }

    public bool XoaPhien(string sessionId)
    {
        bool removed;
        lock (_khoa)
        {
            removed = _phien.RemoveAll(x => x.Id == sessionId) > 0;
            if (removed) GhiXuongTep();
        }
        if (removed) KhiThayDoi?.Invoke();
        return removed;
    }

    public void XoaTatCa()
    {
        lock (_khoa)
        {
            _phien.Clear();
            GhiXuongTep();
        }
        KhiThayDoi?.Invoke();
    }

    private static string LamSachTieuDe(string? raw)
    {
        var text = (raw ?? string.Empty).Replace("**", "").Replace("__", "").Replace("`", "").Replace("#", "");
        text = Regex.Replace(text, @"\s+", " ").Trim().Trim('"', '\'', '“', '”', '.', ',', ':', ';');
        if (string.IsNullOrWhiteSpace(text)) return "Cuộc trò chuyện mới";
        return text.Length > 80 ? text[..80].TrimEnd() + "…" : text;
    }

    private List<PhienChatAi> DocTuTep()
    {
        try
        {
            if (!File.Exists(_tepLuu)) return new();
            return JsonSerializer.Deserialize<List<PhienChatAi>>(File.ReadAllText(_tepLuu)) ?? new();
        }
        catch
        {
            return new();
        }
    }

    private void GhiXuongTep()
    {
        File.WriteAllText(_tepLuu, JsonSerializer.Serialize(_phien, new JsonSerializerOptions { WriteIndented = true }));
    }
}
