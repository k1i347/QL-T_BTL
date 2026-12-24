using System.Net;
using System.Text;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public sealed record BoLocXuatLich(int? TuTuan, int? DenTuan, DateTime? Ngay, string? ToaNha, int? HocVienId)
{
    public static bool KhoangTuanHopLe(int? tuTuan, int? denTuan, int tongTuan)
        => (tuTuan ?? 1) >= 1 && (denTuan ?? tongTuan) <= tongTuan &&
           (tuTuan ?? 1) <= (denTuan ?? tongTuan);
}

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

    public IEnumerable<int> CacTuanHienThi(BoLocXuatLich? boLoc)
    {
        if (NamHoc is null) yield break;
        int dau = boLoc?.TuTuan ?? 1;
        int cuoi = boLoc?.DenTuan ?? NamHoc.TotalWeeks;
        if (boLoc?.Ngay is DateTime ngay)
        {
            if (ngay.Date < NamHoc.StartDate.Date || ngay.Date > NamHoc.EndDate.Date) yield break;
            int tuan = (ngay.Date - NamHoc.StartDate.Date).Days / 7 + 1;
            if (tuan >= dau && tuan <= cuoi) yield return tuan;
            yield break;
        }
        for (int tuan = dau; tuan <= cuoi; tuan++) yield return tuan;
    }

    public ILookup<(int Tuan, int Thu, int Ca), (ScheduleSlot Buoi, int SoTiet)> LapBangTheoCa()
        => DanhSachBuoiHoc.SelectMany(b => HienThiNhanTiengViet.ChiaTietTheoCa(b, CauHinhLich.MorningPeriods))
            .ToLookup(x => (x.Buoi.WeekNumber, x.Buoi.DayOfWeek, x.Ca), x => (x.Buoi, x.SoTiet));
}

public record DongThongKeLop(string MaLop, string TenLop, int TongTietKeHoach, int SoTietChinhKhoa, int SoTietBiHoan, int SoTietHocBu, int SoBuoiThi, int SoTietDaThucHien = 0);
public record DongThongKeGiaoVien(string MaGiaoVien, string HoTen, string TenKhoa, int SoTietChinhKhoa, int SoTietHocBu, int TongTietHieuLuc, string TomTatQuyMo);
public record DongThongKePhongHoc(string MaPhong, string TenPhong, string LoaiPhong, int SucChua, int SoTietSuDung, int KhungTietNam, double TyLeSuDungPhanTram);
public record DongBaoCaoHocBu(string TenSuKien, string MaLop, string TenMonHoc, string TenGiaoVien, string LichGoc, string LichHocBu, string MaPhong, bool LaThuBay, string TrangThai, int Id = 0);
public record DongBaoCaoDieuChinh(DateTime ThoiGian, string HanhDong, string LyDo, string NguoiThucHien, string NguoiPheDuyet, string GiaTriCu, string GiaTriMoi, int Id = 0);

/// <summary>
/// Dịch vụ tra cứu thời khóa biểu 52 tuần, tổng hợp báo cáo thống kê (7.1–7.5) và xuất tệp Excel (.xls), CSV, HTML/PDF (7.6).
/// </summary>
public class DichVuTraCuuVaBaoCao
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;

    public DichVuTraCuuVaBaoCao(IDbContextFactory<UngDungDbContext> nhaMayDb)
    {
        _nhaMayDb = nhaMayDb;
    }

    public async Task<ThongKeTongQuan> LayThongKeTongQuanAsync(int maNamHoc, int? maKhoa = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var banCongBo = await csdl.TimetableVersions.AsNoTracking()
            .Where(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published)
            .OrderByDescending(pb => pb.ApprovedAt ?? pb.SignedAt ?? pb.CreatedAt)
            .ThenByDescending(pb => pb.Id)
            .FirstOrDefaultAsync();

        int soBuoiHieuLuc = 0;
        int soBuoiHocBu = 0;
        if (banCongBo is not null)
        {
            var qSlots = csdl.ScheduleSlots.AsNoTracking()
                .Where(b => b.TimetableVersionId == banCongBo.Id);
            if (maKhoa.HasValue)
            {
                int k = maKhoa.Value;
                qSlots = qSlots.Where(b =>
                    (b.Subject != null && b.Subject.DepartmentId == k) ||
                    (b.Teacher != null && b.Teacher.DepartmentId == k) ||
                    (b.SecondProctor != null && b.SecondProctor.DepartmentId == k));
            }
            soBuoiHieuLuc = await qSlots.CountAsync(b => b.Status == SlotStatus.Active);
            soBuoiHocBu = await qSlots.CountAsync(b => b.IsMakeup && b.Status == SlotStatus.MakeupApproved);
            // Không trả toàn bộ danh sách Slots qua API overview để tránh rò rỉ lịch toàn trường
            banCongBo.Slots = new List<ScheduleSlot>();
            if (maKhoa.HasValue)
            {
                banCongBo.DigitalSignaturePath = null;
                banCongBo.SignatureHash = null;
            }
        }

        if (maKhoa.HasValue)
        {
            int k = maKhoa.Value;
            return new ThongKeTongQuan
            {
                SoLopHoc = await csdl.ClassGroups.CountAsync(c => c.DepartmentId == k),
                SoGiaoVien = await csdl.Teachers.CountAsync(t => t.DepartmentId == k),
                SoMonHoc = await csdl.Subjects.CountAsync(s => s.DepartmentId == k),
                SoPhongHoc = await csdl.Rooms.CountAsync(r => r.IsAvailable),
                SoPhanCong = await csdl.TeachingAssignments.CountAsync(pc => pc.AcademicTermId == maNamHoc &&
                    ((pc.Subject != null && pc.Subject.DepartmentId == k) || (pc.Teacher != null && pc.Teacher.DepartmentId == k))),
                PhienBanDangCongBo = banCongBo,
                SoBuoiHocHieuLuc = soBuoiHieuLuc,
                SoBuoiHocBu = soBuoiHocBu,
                SoSuKienDotXuat = await csdl.EmergencyEvents.CountAsync(sk => sk.AcademicTermId == maNamHoc &&
                    sk.AffectedClasses.Any(ac => ac.ClassGroup != null && ac.ClassGroup.DepartmentId == k)),
                SoBanGhiLuuVet = 0
            };
        }

        return new ThongKeTongQuan
        {
            SoLopHoc = await csdl.ClassGroups.CountAsync(),
            SoGiaoVien = await csdl.Teachers.CountAsync(),
            SoMonHoc = await csdl.Subjects.CountAsync(),
            SoPhongHoc = await csdl.Rooms.CountAsync(),
            SoPhanCong = await csdl.TeachingAssignments.CountAsync(pc => pc.AcademicTermId == maNamHoc),
            PhienBanDangCongBo = banCongBo,
            SoBuoiHocHieuLuc = soBuoiHieuLuc,
            SoBuoiHocBu = soBuoiHocBu,
            SoSuKienDotXuat = await csdl.EmergencyEvents.CountAsync(sk => sk.AcademicTermId == maNamHoc),
            SoBanGhiLuuVet = await csdl.ScheduleAuditLogs.CountAsync(log => log.AcademicTermId == maNamHoc || log.AcademicTermId == null)
        };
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
        bool gopLopLienQuan = true, DateTime? ngay = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        if (!maLopHoc.HasValue && maHocVienUserId.HasValue)
        {
            maLopHoc = await csdl.Users.AsNoTracking()
                .Where(u => u.Id == maHocVienUserId.Value && u.Role == UserRole.SinhVien && u.IsActive &&
                    (!maKhoa.HasValue || (u.ClassGroup != null && u.ClassGroup.DepartmentId == maKhoa.Value)))
                .Select(u => u.ClassGroupId)
                .FirstOrDefaultAsync() ?? 0;
        }

        var namHoc = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == maNamHoc);
        var cauHinh = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
                      ?? new ScheduleConfig { AcademicTermId = maNamHoc };
        var danhSachSuKienNam = await csdl.AnnualCalendarEvents
            .AsNoTracking()
            .Where(sk => sk.AcademicTermId == maNamHoc)
            .OrderBy(sk => sk.StartDate)
            .ToListAsync();

        var phienBan = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value && pb.AcademicTermId == maNamHoc)
            : await csdl.TimetableVersions.AsNoTracking()
                .Where(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published)
                .OrderByDescending(pb => pb.ApprovedAt ?? pb.SignedAt ?? pb.CreatedAt)
                .ThenByDescending(pb => pb.Id)
                .FirstOrDefaultAsync();

        var duLieu = new DuLieuThoiKhoaBieuNam
        {
            NamHoc = namHoc,
            PhienBanLich = phienBan,
            CauHinhLich = cauHinh,
            DanhSachSuKienNam = danhSachSuKienNam
        };

        HashSet<int>? tapLopId = null;
        if (maLopHoc.HasValue)
        {
            var lop = await csdl.ClassGroups.Include(l => l.Department).FirstOrDefaultAsync(l => l.Id == maLopHoc.Value);
            if (!maKhoa.HasValue || lop?.DepartmentId == maKhoa.Value)
                duLieu.LopDangXem = lop;
            tapLopId = new HashSet<int> { maLopHoc.Value };
            if (gopLopLienQuan)
            {
                tapLopId = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, maLopHoc.Value);
            }
        }
        if (maGiaoVien.HasValue)
        {
            var gv = await csdl.Teachers.Include(g => g.Department).FirstOrDefaultAsync(g => g.Id == maGiaoVien.Value);
            if (!maKhoa.HasValue || gv?.DepartmentId == maKhoa.Value)
                duLieu.GiaoVienDangXem = gv;
        }

        var truyVanPhanCong = csdl.TeachingAssignments
            .AsNoTracking()
            .Include(pc => pc.ClassGroup)
            .Include(pc => pc.Subject).ThenInclude(mon => mon!.Department)
            .Include(pc => pc.Teacher)
            .Where(pc => pc.AcademicTermId == maNamHoc);
        if (tapLopId is not null) truyVanPhanCong = truyVanPhanCong.Where(pc => tapLopId.Contains(pc.ClassGroupId));
        if (maGiaoVien.HasValue) truyVanPhanCong = truyVanPhanCong.Where(pc => pc.TeacherId == maGiaoVien.Value);
        if (maMonHoc.HasValue) truyVanPhanCong = truyVanPhanCong.Where(pc => pc.SubjectId == maMonHoc.Value);
        if (maKhoa.HasValue) truyVanPhanCong = truyVanPhanCong.Where(pc => pc.Subject!.DepartmentId == maKhoa.Value || pc.Teacher!.DepartmentId == maKhoa.Value);

        duLieu.DanhSachPhanCong = await truyVanPhanCong
            .OrderBy(pc => pc.PreferredPhase)
            .ThenBy(pc => pc.Subject!.Code)
            .ToListAsync();

        if (phienBan is null) return duLieu;

        var truyVanBuoiHoc = csdl.ScheduleSlots
            .AsNoTracking()
            .Include(b => b.ClassGroup)
            .Include(b => b.Subject).ThenInclude(mon => mon!.Department)
            .Include(b => b.Teacher)
            .Include(b => b.SecondProctor)
            .Include(b => b.Room)
            .Where(b => b.TimetableVersionId == phienBan.Id);

        if (tapLopId is not null) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => tapLopId.Contains(b.ClassGroupId));
        if (maGiaoVien.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.TeacherId == maGiaoVien.Value || b.SecondProctorId == maGiaoVien.Value);
        if (maPhongHoc.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.RoomId == maPhongHoc.Value);
        if (maMonHoc.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.SubjectId == maMonHoc.Value);
        if (maKhoa.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.Teacher!.DepartmentId == maKhoa.Value ||
            b.Subject!.DepartmentId == maKhoa.Value || (b.SecondProctor != null && b.SecondProctor.DepartmentId == maKhoa.Value));
        if (!string.IsNullOrWhiteSpace(toaNha)) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.Room != null && b.Room.Building == toaNha);
        if (chiLayLichBu) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.IsMakeup || b.Status == SlotStatus.CancelledByEvent);
        if (!baoGomLichThi) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => !b.IsExam);
        if (tuTuan.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.WeekNumber >= tuTuan.Value);
        if (denTuan.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.WeekNumber <= denTuan.Value);

        if (ngay.HasValue && namHoc is not null)
        {
            var dayOffset = (ngay.Value.Date - namHoc.StartDate.Date).Days;
            truyVanBuoiHoc = truyVanBuoiHoc.Where(b => (b.WeekNumber - 1) * 7 + b.DayOfWeek - 2 == dayOffset);
        }

        duLieu.DanhSachBuoiHoc = await truyVanBuoiHoc
            .OrderBy(b => b.WeekNumber)
            .ThenBy(b => b.DayOfWeek)
            .ThenBy(b => b.StartPeriod)
            .ToListAsync();

        // Bổ sung phân công của các buổi dạy/học bù thực tế (vd GV dạy thay / khác phân công gốc) để bảng tóm tắt khớp tổng buổi.
        var existingAssignIds = duLieu.DanhSachPhanCong.Select(pc => pc.Id).ToHashSet();
        var missingAssignIds = duLieu.DanhSachBuoiHoc
            .Where(b => b.TeachingAssignmentId.HasValue && !existingAssignIds.Contains(b.TeachingAssignmentId.Value))
            .Select(b => b.TeachingAssignmentId!.Value)
            .Distinct()
            .ToList();
        if (missingAssignIds.Count > 0 && maGiaoVien.HasValue)
        {
            var extraAssigns = await csdl.TeachingAssignments
                .AsNoTracking()
                .Include(pc => pc.ClassGroup)
                .Include(pc => pc.Subject).ThenInclude(mon => mon!.Department)
                .Include(pc => pc.Teacher)
                .Where(pc => missingAssignIds.Contains(pc.Id))
                .ToListAsync();
            if (extraAssigns.Count > 0)
                duLieu.DanhSachPhanCong.AddRange(extraAssigns);
        }

        // Nạp tín chỉ chuẩn từ Chương trình đào tạo dùng chung (nếu đang xem theo lớp)
        if (duLieu.LopDangXem is not null)
        {
            var chuongTrinh = await csdl.TrainingPrograms
                .Include(ct => ct.Items)
                .FirstOrDefaultAsync(ct => ct.AcademicTermId == maNamHoc &&
                                           ct.MajorCode == duLieu.LopDangXem.MajorCode &&
                                           ct.CohortName == duLieu.LopDangXem.CohortName &&
                                           ct.IsActive);
            if (chuongTrinh is not null)
            {
                foreach (var pc in duLieu.DanhSachPhanCong)
                {
                    var hangMucCt = chuongTrinh.Items.FirstOrDefault(i => i.SubjectId == pc.SubjectId);
                    if (hangMucCt is not null && pc.Subject is not null)
                        pc.Subject.Credits = hangMucCt.Credits;
                }
            }
        }

        return duLieu;
    }

    // ==================== 7.1–7.5 BÁO CÁO THỐNG KÊ ====================

    public async Task<int?> LayMaPhienBanHienThiAsync(int maNamHoc, bool chiLayDaCongBo = true)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var pub = await csdl.TimetableVersions
            .AsNoTracking()
            .Where(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published)
            .OrderByDescending(pb => pb.ApprovedAt ?? pb.SignedAt ?? pb.CreatedAt)
            .ThenByDescending(pb => pb.Id)
            .Select(pb => (int?)pb.Id)
            .FirstOrDefaultAsync();

        if (pub.HasValue || chiLayDaCongBo)
            return pub;

        return await csdl.TimetableVersions
            .AsNoTracking()
            .Where(pb => pb.AcademicTermId == maNamHoc &&
                         (pb.Status == TimetableStatus.Draft || pb.Status == TimetableStatus.PendingApproval || pb.Status == TimetableStatus.Rejected))
            .OrderByDescending(pb => pb.CreatedAt)
            .ThenByDescending(pb => pb.Id)
            .Select(pb => (int?)pb.Id)
            .FirstOrDefaultAsync();
    }

    public async Task<(bool HopLe, int? MaPhienBan, string? Loi)> KiemTraVaGiaiQuyetPhienBanAsync(
        int maNamHoc,
        int? maPhienBanYeuCau,
        UserRole vaiTro)
    {
        bool laNguoiXemChinhThuc = vaiTro is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa;
        if (!maPhienBanYeuCau.HasValue)
        {
            var autoId = await LayMaPhienBanHienThiAsync(maNamHoc, chiLayDaCongBo: laNguoiXemChinhThuc);
            return (true, autoId, null);
        }

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var pb = await csdl.TimetableVersions
            .AsNoTracking()
            .Where(v => v.Id == maPhienBanYeuCau.Value)
            .Select(v => new { v.Id, v.AcademicTermId, v.Status })
            .FirstOrDefaultAsync();

        if (pb is null || pb.AcademicTermId != maNamHoc)
            return (false, null, "Phiên bản thời khóa biểu không tồn tại hoặc không thuộc năm học đã chọn.");

        if (laNguoiXemChinhThuc && pb.Status != TimetableStatus.Published)
            return (false, null, "Khoa, giảng viên và sinh viên chỉ được phép xem phiên bản thời khóa biểu đã công bố chính thức.");

        return (true, pb.Id, null);
    }

    public async Task<List<ScheduleSlot>> LayLichSapToiAsync(int maNamHoc, UserRole vaiTro, int? teacherId, int? classId, int soNgay = 7, int? departmentId = null)
    {
        // Fail-closed nếu thiếu claim phạm vi đối tượng
        if (vaiTro == UserRole.GiaoVien && !teacherId.HasValue) return new();
        if (vaiTro == UserRole.SinhVien && !classId.HasValue) return new();
        if (vaiTro == UserRole.Khoa && !departmentId.HasValue) return new();

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == maNamHoc);
        var pub = await csdl.TimetableVersions.AsNoTracking()
            .Where(v => v.AcademicTermId == maNamHoc && v.Status == TimetableStatus.Published)
            .OrderByDescending(v => v.ApprovedAt ?? v.SignedAt ?? v.CreatedAt)
            .ThenByDescending(v => v.Id)
            .FirstOrDefaultAsync();
        if (term is null || pub is null) return new();

        var q = csdl.ScheduleSlots.AsNoTracking()
            .Include(s => s.ClassGroup)
            .Include(s => s.Subject)
            .Include(s => s.Teacher)
            .Include(s => s.SecondProctor)
            .Include(s => s.Room)
            .Where(s => s.TimetableVersionId == pub.Id && s.Status != SlotStatus.CancelledByEvent);

        if (vaiTro == UserRole.GiaoVien)
            q = q.Where(s => s.TeacherId == teacherId!.Value || s.SecondProctorId == teacherId.Value);
        else if (vaiTro == UserRole.SinhVien)
        {
            var relatedIds = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, classId!.Value);
            q = q.Where(s => relatedIds.Contains(s.ClassGroupId));
        }
        else if (vaiTro == UserRole.Khoa)
        {
            int dId = departmentId!.Value;
            q = q.Where(s =>
                (s.Subject != null && s.Subject.DepartmentId == dId) ||
                (s.Teacher != null && s.Teacher.DepartmentId == dId) ||
                (s.SecondProctor != null && s.SecondProctor.DepartmentId == dId));
        }

        var today = DateTime.Today;
        var maxDate = today.AddDays(Math.Clamp(soNgay, 1, (DateTime.MaxValue.Date - today).Days) - 1);
        int maxTuan = Math.Max(1, term.TotalWeeks);
        int currentWeek = Math.Clamp((int)Math.Floor((today - term.StartDate.Date).TotalDays / 7.0) + 1, 1, maxTuan);
        int endWeek = Math.Clamp((int)Math.Floor((maxDate - term.StartDate.Date).TotalDays / 7.0) + 1, currentWeek, maxTuan);

        var slots = await q.Where(s => s.WeekNumber >= currentWeek && s.WeekNumber <= endWeek)
            .OrderBy(s => s.WeekNumber).ThenBy(s => s.DayOfWeek).ThenBy(s => s.StartPeriod)
            .ToListAsync();

        return slots.Where(s =>
        {
            var d = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(term.StartDate, s.WeekNumber, s.DayOfWeek);
            return d >= today && d <= maxDate;
        }).ToList();
    }

    public async Task<List<ScheduleChange>> LayDanhSachDieuChinhPhienBanAsync(int maNamHoc, int? maPhienBanCuThe = null)
    {
        var targetId = maPhienBanCuThe ?? await LayMaPhienBanHienThiAsync(maNamHoc);
        if (!targetId.HasValue) return new();
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.ScheduleChanges
            .Where(c => c.VersionId == targetId.Value)
            .OrderByDescending(c => c.CreatedAt)
            .Take(30)
            .ToListAsync();
    }

    public async Task<List<DongThongKeLop>> LayThongKeTienDoLopAsync(int maNamHoc, int? maPhienBanCuThe = null, int? departmentId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var lopQ = csdl.ClassGroups.AsQueryable();
        if (departmentId.HasValue) lopQ = lopQ.Where(l => l.DepartmentId == departmentId.Value);
        var danhSachLop = await lopQ.OrderBy(l => l.Code).ToListAsync();
        var danhSachPhanCong = await csdl.TeachingAssignments.Where(pc => pc.AcademicTermId == maNamHoc).ToListAsync();
        var banHienThi = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value && pb.AcademicTermId == maNamHoc)
            : await csdl.TimetableVersions.Include(pb => pb.Slots)
                .Where(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published)
                .OrderByDescending(pb => pb.ApprovedAt ?? pb.SignedAt ?? pb.CreatedAt)
                .FirstOrDefaultAsync();

        var cacBuoi = banHienThi?.Slots ?? new List<ScheduleSlot>();

        return danhSachLop.Select(lop =>
        {
            int tongKeHoach = danhSachPhanCong.Where(pc => pc.ClassGroupId == lop.Id).Sum(pc => pc.TotalPeriods);
            var buoiCuaLop = cacBuoi.Where(b => b.ClassGroupId == lop.Id && !b.IsExam).ToList();
            int tietChinhKhoa = buoiCuaLop.Where(b => !b.IsMakeup && b.Status == SlotStatus.Active).Sum(b => b.PeriodCount);
            int tietBiHoan = buoiCuaLop.Where(b => b.Status == SlotStatus.CancelledByEvent).Sum(b => b.PeriodCount);
            int tietHocBu = buoiCuaLop.Where(b => b.IsMakeup && b.Status == SlotStatus.MakeupApproved).Sum(b => b.PeriodCount);
            int tietDaThucHien = buoiCuaLop.Where(b => b.Status != SlotStatus.CancelledByEvent && b.ExecutionStatus is SlotExecutionStatus.DaDay or SlotExecutionStatus.DayBu).Sum(b => b.PeriodCount);
            int soBuoiThi = cacBuoi.Count(b => b.ClassGroupId == lop.Id && b.IsExam && b.Status != SlotStatus.CancelledByEvent);
            return new DongThongKeLop(lop.Code, lop.Name, tongKeHoach, tietChinhKhoa, tietBiHoan, tietHocBu, soBuoiThi, tietDaThucHien);
        }).ToList();
    }

    public async Task<List<DongThongKeGiaoVien>> LayThongKeTaiGiaoVienAsync(int maNamHoc, int? maPhienBanCuThe = null, int? departmentId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var gvQ = csdl.Teachers.Include(gv => gv.Department).AsQueryable();
        if (departmentId.HasValue) gvQ = gvQ.Where(gv => gv.DepartmentId == departmentId.Value);
        var danhSachGv = await gvQ.OrderBy(gv => gv.Code).ToListAsync();
        var banHienThi = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value && pb.AcademicTermId == maNamHoc)
            : await csdl.TimetableVersions.Include(pb => pb.Slots)
                .Where(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published)
                .OrderByDescending(pb => pb.ApprovedAt ?? pb.SignedAt ?? pb.CreatedAt)
                .FirstOrDefaultAsync();

        var cacBuoi = banHienThi?.Slots ?? new List<ScheduleSlot>();

        return danhSachGv.Select(gv =>
        {
            var buoiCuaGv = cacBuoi.Where(b => b.TeacherId == gv.Id && !b.IsExam && b.Status != SlotStatus.CancelledByEvent).ToList();
            int tietChinhKhoa = buoiCuaGv.Where(b => !b.IsMakeup).Sum(b => b.PeriodCount);
            int tietHocBu = buoiCuaGv.Where(b => b.IsMakeup).Sum(b => b.PeriodCount);
            int soLopPhuTrach = buoiCuaGv.Select(b => b.ClassGroupId).Distinct().Count();
            int soCaDay = buoiCuaGv.Count;

            return new DongThongKeGiaoVien(
                gv.Code,
                gv.FullName,
                gv.Department?.Name ?? "",
                tietChinhKhoa,
                tietHocBu,
                tietChinhKhoa + tietHocBu,
                $"{soLopPhuTrach} lớp • {soCaDay} ca dạy cả năm");
        }).ToList();
    }

    public async Task<List<DongThongKePhongHoc>> LayThongKeSuDungPhongAsync(int maNamHoc, int? maPhienBanCuThe = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var namHoc = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == maNamHoc)
                     ?? new AcademicTerm { Id = maNamHoc, TotalWeeks = 52 };
        var danhSachPhong = await csdl.Rooms.AsNoTracking().OrderBy(p => p.Code).ToListAsync();
        var cauHinh = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
                      ?? new ScheduleConfig { AcademicTermId = maNamHoc };
        var ngayNghi = await csdl.AnnualCalendarEvents.AsNoTracking()
            .Where(e => e.AcademicTermId == maNamHoc && e.BlocksClasses && e.IsApproved)
            .ToListAsync();
        var khoaPhong = await csdl.RoomClosures.AsNoTracking()
            .Where(rc => rc.AcademicTermId == maNamHoc)
            .ToListAsync();
        var banHienThi = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.AsNoTracking().Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value)
            : await csdl.TimetableVersions.AsNoTracking().Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

        var cacBuoi = banHienThi?.Slots.Where(b => b.Status != SlotStatus.CancelledByEvent).ToList() ?? new();
        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cauHinh.AllowedRegularDays);
        int tietMoiNgay = cauHinh.MorningPeriods + cauHinh.AfternoonPeriods;
        int tongSoTuan = Math.Max(1, namHoc.TotalWeeks);

        int tongNgayHocThucTe = 0;
        var ngayHocHopLe = new HashSet<DateTime>();
        for (int w = 1; w <= tongSoTuan; w++)
        {
            foreach (var d in cacThuChinhKhoa)
            {
                var date = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(namHoc.StartDate, w, d);
                if (date <= namHoc.EndDate.Date && !ngayNghi.Any(h => date >= h.StartDate.Date && date <= h.EndDate.Date))
                {
                    tongNgayHocThucTe++;
                    ngayHocHopLe.Add(date);
                }
            }
        }
        int khungTietChuan = tongNgayHocThucTe * tietMoiNgay;

        return danhSachPhong.Select(phong =>
        {
            var tietBiKhoa = new HashSet<(DateTime Ngay, int Tiet)>();
            foreach (var rc in khoaPhong.Where(k => k.RoomId == phong.Id))
            {
                foreach (var dt in ngayHocHopLe.Where(d => d >= rc.FromDate.Date && d <= rc.ToDate.Date))
                {
                    for (int tiet = Math.Max(1, rc.FromPeriod); tiet <= Math.Min(tietMoiNgay, rc.ToPeriod); tiet++)
                        tietBiKhoa.Add((dt, tiet));
                }
            }

            int khungKhaDung = phong.IsAvailable ? khungTietChuan - tietBiKhoa.Count : 0;
            int soTietSuDung = cacBuoi.Where(b => b.RoomId == phong.Id).Sum(b => b.PeriodCount);
            double tyLe = khungKhaDung > 0 ? Math.Round(soTietSuDung * 100.0 / khungKhaDung, 1) : 0;
            return new DongThongKePhongHoc(phong.Code, phong.Name, phong.RoomType.ToLabel(), phong.Capacity, soTietSuDung, khungKhaDung, tyLe);
        }).ToList();
    }

    public async Task<List<DongBaoCaoHocBu>> LayThongKeHocBuAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var danhSachDeXuat = await csdl.MakeupProposals
            .Include(dx => dx.EmergencyEvent)
            .Include(dx => dx.ProposedRoom)
            .Include(dx => dx.AffectedSlot).ThenInclude(b => b!.ClassGroup)
            .Include(dx => dx.AffectedSlot).ThenInclude(b => b!.Subject)
            .Include(dx => dx.AffectedSlot).ThenInclude(b => b!.Teacher)
            .Where(dx => dx.EmergencyEvent!.AcademicTermId == maNamHoc &&
                         (dx.Status == ProposalStatus.Approved || dx.Status == ProposalStatus.Selected || dx.Status == ProposalStatus.PendingApproval))
            .OrderByDescending(dx => dx.Id)
            .ToListAsync();

        return danhSachDeXuat.Select(dx =>
        {
            var buoiGoc = dx.AffectedSlot!;
            return new DongBaoCaoHocBu(
                dx.EmergencyEvent?.Title ?? "",
                buoiGoc.ClassGroup?.Code ?? "",
                buoiGoc.Subject?.Name ?? "",
                buoiGoc.Teacher?.FullName ?? "",
                $"Tuần {buoiGoc.WeekNumber}, {HienThiNhanTiengViet.LayTenThu(buoiGoc.DayOfWeek)} ({HienThiNhanTiengViet.LayNhanCaHoc(buoiGoc.SessionBlock)})",
                $"Tuần {dx.ProposedWeekNumber}, {HienThiNhanTiengViet.LayTenThu(dx.ProposedDayOfWeek)} ({HienThiNhanTiengViet.LayNhanCaHoc(dx.ProposedSessionBlock)})",
                dx.ProposedRoom?.Code ?? "",
                dx.IsSaturday,
                dx.Status.ToLabel(),
                dx.Id
            );
        }).ToList();
    }

    public async Task<List<DongBaoCaoDieuChinh>> LayThongKeDieuChinhAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var nhatKy = await csdl.ScheduleAuditLogs
            .Where(log => log.AcademicTermId == maNamHoc || log.AcademicTermId == null)
            .OrderByDescending(log => log.Timestamp)
            .Take(200)
            .ToListAsync();

        return nhatKy.Select(log => new DongBaoCaoDieuChinh(
            log.Timestamp.ToLocalTime(),
            log.ActionType,
            log.Reason,
            log.PerformedByName,
            log.ApprovedByName ?? "-",
            log.OldValueJson,
            log.NewValueJson,
            log.Id
        )).ToList();
    }

    // ==================== 7.6 XUẤT CSV / EXCEL XML (.XLS) / HTML IN PDF ====================

    internal static string TaoNhanBuoiTrongO(ScheduleSlot buoi, int soTiet)
    {
        var nhan = buoi.IsExam
            ? $"Thi {buoi.Subject?.ShortCode}"
            : $"{buoi.Subject?.ShortCode} {soTiet}t";
        if (buoi.Status == SlotStatus.CancelledByEvent) return $"Hoãn: {nhan}";
        return buoi.IsMakeup ? $"Bù: {nhan}" : nhan;
    }

    public async Task<byte[]> XuatThoiKhoaBieuCsvAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        bool baoGomLichThi = true,
        int? maPhienBanCuThe = null, int? maKhoa = null, BoLocXuatLich? boLoc = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi, maKhoa: maKhoa,
            tuTuan: boLoc?.TuTuan, denTuan: boLoc?.DenTuan, toaNha: boLoc?.ToaNha, maHocVienUserId: boLoc?.HocVienId, ngay: boLoc?.Ngay);
        if (!chiLayLichBu)
            duLieu.DanhSachBuoiHoc.RemoveAll(x => x.Status == SlotStatus.CancelledByEvent);
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        var boGhepChuoi = new StringBuilder();

        boGhepChuoi.AppendLine("Tuần,Từ - đến,Ngày,Thứ,Ca,Tiết bắt đầu,Số tiết,Lớp,VT Môn,Tên môn học,Giáo viên / CBCT 1,Giám thị 2,Phòng học,Loại,Trạng thái,Ghi chú");
        foreach (var buoi in duLieu.DanhSachBuoiHoc)
        {
            var loaiBuoi = buoi.IsExam ? "Thi kết thúc" : (buoi.IsMakeup ? "Học bù" : "Chính khóa");
            var ngayBuoi = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(ngayBatDau, buoi.WeekNumber, buoi.DayOfWeek);
            boGhepChuoi.AppendLine(string.Join(",",
                buoi.WeekNumber,
                ThoatKyTuCsv(HienThiNhanTiengViet.DinhDangKhoangNgayTuan(ngayBatDau, buoi.WeekNumber, duLieu.NamHoc?.EndDate)),
                ThoatKyTuCsv(ngayBuoi.ToString("dd/MM/yyyy")),
                ThoatKyTuCsv(HienThiNhanTiengViet.LayTenThu(buoi.DayOfWeek)),
                ThoatKyTuCsv(HienThiNhanTiengViet.LayNhanCaHoc(buoi.SessionBlock)),
                buoi.StartPeriod,
                buoi.PeriodCount,
                ThoatKyTuCsv(buoi.ClassGroup?.Code ?? ""),
                ThoatKyTuCsv(buoi.Subject?.ShortCode ?? ""),
                ThoatKyTuCsv(buoi.Subject?.Name ?? ""),
                ThoatKyTuCsv(buoi.Teacher?.FullName ?? ""),
                ThoatKyTuCsv(buoi.SecondProctor?.FullName ?? ""),
                ThoatKyTuCsv(buoi.Room?.Code ?? ""),
                ThoatKyTuCsv(loaiBuoi),
                ThoatKyTuCsv(buoi.Status.ToLabel()),
                ThoatKyTuCsv(buoi.Notes)));
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(boGhepChuoi.ToString())).ToArray();
    }

    /// <summary>
    /// Xuất lịch học và lịch thi dạng chuẩn RFC 5545 (.ics) để đồng bộ vào Google Calendar, Outlook, Apple Calendar.
    /// </summary>
    public async Task<byte[]> XuatThoiKhoaBieuIcsAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        bool baoGomLichThi = true,
        int? maPhienBanCuThe = null, int? maKhoa = null, BoLocXuatLich? boLoc = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi, maKhoa: maKhoa,
            tuTuan: boLoc?.TuTuan, denTuan: boLoc?.DenTuan, toaNha: boLoc?.ToaNha, maHocVienUserId: boLoc?.HocVienId, ngay: boLoc?.Ngay);
        // gv12: Giữ lại ca CancelledByEvent để xuất STATUS:CANCELLED kèm UID ổn định xuyên phiên bản.
        var ngayBatDau = (duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3)).Date;
        var stamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ");

        static string EscapeIcs(string? text) =>
            (text ?? "")
                .Replace("\\", "\\\\")
                .Replace(";", "\\;")
                .Replace(",", "\\,")
                .Replace("\r\n", "\n")
                .Replace("\r", "\n")
                .Replace("\n", "\\n");

        static void AppendIcsLine(StringBuilder target, string line)
        {
            var bytes = Encoding.UTF8.GetBytes(line);
            if (bytes.Length <= 75)
            {
                target.Append(line).Append("\r\n");
                return;
            }
            int idx = 0;
            bool first = true;
            while (idx < line.Length)
            {
                int limit = first ? 75 : 74;
                int byteLen = 0;
                int start = idx;
                while (idx < line.Length)
                {
                    int charBytes = Encoding.UTF8.GetByteCount(line.AsSpan(idx, 1));
                    if (byteLen + charBytes > limit && idx > start) break;
                    byteLen += charBytes;
                    idx++;
                }
                target.Append(first ? "" : " ").Append(line, start, idx - start).Append("\r\n");
                first = false;
            }
        }

        var sb = new StringBuilder();
        AppendIcsLine(sb, "BEGIN:VCALENDAR");
        AppendIcsLine(sb, "VERSION:2.0");
        AppendIcsLine(sb, "PRODID:-//HVANND//QL-TKB-52Tuan//VI");
        AppendIcsLine(sb, "CALSCALE:GREGORIAN");
        AppendIcsLine(sb, $"X-WR-CALNAME:{EscapeIcs($"Thời khóa biểu {duLieu.NamHoc?.AcademicYear ?? ""}".Trim())}");
        AppendIcsLine(sb, "X-WR-TIMEZONE:Asia/Ho_Chi_Minh");
        AppendIcsLine(sb, "BEGIN:VTIMEZONE");
        AppendIcsLine(sb, "TZID:Asia/Ho_Chi_Minh");
        AppendIcsLine(sb, "BEGIN:STANDARD");
        AppendIcsLine(sb, "DTSTART:19700101T000000");
        AppendIcsLine(sb, "TZOFFSETFROM:+0700");
        AppendIcsLine(sb, "TZOFFSETTO:+0700");
        AppendIcsLine(sb, "TZNAME:ICT");
        AppendIcsLine(sb, "END:STANDARD");
        AppendIcsLine(sb, "END:VTIMEZONE");

        foreach (var buoi in duLieu.DanhSachBuoiHoc)
        {
            var ngay = ngayBatDau.AddDays((buoi.WeekNumber - 1) * 7 + (buoi.DayOfWeek - 2));
            int tietDau = buoi.StartPeriod;
            long tietCuoi = (long)tietDau + buoi.PeriodCount - 1;
            int sang = Math.Max(1, duLieu.CauHinhLich.MorningPeriods);
            int chieu = Math.Max(0, duLieu.CauHinhLich.AfternoonPeriods);
            int tietToiDa = Math.Max(1, sang + chieu);
            if (tietDau < 1 || buoi.PeriodCount < 1 || tietCuoi > tietToiDa)
                throw new ArgumentException($"Không thể xuất ICS cho ca {buoi.Subject?.ShortCode} tuần {buoi.WeekNumber}, tiết {tietDau}–{tietCuoi}. Khung giờ học hiện chỉ cấu hình tiết 1–{tietToiDa}.");

            var (startSpan, endSpan, _) = CauHinhKhungGio.LayKhoangGioBuoi(tietDau, buoi.PeriodCount, sang);
            var dtStart = ngay.Add(startSpan);
            var dtEnd = ngay.Add(endSpan);

            var prefix = buoi.IsExam ? "[THI] " : (buoi.IsMakeup ? "[HỌC BÙ] " : "");
            var subjectName = buoi.Subject?.Name ?? buoi.Subject?.ShortCode ?? "Môn học";
            var classCode = buoi.ClassGroup?.Code ?? "";
            var summary = string.IsNullOrEmpty(classCode) ? $"{prefix}{subjectName}" : $"{prefix}{subjectName} ({classCode})";

            var roomCode = buoi.Room?.Code ?? "";
            var roomName = buoi.Room?.Name ?? "";
            var building = buoi.Room?.Building ?? "";
            var location = string.IsNullOrWhiteSpace(roomName)
                ? roomCode
                : (string.IsNullOrWhiteSpace(building) ? $"{roomCode} - {roomName}" : $"{roomCode} - {roomName} ({building})");

            var desc = $"Tuần {buoi.WeekNumber} | Tiết {tietDau}-{tietCuoi} | Lớp: {classCode} | GV: {buoi.Teacher?.FullName ?? ""} | Phòng: {roomCode}";
            if (buoi.SecondProctor is not null) desc += $" | GT2: {buoi.SecondProctor.FullName}";
            if (!string.IsNullOrWhiteSpace(buoi.Notes)) desc += $" | {buoi.Notes}";

            var origW = buoi.OriginalWeek ?? buoi.WeekNumber;
            var origD = buoi.OriginalDay ?? buoi.DayOfWeek;
            var origP = buoi.OriginalPeriod ?? buoi.StartPeriod;
            var stableUid = $"qlbtl-t{maNamHoc}-c{buoi.ClassGroupId}-s{buoi.SubjectId}-{(buoi.IsExam ? "e" : "l")}-w{origW}d{origD}p{origP}@hvannd.edu.vn";
            var isCancelled = buoi.Status == SlotStatus.CancelledByEvent;

            AppendIcsLine(sb, "BEGIN:VEVENT");
            AppendIcsLine(sb, $"UID:{stableUid}");
            AppendIcsLine(sb, $"SEQUENCE:{Math.Max(0, buoi.Revision)}");
            AppendIcsLine(sb, $"STATUS:{(isCancelled ? "CANCELLED" : "CONFIRMED")}");
            AppendIcsLine(sb, $"DTSTAMP:{stamp}");
            AppendIcsLine(sb, $"DTSTART;TZID=Asia/Ho_Chi_Minh:{dtStart:yyyyMMddTHHmmss}");
            AppendIcsLine(sb, $"DTEND;TZID=Asia/Ho_Chi_Minh:{dtEnd:yyyyMMddTHHmmss}");
            AppendIcsLine(sb, $"SUMMARY:{EscapeIcs((isCancelled ? "[ĐÃ HOÃN] " : "") + summary)}");
            if (!string.IsNullOrWhiteSpace(location))
                AppendIcsLine(sb, $"LOCATION:{EscapeIcs(location)}");
            AppendIcsLine(sb, $"DESCRIPTION:{EscapeIcs(desc)}");
            AppendIcsLine(sb, "END:VEVENT");
        }

        AppendIcsLine(sb, "END:VCALENDAR");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Xuất Excel XML (.xls gồm 2 sheet: Danh mục môn học &amp; Lịch giảng dạy 52 tuần).
    /// </summary>
    public async Task<byte[]> XuatThoiKhoaBieuExcelXmlAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        bool baoGomLichThi = true,
        int? maPhienBanCuThe = null,
        int? maKhoa = null, BoLocXuatLich? boLoc = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi, maKhoa: maKhoa,
            tuTuan: boLoc?.TuTuan, denTuan: boLoc?.DenTuan, toaNha: boLoc?.ToaNha, maHocVienUserId: boLoc?.HocVienId, ngay: boLoc?.Ngay);
        if (!chiLayLichBu)
            duLieu.DanhSachBuoiHoc.RemoveAll(x => x.Status == SlotStatus.CancelledByEvent);
        bool cheDoGiaoVien = duLieu.GiaoVienDangXem is not null && duLieu.LopDangXem is null;
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        var lichTheoCa = duLieu.LapBangTheoCa();

        static string MaHoaXml(string? giaTri) => WebUtility.HtmlEncode(giaTri ?? string.Empty);
        static string TaoOExcel(string? giaTri, string kieu = "Cell") => $"<Cell ss:StyleID=\"{kieu}\"><Data ss:Type=\"String\">{MaHoaXml(giaTri)}</Data></Cell>";

        var boGhepXml = new StringBuilder();
        boGhepXml.AppendLine("<?xml version=\"1.0\"?>");
        boGhepXml.AppendLine("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:x=\"urn:schemas-microsoft-com:office:excel\" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\">");
        boGhepXml.AppendLine("<Styles>");
        boGhepXml.AppendLine("<Style ss:ID=\"Default\" ss:Name=\"Normal\"><Alignment ss:Vertical=\"Center\"/><Font ss:FontName=\"Times New Roman\" ss:Size=\"10\"/></Style>");
        boGhepXml.AppendLine("<Style ss:ID=\"Title\"><Font ss:Bold=\"1\" ss:Size=\"13\"/><Alignment ss:Horizontal=\"Center\"/></Style>");
        boGhepXml.AppendLine("<Style ss:ID=\"Head\"><Font ss:Bold=\"1\"/><Interior ss:Color=\"#DCE8F5\" ss:Pattern=\"Solid\"/><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/></Style>");
        boGhepXml.AppendLine("<Style ss:ID=\"Cell\"><Alignment ss:Vertical=\"Center\" ss:WrapText=\"1\"/></Style>");
        boGhepXml.AppendLine("</Styles>");

        // Sheet 1: Danh mục môn học / Phân công
        boGhepXml.AppendLine("<Worksheet ss:Name=\"Danh muc mon hoc\"><Table>");
        boGhepXml.AppendLine($"<Row>{TaoOExcel("BỘ CÔNG AN", "Title")}{TaoOExcel("HỌC VIỆN AN NINH NHÂN DÂN", "Title")}</Row>");
        boGhepXml.AppendLine($"<Row>{TaoOExcel($"LỊCH GIẢNG DẠY NĂM HỌC {duLieu.NamHoc?.AcademicYear ?? "2026-2027"}", "Title")}</Row>");
        var tieuDePhu = cheDoGiaoVien
            ? $"GIÁO VIÊN: {duLieu.GiaoVienDangXem!.FullName} ({duLieu.GiaoVienDangXem.Code})"
            : $"LỚP: {duLieu.LopDangXem?.Code ?? "TOÀN TRƯỜNG"}";
        boGhepXml.AppendLine($"<Row>{TaoOExcel(tieuDePhu, "Head")}</Row>");
        boGhepXml.AppendLine($"<Row>{TaoOExcel("STT", "Head")}{TaoOExcel("VT", "Head")}{TaoOExcel("TÊN MÔN HỌC", "Head")}{TaoOExcel("STC/ST", "Head")}{TaoOExcel("LỚP / ĐƠN VỊ", "Head")}</Row>");
        int soThuTu = 1;
        foreach (var phanCong in duLieu.DanhSachPhanCong)
        {
            var thongTinPhu = cheDoGiaoVien ? (phanCong.ClassGroup?.Code ?? "") : (phanCong.Subject?.Department?.Code ?? "");
            boGhepXml.AppendLine($"<Row>{TaoOExcel((soThuTu++).ToString())}{TaoOExcel(phanCong.Subject?.ShortCode)}{TaoOExcel(phanCong.Subject?.Name)}{TaoOExcel($"{phanCong.Subject?.Credits}/{phanCong.TotalPeriods}")}{TaoOExcel(thongTinPhu)}</Row>");
        }
        boGhepXml.AppendLine("</Table></Worksheet>");

        // Sheet 2: Lịch giảng dạy theo phạm vi tra cứu
        boGhepXml.AppendLine("<Worksheet ss:Name=\"Lich giang day\"><Table>");
        boGhepXml.AppendLine($"<Row>{TaoOExcel("Tuần", "Head")}{TaoOExcel("Từ ngày", "Head")}{TaoOExcel("Đến ngày", "Head")}{TaoOExcel("Thứ", "Head")}{TaoOExcel("S1", "Head")}{TaoOExcel("S2", "Head")}{TaoOExcel("C1", "Head")}{TaoOExcel("C2", "Head")}</Row>");

        int thuCuoi = duLieu.CauHinhLich.AllowSunday || duLieu.DanhSachBuoiHoc.Any(b => b.DayOfWeek == 8) ? 8 : 7;
        foreach (int soTuan in duLieu.CacTuanHienThi(boLoc))
        {
            var ngayThuHai = ngayBatDau.AddDays((soTuan - 1) * 7);
            var ngayChuNhat = ngayThuHai.AddDays(6);
            if (ngayChuNhat > duLieu.NamHoc!.EndDate.Date) ngayChuNhat = duLieu.NamHoc.EndDate.Date;
            var nghiCaTuan = boLoc?.Ngay is null
                ? HienThiNhanTiengViet.TimSuKienNghiCaTuan(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, thuCuoi == 8)
                : null;
            if (nghiCaTuan is not null && (!chiLayLichBu || !duLieu.DanhSachBuoiHoc.Any(b => b.WeekNumber == soTuan)))
            {
                boGhepXml.AppendLine($"<Row>{TaoOExcel(soTuan.ToString())}{TaoOExcel(ngayThuHai.ToString("dd/MM/yyyy"))}{TaoOExcel(ngayChuNhat.ToString("dd/MM/yyyy"))}{TaoOExcel("Cả tuần")}{TaoOExcel(nghiCaTuan.Title)}{TaoOExcel("")}{TaoOExcel("")}{TaoOExcel("")}</Row>");
                continue;
            }

            for (int thu = 2; thu <= thuCuoi; thu++)
            {
                var ngayHoc = ngayThuHai.AddDays(thu - 2).Date;
                if (ngayHoc > ngayChuNhat || (boLoc?.Ngay is DateTime ngayXem && ngayHoc != ngayXem.Date)) continue;
                var nghiTrongNgay = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, thu);
                if (nghiTrongNgay is not null && (!chiLayLichBu || !duLieu.DanhSachBuoiHoc.Any(b => b.WeekNumber == soTuan && b.DayOfWeek == thu)))
                {
                    boGhepXml.AppendLine($"<Row>{TaoOExcel(soTuan.ToString())}{TaoOExcel(ngayThuHai.ToString("dd/MM/yyyy"))}{TaoOExcel(ngayChuNhat.ToString("dd/MM/yyyy"))}{TaoOExcel(HienThiNhanTiengViet.LayTenThu(thu))}{TaoOExcel(nghiTrongNgay.Title)}{TaoOExcel("")}{TaoOExcel("")}{TaoOExcel("")}</Row>");
                    continue;
                }

                string[] noiDungCacCa = new string[4];
                for (int ca = 1; ca <= 4; ca++)
                {
                    noiDungCacCa[ca - 1] = string.Join("; ", lichTheoCa[(soTuan, thu, ca)].Select(x =>
                    {
                        var b = x.Buoi;
                        var nhanMon = TaoNhanBuoiTrongO(b, x.SoTiet);
                        return cheDoGiaoVien || chiLayLichBu
                            ? $"{nhanMon} [{b.ClassGroup?.Code} - {b.Room?.Code}]"
                            : $"{nhanMon} ({b.Room?.Code})";
                    }));
                }
                boGhepXml.AppendLine($"<Row>{TaoOExcel(soTuan.ToString())}{TaoOExcel(ngayThuHai.ToString("dd/MM/yyyy"))}{TaoOExcel(ngayChuNhat.ToString("dd/MM/yyyy"))}{TaoOExcel(HienThiNhanTiengViet.LayTenThu(thu))}{TaoOExcel(noiDungCacCa[0])}{TaoOExcel(noiDungCacCa[1])}{TaoOExcel(noiDungCacCa[2])}{TaoOExcel(noiDungCacCa[3])}</Row>");
            }
        }
        boGhepXml.AppendLine("</Table></Worksheet></Workbook>");

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(boGhepXml.ToString())).ToArray();
    }

    /// <summary>
    /// Xuất trang HTML in ấn A4 ngang theo đúng biểu mẫu chuẩn Học viện An ninh nhân dân (kèm Logo góc trên bên trái).
    /// </summary>
    public async Task<string> XuatThoiKhoaBieuHtmlAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        bool baoGomLichThi = true,
        int? maPhienBanCuThe = null, int? maKhoa = null, BoLocXuatLich? boLoc = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi, maKhoa: maKhoa,
            tuTuan: boLoc?.TuTuan, denTuan: boLoc?.DenTuan, toaNha: boLoc?.ToaNha, maHocVienUserId: boLoc?.HocVienId, ngay: boLoc?.Ngay);
        if (!chiLayLichBu)
            duLieu.DanhSachBuoiHoc.RemoveAll(x => x.Status == SlotStatus.CancelledByEvent);
        bool cheDoGiaoVien = duLieu.GiaoVienDangXem is not null && duLieu.LopDangXem is null;
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        var lichTheoCa = duLieu.LapBangTheoCa();

        string? logoDataUri = null;
        var duongDanLogo = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "logo-hvannd.jpg");
        if (!File.Exists(duongDanLogo))
            duongDanLogo = Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", "logo-hvannd.jpg");
        if (File.Exists(duongDanLogo))
            logoDataUri = "data:image/jpeg;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync(duongDanLogo));

        var boGhepHtml = new StringBuilder();
        boGhepHtml.AppendLine("<!DOCTYPE html><html lang='vi'><head><meta charset='utf-8'/>");
        boGhepHtml.AppendLine("<title>Lịch Giảng Dạy Năm Học</title>");
        boGhepHtml.AppendLine("<style>");
        boGhepHtml.AppendLine("@page { size: A4 landscape; margin: 8mm; }");
        boGhepHtml.AppendLine("body{font-family:'Times New Roman',serif;margin:12px;color:#000;font-size:11px}");
        boGhepHtml.AppendLine(".hdr{display:flex;justify-content:space-between;align-items:center;margin-bottom:6px;gap:12px}");
        boGhepHtml.AppendLine(".hdr-left-wrap{display:flex;align-items:center;gap:8px}");
        boGhepHtml.AppendLine(".hdr-left-wrap img{width:46px;height:46px;border-radius:50%;object-fit:cover}");
        boGhepHtml.AppendLine(".hdr-left,.hdr-right{font-weight:bold;font-size:12px;text-align:center}");
        boGhepHtml.AppendLine(".hdr-center{text-align:center;flex:1}");
        boGhepHtml.AppendLine(".hdr-center h1{margin:0;font-size:16px;text-transform:uppercase}");
        boGhepHtml.AppendLine(".hdr-center p{margin:2px 0 0;font-style:italic;font-size:10px}");
        boGhepHtml.AppendLine("table{width:100%;border-collapse:collapse;margin-bottom:6px}");
        boGhepHtml.AppendLine("th,td{border:1px solid #222;padding:2px 3px;text-align:center;vertical-align:middle}");
        boGhepHtml.AppendLine("th{background:#f1f5f9;font-weight:bold}");
        boGhepHtml.AppendLine(".left{text-align:left}");
        boGhepHtml.AppendLine(".holiday{background:#eef2f6;font-style:italic;font-weight:bold}");
        boGhepHtml.AppendLine(".exam{font-style:italic;font-weight:bold;background:#fff8db}");
        boGhepHtml.AppendLine(".makeup{background:#e6f4ea;font-weight:bold}");
        boGhepHtml.AppendLine(".cancelled{background:#fdecea;color:#b71c1c;text-decoration:line-through}");
        boGhepHtml.AppendLine(".footer{display:flex;justify-content:space-between;align-items:flex-start;margin-top:8px;font-size:11px}");
        boGhepHtml.AppendLine("@media print{.no-print{display:none}}");
        boGhepHtml.AppendLine("</style></head><body>");
        boGhepHtml.AppendLine("<div class='no-print' style='margin-bottom:8px'><button onclick='window.print()'>In / Lưu PDF (A4 Ngang)</button></div>");

        boGhepHtml.AppendLine("<div class='hdr'>");
        boGhepHtml.Append("<div class='hdr-left-wrap'>");
        if (!string.IsNullOrEmpty(logoDataUri))
            boGhepHtml.Append($"<img src='{logoDataUri}' alt='Logo Học viện An ninh nhân dân'/>");
        boGhepHtml.AppendLine("<div class='hdr-left'>BỘ CÔNG AN<br/>HỌC VIỆN AN NINH NHÂN DÂN</div></div>");
        var phuDeTkb = baoGomLichThi ? "(Tổng hợp lịch học chính khóa &amp; lịch thi kết thúc học phần)" : "(Lịch học chính khóa)";
        boGhepHtml.AppendLine($"<div class='hdr-center'><h1>LỊCH GIẢNG DẠY NĂM HỌC {WebUtility.HtmlEncode(duLieu.NamHoc?.AcademicYear ?? "2026-2027")}</h1>" +
                               $"<p>{phuDeTkb}</p></div>");
        if (cheDoGiaoVien)
            boGhepHtml.AppendLine($"<div class='hdr-right'>GIÁO VIÊN: {WebUtility.HtmlEncode(duLieu.GiaoVienDangXem!.FullName)}<br/><span style='font-weight:normal'>Mã GV: {WebUtility.HtmlEncode(duLieu.GiaoVienDangXem.Code)}</span></div>");
        else
            boGhepHtml.AppendLine($"<div class='hdr-right'>LỚP: {WebUtility.HtmlEncode(duLieu.LopDangXem?.Code ?? "TOÀN TRƯỜNG")}</div>");
        boGhepHtml.AppendLine("</div>");

        if (cheDoGiaoVien)
        {
            boGhepHtml.AppendLine("<table><thead><tr><th>STT</th><th>VT</th><th class='left'>Tên môn học</th><th>Lớp phụ trách</th><th>Số buổi dạy</th><th>Tổng tiết</th><th>Phòng chính</th></tr></thead><tbody>");
            int stt = 1;
            foreach (var phanCong in duLieu.DanhSachPhanCong)
            {
                var cacBuoiDay = duLieu.DanhSachBuoiHoc.Where(b => b.TeachingAssignmentId == phanCong.Id && !b.IsExam && b.Status != SlotStatus.CancelledByEvent).ToList();
                var phongChinh = cacBuoiDay.GroupBy(b => b.Room?.Code).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "-";
                boGhepHtml.AppendLine($"<tr><td>{stt++}</td><td><b>{WebUtility.HtmlEncode(phanCong.Subject?.ShortCode)}</b></td><td class='left'>{WebUtility.HtmlEncode(phanCong.Subject?.Name)}</td><td><b>{WebUtility.HtmlEncode(phanCong.ClassGroup?.Code)}</b></td><td>{cacBuoiDay.Count}</td><td>{cacBuoiDay.Sum(b => b.PeriodCount)}/{phanCong.TotalPeriods}</td><td>{WebUtility.HtmlEncode(phongChinh)}</td></tr>");
            }
            boGhepHtml.AppendLine("</tbody></table>");
        }
        else
        {
            var danhSachMon = duLieu.DanhSachPhanCong.GroupBy(pc => pc.SubjectId).Select(g => g.First()).ToList();
            int soDong = (int)Math.Ceiling(danhSachMon.Count / 3.0);
            if (soDong > 0)
            {
                boGhepHtml.AppendLine("<table><thead><tr>");
                for (int nhomCot = 0; nhomCot < 3; nhomCot++)
                    boGhepHtml.Append("<th>STT</th><th>VT</th><th class='left'>Tên môn học</th><th>STC/ST</th><th>ĐV</th>");
                boGhepHtml.AppendLine("</tr></thead><tbody>");
                for (int dong = 0; dong < soDong; dong++)
                {
                    boGhepHtml.Append("<tr>");
                    for (int nhomCot = 0; nhomCot < 3; nhomCot++)
                    {
                        int chiSo = dong + nhomCot * soDong;
                        if (chiSo < danhSachMon.Count)
                        {
                            var phanCong = danhSachMon[chiSo];
                            boGhepHtml.Append($"<td>{chiSo + 1}</td><td><b>{WebUtility.HtmlEncode(phanCong.Subject?.ShortCode)}</b></td><td class='left'>{WebUtility.HtmlEncode(phanCong.Subject?.Name)}</td><td>{phanCong.Subject?.Credits}/{phanCong.TotalPeriods}</td><td>{WebUtility.HtmlEncode(phanCong.Subject?.Department?.Code)}</td>");
                        }
                        else
                        {
                            boGhepHtml.Append("<td></td><td></td><td></td><td></td><td></td>");
                        }
                    }
                    boGhepHtml.AppendLine("</tr>");
                }
                boGhepHtml.AppendLine("</tbody></table>");
            }
        }

        bool coChuNhat = duLieu.CauHinhLich.AllowSunday || duLieu.DanhSachBuoiHoc.Any(s => s.DayOfWeek == 8);
        int maxThu = coChuNhat ? 8 : 7;
        int colSpanNghi = (maxThu - 1) * 4;

        boGhepHtml.AppendLine("<table><thead>");
        var thDays = new StringBuilder("<tr><th rowspan='2'>Tuần</th><th rowspan='2'>Từ - đến</th>");
        for (int thu = 2; thu <= maxThu; thu++)
            thDays.Append($"<th colspan='4'>{HienThiNhanTiengViet.LayTenThu(thu)}</th>");
        thDays.Append("</tr>");
        boGhepHtml.AppendLine(thDays.ToString());
        boGhepHtml.AppendLine("<tr>");
        for (int thu = 2; thu <= maxThu; thu++) boGhepHtml.Append("<th>S1</th><th>S2</th><th>C1</th><th>C2</th>");
        boGhepHtml.AppendLine("</tr></thead><tbody>");

        var danhSachOCaHoc = Enumerable.Range(2, maxThu - 1)
            .SelectMany(thu => Enumerable.Range(1, 4).Select(ca => (Thu: thu, Ca: ca)))
            .ToArray();

        foreach (int soTuan in duLieu.CacTuanHienThi(boLoc))
        {
            var nhanNgay = boLoc?.Ngay?.ToString("dd/MM/yyyy") ?? HienThiNhanTiengViet.DinhDangKhoangNgayTuan(ngayBatDau, soTuan, duLieu.NamHoc?.EndDate);
            boGhepHtml.Append($"<tr><td><b>{soTuan}</b></td><td style='white-space:nowrap'>{WebUtility.HtmlEncode(nhanNgay)}</td>");
            var nghiCaTuan = boLoc?.Ngay is null
                ? HienThiNhanTiengViet.TimSuKienNghiCaTuan(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, coChuNhat)
                : null;
            if (nghiCaTuan is not null && (!chiLayLichBu || !duLieu.DanhSachBuoiHoc.Any(b => b.WeekNumber == soTuan)))
            {
                boGhepHtml.Append($"<td colspan='{colSpanNghi}' class='holiday'>{WebUtility.HtmlEncode(nghiCaTuan.Title)}</td></tr>");
                continue;
            }

            foreach (var (thu, ca) in danhSachOCaHoc)
            {
                var ngayHoc = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(ngayBatDau, soTuan, thu);
                if (ngayHoc > duLieu.NamHoc!.EndDate.Date || (boLoc?.Ngay is DateTime ngayXem && ngayHoc != ngayXem.Date))
                {
                    boGhepHtml.Append("<td></td>");
                    continue;
                }
                var nghiTrongNgay = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, thu);
                if (nghiTrongNgay is not null && (!chiLayLichBu || !lichTheoCa.Contains((soTuan, thu, ca))))
                {
                    boGhepHtml.Append($"<td class='holiday'>{WebUtility.HtmlEncode(nghiTrongNgay.Title)}</td>");
                    continue;
                }

                var buoiTrongO = lichTheoCa[(soTuan, thu, ca)].ToList();
                if (buoiTrongO.Count == 0)
                {
                    boGhepHtml.Append("<td></td>");
                }
                else
                {
                    var (buoiChinh, soTiet) = buoiTrongO[0];
                    var lopCss = buoiChinh.Status == SlotStatus.CancelledByEvent
                        ? "cancelled"
                        : (buoiChinh.IsExam ? "exam" : (buoiChinh.IsMakeup ? "makeup" : ""));
                    var nhanMon = WebUtility.HtmlEncode(TaoNhanBuoiTrongO(buoiChinh, soTiet));
                    var maLop = WebUtility.HtmlEncode(buoiChinh.ClassGroup?.Code ?? "");
                    var maPhong = WebUtility.HtmlEncode(buoiChinh.Room?.Code ?? "");
                    var noiDungO = buoiChinh.IsExam || cheDoGiaoVien || chiLayLichBu
                        ? $"{nhanMon}<br/><small>{maLop} ({maPhong})</small>"
                        : $"{nhanMon}<br/><small>{maPhong}</small>";
                    if (buoiTrongO.Count > 1) noiDungO += $" (+{buoiTrongO.Count - 1})";
                    boGhepHtml.Append($"<td class='{lopCss}'>{noiDungO}</td>");
                }
            }
            boGhepHtml.AppendLine("</tr>");
        }
        boGhepHtml.AppendLine("</tbody></table>");

        if (chiLayLichBu && duLieu.DanhSachBuoiHoc.Count > 0)
        {
            boGhepHtml.AppendLine("<h3>CHI TIẾT LỊCH HỌC BÙ / HOÃN</h3>");
            boGhepHtml.AppendLine("<table><thead><tr><th>Ngày</th><th>Tuần</th><th>Tiết</th><th>Lớp</th><th>Môn</th><th>Giảng viên / Giám thị</th><th>Phòng</th><th>Trạng thái</th></tr></thead><tbody>");
            foreach (var buoi in duLieu.DanhSachBuoiHoc)
            {
                var ngayHoc = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(ngayBatDau, buoi.WeekNumber, buoi.DayOfWeek);
                var giangVien = buoi.SecondProctor is null
                    ? buoi.Teacher?.FullName
                    : $"{buoi.Teacher?.FullName} / {buoi.SecondProctor.FullName}";
                boGhepHtml.AppendLine($"<tr><td>{ngayHoc:dd/MM/yyyy}</td><td>{buoi.WeekNumber}</td><td>{buoi.StartPeriod}–{buoi.StartPeriod + buoi.PeriodCount - 1}</td><td>{WebUtility.HtmlEncode(buoi.ClassGroup?.Code)}</td><td>{WebUtility.HtmlEncode(TaoNhanBuoiTrongO(buoi, buoi.PeriodCount))}</td><td class='left'>{WebUtility.HtmlEncode(giangVien)}</td><td>{WebUtility.HtmlEncode(buoi.Room?.Code)}</td><td>{WebUtility.HtmlEncode(buoi.Status.ToLabel())}</td></tr>");
            }
            boGhepHtml.AppendLine("</tbody></table>");
        }

        int sangLeg = Math.Max(1, duLieu.CauHinhLich.MorningPeriods);
        int chieuLeg = Math.Max(1, duLieu.CauHinhLich.AfternoonPeriods);
        int soDongLeg = Math.Max(sangLeg, chieuLeg);
        var (sangBd, _, _) = CauHinhKhungGio.LayKhungGioTiet(1, sangLeg);
        var (_, sangKt, _) = CauHinhKhungGio.LayKhungGioTiet(sangLeg, sangLeg);
        var (chieuBd, _, _) = CauHinhKhungGio.LayKhungGioTiet(sangLeg + 1, sangLeg);
        var (_, chieuKt, _) = CauHinhKhungGio.LayKhungGioTiet(sangLeg + chieuLeg, sangLeg);

        boGhepHtml.AppendLine("<div class='footer'>");
        boGhepHtml.AppendLine("<div><b>Ghi chú:</b><br/>- Cán bộ quản lý đào tạo: Phòng QLĐT.<br/>- Lịch có hiệu lực toàn năm học.</div>");
        boGhepHtml.AppendLine($"<table><thead><tr><th colspan='3'>Thời gian biểu</th></tr><tr><th></th><th>Sáng ({sangBd.Hours}h{sangBd.Minutes:D2}–{sangKt.Hours}h{sangKt.Minutes:D2})</th><th>Chiều ({chieuBd.Hours}h{chieuBd.Minutes:D2}–{chieuKt.Hours}h{chieuKt.Minutes:D2})</th></tr></thead><tbody>");
        for (int i = 1; i <= soDongLeg; i++)
        {
            var nhanS = i <= sangLeg ? CauHinhKhungGio.LayKhungGioTiet(i, sangLeg).Label : "—";
            var nhanC = i <= chieuLeg ? CauHinhKhungGio.LayKhungGioTiet(sangLeg + i, sangLeg).Label : "—";
            boGhepHtml.AppendLine($"<tr><td>Tiết {i}</td><td>{nhanS}</td><td>{nhanC}</td></tr>");
        }
        boGhepHtml.AppendLine("</tbody></table>");
        var chucDanhKy = duLieu.PhienBanLich?.SignedByTitle ?? "TL. GIÁM ĐỐC<br/>TRƯỞNG PHÒNG QLĐT";
        string? chuKyDataUri = null;
        if (!string.IsNullOrWhiteSpace(duLieu.PhienBanLich?.DigitalSignaturePath))
        {
            var duongDanTuongDoi = duLieu.PhienBanLich.DigitalSignaturePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var duongDanVatLy = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", duongDanTuongDoi);
            if (!File.Exists(duongDanVatLy))
                duongDanVatLy = Path.Combine(AppContext.BaseDirectory, "wwwroot", duongDanTuongDoi);
            if (File.Exists(duongDanVatLy))
                chuKyDataUri = "data:image/png;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync(duongDanVatLy));
        }

        boGhepHtml.Append("<div style='text-align:center'><i>Hà Nội, ngày " + DateTime.Now.ToString("dd") + " tháng " + DateTime.Now.ToString("MM") + " năm " + DateTime.Now.ToString("yyyy") + "</i><br/>");
        boGhepHtml.Append($"<b>{WebUtility.HtmlEncode(chucDanhKy).Replace(" / ", "<br/>")}</b><br/>");
        if (!string.IsNullOrEmpty(chuKyDataUri))
        {
            boGhepHtml.Append($"<div style='margin:4px auto'><img src='{chuKyDataUri}' alt='Chữ ký số' style='height:46px;max-width:170px;object-fit:contain'/></div>");
            boGhepHtml.Append($"<div><b>{WebUtility.HtmlEncode(duLieu.PhienBanLich?.SignedByName)}</b></div>");
            if (!string.IsNullOrWhiteSpace(duLieu.PhienBanLich?.SignatureHash))
                boGhepHtml.Append($"<div style='color:#166534;font-size:9px'>✓ Đã ký số · {duLieu.PhienBanLich.SignedAt?.ToLocalTime():dd/MM/yyyy HH:mm} · {duLieu.PhienBanLich.SignatureHash[..Math.Min(12, duLieu.PhienBanLich.SignatureHash.Length)]}</div>");
        }
        boGhepHtml.AppendLine("</div>");
        boGhepHtml.AppendLine("</div></body></html>");
        return boGhepHtml.ToString();
    }

    public async Task<byte[]> XuatBaoCaoThongKeCsvAsync(int maNamHoc, string loaiBaoCao, int? maPhienBanCuThe = null)
    {
        var boGhepCsv = new StringBuilder();
        switch (loaiBaoCao)
        {
            case "classes":
                boGhepCsv.AppendLine("Mã lớp,Tên lớp,Tổng tiết KH/năm,Chính khóa đã xếp,Hoãn do sự kiện,Học bù đã duyệt,Số buổi thi,Số tiết đã thực hiện");
                foreach (var dong in await LayThongKeTienDoLopAsync(maNamHoc, maPhienBanCuThe))
                    boGhepCsv.AppendLine($"{ThoatKyTuCsv(dong.MaLop)},{ThoatKyTuCsv(dong.TenLop)},{dong.TongTietKeHoach},{dong.SoTietChinhKhoa},{dong.SoTietBiHoan},{dong.SoTietHocBu},{dong.SoBuoiThi},{dong.SoTietDaThucHien}");
                break;
            case "teachers":
                boGhepCsv.AppendLine("Mã GV,Họ tên,Khoa/Đơn vị,Tiết chính khóa,Tiết học bù,Tổng tiết năm,Quy mô giảng dạy");
                foreach (var dong in await LayThongKeTaiGiaoVienAsync(maNamHoc, maPhienBanCuThe))
                    boGhepCsv.AppendLine($"{ThoatKyTuCsv(dong.MaGiaoVien)},{ThoatKyTuCsv(dong.HoTen)},{ThoatKyTuCsv(dong.TenKhoa)},{dong.SoTietChinhKhoa},{dong.SoTietHocBu},{dong.TongTietHieuLuc},{ThoatKyTuCsv(dong.TomTatQuyMo)}");
                break;
            case "rooms":
                boGhepCsv.AppendLine("Mã phòng,Tên phòng,Loại phòng,Sức chứa,Số tiết sử dụng,Khung tiết năm,Tỷ lệ sử dụng (%)");
                foreach (var dong in await LayThongKeSuDungPhongAsync(maNamHoc, maPhienBanCuThe))
                    boGhepCsv.AppendLine($"{ThoatKyTuCsv(dong.MaPhong)},{ThoatKyTuCsv(dong.TenPhong)},{ThoatKyTuCsv(dong.LoaiPhong)},{dong.SucChua},{dong.SoTietSuDung},{dong.KhungTietNam},{dong.TyLeSuDungPhanTram}");
                break;
            case "students":
                boGhepCsv.AppendLine("Tên đăng nhập,Họ tên,Mã lớp");
                foreach (var hv in await LayDanhSachHocVienTraCuuAsync())
                    boGhepCsv.AppendLine($"{ThoatKyTuCsv(hv.Username)},{ThoatKyTuCsv(hv.FullName)},{ThoatKyTuCsv(hv.ClassCode)}");
                break;
            case "makeup":
                boGhepCsv.AppendLine("Sự kiện,Lớp,Môn học,Giáo viên,Tiết gốc,Lịch học bù,Phòng,Thứ Bảy,Trạng thái");
                foreach (var dong in await LayThongKeHocBuAsync(maNamHoc))
                    boGhepCsv.AppendLine($"{ThoatKyTuCsv(dong.TenSuKien)},{ThoatKyTuCsv(dong.MaLop)},{ThoatKyTuCsv(dong.TenMonHoc)},{ThoatKyTuCsv(dong.TenGiaoVien)},{ThoatKyTuCsv(dong.LichGoc)},{ThoatKyTuCsv(dong.LichHocBu)},{ThoatKyTuCsv(dong.MaPhong)},{(dong.LaThuBay ? "Có" : "Không")},{ThoatKyTuCsv(dong.TrangThai)}");
                break;
            default:
                boGhepCsv.AppendLine("Thời gian,Hành động,Lý do,Người thực hiện,Người phê duyệt,Giá trị cũ,Giá trị mới");
                foreach (var dong in await LayThongKeDieuChinhAsync(maNamHoc))
                    boGhepCsv.AppendLine($"{dong.ThoiGian:yyyy-MM-dd HH:mm:ss},{ThoatKyTuCsv(dong.HanhDong)},{ThoatKyTuCsv(dong.LyDo)},{ThoatKyTuCsv(dong.NguoiThucHien)},{ThoatKyTuCsv(dong.NguoiPheDuyet)},{ThoatKyTuCsv(dong.GiaTriCu)},{ThoatKyTuCsv(dong.GiaTriMoi)}");
                break;
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(boGhepCsv.ToString())).ToArray();
    }

    private static string ThoatKyTuCsv(string? giaTri)
    {
        var chuoi = giaTri ?? string.Empty;
        if (chuoi.Length > 0 && (chuoi[0] is '=' or '+' or '-' or '@' or '\t' or '\r'))
            chuoi = "'" + chuoi;
        if (chuoi.Contains(',') || chuoi.Contains('"') || chuoi.Contains('\n') || chuoi.Contains('\r'))
            return $"\"{chuoi.Replace("\"", "\"\"")}\"";
        return chuoi;
    }

    // ==================== 7.7 THỐNG KÊ CHUYÊN SÂU QLXL & TRA CỨU HỌC VIÊN ====================

    public async Task<List<HocVienTraCuuDto>> LayDanhSachHocVienTraCuuAsync(int? departmentId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Users
            .AsNoTracking()
            .Include(u => u.ClassGroup)
            .Where(u => u.Role == UserRole.SinhVien && u.IsActive &&
                (!departmentId.HasValue || (u.ClassGroup != null && u.ClassGroup.DepartmentId == departmentId.Value)))
            .OrderBy(u => u.Username)
            .Select(u => new HocVienTraCuuDto
            {
                UserId = u.Id,
                Username = u.Username,
                FullName = u.FullName,
                ClassGroupId = u.ClassGroupId,
                ClassCode = u.ClassGroup != null ? u.ClassGroup.Code : ""
            })
            .ToListAsync();
    }

    public async Task<KetQuaTanSuatDonViDto> LayThongKeTanSuatDonViAsync(int maNamHoc, int? departmentId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var q = csdl.TeachingAssignments
            .AsNoTracking()
            .Include(pc => pc.ClassGroup)
            .Include(pc => pc.Subject)
            .Include(pc => pc.Teacher)
            .Where(pc => pc.AcademicTermId == maNamHoc);

        if (departmentId.HasValue)
            q = q.Where(pc => (pc.Teacher != null && pc.Teacher.DepartmentId == departmentId.Value) ||
                              (pc.Subject != null && pc.Subject.DepartmentId == departmentId.Value));

        var list = await q.OrderBy(pc => pc.Teacher!.FullName).ThenBy(pc => pc.ClassGroup!.Code).ToListAsync();

        var chiTiet = list.Select(pc => new TanSuatDonViChiTietDto
        {
            MaLop = pc.ClassGroup?.Code ?? "",
            TenLop = pc.ClassGroup?.Name ?? "",
            MaMon = pc.Subject?.ShortCode ?? "",
            TenMon = pc.Subject?.Name ?? "",
            SoTiet = pc.TotalPeriods,
            SoTinChi = pc.Subject?.Credits ?? 0,
            TeacherId = pc.TeacherId,
            MaGiaoVien = pc.Teacher?.Code ?? "",
            HoTen = pc.Teacher?.FullName ?? ""
        }).ToList();

        var tongHop = list
            .GroupBy(pc => pc.TeacherId)
            .Select(g =>
            {
                var first = g.First();
                return new TanSuatGiaoVienTongHopDto
                {
                    TeacherId = g.Key,
                    MaGiaoVien = first.Teacher?.Code ?? "",
                    HoTen = first.Teacher?.FullName ?? "",
                    TongTiet = g.Sum(x => x.TotalPeriods),
                    TongTinChi = g.Sum(x => x.Subject?.Credits ?? 0),
                    SoHocPhan = g.Select(x => x.SubjectId).Distinct().Count(),
                    SoLop = g.Select(x => x.ClassGroupId).Distinct().Count()
                };
            })
            .OrderByDescending(x => x.TongTiet)
            .ToList();

        return new KetQuaTanSuatDonViDto { ChiTiet = chiTiet, TongHopGiaoVien = tongHop };
    }

    public async Task<List<OMatDoLichDto>> LayThongKeMatDoMonHocAsync(
        int maNamHoc,
        int? departmentId = null,
        int? subjectId = null,
        int? maPhienBanCuThe = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var verId = maPhienBanCuThe ?? await LayMaPhienBanHienThiAsync(maNamHoc, chiLayDaCongBo: false);
        if (!verId.HasValue) return new();

        var q = csdl.ScheduleSlots
            .AsNoTracking()
            .Include(s => s.ClassGroup)
            .Include(s => s.Subject)
            .Where(s => s.TimetableVersionId == verId.Value && s.Status != SlotStatus.CancelledByEvent);

        if (subjectId.HasValue) q = q.Where(s => s.SubjectId == subjectId.Value);
        if (departmentId.HasValue) q = q.Where(s => s.Subject != null && s.Subject.DepartmentId == departmentId.Value);

        var slots = await q.ToListAsync();
        var soTietSang = await csdl.ScheduleConfigs.Where(c => c.AcademicTermId == maNamHoc)
            .Select(c => (int?)c.MorningPeriods).FirstOrDefaultAsync() ?? 4;
        return slots.SelectMany(s => HienThiNhanTiengViet.ChiaTietTheoCa(s, soTietSang))
            .GroupBy(x => (x.Buoi.WeekNumber, x.Buoi.DayOfWeek, SessionBlock: x.Ca))
            .Select(g => new OMatDoLichDto
            {
                WeekNumber = g.Key.WeekNumber,
                DayOfWeek = g.Key.DayOfWeek,
                SessionBlock = g.Key.SessionBlock,
                SoBuoi = g.Select(x => x.Buoi.Id).Distinct().Count(),
                TongTiet = g.Sum(x => x.SoTiet),
                MoTa = string.Join(", ", g.Select(x => $"{x.Buoi.ClassGroup?.Code}:{x.Buoi.Subject?.ShortCode}").Distinct().Take(6))
            })
            .OrderBy(x => x.WeekNumber)
            .ThenBy(x => x.DayOfWeek)
            .ThenBy(x => x.SessionBlock)
            .ToList();
    }

    public async Task<List<OMatDoLichDto>> LayThongKeMatDoTongTheNamAsync(int maNamHoc, int? maPhienBanCuThe = null, int? departmentId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var verId = maPhienBanCuThe ?? await LayMaPhienBanHienThiAsync(maNamHoc, chiLayDaCongBo: departmentId.HasValue);
        if (!verId.HasValue) return new();

        var q = csdl.ScheduleSlots
            .AsNoTracking()
            .Include(s => s.Subject)
            .Include(s => s.Teacher)
            .Include(s => s.SecondProctor)
            .Where(s => s.TimetableVersionId == verId.Value && s.Status != SlotStatus.CancelledByEvent);
        if (departmentId.HasValue)
            q = q.Where(s => (s.Subject != null && s.Subject.DepartmentId == departmentId.Value) ||
                             (s.Teacher != null && s.Teacher.DepartmentId == departmentId.Value) ||
                             (s.SecondProctor != null && s.SecondProctor.DepartmentId == departmentId.Value));
        var slots = await q.ToListAsync();

        return slots
            .GroupBy(s => (s.WeekNumber, s.DayOfWeek))
            .Select(g => new OMatDoLichDto
            {
                WeekNumber = g.Key.WeekNumber,
                DayOfWeek = g.Key.DayOfWeek,
                SessionBlock = 0,
                SoBuoi = g.Select(x => x.Id).Distinct().Count(),
                TongTiet = g.Sum(x => x.PeriodCount),
                MoTa = $"{g.Select(x => x.RoomId).Distinct().Count()} phòng"
            })
            .OrderBy(x => x.WeekNumber)
            .ThenBy(x => x.DayOfWeek)
            .ToList();
    }
}
