using System.Text.Json;
using BaiTapLon.Models;

namespace BaiTapLon.Services;

public record DichDen(int SlotId, int Revision, int Week, int Day, int Period, int Room, int? TeacherId = null);

public class DieuChinhLich(ApiClient api)
{
    public static DateTime Ngay(AcademicTerm term, int week, int day) => term.StartDate.Date.AddDays((week - 1) * 7 + day - 2);
    public static string ViTri(ScheduleSlot s, BoiCanhXepLich ctx) =>
        $"{Ngay(ctx.NamHoc, s.WeekNumber, s.DayOfWeek):dd/MM/yyyy} · tiết {s.StartPeriod}–{s.StartPeriod + s.PeriodCount - 1} · {ctx.DanhMucPhongHoc.GetValueOrDefault(s.RoomId)?.Code}";

    public static ScheduleSlot Chuyen(ScheduleSlot source, DichDen to, BoiCanhXepLich ctx)
    {
        var candidate = source.Copy();
        candidate.WeekNumber = to.Week;
        candidate.DayOfWeek = to.Day;
        candidate.StartPeriod = to.Period;
        candidate.RoomId = to.Room;
        if (to.TeacherId is > 0)
        {
            candidate.TeacherId = to.TeacherId.Value;
            candidate.Teacher = ctx.DanhMucGiaoVien.GetValueOrDefault(to.TeacherId.Value);
        }
        candidate.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(to.Period, ctx.CauHinhLich.MorningPeriods);
        candidate.SpecificDate = Ngay(ctx.NamHoc, to.Week, to.Day);
        return candidate;
    }

    public async Task<int> MoBanSua(int version, int userId)
    {
        var (ok, root, _) = await api.PostRawAsync($"api/timetable/versions/{version}/open-edit", new { });
        if (ok && root is not null && root.Value.TryGetProperty("versionId", out var v))
            return v.GetInt32();
        return 0;
    }

    public Task<KetQuaXuLy> Luu(int version, List<DichDen> moves, string title, string detail, int userId, bool rooms)
        => api.PostKetQuaAsync($"api/timetable/versions/{version}/moves", new
        {
            Moves = moves,
            Title = title,
            Detail = detail,
            RoomsOnly = rooms
        });

    public Task<KetQuaXuLy> BoSung(int version, int assignment, bool exam, int length, DichDen dest, int userId)
        => api.PostKetQuaAsync($"api/timetable/versions/{version}/slots/add-missing", new
        {
            AssignmentId = assignment,
            IsExam = exam,
            Length = length,
            Dest = dest
        });

    public async Task<List<ScheduleChange>> LichSu(int version)
        => await api.GetAsync<List<ScheduleChange>>($"api/timetable/versions/{version}/changes") ?? new();

    public Task<KetQuaXuLy> DoiGiaoVienBuoi(int version, int slotId, int revision, int newTeacherId, string reason, int userId)
        => api.PostKetQuaAsync($"api/timetable/versions/{version}/slots/{slotId}/teacher", new
        {
            Revision = revision,
            NewTeacherId = newTeacherId,
            Reason = reason
        });

    public Task<KetQuaXuLy> XoaBuoi(int version, int slotId, string reason, int userId)
        => api.DeleteKetQuaAsync($"api/timetable/versions/{version}/slots/{slotId}?reason={Uri.EscapeDataString(reason)}");

    public async Task<(KetQuaXuLy KetQua, TimetableVersion? PhienBan)> TaoPhienBanThuCong(
        int termId, string name, string? notes, int userId, int? cloneFromVersionId = null)
    {
        var (ok, root, err) = await api.PostRawAsync("api/timetable/versions", new
        {
            TermId = termId,
            Name = name,
            Notes = notes,
            CloneFromVersionId = cloneFromVersionId
        });
        if (!ok || root is null) return (KetQuaXuLy.Loi(err), null);
        var r = root.Value;
        var thanhCong = r.TryGetProperty("thanhCong", out var okP) && okP.GetBoolean();
        var thongBao = r.TryGetProperty("thongBao", out var msgP) ? (msgP.GetString() ?? "Hoàn tất.") : "Hoàn tất.";
        TimetableVersion? pb = null;
        if (r.TryGetProperty("phienBan", out var pbP) && pbP.ValueKind == JsonValueKind.Object)
            pb = JsonSerializer.Deserialize<TimetableVersion>(pbP.GetRawText(), ApiClient.JsonOptions);
        return (new KetQuaXuLy(thanhCong, thongBao), pb);
    }

    public Task<KetQuaXuLy> CapNhatPhienBan(int versionId, string name, string? notes, int userId)
        => api.PutKetQuaAsync($"api/timetable/versions/{versionId}", new { Name = name, Notes = notes });

    public Task<KetQuaXuLy> XoaPhienBan(int versionId, int userId, bool choPhepXoaCongBo = false)
        => api.DeleteKetQuaAsync($"api/timetable/versions/{versionId}?allowPublished={choPhepXoaCongBo.ToString().ToLowerInvariant()}");

    public Task<KetQuaXuLy> LuuTruPhienBan(int versionId)
        => api.PostEmptyKetQuaAsync($"api/timetable/versions/{versionId}/archive");

    public Task<KetQuaXuLy> DatKhoaBuoi(int versionId, int slotId, bool locked)
        => api.PutKetQuaAsync($"api/timetable/versions/{versionId}/slots/{slotId}/lock?locked={locked.ToString().ToLowerInvariant()}", new { });

    public Task<KetQuaXuLy> TaoDieuChinhTuLichBanAsync(int unavailabilityId, bool preferSubstitute = true)
        => api.PostEmptyKetQuaAsync($"api/training/teacher-unavailabilities/{unavailabilityId}/resolve?preferSubstitute={preferSubstitute.ToString().ToLowerInvariant()}");

    public Task<KetQuaXuLy> XoaSuKienDotXuat(int eventId, int userId)
        => api.DeleteKetQuaAsync($"api/events/{eventId}");

    public Task<KetQuaXuLy> XoaLichSuThayDoi(int changeId, int userId)
        => api.DeleteKetQuaAsync($"api/timetable/changes/{changeId}");

    public Task<KetQuaXuLy> XoaNhatKyLuuVet(int logId, int userId)
        => api.DeleteKetQuaAsync($"api/timetable/audit-logs/{logId}");

    public Task<KetQuaXuLy> XoaDeXuatHocBu(int proposalId, int userId)
        => api.DeleteKetQuaAsync($"api/events/proposals/{proposalId}");

    public Task<KetQuaXuLy> ThemKhoaPhong(int termId, int roomId, DateTime from, DateTime to, int fromPeriod, int toPeriod, string reason, int userId)
        => api.PostKetQuaAsync("api/training/room-closures", new
        {
            TermId = termId,
            RoomId = roomId,
            FromDate = from,
            ToDate = to,
            FromPeriod = fromPeriod,
            ToPeriod = toPeriod,
            Reason = reason
        });

    public Task<KetQuaXuLy> XoaKhoaPhong(int closureId, int userId)
        => api.DeleteKetQuaAsync($"api/training/room-closures/{closureId}");
}
