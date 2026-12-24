using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class DichVuDaoTaoVaRangBuoc(ApiClient api)
{
    private sealed class ValidateDto
    {
        public bool Valid { get; set; }
        public List<string> Errors { get; set; } = new();
    }

    public async Task<List<TrainingProgram>> LayDanhSachChuongTrinhAsync(int? maNamHoc = null)
        => await api.GetAsync<List<TrainingProgram>>(maNamHoc.HasValue ? $"api/training/programs?termId={maNamHoc.Value}" : "api/training/programs") ?? new();

    public Task<KetQuaXuLy> LuuChuongTrinhMoiAsync(TrainingProgram chuongTrinh)
        => api.PostKetQuaAsync("api/training/programs", chuongTrinh);

    public Task<KetQuaXuLy> XoaChuongTrinhAsync(int maChuongTrinh)
        => api.DeleteKetQuaAsync($"api/training/programs/{maChuongTrinh}");

    public async Task<List<CurriculumItem>> LayChuongTrinhDaoTaoAsync(int maNamHoc)
        => await api.GetAsync<List<CurriculumItem>>($"api/training/curriculum-items?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> LuuChuongTrinhDaoTaoAsync(CurriculumItem hangMucDaoTao)
        => api.PostKetQuaAsync("api/training/curriculum-items", hangMucDaoTao);

    public Task<KetQuaXuLy> XoaChuongTrinhDaoTaoAsync(int maHangMuc)
        => api.DeleteKetQuaAsync($"api/training/curriculum-items/{maHangMuc}");

    public async Task<List<TeachingAssignment>> LayDanhSachPhanCongAsync(int maNamHoc)
        => await api.GetAsync<List<TeachingAssignment>>($"api/training/assignments?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> LuuPhanCongAsync(TeachingAssignment phanCong)
        => api.PostKetQuaAsync("api/training/assignments", phanCong);

    public Task<KetQuaXuLy> XoaPhanCongAsync(int maPhanCong)
        => api.DeleteKetQuaAsync($"api/training/assignments/{maPhanCong}");

    public Task<ApiReadResult<List<TeacherUnavailability>>> TryLayLichBanGiaoVienAsync(int maNamHoc)
        => api.TryGetAsync<List<TeacherUnavailability>>($"api/training/teacher-unavailabilities?termId={maNamHoc}");

    public async Task<List<TeacherUnavailability>> LayLichBanGiaoVienAsync(int maNamHoc)
        => await api.GetAsync<List<TeacherUnavailability>>($"api/training/teacher-unavailabilities?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> LuuLichBanGiaoVienAsync(TeacherUnavailability lichBan)
        => api.PostKetQuaAsync("api/training/teacher-unavailabilities", lichBan);

    public Task<KetQuaXuLy> DuyetLichBanGiaoVienAsync(int maLichBan, bool daDuyet = true, int? maNguoiDuyet = null, string? ghiChu = null)
    {
        var qs = $"approved={daDuyet.ToString().ToLowerInvariant()}";
        if (!string.IsNullOrWhiteSpace(ghiChu))
            qs += $"&note={Uri.EscapeDataString(ghiChu)}";
        return api.PostEmptyKetQuaAsync($"api/training/teacher-unavailabilities/{maLichBan}/approve?{qs}");
    }

    public Task<KetQuaXuLy> XoaLichBanGiaoVienAsync(int maLichBan)
        => api.DeleteKetQuaAsync($"api/training/teacher-unavailabilities/{maLichBan}");

    public record GoiYThayTheLichBan(int TeacherId, string TeacherCode, string TeacherName);
    public record GoiYHocBuLichBan(int WeekNumber, int DayOfWeek, int StartPeriod, int RoomId, string RoomCode, string Label);
    public record BuoiAnhHuongLichBanDto(
        int SlotId, int Revision, int ClassGroupId, string ClassCode, int SubjectId, string SubjectName,
        int WeekNumber, int DayOfWeek, int StartPeriod, int PeriodCount, int RoomId, string RoomCode,
        List<GoiYThayTheLichBan> DanhSachGvThayThe, List<GoiYHocBuLichBan> DanhSachLichBuGoiY,
        string VaiTroPhuTrach = "Giảng viên", bool IsExam = false);

    public async Task<List<BuoiAnhHuongLichBanDto>> QuetBuoiAnhHuongLichBanAsync(int maLichBan)
        => await api.GetAsync<List<BuoiAnhHuongLichBanDto>>($"api/training/teacher-unavailabilities/{maLichBan}/affected-slots") ?? new();

    public async Task<List<TeacherSubject>> LayChuyenMonGiaoVienAsync(int? teacherId = null)
        => await api.GetAsync<List<TeacherSubject>>(teacherId.HasValue ? $"api/training/teacher-subjects?teacherId={teacherId.Value}" : "api/training/teacher-subjects") ?? new();

    public Task<KetQuaXuLy> LuuChuyenMonGiaoVienAsync(int teacherId, int subjectId, bool isPrimary = true)
        => api.PostKetQuaAsync("api/training/teacher-subjects", new { TeacherId = teacherId, SubjectId = subjectId, IsPrimary = isPrimary });

    public Task<KetQuaXuLy> XoaChuyenMonGiaoVienAsync(int id)
        => api.DeleteKetQuaAsync($"api/training/teacher-subjects/{id}");

    public async Task<List<StudyPhase>> LayDanhSachDotHocAsync(int maNamHoc)
        => await api.GetAsync<List<StudyPhase>>($"api/training/study-phases?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> LuuDotHocAsync(StudyPhase dotHoc)
        => api.PostKetQuaAsync("api/training/study-phases", dotHoc);

    public Task<KetQuaXuLy> XoaDotHocAsync(int id)
        => api.DeleteKetQuaAsync($"api/training/study-phases/{id}");

    public Task<ApiReadResult<List<AnnualCalendarEvent>>> TryLaySuKienNamHocAsync(int maNamHoc)
        => api.TryGetAsync<List<AnnualCalendarEvent>>($"api/training/holidays?termId={maNamHoc}");

    public async Task<List<AnnualCalendarEvent>> LaySuKienNamHocAsync(int maNamHoc)
        => await api.GetAsync<List<AnnualCalendarEvent>>($"api/training/holidays?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> LuuSuKienNamHocAsync(AnnualCalendarEvent suKienNamHoc)
        => api.PostKetQuaAsync("api/training/holidays", suKienNamHoc);

    public Task<KetQuaXuLy> DuyetSuKienNamHocAsync(int maSuKien, bool daDuyet = true, int? maNguoiDuyet = null, string? ghiChu = null)
    {
        var qs = $"approved={daDuyet.ToString().ToLowerInvariant()}";
        if (!string.IsNullOrWhiteSpace(ghiChu))
            qs += $"&note={Uri.EscapeDataString(ghiChu)}";
        return api.PostEmptyKetQuaAsync($"api/training/holidays/{maSuKien}/approve?{qs}");
    }

    public Task<KetQuaXuLy> XoaSuKienNamHocAsync(int maSuKien)
        => api.DeleteKetQuaAsync($"api/training/holidays/{maSuKien}");

    public async Task<List<RoomClosure>> LayKhoaPhongAsync(int maNamHoc)
        => await api.GetAsync<List<RoomClosure>>($"api/training/room-closures?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> ThemKhoaPhongAsync(int termId, int roomId, DateTime from, DateTime to, int fromPeriod, int toPeriod, string reason)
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

    public Task<KetQuaXuLy> XoaKhoaPhongAsync(int closureId)
        => api.DeleteKetQuaAsync($"api/training/room-closures/{closureId}");

    public async Task<ScheduleConfig> LayHoacTaoCauHinhLichAsync(int maNamHoc)
        => await api.GetAsync<ScheduleConfig>($"api/training/schedule-config/{maNamHoc}") ?? new ScheduleConfig { AcademicTermId = maNamHoc };

    public Task<KetQuaXuLy> LuuCauHinhLichAsync(ScheduleConfig cauHinhMoi)
        => api.PutKetQuaAsync("api/training/schedule-config", cauHinhMoi);

    public async Task<List<string>> KiemTraDuLieuDauVaoXepLichAsync(int maNamHoc)
        => (await api.GetAsync<ValidateDto>($"api/training/validate/{maNamHoc}"))?.Errors ?? new();

    public static List<int> TachDanhSachThu(string chuoiThuCsv)
        => chuoiThuCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var thu) ? thu : -1)
            .Where(thu => thu is >= 2 and <= 8)
            .Distinct()
            .ToList();

    public static bool KiemTraLoaiPhongPhuHop(RoomType loaiPhongYeuCau, RoomType loaiPhongThucTe)
    {
        if (loaiPhongYeuCau == RoomType.LyThuyet)
            return loaiPhongThucTe is RoomType.LyThuyet or RoomType.HoiTruong;
        return loaiPhongYeuCau == loaiPhongThucTe;
    }
}
