using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class ThongKeTongQuan
{
    public int SoLopHoc { get; set; }
    public int SoGiaoVien { get; set; }
    public int SoMonHoc { get; set; }
    public int SoPhongHoc { get; set; }
    public int SoPhanCong { get; set; }
    public TimetableVersion? PhienBanDangCongBo { get; set; }
    public int SoBuoiHocHieuLuc { get; set; }
    public int SoBuoiHocBu { get; set; }
    public int SoSuKienDotXuat { get; set; }
    public int SoBanGhiLuuVet { get; set; }
}

public class DuLieuThoiKhoaBieuNam
{
    public AcademicTerm? NamHoc { get; set; }
    public TimetableVersion? PhienBanLich { get; set; }
    public ScheduleConfig CauHinhLich { get; set; } = new();
    public List<ScheduleSlot> DanhSachBuoiHoc { get; set; } = new();
    public List<AnnualCalendarEvent> DanhSachSuKienNam { get; set; } = new();
    public List<TeachingAssignment> DanhSachPhanCong { get; set; } = new();
    public ClassGroup? LopDangXem { get; set; }
    public Teacher? GiaoVienDangXem { get; set; }
}

public record DongThongKeLop(string MaLop, string TenLop, int TongTietKeHoach, int SoTietChinhKhoa, int SoTietBiHoan, int SoTietHocBu, int SoBuoiThi, int SoTietDaThucHien = 0);
public record DongThongKeGiaoVien(string MaGiaoVien, string HoTen, string TenKhoa, int SoTietChinhKhoa, int SoTietHocBu, int TongTietHieuLuc, string TomTatQuyMo);
public record DongThongKePhongHoc(string MaPhong, string TenPhong, string LoaiPhong, int SucChua, int SoTietSuDung, int KhungTietNam, double TyLeSuDungPhanTram);
public record DongBaoCaoHocBu(string TenSuKien, string MaLop, string TenMonHoc, string TenGiaoVien, string LichGoc, string LichHocBu, string MaPhong, bool LaThuBay, string TrangThai, int Id = 0);
public record DongBaoCaoDieuChinh(DateTime ThoiGian, string HanhDong, string LyDo, string NguoiThucHien, string NguoiPheDuyet, string GiaTriCu, string GiaTriMoi, int Id = 0);

public class DichVuTraCuuVaBaoCao(ApiClient api)
{
    public Task<ApiReadResult<ThongKeTongQuan>> TryLayThongKeTongQuanAsync(int maNamHoc)
        => api.TryGetAsync<ThongKeTongQuan>($"api/reports/overview?termId={maNamHoc}");

    public async Task<ThongKeTongQuan> LayThongKeTongQuanAsync(int maNamHoc)
        => await api.GetAsync<ThongKeTongQuan>($"api/reports/overview?termId={maNamHoc}") ?? new ThongKeTongQuan();

    public Task<ApiReadResult<DuLieuThoiKhoaBieuNam>> TryLayDuLieuThoiKhoaBieuNamAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        int? maPhienBanCuThe = null,
        bool baoGomLichThi = true,
        int? tuTuan = null,
        int? denTuan = null,
        int? maKhoa = null,
        string? toaNha = null,
        int? maHocVienUserId = null,
        bool gopLopLienQuan = true)
    {
        var qs = new List<string>
        {
            $"termId={maNamHoc}",
            $"makeupOnly={chiLayLichBu.ToString().ToLowerInvariant()}",
            $"includeExams={baoGomLichThi.ToString().ToLowerInvariant()}",
            $"includeRelatedClasses={gopLopLienQuan.ToString().ToLowerInvariant()}"
        };
        if (maLopHoc.HasValue) qs.Add($"classId={maLopHoc.Value}");
        if (maGiaoVien.HasValue) qs.Add($"teacherId={maGiaoVien.Value}");
        if (maPhongHoc.HasValue) qs.Add($"roomId={maPhongHoc.Value}");
        if (maMonHoc.HasValue) qs.Add($"subjectId={maMonHoc.Value}");
        if (maPhienBanCuThe.HasValue) qs.Add($"versionId={maPhienBanCuThe.Value}");
        if (tuTuan.HasValue) qs.Add($"fromWeek={tuTuan.Value}");
        if (denTuan.HasValue) qs.Add($"toWeek={denTuan.Value}");
        if (maKhoa.HasValue) qs.Add($"departmentId={maKhoa.Value}");
        if (!string.IsNullOrWhiteSpace(toaNha)) qs.Add($"building={Uri.EscapeDataString(toaNha)}");
        if (maHocVienUserId.HasValue) qs.Add($"studentUserId={maHocVienUserId.Value}");

        return api.TryGetAsync<DuLieuThoiKhoaBieuNam>($"api/reports/timetable?{string.Join("&", qs)}");
    }

    public async Task<DuLieuThoiKhoaBieuNam> LayDuLieuThoiKhoaBieuNamAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        int? maPhienBanCuThe = null,
        bool baoGomLichThi = true,
        int? tuTuan = null,
        int? denTuan = null,
        int? maKhoa = null,
        string? toaNha = null,
        int? maHocVienUserId = null,
        bool gopLopLienQuan = true)
    {
        var qs = new List<string>
        {
            $"termId={maNamHoc}",
            $"makeupOnly={chiLayLichBu.ToString().ToLowerInvariant()}",
            $"includeExams={baoGomLichThi.ToString().ToLowerInvariant()}",
            $"includeRelatedClasses={gopLopLienQuan.ToString().ToLowerInvariant()}"
        };
        if (maLopHoc.HasValue) qs.Add($"classId={maLopHoc.Value}");
        if (maGiaoVien.HasValue) qs.Add($"teacherId={maGiaoVien.Value}");
        if (maPhongHoc.HasValue) qs.Add($"roomId={maPhongHoc.Value}");
        if (maMonHoc.HasValue) qs.Add($"subjectId={maMonHoc.Value}");
        if (maPhienBanCuThe.HasValue) qs.Add($"versionId={maPhienBanCuThe.Value}");
        if (tuTuan.HasValue) qs.Add($"fromWeek={tuTuan.Value}");
        if (denTuan.HasValue) qs.Add($"toWeek={denTuan.Value}");
        if (maKhoa.HasValue) qs.Add($"departmentId={maKhoa.Value}");
        if (!string.IsNullOrWhiteSpace(toaNha)) qs.Add($"building={Uri.EscapeDataString(toaNha)}");
        if (maHocVienUserId.HasValue) qs.Add($"studentUserId={maHocVienUserId.Value}");

        return await api.GetAsync<DuLieuThoiKhoaBieuNam>($"api/reports/timetable?{string.Join("&", qs)}") ?? new DuLieuThoiKhoaBieuNam();
    }

    public async Task<List<ScheduleSlot>> LayLichSapToiAsync(int maNamHoc, int soNgay = 7)
        => await api.GetAsync<List<ScheduleSlot>>($"api/reports/upcoming?termId={maNamHoc}&days={soNgay}") ?? new();

    public async Task<ApiReadResult<int?>> TryLayMaPhienBanHienThiAsync(int maNamHoc, bool chiLayDaCongBo = false)
    {
        var res = await api.TryGetAsync<Dictionary<string, int?>>(
            $"api/timetable/versions/display?termId={maNamHoc}&publishedOnly={chiLayDaCongBo.ToString().ToLowerInvariant()}");
        if (!res.ThanhCong)
            return ApiReadResult<int?>.Loi(res.ThongBaoLoi, res.StatusCode);
        if (res.DuLieu != null && res.DuLieu.TryGetValue("versionId", out var vid))
            return ApiReadResult<int?>.Ok(vid, res.StatusCode ?? 200);
        return ApiReadResult<int?>.Ok(null, res.StatusCode ?? 200);
    }

    public async Task<int?> LayMaPhienBanHienThiAsync(int maNamHoc, bool chiLayDaCongBo = false)
    {
        var res = await TryLayMaPhienBanHienThiAsync(maNamHoc, chiLayDaCongBo);
        return res.ThanhCong ? res.DuLieu : null;
    }

    public async Task<List<ScheduleChange>> LayDanhSachDieuChinhPhienBanAsync(int maNamHoc, int? maPhienBanCuThe = null)
        => await api.GetAsync<List<ScheduleChange>>(
               maPhienBanCuThe.HasValue
                   ? $"api/reports/version-changes?termId={maNamHoc}&versionId={maPhienBanCuThe.Value}"
                   : $"api/reports/version-changes?termId={maNamHoc}") ?? new();

    public async Task<List<DongThongKeLop>> LayThongKeTienDoLopAsync(int maNamHoc, int? maPhienBanCuThe = null)
        => await api.GetAsync<List<DongThongKeLop>>(
               maPhienBanCuThe.HasValue
                   ? $"api/reports/class-progress?termId={maNamHoc}&versionId={maPhienBanCuThe.Value}"
                   : $"api/reports/class-progress?termId={maNamHoc}") ?? new();

    public async Task<List<DongThongKeGiaoVien>> LayThongKeTaiGiaoVienAsync(int maNamHoc, int? maPhienBanCuThe = null)
        => await api.GetAsync<List<DongThongKeGiaoVien>>(
               maPhienBanCuThe.HasValue
                   ? $"api/reports/teacher-load?termId={maNamHoc}&versionId={maPhienBanCuThe.Value}"
                   : $"api/reports/teacher-load?termId={maNamHoc}") ?? new();

    public async Task<List<DongThongKePhongHoc>> LayThongKeSuDungPhongAsync(int maNamHoc, int? maPhienBanCuThe = null)
        => await api.GetAsync<List<DongThongKePhongHoc>>(
               maPhienBanCuThe.HasValue
                   ? $"api/reports/room-usage?termId={maNamHoc}&versionId={maPhienBanCuThe.Value}"
                   : $"api/reports/room-usage?termId={maNamHoc}") ?? new();

    public async Task<List<DongBaoCaoHocBu>> LayThongKeHocBuAsync(int maNamHoc)
        => await api.GetAsync<List<DongBaoCaoHocBu>>($"api/reports/makeup?termId={maNamHoc}") ?? new();

    public async Task<List<DongBaoCaoDieuChinh>> LayThongKeDieuChinhAsync(int maNamHoc)
        => await api.GetAsync<List<DongBaoCaoDieuChinh>>($"api/reports/changes?termId={maNamHoc}") ?? new();

    public async Task<List<DongSuKienThongKe>> LayThongKeSuKienTongHopAsync(int maNamHoc)
        => await api.GetAsync<List<DongSuKienThongKe>>($"api/events/statistics?termId={maNamHoc}") ?? new();

    public async Task<List<HocVienTraCuuDto>> LayDanhSachHocVienTraCuuAsync()
        => await api.GetAsync<List<HocVienTraCuuDto>>("api/reports/students") ?? new();

    public async Task<KetQuaTanSuatDonViDto> LayThongKeTanSuatDonViAsync(int termId, int? departmentId = null)
        => await api.GetAsync<KetQuaTanSuatDonViDto>(
               departmentId.HasValue
                   ? $"api/reports/qlxl/department-frequency?termId={termId}&departmentId={departmentId.Value}"
                   : $"api/reports/qlxl/department-frequency?termId={termId}") ?? new();

    public async Task<List<OMatDoLichDto>> LayThongKeMatDoMonHocAsync(int termId, int? departmentId = null, int? subjectId = null, int? versionId = null)
    {
        var qs = new List<string> { $"termId={termId}" };
        if (departmentId.HasValue) qs.Add($"departmentId={departmentId.Value}");
        if (subjectId.HasValue) qs.Add($"subjectId={subjectId.Value}");
        if (versionId.HasValue) qs.Add($"versionId={versionId.Value}");
        return await api.GetAsync<List<OMatDoLichDto>>($"api/reports/qlxl/subject-density?{string.Join("&", qs)}") ?? new();
    }

    public async Task<List<OMatDoLichDto>> LayThongKeMatDoTongTheNamAsync(int termId, int? versionId = null)
        => await api.GetAsync<List<OMatDoLichDto>>(
               versionId.HasValue
                   ? $"api/reports/qlxl/annual-density?termId={termId}&versionId={versionId.Value}"
                   : $"api/reports/qlxl/annual-density?termId={termId}") ?? new();
}
