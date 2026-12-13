using System.Net;
using System.Text;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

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

public record DongThongKeLop(string MaLop, string TenLop, int TongTietKeHoach, int SoTietChinhKhoa, int SoTietBiHoan, int SoTietHocBu, int SoBuoiThi);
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

    public async Task<ThongKeTongQuan> LayThongKeTongQuanAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var banCongBo = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

        return new ThongKeTongQuan
        {
            SoLopHoc = await csdl.ClassGroups.CountAsync(),
            SoGiaoVien = await csdl.Teachers.CountAsync(),
            SoMonHoc = await csdl.Subjects.CountAsync(),
            SoPhongHoc = await csdl.Rooms.CountAsync(),
            SoPhanCong = await csdl.TeachingAssignments.CountAsync(pc => pc.AcademicTermId == maNamHoc),
            PhienBanDangCongBo = banCongBo,
            SoBuoiHocHieuLuc = banCongBo?.Slots.Count(b => b.Status == SlotStatus.Active) ?? 0,
            SoBuoiHocBu = banCongBo?.Slots.Count(b => b.IsMakeup && b.Status == SlotStatus.MakeupApproved) ?? 0,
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
        bool baoGomLichThi = true)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var namHoc = await csdl.AcademicTerms.FirstOrDefaultAsync(t => t.Id == maNamHoc);
        var cauHinh = await csdl.ScheduleConfigs.FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
                      ?? new ScheduleConfig { AcademicTermId = maNamHoc };
        var danhSachSuKienNam = await csdl.AnnualCalendarEvents
            .Where(sk => sk.AcademicTermId == maNamHoc)
            .OrderBy(sk => sk.StartDate)
            .ToListAsync();

        var phienBan = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value)
            : await csdl.TimetableVersions.FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

        var duLieu = new DuLieuThoiKhoaBieuNam
        {
            NamHoc = namHoc,
            PhienBanLich = phienBan,
            CauHinhLich = cauHinh,
            DanhSachSuKienNam = danhSachSuKienNam
        };

        if (maLopHoc.HasValue)
            duLieu.LopDangXem = await csdl.ClassGroups.Include(l => l.Department).FirstOrDefaultAsync(l => l.Id == maLopHoc.Value);
        if (maGiaoVien.HasValue)
            duLieu.GiaoVienDangXem = await csdl.Teachers.Include(gv => gv.Department).FirstOrDefaultAsync(gv => gv.Id == maGiaoVien.Value);

        var truyVanPhanCong = csdl.TeachingAssignments
            .Include(pc => pc.ClassGroup)
            .Include(pc => pc.Subject).ThenInclude(mon => mon!.Department)
            .Include(pc => pc.Teacher)
            .Where(pc => pc.AcademicTermId == maNamHoc);
        if (maLopHoc.HasValue) truyVanPhanCong = truyVanPhanCong.Where(pc => pc.ClassGroupId == maLopHoc.Value);
        if (maGiaoVien.HasValue) truyVanPhanCong = truyVanPhanCong.Where(pc => pc.TeacherId == maGiaoVien.Value);

        duLieu.DanhSachPhanCong = await truyVanPhanCong
            .OrderBy(pc => pc.PreferredPhase)
            .ThenBy(pc => pc.Subject!.Code)
            .ToListAsync();

        if (phienBan is null) return duLieu;

        var truyVanBuoiHoc = csdl.ScheduleSlots
            .Include(b => b.ClassGroup)
            .Include(b => b.Subject).ThenInclude(mon => mon!.Department)
            .Include(b => b.Teacher)
            .Include(b => b.Room)
            .Where(b => b.TimetableVersionId == phienBan.Id);

        if (maLopHoc.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.ClassGroupId == maLopHoc.Value);
        if (maGiaoVien.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.TeacherId == maGiaoVien.Value);
        if (maPhongHoc.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.RoomId == maPhongHoc.Value);
        if (maMonHoc.HasValue) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.SubjectId == maMonHoc.Value);
        if (chiLayLichBu) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => b.IsMakeup || b.Status == SlotStatus.CancelledByEvent);
        if (!baoGomLichThi) truyVanBuoiHoc = truyVanBuoiHoc.Where(b => !b.IsExam);

        duLieu.DanhSachBuoiHoc = await truyVanBuoiHoc
            .OrderBy(b => b.WeekNumber)
            .ThenBy(b => b.DayOfWeek)
            .ThenBy(b => b.StartPeriod)
            .ToListAsync();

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

    public async Task<int?> LayMaPhienBanHienThiAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var ungVien = await csdl.TimetableVersions
            .Where(pb => pb.AcademicTermId == maNamHoc &&
                         (pb.Status == TimetableStatus.Published ||
                          ((pb.Status == TimetableStatus.Draft || pb.Status == TimetableStatus.Rejected) && pb.ParentVersionId == null)))
            .Select(pb => new { pb.Id, pb.Status, pb.CreatedAt, pb.ApprovedAt, pb.SignedAt })
            .ToListAsync();

        if (ungVien.Count == 0) return null;

        var ids = ungVien.Select(x => x.Id).ToList();
        var suaGanNhat = await csdl.ScheduleChanges
            .Where(c => ids.Contains(c.VersionId))
            .GroupBy(c => c.VersionId)
            .Select(g => new { VersionId = g.Key, LastAt = g.Max(c => c.CreatedAt) })
            .ToDictionaryAsync(x => x.VersionId, x => x.LastAt);

        DateTime MocMoiNhat(DateTime createdAt, DateTime? approvedAt, DateTime? signedAt, DateTime? lastEdit)
        {
            var m = createdAt;
            if (approvedAt.HasValue && approvedAt.Value > m) m = approvedAt.Value;
            if (signedAt.HasValue && signedAt.Value > m) m = signedAt.Value;
            if (lastEdit.HasValue && lastEdit.Value > m) m = lastEdit.Value;
            return m;
        }

        return ungVien
            .OrderByDescending(x => MocMoiNhat(x.CreatedAt, x.ApprovedAt, x.SignedAt, suaGanNhat.TryGetValue(x.Id, out var t) ? t : null))
            .ThenByDescending(x => x.Status == TimetableStatus.Published)
            .ThenByDescending(x => x.Id)
            .First().Id;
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

    public async Task<List<DongThongKeLop>> LayThongKeTienDoLopAsync(int maNamHoc, int? maPhienBanCuThe = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var danhSachLop = await csdl.ClassGroups.OrderBy(l => l.Code).ToListAsync();
        var danhSachPhanCong = await csdl.TeachingAssignments.Where(pc => pc.AcademicTermId == maNamHoc).ToListAsync();
        var banHienThi = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value)
            : await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

        var cacBuoi = banHienThi?.Slots ?? new List<ScheduleSlot>();

        return danhSachLop.Select(lop =>
        {
            int tongKeHoach = danhSachPhanCong.Where(pc => pc.ClassGroupId == lop.Id).Sum(pc => pc.TotalPeriods);
            var buoiCuaLop = cacBuoi.Where(b => b.ClassGroupId == lop.Id && !b.IsExam).ToList();
            int tietChinhKhoa = buoiCuaLop.Where(b => !b.IsMakeup && b.Status == SlotStatus.Active).Sum(b => b.PeriodCount);
            int tietBiHoan = buoiCuaLop.Where(b => b.Status == SlotStatus.CancelledByEvent).Sum(b => b.PeriodCount);
            int tietHocBu = buoiCuaLop.Where(b => b.IsMakeup && b.Status == SlotStatus.MakeupApproved).Sum(b => b.PeriodCount);
            int soBuoiThi = cacBuoi.Count(b => b.ClassGroupId == lop.Id && b.IsExam && b.Status != SlotStatus.CancelledByEvent);
            return new DongThongKeLop(lop.Code, lop.Name, tongKeHoach, tietChinhKhoa, tietBiHoan, tietHocBu, soBuoiThi);
        }).ToList();
    }

    public async Task<List<DongThongKeGiaoVien>> LayThongKeTaiGiaoVienAsync(int maNamHoc, int? maPhienBanCuThe = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var danhSachGv = await csdl.Teachers.Include(gv => gv.Department).OrderBy(gv => gv.Code).ToListAsync();
        var banHienThi = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value)
            : await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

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
        var danhSachPhong = await csdl.Rooms.OrderBy(p => p.Code).ToListAsync();
        var cauHinh = await csdl.ScheduleConfigs.FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
                      ?? new ScheduleConfig { AcademicTermId = maNamHoc };
        var banHienThi = maPhienBanCuThe.HasValue
            ? await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.Id == maPhienBanCuThe.Value)
            : await csdl.TimetableVersions.Include(pb => pb.Slots).FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

        var cacBuoi = banHienThi?.Slots.Where(b => b.Status != SlotStatus.CancelledByEvent).ToList() ?? new();
        int soNgayTrongTuan = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cauHinh.AllowedRegularDays).Count;
        int soTuanThucHoc = 38;
        int khungTietCaNam = Math.Max(1, soTuanThucHoc * soNgayTrongTuan * (cauHinh.MorningPeriods + cauHinh.AfternoonPeriods));

        return danhSachPhong.Select(phong =>
        {
            int soTietSuDung = cacBuoi.Where(b => b.RoomId == phong.Id).Sum(b => b.PeriodCount);
            double tyLe = Math.Round(soTietSuDung * 100.0 / khungTietCaNam, 1);
            return new DongThongKePhongHoc(phong.Code, phong.Name, phong.RoomType.ToLabel(), phong.Capacity, soTietSuDung, khungTietCaNam, tyLe);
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

    public async Task<byte[]> XuatThoiKhoaBieuCsvAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        bool baoGomLichThi = true,
        int? maPhienBanCuThe = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi);
        duLieu.DanhSachBuoiHoc.RemoveAll(x=>x.Status==SlotStatus.CancelledByEvent);
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        var boGhepChuoi = new StringBuilder();

        boGhepChuoi.AppendLine("Tuần,Từ - đến,Thứ,Ca,Tiết bắt đầu,Số tiết,Lớp,VT Môn,Tên môn học,Giáo viên,Phòng học,Loại,Trạng thái,Ghi chú");
        foreach (var buoi in duLieu.DanhSachBuoiHoc)
        {
            var loaiBuoi = buoi.IsExam ? "Thi kết thúc" : (buoi.IsMakeup ? "Học bù" : "Chính khóa");
            boGhepChuoi.AppendLine(string.Join(",",
                buoi.WeekNumber,
                ThoatKyTuCsv(HienThiNhanTiengViet.DinhDangKhoangNgayTuan(ngayBatDau, buoi.WeekNumber)),
                ThoatKyTuCsv(HienThiNhanTiengViet.LayTenThu(buoi.DayOfWeek)),
                ThoatKyTuCsv(HienThiNhanTiengViet.LayNhanCaHoc(buoi.SessionBlock)),
                buoi.StartPeriod,
                buoi.PeriodCount,
                ThoatKyTuCsv(buoi.ClassGroup?.Code ?? ""),
                ThoatKyTuCsv(buoi.Subject?.ShortCode ?? ""),
                ThoatKyTuCsv(buoi.Subject?.Name ?? ""),
                ThoatKyTuCsv(buoi.Teacher?.FullName ?? ""),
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
        int? maPhienBanCuThe = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi);
        duLieu.DanhSachBuoiHoc.RemoveAll(x => x.Status == SlotStatus.CancelledByEvent);
        var ngayBatDau = (duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3)).Date;
        var stamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ");

        static string EscapeIcs(string? text) =>
            (text ?? "")
                .Replace("\\", "\\\\")
                .Replace(";", "\\;")
                .Replace(",", "\\,")
                .Replace("\r\n", "\\n")
                .Replace("\n", "\\n");

        static (int Hour, int Minute) GioBatDauTiet(int tiet) => tiet switch
        {
            1 => (7, 30),
            2 => (8, 25),
            3 => (9, 25),
            4 => (10, 20),
            5 => (13, 30),
            6 => (14, 25),
            7 => (15, 25),
            8 => (16, 20),
            9 => (18, 0),
            _ => (18, 55)
        };

        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\n");
        sb.Append("VERSION:2.0\r\n");
        sb.Append("PRODID:-//HVANND//QL-TKB-52Tuan//VI\r\n");
        sb.Append("CALSCALE:GREGORIAN\r\n");
        sb.Append($"X-WR-CALNAME:{EscapeIcs($"Thời khóa biểu {duLieu.NamHoc?.AcademicYear ?? ""}".Trim())}\r\n");
        sb.Append("X-WR-TIMEZONE:Asia/Ho_Chi_Minh\r\n");

        foreach (var buoi in duLieu.DanhSachBuoiHoc)
        {
            var ngay = ngayBatDau.AddDays((buoi.WeekNumber - 1) * 7 + (buoi.DayOfWeek - 2));
            int tietDau = Math.Clamp(buoi.StartPeriod, 1, 10);
            int tietCuoi = Math.Clamp(tietDau + Math.Max(1, buoi.PeriodCount) - 1, tietDau, 10);
            var (sh, sm) = GioBatDauTiet(tietDau);
            var (eh, em) = GioBatDauTiet(tietCuoi);
            var dtStart = ngay.AddHours(sh).AddMinutes(sm);
            var dtEnd = ngay.AddHours(eh).AddMinutes(em + 50);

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
            if (!string.IsNullOrWhiteSpace(buoi.Notes)) desc += $" | {buoi.Notes}";

            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:qlbtl-slot-{buoi.Id}-v{buoi.TimetableVersionId}@hvannd.edu.vn\r\n");
            sb.Append($"DTSTAMP:{stamp}\r\n");
            sb.Append($"DTSTART;TZID=Asia/Ho_Chi_Minh:{dtStart:yyyyMMddTHHmmss}\r\n");
            sb.Append($"DTEND;TZID=Asia/Ho_Chi_Minh:{dtEnd:yyyyMMddTHHmmss}\r\n");
            sb.Append($"SUMMARY:{EscapeIcs(summary)}\r\n");
            if (!string.IsNullOrWhiteSpace(location))
                sb.Append($"LOCATION:{EscapeIcs(location)}\r\n");
            sb.Append($"DESCRIPTION:{EscapeIcs(desc)}\r\n");
            sb.Append("END:VEVENT\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Xuất Excel XML (.xls gồm 2 sheet: Danh mục môn học &amp; Lịch giảng dạy 52 tuần).
    /// </summary>
    public async Task<byte[]> XuatThoiKhoaBieuExcelXmlAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maMonHoc = null,
        int? maPhienBanCuThe = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, null, maMonHoc, false, maPhienBanCuThe: maPhienBanCuThe);
        duLieu.DanhSachBuoiHoc.RemoveAll(x=>x.Status==SlotStatus.CancelledByEvent);
        bool cheDoGiaoVien = duLieu.GiaoVienDangXem is not null && duLieu.LopDangXem is null;
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        int tongSoTuan = Math.Max(52, duLieu.NamHoc?.TotalWeeks ?? 52);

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

        // Sheet 2: Lịch giảng dạy 52 tuần
        boGhepXml.AppendLine("<Worksheet ss:Name=\"Lich giang day 52 tuan\"><Table>");
        boGhepXml.AppendLine($"<Row>{TaoOExcel("Tuần", "Head")}{TaoOExcel("Từ ngày", "Head")}{TaoOExcel("Đến ngày", "Head")}{TaoOExcel("Thứ", "Head")}{TaoOExcel("S1", "Head")}{TaoOExcel("S2", "Head")}{TaoOExcel("C1", "Head")}{TaoOExcel("C2", "Head")}</Row>");

        for (int soTuan = 1; soTuan <= tongSoTuan; soTuan++)
        {
            var ngayThuHai = ngayBatDau.AddDays((soTuan - 1) * 7);
            var ngayChuNhat = ngayThuHai.AddDays(6);
            var nghiCaTuan = HienThiNhanTiengViet.TimSuKienNghiCaTuan(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan);
            if (nghiCaTuan is not null)
            {
                boGhepXml.AppendLine($"<Row>{TaoOExcel(soTuan.ToString())}{TaoOExcel(ngayThuHai.ToString("dd/MM/yyyy"))}{TaoOExcel(ngayChuNhat.ToString("dd/MM/yyyy"))}{TaoOExcel("Cả tuần")}{TaoOExcel(nghiCaTuan.Title)}{TaoOExcel("")}{TaoOExcel("")}{TaoOExcel("")}</Row>");
                continue;
            }

            for (int thu = 2; thu <= 7; thu++)
            {
                var nghiTrongNgay = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, thu);
                if (nghiTrongNgay is not null)
                {
                    boGhepXml.AppendLine($"<Row>{TaoOExcel(soTuan.ToString())}{TaoOExcel(ngayThuHai.ToString("dd/MM/yyyy"))}{TaoOExcel(ngayChuNhat.ToString("dd/MM/yyyy"))}{TaoOExcel(HienThiNhanTiengViet.LayTenThu(thu))}{TaoOExcel(nghiTrongNgay.Title)}{TaoOExcel("")}{TaoOExcel("")}{TaoOExcel("")}</Row>");
                    continue;
                }

                string[] noiDungCacCa = new string[4];
                for (int ca = 1; ca <= 4; ca++)
                {
                    if (thu == 7 && ca > 2) { noiDungCacCa[ca - 1] = ""; continue; }
                    var cacBuoiKhop = duLieu.DanhSachBuoiHoc.Where(b => b.WeekNumber == soTuan && b.DayOfWeek == thu && b.SessionBlock == ca).ToList();
                    noiDungCacCa[ca - 1] = string.Join("; ", cacBuoiKhop.Select(b =>
                    {
                        var nhanMon = b.IsExam ? $"Thi {b.Subject?.ShortCode}" : $"{b.Subject?.ShortCode} {b.PeriodCount}t";
                        return cheDoGiaoVien ? $"{nhanMon} [{b.ClassGroup?.Code} - {b.Room?.Code}]" : $"{nhanMon} ({b.Room?.Code})";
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
        int? maPhienBanCuThe = null)
    {
        var duLieu = await LayDuLieuThoiKhoaBieuNamAsync(maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi);
        duLieu.DanhSachBuoiHoc.RemoveAll(x=>x.Status==SlotStatus.CancelledByEvent);
        bool cheDoGiaoVien = duLieu.GiaoVienDangXem is not null && duLieu.LopDangXem is null;
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        int tongSoTuan = Math.Max(52, duLieu.NamHoc?.TotalWeeks ?? 52);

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
        var phuDeTkb = baoGomLichThi ? "(Tổng hợp lịch học chính khóa &amp; lịch thi kết thúc học phần)" : "(Lịch học chính khóa 52 tuần)";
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

        boGhepHtml.AppendLine("<table><thead>");
        boGhepHtml.AppendLine("<tr><th rowspan='2'>Tuần</th><th rowspan='2'>Từ - đến</th>" +
                              "<th colspan='4'>Thứ 2</th><th colspan='4'>Thứ 3</th><th colspan='4'>Thứ 4</th>" +
                              "<th colspan='4'>Thứ 5</th><th colspan='4'>Thứ 6</th><th colspan='4'>Thứ 7</th></tr>");
        boGhepHtml.AppendLine("<tr>");
        for (int thu = 2; thu <= 6; thu++) boGhepHtml.Append("<th>S1</th><th>S2</th><th>C1</th><th>C2</th>");
        boGhepHtml.Append("<th>S1</th><th>S2</th><th>C1</th><th>C2</th>");
        boGhepHtml.AppendLine("</tr></thead><tbody>");

        var danhSachOCaHoc = new (int Thu, int Ca)[]
        {
            (2,1),(2,2),(2,3),(2,4), (3,1),(3,2),(3,3),(3,4), (4,1),(4,2),(4,3),(4,4),
            (5,1),(5,2),(5,3),(5,4), (6,1),(6,2),(6,3),(6,4), (7,1),(7,2),(7,3),(7,4)
        };

        for (int soTuan = 1; soTuan <= tongSoTuan; soTuan++)
        {
            boGhepHtml.Append($"<tr><td><b>{soTuan}</b></td><td style='white-space:nowrap'>{WebUtility.HtmlEncode(HienThiNhanTiengViet.DinhDangKhoangNgayTuan(ngayBatDau, soTuan))}</td>");
            var nghiCaTuan = HienThiNhanTiengViet.TimSuKienNghiCaTuan(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan);
            if (nghiCaTuan is not null)
            {
                boGhepHtml.Append($"<td colspan='24' class='holiday'>{WebUtility.HtmlEncode(nghiCaTuan.Title)}</td></tr>");
                continue;
            }

            var buoiTrongTuan = duLieu.DanhSachBuoiHoc.Where(b => b.WeekNumber == soTuan).ToList();
            foreach (var (thu, ca) in danhSachOCaHoc)
            {
                var nghiTrongNgay = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, thu);
                if (nghiTrongNgay is not null)
                {
                    boGhepHtml.Append($"<td class='holiday'>{WebUtility.HtmlEncode(nghiTrongNgay.Title)}</td>");
                    continue;
                }

                var buoiTrongO = buoiTrongTuan.Where(b => b.DayOfWeek == thu && b.SessionBlock == ca).ToList();
                if (buoiTrongO.Count == 0)
                {
                    boGhepHtml.Append("<td></td>");
                }
                else
                {
                    var buoiChinh = buoiTrongO[0];
                    var lopCss = buoiChinh.IsExam ? "exam" : "";
                    var noiDungO = buoiChinh.IsExam
                        ? $"Thi {buoiChinh.Subject?.ShortCode}"
                        : (cheDoGiaoVien
                            ? $"{buoiChinh.Subject?.ShortCode} {buoiChinh.PeriodCount}t<br/><small>{buoiChinh.ClassGroup?.Code} ({buoiChinh.Room?.Code})</small>"
                            : $"{buoiChinh.Subject?.ShortCode} {buoiChinh.PeriodCount}t");
                    if (buoiTrongO.Count > 1) noiDungO += $" (+{buoiTrongO.Count - 1})";
                    boGhepHtml.Append($"<td class='{lopCss}'>{noiDungO}</td>");
                }
            }
            boGhepHtml.AppendLine("</tr>");
        }
        boGhepHtml.AppendLine("</tbody></table>");

        boGhepHtml.AppendLine("<div class='footer'>");
        boGhepHtml.AppendLine("<div><b>Ghi chú:</b><br/>- Cán bộ quản lý đào tạo: Phòng QLĐT.<br/>- Lịch có hiệu lực toàn năm học.</div>");
        boGhepHtml.AppendLine("<table><thead><tr><th colspan='3'>Thời gian biểu</th></tr><tr><th></th><th>Sáng</th><th>Chiều</th></tr></thead>" +
                              "<tbody><tr><td>Tiết 1</td><td>7h30–8h20</td><td>13h00–13h50</td></tr>" +
                              "<tr><td>Tiết 2</td><td>8h30–9h20</td><td>14h00–14h50</td></tr>" +
                              "<tr><td>Tiết 3</td><td>9h30–10h20</td><td>15h00–15h50</td></tr>" +
                              "<tr><td>Tiết 4</td><td>10h30–11h20</td><td>16h00–16h50</td></tr></tbody></table>");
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
                boGhepCsv.AppendLine("Mã lớp,Tên lớp,Tổng tiết KH/năm,Chính khóa đã xếp,Hoãn do sự kiện,Học bù đã duyệt,Số buổi thi");
                foreach (var dong in await LayThongKeTienDoLopAsync(maNamHoc, maPhienBanCuThe))
                    boGhepCsv.AppendLine($"{ThoatKyTuCsv(dong.MaLop)},{ThoatKyTuCsv(dong.TenLop)},{dong.TongTietKeHoach},{dong.SoTietChinhKhoa},{dong.SoTietBiHoan},{dong.SoTietHocBu},{dong.SoBuoiThi}");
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
        if (chuoi.Contains(',') || chuoi.Contains('"') || chuoi.Contains('\n') || chuoi.Contains('\r'))
            return $"\"{chuoi.Replace("\"", "\"\"")}\"";
        return chuoi;
    }
}
