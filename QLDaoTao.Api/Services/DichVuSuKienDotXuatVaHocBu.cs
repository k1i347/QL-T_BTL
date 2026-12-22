using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public class KetQuaGhiNhanSuKien
{
    public bool ThanhCong { get; set; }
    public string ThongBao { get; set; } = string.Empty;
    public EmergencyEvent? SuKien { get; set; }
    public List<ScheduleSlot> CacBuoiBiAnhHuong { get; set; } = new();
}

public class KetQuaDeXuatHocBu
{
    public bool ThanhCong { get; set; }
    public List<MakeupProposal> DanhSachDeXuat { get; set; } = new();
    public List<string> LyDoKhongKhaThi { get; set; } = new();
}

/// <summary>
/// Dịch vụ xử lý Sự kiện đột xuất và Tự động tìm phương án học bù ngày thường / Thứ Bảy (4.1–4.8, BR08–BR10).
/// </summary>
public class DichVuSuKienDotXuatVaHocBu
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;
    private readonly DichVuXepLichTuDong _dichVuXepLich;
    private readonly BoKiemTraXungDotLich _boKiemTraXungDot;

    public DichVuSuKienDotXuatVaHocBu(
        IDbContextFactory<UngDungDbContext> nhaMayDb,
        DichVuXepLichTuDong dichVuXepLich,
        BoKiemTraXungDotLich boKiemTraXungDot)
    {
        _nhaMayDb = nhaMayDb;
        _dichVuXepLich = dichVuXepLich;
        _boKiemTraXungDot = boKiemTraXungDot;
    }

    public async Task<List<EmergencyEvent>> LayDanhSachSuKienAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.EmergencyEvents
            .Include(sk => sk.AffectedClasses).ThenInclude(lopAnhHuong => lopAnhHuong.ClassGroup)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.ProposedRoom)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.AffectedSlot).ThenInclude(b => b!.ClassGroup)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.AffectedSlot).ThenInclude(b => b!.Subject)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.AffectedSlot).ThenInclude(b => b!.Teacher)
            .Where(sk => sk.AcademicTermId == maNamHoc)
            .OrderByDescending(sk => sk.Id)
            .ToListAsync();
    }

    /// <summary>
    /// 4.1 &amp; 4.2: Ghi nhận sự kiện đột xuất và tự động quét các buổi học bị ảnh hưởng (AT04).
    /// </summary>
    public async Task<KetQuaGhiNhanSuKien> GhiNhanSuKienDotXuatAsync(
        int maNamHoc,
        string tenSuKien,
        string lyDo,
        DateTime ngayDienRa,
        int soTuan,
        int thuTrongTuan,
        int tietBatDau,
        int tietKetThuc,
        List<int> danhSachMaLop,
        int maNguoiThucHien)
    {
        if (string.IsNullOrWhiteSpace(tenSuKien))
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Tên sự kiện đột xuất không được để trống." };
        if (danhSachMaLop.Count == 0)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Phải chọn ít nhất một lớp bị huy động." };
        if (soTuan < 1 || soTuan > 52)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Tuần học phải từ 1 đến 52." };
        if (tietBatDau > tietKetThuc || tietBatDau < 1)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Khoảng tiết bị ảnh hưởng không hợp lệ." };

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var namHoc = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(n => n.Id == maNamHoc);
        if (namHoc is null)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Không tìm thấy năm học." };
        if (ngayDienRa.Date < namHoc.StartDate.Date || ngayDienRa.Date > namHoc.EndDate.Date)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = $"Ngày sự kiện phải nằm trong năm học ({namHoc.StartDate:dd/MM/yyyy} – {namHoc.EndDate:dd/MM/yyyy})." };
        if (soTuan > namHoc.TotalWeeks || thuTrongTuan < 2 || thuTrongTuan > 8 ||
            DieuChinhLich.Ngay(namHoc, soTuan, thuTrongTuan) != ngayDienRa.Date)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Tuần học và thứ phải khớp ngày diễn ra sự kiện." };
        var cauHinh = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
            ?? new ScheduleConfig { AcademicTermId = maNamHoc };
        int tongTietTrongNgay = cauHinh.MorningPeriods + cauHinh.AfternoonPeriods;
        if (tietKetThuc > tongTietTrongNgay)
            return new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = $"Khoảng tiết bị ảnh hưởng không hợp lệ (chỉ hỗ trợ từ tiết 1 đến tiết {tongTietTrongNgay})." };

        var lichChinhThuc = await csdl.TimetableVersions
            .Include(pb => pb.Slots).ThenInclude(b => b.ClassGroup)
            .Include(pb => pb.Slots).ThenInclude(b => b.Subject)
            .Include(pb => pb.Slots).ThenInclude(b => b.Teacher)
            .Include(pb => pb.Slots).ThenInclude(b => b.Room)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);

        if (lichChinhThuc is null)
        {
            return new KetQuaGhiNhanSuKien
            {
                ThanhCong = false,
                ThongBao = "Chưa có thời khóa biểu chính thức (Đã công bố) cho năm học này."
            };
        }

        var suKienMoi = new EmergencyEvent
        {
            AcademicTermId = maNamHoc,
            Title = tenSuKien.Trim(),
            Reason = lyDo.Trim(),
            EventDate = ngayDienRa,
            WeekNumber = soTuan,
            DayOfWeek = thuTrongTuan,
            StartPeriod = tietBatDau,
            EndPeriod = tietKetThuc,
            Status = EventStatus.Recorded,
            CreatedByUserId = maNguoiThucHien,
            CreatedAt = DateTime.UtcNow
        };
        foreach (var maLop in danhSachMaLop.Distinct())
            suKienMoi.AffectedClasses.Add(new EmergencyEventClass { ClassGroupId = maLop });

        csdl.EmergencyEvents.Add(suKienMoi);
        await csdl.SaveChangesAsync();

        var cacBuoiBiAnhHuong = TimCacBuoiBiAnhHuong(lichChinhThuc.Slots, suKienMoi, danhSachMaLop);

        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);
        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = maNamHoc,
            EntityType = nameof(EmergencyEvent),
            EntityId = suKienMoi.Id,
            ActionType = "RecordEmergencyEvent",
            OldValueJson = "{}",
            NewValueJson = JsonSerializer.Serialize(new
            {
                suKienMoi.Title,
                suKienMoi.WeekNumber,
                suKienMoi.DayOfWeek,
                suKienMoi.StartPeriod,
                suKienMoi.EndPeriod,
                DanhSachLopBiHuyDong = danhSachMaLop,
                DanhSachBuoiBiAnhHuong = cacBuoiBiAnhHuong.Select(b => b.Id).ToList()
            }),
            Reason = lyDo.Trim(),
            PerformedByUserId = maNguoiThucHien,
            PerformedByName = nguoiThucHien?.FullName ?? "Phòng đào tạo",
            Timestamp = DateTime.UtcNow
        });
        await csdl.SaveChangesAsync();

        return new KetQuaGhiNhanSuKien
        {
            ThanhCong = true,
            ThongBao = $"Đã ghi nhận sự kiện Tuần {soTuan} ({HienThiNhanTiengViet.LayTenThu(thuTrongTuan)}) và phát hiện {cacBuoiBiAnhHuong.Count} buổi học bị ảnh hưởng.",
            SuKien = suKienMoi,
            CacBuoiBiAnhHuong = cacBuoiBiAnhHuong
        };
    }

    public async Task<List<ScheduleSlot>> LayCacBuoiBiAnhHuongCuaSuKienAsync(int maSuKien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var suKien = await csdl.EmergencyEvents
            .Include(sk => sk.AffectedClasses)
            .FirstOrDefaultAsync(sk => sk.Id == maSuKien);
        if (suKien is null) return new();

        var lichChinhThuc = await csdl.TimetableVersions
            .Include(pb => pb.Slots).ThenInclude(b => b.ClassGroup)
            .Include(pb => pb.Slots).ThenInclude(b => b.Subject)
            .Include(pb => pb.Slots).ThenInclude(b => b.Teacher)
            .Include(pb => pb.Slots).ThenInclude(b => b.Room)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == suKien.AcademicTermId && pb.Status == TimetableStatus.Published);

        if (lichChinhThuc is null) return new();

        var danhSachMaLop = suKien.AffectedClasses.Select(l => l.ClassGroupId).ToList();
        return TimCacBuoiBiAnhHuong(lichChinhThuc.Slots, suKien, danhSachMaLop);
    }

    private static List<ScheduleSlot> TimCacBuoiBiAnhHuong(
        IEnumerable<ScheduleSlot> tatCaBuoiHoc,
        EmergencyEvent suKien,
        List<int> danhSachMaLop)
    {
        int doDaiSuKien = suKien.EndPeriod - suKien.StartPeriod + 1;
        return tatCaBuoiHoc
            .Where(buoi => buoi.Status != SlotStatus.CancelledByEvent &&
                           danhSachMaLop.Contains(buoi.ClassGroupId) &&
                           buoi.WeekNumber == suKien.WeekNumber &&
                           buoi.DayOfWeek == suKien.DayOfWeek &&
                           BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(buoi.StartPeriod, buoi.PeriodCount, suKien.StartPeriod, doDaiSuKien))
            .OrderBy(buoi => buoi.ClassGroup?.Code)
            .ThenBy(buoi => buoi.StartPeriod)
            .ToList();
    }

    private static bool CoDuPhuongAnHocBu(
        IEnumerable<ScheduleSlot> cacBuoiHoc,
        EmergencyEvent suKien,
        IEnumerable<MakeupProposal> cacDeXuat)
    {
        var maLop = suKien.AffectedClasses.Select(l => l.ClassGroupId).ToList();
        var maBuoiAnhHuong = TimCacBuoiBiAnhHuong(cacBuoiHoc, suKien, maLop).Select(b => b.Id).ToHashSet();
        var maBuoiDaChon = cacDeXuat.Select(dx => dx.AffectedSlotId).ToList();
        return maBuoiAnhHuong.Count > 0 && maBuoiAnhHuong.Count == maBuoiDaChon.Count &&
            maBuoiAnhHuong.SetEquals(maBuoiDaChon);
    }

    /// <summary>
    /// 4.4–4.6: Tự động tìm phương án học bù (ưu tiên ngày thường trước, mở rộng sang Thứ Bảy khi được phép - BR08..BR10).
    /// </summary>
    public async Task<KetQuaDeXuatHocBu> TimPhuongAnHocBuAsync(
        int maSuKien,
        int soPhuongAnToiDaMoiBuoi = 5,
        bool choPhepHocTruoc = false)
    {
        var ketQua = new KetQuaDeXuatHocBu();
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();

        var suKien = await csdl.EmergencyEvents
            .Include(sk => sk.AffectedClasses)
            .Include(sk => sk.Proposals)
            .FirstOrDefaultAsync(sk => sk.Id == maSuKien);

        if (suKien is null)
        {
            ketQua.LyDoKhongKhaThi.Add("Không tìm thấy sự kiện đột xuất.");
            return ketQua;
        }
        if (suKien.Status is EventStatus.PendingApproval or EventStatus.Approved)
        {
            ketQua.LyDoKhongKhaThi.Add("Sự kiện đang chờ duyệt hoặc đã phê duyệt học bù, không thể tìm lại phương án.");
            return ketQua;
        }

        var lichChinhThuc = await csdl.TimetableVersions
            .Include(pb => pb.Slots).ThenInclude(b => b.ClassGroup)
            .Include(pb => pb.Slots).ThenInclude(b => b.Subject)
            .Include(pb => pb.Slots).ThenInclude(b => b.Teacher)
            .Include(pb => pb.Slots).ThenInclude(b => b.Room)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == suKien.AcademicTermId && pb.Status == TimetableStatus.Published);

        if (lichChinhThuc is null)
        {
            ketQua.LyDoKhongKhaThi.Add("Chưa có thời khóa biểu chính thức.");
            return ketQua;
        }

        var deXuatCu = suKien.Proposals.Where(dx => dx.Status != ProposalStatus.Approved).ToList();
        if (deXuatCu.Count > 0)
            csdl.MakeupProposals.RemoveRange(deXuatCu);

        var danhSachMaLop = suKien.AffectedClasses.Select(l => l.ClassGroupId).ToList();
        var cacBuoiBiAnhHuong = TimCacBuoiBiAnhHuong(lichChinhThuc.Slots, suKien, danhSachMaLop);
        if (cacBuoiBiAnhHuong.Count == 0)
        {
            ketQua.LyDoKhongKhaThi.Add("Sự kiện này không làm ảnh hưởng tiết học nào trong TKB hiện hành.");
            return ketQua;
        }

        var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(suKien.AcademicTermId);
        var cauHinh = boiCanh.CauHinhLich;
        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cauHinh.AllowedRegularDays);
        int tongTietTrongNgay = cauHinh.MorningPeriods + cauHinh.AfternoonPeriods;

        var tapMaBuoiSeHoan = cacBuoiBiAnhHuong.Select(b => b.Id).ToHashSet();
        var cacBuoiDangHieuLuc = lichChinhThuc.Slots
            .Where(b => b.Status != SlotStatus.CancelledByEvent && !tapMaBuoiSeHoan.Contains(b.Id)).ToList();
        var cacBuoiAoDaDatTruoc = new List<ScheduleSlot>();

        int maxTuan = Math.Max(1, boiCanh.NamHoc.TotalWeeks);
        var cacTuanTimKiem = (choPhepHocTruoc
                ? new[] { suKien.WeekNumber - 1, suKien.WeekNumber, suKien.WeekNumber + 1, suKien.WeekNumber + 2 }
                : new[] { suKien.WeekNumber, suKien.WeekNumber + 1, suKien.WeekNumber + 2 })
            .Where(tuan => tuan >= 1 && tuan <= maxTuan)
            .Distinct()
            .ToList();

        var ngayHomNay = DateTime.Today;
        bool suKienTuongLai = suKien.EventDate.Date >= ngayHomNay;

        foreach (var buoiBiAnhHuong in cacBuoiBiAnhHuong)
        {
            var danhSachUngVien = new List<(int SoTuan, int Thu, int TietBatDau, int MaPhong, bool LaThuBay, int DiemPhat, string GhiChu)>();
            var cacBuoiHienCo = cacBuoiDangHieuLuc.Concat(cacBuoiAoDaDatTruoc).ToList();

            var cacThuTimKiem = new List<int>(cacThuChinhKhoa);
            if (cauHinh.AllowSaturdayMakeup && !cacThuTimKiem.Contains(7))
                cacThuTimKiem.Add(7);
            if (cauHinh.AllowSunday && !cacThuTimKiem.Contains(8))
                cacThuTimKiem.Add(8);

            foreach (int soTuan in cacTuanTimKiem)
            {
                var cacBuoiTrongTuan = cacBuoiHienCo.Where(b => b.WeekNumber == soTuan).ToList();

                foreach (int thu in cacThuTimKiem)
                {
                    bool laThuBay = thu == 7 && !cacThuChinhKhoa.Contains(7);
                    bool laChuNhat = thu == 8 && !cacThuChinhKhoa.Contains(8);
                    var ngayUngVien = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(boiCanh.NamHoc.StartDate, soTuan, thu);
                    if (suKienTuongLai && ngayUngVien < ngayHomNay)
                        continue;

                    for (int tietBatDau = 1; tietBatDau + buoiBiAnhHuong.PeriodCount - 1 <= tongTietTrongNgay; tietBatDau++)
                    {
                        if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(tietBatDau, buoiBiAnhHuong.PeriodCount, cauHinh.MorningPeriods, cauHinh.AfternoonPeriods))
                            continue;

                        if (!choPhepHocTruoc)
                        {
                            bool truocHoacTrungBuoiGoc =
                                soTuan < buoiBiAnhHuong.WeekNumber ||
                                (soTuan == buoiBiAnhHuong.WeekNumber &&
                                 (thu < buoiBiAnhHuong.DayOfWeek ||
                                  (thu == buoiBiAnhHuong.DayOfWeek && tietBatDau < buoiBiAnhHuong.StartPeriod + buoiBiAnhHuong.PeriodCount)));
                            if (truocHoacTrungBuoiGoc)
                                continue;
                        }

                        if (soTuan == suKien.WeekNumber && thu == suKien.DayOfWeek &&
                            BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(tietBatDau, buoiBiAnhHuong.PeriodCount, suKien.StartPeriod, suKien.EndPeriod - suKien.StartPeriod + 1))
                            continue;

                        foreach (var phong in boiCanh.DanhMucPhongHoc.Values.OrderBy(p => p.Capacity))
                        {
                            var buoiThuNghiem = new ScheduleSlot
                            {
                                Id = buoiBiAnhHuong.Id,
                                TeachingAssignmentId = buoiBiAnhHuong.TeachingAssignmentId,
                                LessonId = buoiBiAnhHuong.LessonId,
                                ClassGroupId = buoiBiAnhHuong.ClassGroupId,
                                SubjectId = buoiBiAnhHuong.SubjectId,
                                TeacherId = buoiBiAnhHuong.TeacherId,
                                SecondProctorId = buoiBiAnhHuong.SecondProctorId,
                                IsExam = buoiBiAnhHuong.IsExam,
                                RoomId = phong.Id,
                                WeekNumber = soTuan,
                                DayOfWeek = thu,
                                SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDau, cauHinh.MorningPeriods),
                                StartPeriod = tietBatDau,
                                PeriodCount = buoiBiAnhHuong.PeriodCount,
                                IsMakeup = true,
                                Status = SlotStatus.Active
                            };

                            var baoCao = _boKiemTraXungDot.KiemTraMotBuoiHoc(buoiThuNghiem, cacBuoiTrongTuan, boiCanh, laLichHocBu: true);
                            if (!baoCao.CoXungDotCung)
                                DichVuDoiLichVaMuonPhong.KiemTraGianCachCaThi(buoiThuNghiem, cacBuoiHienCo, boiCanh, baoCao);
                            if (baoCao.CoXungDotCung) continue;

                            int diemPhatKhoangCachTuan = Math.Abs(soTuan - suKien.WeekNumber) * 40;
                            int diemPhatCuoiTuan = laChuNhat ? 800 : (laThuBay ? 500 : 0);
                            int diemPhatTong = diemPhatKhoangCachTuan
                                             + diemPhatCuoiTuan
                                             + (phong.Id == buoiBiAnhHuong.RoomId ? 0 : 15)
                                             + tietBatDau;

                            var ghiChu = laChuNhat
                                ? $"Đề xuất học bù Chủ nhật Tuần {soTuan}"
                                : (laThuBay
                                    ? $"Đề xuất học bù Thứ Bảy Tuần {soTuan} (ngày thường hết khung giờ hoặc dự phòng)"
                                    : $"Đề xuất ngày thường Tuần {soTuan} (không xáo trộn lịch hiện hành)");
                            danhSachUngVien.Add((soTuan, thu, tietBatDau, phong.Id, laThuBay || laChuNhat, diemPhatTong, ghiChu));
                        }
                    }
                }
            }

            var phuongAnNgayThuong = danhSachUngVien.Where(u => !u.LaThuBay).OrderBy(u => u.DiemPhat).Take(soPhuongAnToiDaMoiBuoi).ToList();
            var phuongAnThuBay = danhSachUngVien.Where(u => u.LaThuBay).OrderBy(u => u.DiemPhat).Take(soPhuongAnToiDaMoiBuoi).ToList();
            var danhSachChot = phuongAnNgayThuong.Count > 0 ? phuongAnNgayThuong : phuongAnThuBay;

            if (danhSachChot.Count == 0)
            {
                var maLop = buoiBiAnhHuong.ClassGroup?.Code ?? $"Lớp#{buoiBiAnhHuong.ClassGroupId}";
                var tenMon = buoiBiAnhHuong.Subject?.Name ?? $"Môn#{buoiBiAnhHuong.SubjectId}";
                var goiYThuBay = cauHinh.AllowSaturdayMakeup
                    ? "kể cả Thứ Bảy"
                    : "và nhà trường chưa bật cho phép học bù Thứ Bảy";
                ketQua.LyDoKhongKhaThi.Add(
                    $"Không tìm thấy phương án học bù hợp lệ cho {maLop} - {tenMon} ({buoiBiAnhHuong.PeriodCount} tiết) quanh Tuần {suKien.WeekNumber} ({goiYThuBay}). Hệ thống không tự tạo lịch vi phạm ràng buộc cứng."
                );
                continue;
            }

            bool daChonPhuongAnDau = false;
            foreach (var phuongAn in danhSachChot)
            {
                var deXuatMoi = new MakeupProposal
                {
                    EmergencyEventId = suKien.Id,
                    AffectedSlotId = buoiBiAnhHuong.Id,
                    ProposedWeekNumber = phuongAn.SoTuan,
                    ProposedDayOfWeek = phuongAn.Thu,
                    ProposedSessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(phuongAn.TietBatDau, cauHinh.MorningPeriods),
                    ProposedStartPeriod = phuongAn.TietBatDau,
                    PeriodCount = buoiBiAnhHuong.PeriodCount,
                    ProposedRoomId = phuongAn.MaPhong,
                    IsSaturday = phuongAn.LaThuBay,
                    Score = phuongAn.DiemPhat,
                    Status = !daChonPhuongAnDau ? ProposalStatus.Selected : ProposalStatus.Proposed,
                    Notes = phuongAn.GhiChu
                };

                if (!daChonPhuongAnDau)
                {
                    daChonPhuongAnDau = true;
                    cacBuoiAoDaDatTruoc.Add(new ScheduleSlot
                    {
                        Id = buoiBiAnhHuong.Id,
                        TeachingAssignmentId = buoiBiAnhHuong.TeachingAssignmentId,
                        LessonId = buoiBiAnhHuong.LessonId,
                        ClassGroupId = buoiBiAnhHuong.ClassGroupId,
                        SubjectId = buoiBiAnhHuong.SubjectId,
                        TeacherId = buoiBiAnhHuong.TeacherId,
                        SecondProctorId = buoiBiAnhHuong.SecondProctorId,
                        IsExam = buoiBiAnhHuong.IsExam,
                        RoomId = phuongAn.MaPhong,
                        WeekNumber = phuongAn.SoTuan,
                        DayOfWeek = phuongAn.Thu,
                        SessionBlock = deXuatMoi.ProposedSessionBlock,
                        StartPeriod = phuongAn.TietBatDau,
                        PeriodCount = buoiBiAnhHuong.PeriodCount,
                        IsMakeup = true,
                        Status = SlotStatus.Active
                    });
                }

                csdl.MakeupProposals.Add(deXuatMoi);
                ketQua.DanhSachDeXuat.Add(deXuatMoi);
            }
        }

        if (ketQua.DanhSachDeXuat.Count > 0)
            suKien.Status = EventStatus.MakeupProposed;

        await csdl.SaveChangesAsync();
        ketQua.ThanhCong = ketQua.DanhSachDeXuat.Count > 0 && ketQua.LyDoKhongKhaThi.Count == 0;
        return ketQua;
    }

    public async Task<KetQuaXuLy> ChonPhuongAnHocBuAsync(int maDeXuat)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var deXuatMucTieu = await csdl.MakeupProposals.FindAsync(maDeXuat);
        if (deXuatMucTieu is null) return KetQuaXuLy.Loi("Không tìm thấy phương án đề xuất.");
        var suKien = await csdl.EmergencyEvents.AsNoTracking().FirstOrDefaultAsync(e => e.Id == deXuatMucTieu.EmergencyEventId);
        if (suKien is null || suKien.Status is not (EventStatus.Recorded or EventStatus.MakeupProposed))
            return KetQuaXuLy.Loi("Chỉ được đổi phương án học bù khi sự kiện chưa trình duyệt hoặc chưa phê duyệt.");

        var cacDeXuatCungBuoi = await csdl.MakeupProposals
            .Where(dx => dx.EmergencyEventId == deXuatMucTieu.EmergencyEventId && dx.AffectedSlotId == deXuatMucTieu.AffectedSlotId)
            .ToListAsync();

        foreach (var deXuat in cacDeXuatCungBuoi)
            deXuat.Status = deXuat.Id == maDeXuat ? ProposalStatus.Selected : ProposalStatus.Proposed;

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã chọn phương án học bù.");
    }

    public async Task<KetQuaXuLy> TrinhDuyetHocBuAsync(int maSuKien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var suKien = await csdl.EmergencyEvents.Include(sk => sk.Proposals).Include(sk => sk.AffectedClasses)
            .FirstOrDefaultAsync(sk => sk.Id == maSuKien);
        if (suKien is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện.");
        if (suKien.Status is not (EventStatus.Recorded or EventStatus.MakeupProposed))
            return KetQuaXuLy.Loi("Sự kiện không ở trạng thái có thể trình duyệt.");
        var cacDeXuatDuocChon = suKien.Proposals.Where(dx => dx.Status == ProposalStatus.Selected).ToList();
        if (cacDeXuatDuocChon.Count == 0)
            return KetQuaXuLy.Loi("Chưa có phương án học bù nào được chọn để trình duyệt.");
        var lichChinhThuc = await csdl.TimetableVersions.AsNoTracking().Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == suKien.AcademicTermId && pb.Status == TimetableStatus.Published);
        if (lichChinhThuc is null || !CoDuPhuongAnHocBu(lichChinhThuc.Slots, suKien, cacDeXuatDuocChon))
            return KetQuaXuLy.Loi("Cần chọn đúng một phương án học bù cho mỗi ca bị ảnh hưởng trong thời khóa biểu hiện hành trước khi trình duyệt.");

        suKien.Status = EventStatus.PendingApproval;
        foreach (var deXuat in cacDeXuatDuocChon)
            deXuat.Status = ProposalStatus.PendingApproval;

        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = "Có phương án học bù chờ phê duyệt",
            Message = $"Sự kiện '{suKien.Title}' ({suKien.EventDate:dd/MM/yyyy}) đã chọn phương án học bù và trình Lãnh đạo Phòng QLĐT phê duyệt.",
            TargetRole = UserRole.LanhDao,
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã trình phương án học bù chờ phê duyệt.");
    }

    public async Task<KetQuaXuLy> PheDuyetVaApDungHocBuAsync(int maSuKien, int maNguoiPheDuyet)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await csdl.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={$"BaiTapLon:SuKien:{maSuKien}"}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51006, N'Sự kiện đang được phê duyệt.', 1;");
        var nguoiPheDuyet = await csdl.Users.FindAsync(maNguoiPheDuyet);
        if (nguoiPheDuyet is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiPheDuyet.Role))
            return KetQuaXuLy.Loi("Từ chối thao tác: Chỉ Lãnh đạo Phòng QLĐT hoặc Quản trị viên mới có quyền phê duyệt học bù (BR11).");

        var suKien = await csdl.EmergencyEvents
            .Include(sk => sk.AffectedClasses)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.ProposedRoom)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.AffectedSlot).ThenInclude(b => b!.ClassGroup)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.AffectedSlot).ThenInclude(b => b!.Subject)
            .Include(sk => sk.Proposals).ThenInclude(dx => dx.AffectedSlot).ThenInclude(b => b!.Teacher)
            .FirstOrDefaultAsync(sk => sk.Id == maSuKien);

        if (suKien is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện đột xuất.");
        if (suKien.Status == EventStatus.Approved) return KetQuaXuLy.Loi("Sự kiện đã được phê duyệt.");

        var cacDeXuatDuocChon = suKien.Proposals
            .Where(dx => dx.Status == ProposalStatus.Selected || dx.Status == ProposalStatus.PendingApproval)
            .ToList();
        if (cacDeXuatDuocChon.Count == 0)
            return KetQuaXuLy.Loi("Không có phương án học bù nào được chọn.");

        await DieuChinhLich.KhoaNamCongBoAsync(csdl, suKien.AcademicTermId);
        var lichChinhThuc = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == suKien.AcademicTermId && pb.Status == TimetableStatus.Published);
        if (lichChinhThuc is null)
            return KetQuaXuLy.Loi("Không tìm thấy thời khóa biểu chính thức.");
        await DieuChinhLich.KhoaPhienBan(csdl, lichChinhThuc.Id);
        if (cacDeXuatDuocChon.Any(dx => dx.AffectedSlot is null || dx.AffectedSlot.TimetableVersionId != lichChinhThuc.Id ||
            dx.AffectedSlot.Status == SlotStatus.CancelledByEvent || dx.AffectedSlot.IsLocked))
            return KetQuaXuLy.Loi("Lịch gốc đã thay đổi hoặc có ca bị khóa. Hãy lập lại phương án học bù.");
        if (!CoDuPhuongAnHocBu(lichChinhThuc.Slots, suKien, cacDeXuatDuocChon))
            return KetQuaXuLy.Loi("Cần chọn đúng một phương án học bù cho mỗi ca bị ảnh hưởng trong thời khóa biểu hiện hành trước khi phê duyệt.");

        var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(suKien.AcademicTermId);
        var tapMaBuoiSeHoan = cacDeXuatDuocChon.Select(dx => dx.AffectedSlotId).ToHashSet();
        var danhSachBuoiNen = lichChinhThuc.Slots
            .Where(b => b.Status != SlotStatus.CancelledByEvent && !tapMaBuoiSeHoan.Contains(b.Id))
            .ToList();

        // Kiểm tra lại xung đột trước khi chính thức áp dụng (BR10)
        foreach (var deXuat in cacDeXuatDuocChon)
        {
            var buoiGoc = deXuat.AffectedSlot!;
            var buoiBuThuNghiem = new ScheduleSlot
            {
                Id = buoiGoc.Id,
                TeachingAssignmentId = buoiGoc.TeachingAssignmentId,
                LessonId = buoiGoc.LessonId,
                ClassGroupId = buoiGoc.ClassGroupId,
                SubjectId = buoiGoc.SubjectId,
                TeacherId = buoiGoc.TeacherId,
                SecondProctorId = buoiGoc.SecondProctorId,
                IsExam = buoiGoc.IsExam,
                RoomId = deXuat.ProposedRoomId,
                WeekNumber = deXuat.ProposedWeekNumber,
                DayOfWeek = deXuat.ProposedDayOfWeek,
                SessionBlock = deXuat.ProposedSessionBlock,
                StartPeriod = deXuat.ProposedStartPeriod,
                PeriodCount = deXuat.PeriodCount,
                IsMakeup = true,
                Status = SlotStatus.Active
            };

            var cacBuoiCungTuan = danhSachBuoiNen.Where(b => b.WeekNumber == buoiBuThuNghiem.WeekNumber).ToList();
            var baoCao = _boKiemTraXungDot.KiemTraMotBuoiHoc(buoiBuThuNghiem, cacBuoiCungTuan, boiCanh, laLichHocBu: true);
            if (!baoCao.CoXungDotCung)
                DichVuDoiLichVaMuonPhong.KiemTraGianCachCaThi(buoiBuThuNghiem, danhSachBuoiNen, boiCanh, baoCao);
            if (baoCao.CoXungDotCung)
            {
                var chiTietLoi = string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
                return KetQuaXuLy.Loi("Không thể phê duyệt do phát hiện xung đột (BR10): " + chiTietLoi);
            }
            danhSachBuoiNen.Add(buoiBuThuNghiem);
        }

        // Cập nhật trạng thái buổi gốc -> Hoãn do sự kiện, thêm buổi học bù, ghi lưu vết & thông báo
        var (revision, copiedSlots) = await DieuChinhLich.TaoBanDieuChinhAsync(csdl, lichChinhThuc, maNguoiPheDuyet, $"Điều chỉnh học bù sự kiện #{suKien.Id}");
        foreach (var deXuat in cacDeXuatDuocChon)
        {
            var buoiGoc = copiedSlots[deXuat.AffectedSlotId];
            var trangThaiCuJson = JsonSerializer.Serialize(new
            {
                buoiGoc.Id,
                buoiGoc.WeekNumber,
                buoiGoc.DayOfWeek,
                buoiGoc.StartPeriod,
                buoiGoc.PeriodCount,
                buoiGoc.RoomId,
                TrangThai = buoiGoc.Status.ToLabel()
            });

            buoiGoc.Status = SlotStatus.CancelledByEvent;
            buoiGoc.EmergencyEventId = suKien.Id;
            buoiGoc.Revision++;

            var buoiHocBuMoi = new ScheduleSlot
            {
                TimetableVersionId = revision.Id,
                TeachingAssignmentId = buoiGoc.TeachingAssignmentId,
                LessonId = buoiGoc.LessonId,
                ClassGroupId = buoiGoc.ClassGroupId,
                SubjectId = buoiGoc.SubjectId,
                TeacherId = buoiGoc.TeacherId,
                SecondProctorId = buoiGoc.SecondProctorId,
                IsExam = buoiGoc.IsExam,
                RoomId = deXuat.ProposedRoomId,
                WeekNumber = deXuat.ProposedWeekNumber,
                DayOfWeek = deXuat.ProposedDayOfWeek,
                SessionBlock = deXuat.ProposedSessionBlock,
                StartPeriod = deXuat.ProposedStartPeriod,
                PeriodCount = deXuat.PeriodCount,
                IsMakeup = true,
                ReplacedSlotId = buoiGoc.Id,
                EmergencyEventId = suKien.Id,
                SpecificDate = DieuChinhLich.Ngay(boiCanh.NamHoc, deXuat.ProposedWeekNumber, deXuat.ProposedDayOfWeek),
                Status = SlotStatus.MakeupApproved,
                Notes = $"{(buoiGoc.IsExam ? "Thi bù" : "Học bù")} ngày {suKien.EventDate:dd/MM} (Tuần {buoiGoc.WeekNumber} {HienThiNhanTiengViet.LayTenThu(buoiGoc.DayOfWeek)})"
            };

            csdl.ScheduleSlots.Add(buoiHocBuMoi);
            deXuat.Status = ProposalStatus.Approved;

            csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = suKien.AcademicTermId,
                EntityType = nameof(ScheduleSlot),
                EntityId = buoiGoc.Id,
                ActionType = "ApproveMakeupSchedule",
                OldValueJson = trangThaiCuJson,
                NewValueJson = JsonSerializer.Serialize(new
                {
                    TuanBu = buoiHocBuMoi.WeekNumber,
                    ThuBu = buoiHocBuMoi.DayOfWeek,
                    TietBatDauBu = buoiHocBuMoi.StartPeriod,
                    buoiHocBuMoi.PeriodCount,
                    buoiHocBuMoi.RoomId,
                    MaPhong = deXuat.ProposedRoom?.Code,
                    MaBuoiGoc = buoiGoc.Id,
                    TenSuKien = suKien.Title
                }),
                Reason = $"Duyệt lịch học bù cho sự kiện '{suKien.Title}': {suKien.Reason}",
                PerformedByUserId = suKien.CreatedByUserId,
                PerformedByName = "Phòng đào tạo",
                ApprovedByUserId = nguoiPheDuyet.Id,
                ApprovedByName = nguoiPheDuyet.FullName,
                Timestamp = DateTime.UtcNow
            });

            string loaiLichBu = buoiGoc.IsExam ? "thi bù" : "học bù";
            int soTietSang = boiCanh.CauHinhLich.MorningPeriods;
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = $"Thông báo lịch {loaiLichBu} lớp {deXuat.AffectedSlot?.ClassGroup?.Code}",
                Message = $"Do sự kiện '{suKien.Title}', môn {deXuat.AffectedSlot?.Subject?.Name} (Tuần {buoiGoc.WeekNumber} {HienThiNhanTiengViet.LayTenThu(buoiGoc.DayOfWeek)}, {CauHinhKhungGio.LayNhanKhoangTiet(buoiGoc.StartPeriod, buoiGoc.PeriodCount, soTietSang)}, phòng {buoiGoc.Room?.Code}) được chuyển sang {loaiLichBu} vào Tuần {deXuat.ProposedWeekNumber} {HienThiNhanTiengViet.LayTenThu(deXuat.ProposedDayOfWeek)}, {CauHinhKhungGio.LayNhanKhoangTiet(deXuat.ProposedStartPeriod, deXuat.PeriodCount, soTietSang)}, phòng {deXuat.ProposedRoom?.Code}.",
                TargetClassGroupId = buoiGoc.ClassGroupId,
                RequiresConfirmation = true,
                CreatedAt = DateTime.UtcNow
            });
            var maGvNhanThongBao = new List<int> { buoiGoc.TeacherId };
            if (buoiGoc.IsExam && buoiGoc.SecondProctorId.HasValue)
                maGvNhanThongBao.Add(buoiGoc.SecondProctorId.Value);
            var danhSachTkGv = await csdl.Users.AsNoTracking()
                .Where(u => u.TeacherId.HasValue && maGvNhanThongBao.Contains(u.TeacherId.Value)).ToListAsync();
            foreach (var tkGv in danhSachTkGv)
            {
                csdl.SystemNotifications.Add(new SystemNotification
                {
                    Title = $"Lịch {(buoiGoc.IsExam ? "coi thi bù" : "dạy bù")}: {deXuat.AffectedSlot?.ClassGroup?.Code} - {deXuat.AffectedSlot?.Subject?.ShortCode}",
                    Message = $"Do sự kiện '{suKien.Title}', ca {(buoiGoc.IsExam ? "thi" : "dạy")} Tuần {buoiGoc.WeekNumber} {HienThiNhanTiengViet.LayTenThu(buoiGoc.DayOfWeek)} chuyển sang {loaiLichBu} Tuần {deXuat.ProposedWeekNumber} {HienThiNhanTiengViet.LayTenThu(deXuat.ProposedDayOfWeek)} ({CauHinhKhungGio.LayNhanKhoangTiet(deXuat.ProposedStartPeriod, deXuat.PeriodCount, soTietSang)}), phòng {deXuat.ProposedRoom?.Code}.",
                    TargetUserId = tkGv.Id,
                    RequiresConfirmation = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        foreach (var deXuatConLai in suKien.Proposals.Where(dx => dx.Status == ProposalStatus.Proposed))
            deXuatConLai.Status = ProposalStatus.Rejected;

        suKien.Status = EventStatus.Approved;
        await DieuChinhLich.CongBoBanDieuChinhDaDuyetAsync(csdl, lichChinhThuc, revision, maNguoiPheDuyet);
        await DichVuDoiLichVaMuonPhong.AnhXaPhieuChoSangBanMoiAsync(csdl, lichChinhThuc.Id, revision.Id, copiedSlots);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã phê duyệt {cacDeXuatDuocChon.Count} lịch học bù và công bố bản điều chỉnh #{revision.Id}.");
    }
}
