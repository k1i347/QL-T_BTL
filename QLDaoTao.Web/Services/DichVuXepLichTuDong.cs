using BaiTapLon.Models;

namespace BaiTapLon.Services;

public record MucChuaXepDuoc(
    int AssignmentId,
    string MaLop,
    string MaMon,
    string TenMon,
    int SoTietThieu,
    bool ThieuThi,
    string NguyenNhan,
    string HuongXuLy);

public class TrangThaiTacVuXepLichDto
{
    public string JobId { get; set; } = "";
    public int TermId { get; set; }
    public int? PlanId { get; set; }
    public string? PlanName { get; set; }
    public string StartedByName { get; set; } = "";
    public string TrangThai { get; set; } = "";
    public int PhanTram { get; set; }
    public string GiaiDoan { get; set; } = "";
    public string ChiTiet { get; set; } = "";
    public KetQuaXepLichTuDong? KetQua { get; set; }
}

public record KetQuaKhoiChayXepLichNen(
    bool Started,
    string Message,
    string? JobId,
    int? ActivePlanId = null,
    string? ActivePlanName = null,
    string? StartedByName = null,
    DateTime? StartedAtUtc = null,
    bool SamePlan = true);

public class KetQuaXepLichTuDong
{
    public bool ThanhCong { get; set; }
    public ScheduleRunStatus TrangThaiKetQua { get; set; } = ScheduleRunStatus.Failed;
    public bool HoanThanhMotPhan => TrangThaiKetQua == ScheduleRunStatus.PartialSuccess;
    public TimetableVersion? PhienBanLich { get; set; }
    public List<string> DanhSachLyDoThatBai { get; set; } = new();
    public List<string> DanhSachCanhBao { get; set; } = new();
    public List<MucChuaXepDuoc> DanhSachThieu { get; set; } = new();
    public double ThoiGianGiaiMs { get; set; }
    public int DiemPhatBanDau { get; set; }
    public int DiemPhatSauToiUu { get; set; }
    public int SoTietTrong { get; set; }
    public int SoTietDaXep { get; set; }
    public int TongTietYeuCau { get; set; }
    public int SoBuoiThiDaXep { get; set; }
    public int TongBuoiThiYeuCau { get; set; }
    public string ThongTinThi { get; set; } = "";
    public string ThongTinTienDo { get; set; } = "";
    public int TongSoBuoiDaTao { get; set; }
}

public class DichVuXepLichTuDong(ApiClient api)
{
    public async Task<BoiCanhXepLich> XayDungBoiCanhXepLichAsync(int maNamHoc)
        => await api.GetAsync<BoiCanhXepLich>($"api/timetable/context?termId={maNamHoc}")
           ?? new BoiCanhXepLich
           {
               NamHoc = new AcademicTerm(),
               CauHinhLich = new ScheduleConfig(),
               DanhMucLop = new(),
               DanhMucGiaoVien = new(),
               DanhMucMonHoc = new(),
               DanhMucPhongHoc = new(),
               DanhSachLichBan = new(),
               DanhSachPhanCong = new(),
               DanhSachSuKienNam = new()
           };

    public static (int TuanBatDau, int TuanKetThuc) LayKhoangTuanTheoDot(int dotHoc, int tongSoTuan, List<StudyPhase>? danhSachDotHoc = null)
    {
        int maxTuan = Math.Max(1, tongSoTuan);
        if (danhSachDotHoc is { Count: > 0 })
        {
            var dot = danhSachDotHoc.FirstOrDefault(d => d.PhaseNumber == dotHoc);
            if (dot is not null)
                return (Math.Clamp(dot.StartWeek, 1, maxTuan), Math.Clamp(dot.EndWeek, 1, maxTuan));
        }
        if (maxTuan < 12) return (1, maxTuan);
        return dotHoc switch
        {
            1 => (1, Math.Min(6, maxTuan)),
            2 => (7, Math.Min(12, maxTuan)),
            3 => (13, Math.Min(18, maxTuan)),
            4 => (19, Math.Min(24, maxTuan)),
            5 => (25, Math.Min(30, maxTuan)),
            6 => (31, Math.Min(36, maxTuan)),
            7 => (37, Math.Min(42, maxTuan)),
            8 => (43, Math.Min(47, maxTuan)),
            9 => (48, maxTuan),
            _ => (1, maxTuan)
        };
    }

    public async Task<KetQuaXepLichTuDong> XepLichTuDongCaNamAsync(
        int maNamHoc,
        int maNguoiThucHien,
        string? tenPhienBanTuyChon = null,
        bool kemThi = true,
        int? preserveFromVersionId = null,
        int? fromWeek = null,
        bool allowOutOfPhase = false,
        int? planId = null)
    {
        var res = await api.PostAsync<object, KetQuaXepLichTuDong>("api/timetable/auto-schedule", new
        {
            TermId = maNamHoc,
            Name = tenPhienBanTuyChon,
            IncludeExams = kemThi,
            PreserveFromVersionId = preserveFromVersionId,
            FromWeek = fromWeek,
            AllowOutOfPhase = allowOutOfPhase,
            PlanId = planId
        });
        return res ?? new KetQuaXepLichTuDong { ThanhCong = false, DanhSachLyDoThatBai = { "Không nhận được phản hồi từ API xếp lịch." } };
    }

    public async Task<KetQuaKhoiChayXepLichNen> BatDauXepLichNenChiTietAsync(
        int maNamHoc,
        string? tenPhienBanTuyChon = null,
        bool kemThi = true,
        int? preserveFromVersionId = null,
        int? fromWeek = null,
        bool allowOutOfPhase = false,
        int? planId = null)
    {
        var (ok, root, err) = await api.PostRawAsync("api/timetable/auto-schedule/start", new
        {
            TermId = maNamHoc,
            Name = tenPhienBanTuyChon,
            IncludeExams = kemThi,
            PreserveFromVersionId = preserveFromVersionId,
            FromWeek = fromWeek,
            AllowOutOfPhase = allowOutOfPhase,
            PlanId = planId
        });
        if (root is null) return new(false, err, null);
        bool started = root.Value.TryGetProperty("started", out var s) && s.GetBoolean();
        string msg = root.Value.TryGetProperty("message", out var m) ? (m.GetString() ?? err) : err;
        string? jid = root.Value.TryGetProperty("jobId", out var j) ? j.GetString() : null;
        int? activePlanId = root.Value.TryGetProperty("activePlanId", out var ap) && ap.ValueKind == System.Text.Json.JsonValueKind.Number ? ap.GetInt32() : null;
        string? activePlanName = root.Value.TryGetProperty("activePlanName", out var apn) && apn.ValueKind == System.Text.Json.JsonValueKind.String ? apn.GetString() : null;
        string? startedBy = root.Value.TryGetProperty("startedByName", out var sb) && sb.ValueKind == System.Text.Json.JsonValueKind.String ? sb.GetString() : null;
        DateTime? startedAt = root.Value.TryGetProperty("startedAtUtc", out var sa) && sa.ValueKind == System.Text.Json.JsonValueKind.String && sa.TryGetDateTime(out var dt) ? dt : null;
        bool samePlan = !root.Value.TryGetProperty("samePlan", out var sp) || sp.GetBoolean();
        return new(started || ok, msg, jid, activePlanId, activePlanName, startedBy, startedAt, samePlan);
    }

    public async Task<(bool Started, string Message, string? JobId)> BatDauXepLichNenAsync(
        int maNamHoc,
        string? tenPhienBanTuyChon = null,
        bool kemThi = true,
        int? preserveFromVersionId = null,
        int? fromWeek = null,
        bool allowOutOfPhase = false,
        int? planId = null)
    {
        var r = await BatDauXepLichNenChiTietAsync(maNamHoc, tenPhienBanTuyChon, kemThi, preserveFromVersionId, fromWeek, allowOutOfPhase, planId);
        return (r.Started, r.Message, r.JobId);
    }

    public Task<TrangThaiTacVuXepLichDto?> LayTrangThaiTacVuNenAsync(string jobId)
        => api.GetAsync<TrangThaiTacVuXepLichDto>($"api/timetable/auto-schedule/jobs/{jobId}");

    public Task<KetQuaXuLy> HuyTacVuNenAsync(string jobId)
        => api.PostEmptyKetQuaAsync($"api/timetable/auto-schedule/jobs/{jobId}/cancel");

    public async Task<List<MucChuaXepDuoc>> LayDanhSachThieuAsync(int versionId)
        => await api.GetAsync<List<MucChuaXepDuoc>>($"api/timetable/versions/{versionId}/missing") ?? new();

    public async Task<List<ScheduleSlot>> LayLichThiAsync(int maNamHoc, int? maLopHoc = null, int? maGiaoVien = null, int? versionId = null)
    {
        var qs = new List<string> { $"termId={maNamHoc}" };
        if (maLopHoc.HasValue) qs.Add($"classId={maLopHoc.Value}");
        if (maGiaoVien.HasValue) qs.Add($"teacherId={maGiaoVien.Value}");
        if (versionId.HasValue) qs.Add($"versionId={versionId.Value}");
        return await api.GetAsync<List<ScheduleSlot>>($"api/timetable/exams?{string.Join("&", qs)}") ?? new();
    }

    public Task<KetQuaXuLy> XepLichThiTuDongChoLopAsync(int maNamHoc, int? maLopHoc, int maNguoiThucHien)
        => api.PostKetQuaAsync("api/timetable/exams/auto", new { TermId = maNamHoc, ClassGroupId = maLopHoc });

    public Task<KetQuaXuLy> LuuLichThiThuCongAsync(int maNamHoc, ScheduleSlot thongTinLichThi, int maNguoiThucHien)
        => api.PostKetQuaAsync("api/timetable/exams", new { TermId = maNamHoc, Slot = thongTinLichThi });

    public Task<KetQuaXuLy> XoaLichThiAsync(int maBuoiThi)
        => api.DeleteKetQuaAsync($"api/timetable/exams/{maBuoiThi}");
}
