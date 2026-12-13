using BaiTapLon.Models;

namespace BaiTapLon.Services;

/// <summary>
/// Mô tả 1 lỗi vi phạm ràng buộc cứng (kèm mã quy tắc BR01..BR10).
/// </summary>
public record VanDeXungDot(string MaQuyTac, string MoTaChiTiet, int? MaBuoiHoc = null);

/// <summary>
/// Báo cáo tổng hợp kết quả kiểm tra ràng buộc cứng và điểm phạt ràng buộc mềm của thời khóa biểu.
/// </summary>
public class BaoCaoXungDot
{
    public List<VanDeXungDot> DanhSachXungDotCung { get; set; } = new();
    public bool CoXungDotCung => DanhSachXungDotCung.Count > 0;
    public int DiemPhatRangBuocMem { get; set; }
    public int SoTietTrong { get; set; }
    public double PhuongSaiTaiGiaoVien { get; set; }
}

/// <summary>
/// Tập hợp đầy đủ dữ liệu đầu vào (đã nạp vào bộ nhớ RAM) để thuật toán xếp lịch và kiểm tra xung đột chạy nhanh.
/// </summary>
public class BoiCanhXepLich
{
    public List<RoomClosure> RoomClosures { get; init; } = new();
    public bool PhongBiKhoa(int room, int week, int day, int period, int count)
    {
        var date = NamHoc.StartDate.Date.AddDays((week - 1) * 7 + day - 2);
        return RoomClosures.Any(x => x.RoomId == room && x.FromDate <= date && x.ToDate >= date
            && x.FromPeriod < period + count && x.ToPeriod >= period);
    }
    public required AcademicTerm NamHoc { get; init; }
    public required ScheduleConfig CauHinhLich { get; init; }
    public required Dictionary<int, ClassGroup> DanhMucLop { get; init; }
    public required Dictionary<int, Teacher> DanhMucGiaoVien { get; init; }
    public required Dictionary<int, Subject> DanhMucMonHoc { get; init; }
    public required Dictionary<int, Room> DanhMucPhongHoc { get; init; }
    public required List<TeacherUnavailability> DanhSachLichBan { get; init; }
    public required List<TeachingAssignment> DanhSachPhanCong { get; init; }
    public required List<AnnualCalendarEvent> DanhSachSuKienNam { get; init; }
}

/// <summary>
/// Bộ kiểm tra xung đột dùng chung cho cả Xếp lịch tự động, Sửa lịch thủ công và Đề xuất học bù (BR01–BR10, BR13–BR15).
/// </summary>
public class BoKiemTraXungDotLich
{
    /// <summary>Kiểm tra một lịch bận giáo viên có trùng với buổi học theo ngày cụ thể (nếu có) hoặc thứ lặp hằng tuần hay không.</summary>
    public static bool KhopLichBan(TeacherUnavailability lb, AcademicTerm namHoc, int soTuan, int thu, int tietBatDau, int soTiet)
    {
        if (lb.SpecificDate.HasValue)
        {
            var ngayBuoi = namHoc.StartDate.Date.AddDays((soTuan - 1) * 7 + (thu - 2));
            if (ngayBuoi != lb.SpecificDate.Value.Date) return false;
        }
        else if (lb.DayOfWeek != thu)
        {
            return false;
        }
        return KiemTraTrungKhoangTiet(tietBatDau, soTiet, lb.StartPeriod, lb.EndPeriod - lb.StartPeriod + 1);
    }

    /// <summary>Kiểm tra 2 khoảng tiết trong cùng một ngày có giao nhau hay không.</summary>
    public static bool KiemTraTrungKhoangTiet(int tietBatDauA, int soTietA, int tietBatDauB, int soTietB)
    {
        int tietKetThucA = tietBatDauA + soTietA - 1;
        int tietKetThucB = tietBatDauB + soTietB - 1;
        return tietBatDauA <= tietKetThucB && tietBatDauB <= tietKetThucA;
    }

    /// <summary>Kiểm tra buổi học nằm trọn trong buổi Sáng hoặc buổi Chiều (không vắt ngang trưa).</summary>
    public static bool KiemTraCungBuoiHoc(int tietBatDau, int soTiet, int soTietSang, int soTietChieu)
    {
        int tietKetThuc = tietBatDau + soTiet - 1;
        int tongTietTrongNgay = soTietSang + soTietChieu;
        if (tietBatDau < 1 || tietKetThuc > tongTietTrongNgay || soTiet <= 0) return false;
        if (tietBatDau <= soTietSang && tietKetThuc > soTietSang) return false;
        return true;
    }

    /// <summary>Kiểm tra khung giờ (Tuần, Thứ, Tiết) có rơi vào khoảng ngày nghỉ lễ / Tết / nghỉ hè toàn trường không.</summary>
    public static bool KiemTraBiChanBoiLichNghi(
        int soTuan,
        int thuTrongTuan,
        int tietBatDau,
        int soTiet,
        BoiCanhXepLich boiCanh,
        out string? tenSuKienChan)
    {
        var suKienNghi = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(
            boiCanh.DanhSachSuKienNam, boiCanh.NamHoc.StartDate, soTuan, thuTrongTuan);
        tenSuKienChan = suKienNghi?.Title;
        return suKienNghi is not null;
    }

    /// <summary>
    /// Kiểm tra hợp lệ cho 1 buổi học ứng viên so với toàn bộ danh sách buổi học hiện có.
    /// </summary>
    public BaoCaoXungDot KiemTraMotBuoiHoc(
        ScheduleSlot buoiUngVien,
        IEnumerable<ScheduleSlot> danhSachBuoiHienCo,
        BoiCanhXepLich boiCanh,
        bool laLichHocBu = false)
    {
        var baoCao = new BaoCaoXungDot();
        var cauHinh = boiCanh.CauHinhLich;

        if (boiCanh.PhongBiKhoa(buoiUngVien.RoomId, buoiUngVien.WeekNumber, buoiUngVien.DayOfWeek, buoiUngVien.StartPeriod, buoiUngVien.PeriodCount))
            baoCao.DanhSachXungDotCung.Add(new("BR03", "Phòng đã khóa trong khoảng tiết này.", buoiUngVien.Id));

        // BR07: Kiểm tra phạm vi tuần, buổi sáng/chiều, lịch nghỉ và khung ngày cho phép
        if (buoiUngVien.WeekNumber < 1 || buoiUngVien.WeekNumber > Math.Max(52, boiCanh.NamHoc.TotalWeeks))
        {
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR07", $"Tuần {buoiUngVien.WeekNumber} nằm ngoài phạm vi năm học.", buoiUngVien.Id));
        }

        if (!KiemTraCungBuoiHoc(buoiUngVien.StartPeriod, buoiUngVien.PeriodCount, cauHinh.MorningPeriods, cauHinh.AfternoonPeriods))
        {
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                "BR07",
                $"Tiết học ({buoiUngVien.StartPeriod}..{buoiUngVien.StartPeriod + buoiUngVien.PeriodCount - 1}) không hợp lệ hoặc vắt ngang giữa buổi sáng và chiều.",
                buoiUngVien.Id
            ));
        }

        if (KiemTraBiChanBoiLichNghi(buoiUngVien.WeekNumber, buoiUngVien.DayOfWeek, buoiUngVien.StartPeriod, buoiUngVien.PeriodCount, boiCanh, out var tenNgayNghi))
        {
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                "BR07",
                $"Tuần {buoiUngVien.WeekNumber} ({HienThiNhanTiengViet.LayTenThu(buoiUngVien.DayOfWeek)}) trùng lịch nghỉ/sự kiện toàn trường: {tenNgayNghi}.",
                buoiUngVien.Id
            ));
        }

        if (buoiUngVien.DayOfWeek == 8 && !cauHinh.AllowSunday)
        {
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR07", "Không được phép xếp lịch vào Chủ nhật.", buoiUngVien.Id));
        }
        else if (buoiUngVien.DayOfWeek == 7)
        {
            if (!laLichHocBu && !buoiUngVien.IsExam)
            {
                var ngayChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cauHinh.AllowedRegularDays);
                if (!ngayChinhKhoa.Contains(7))
                    baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR07", "Thứ Bảy không nằm trong khung ngày học chính khóa.", buoiUngVien.Id));
            }
            else if (laLichHocBu)
            {
                if (!cauHinh.AllowSaturdayMakeup)
                {
                    baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR09", "Cấu hình năm học không cho phép học bù vào Thứ Bảy.", buoiUngVien.Id));
                }
                else
                {
                    bool laBuoiSang = buoiUngVien.StartPeriod <= cauHinh.MorningPeriods;
                    var caChoPhepThuBay = cauHinh.SaturdayAllowedSessions;
                    if (laBuoiSang && !caChoPhepThuBay.Contains("Sang", StringComparison.OrdinalIgnoreCase))
                        baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR09", "Thứ Bảy chỉ cho phép học bù buổi chiều.", buoiUngVien.Id));
                    if (!laBuoiSang && !caChoPhepThuBay.Contains("Chieu", StringComparison.OrdinalIgnoreCase))
                        baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR09", "Thứ Bảy chỉ cho phép học bù buổi sáng.", buoiUngVien.Id));
                }
            }
        }
        else
        {
            var ngayChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cauHinh.AllowedRegularDays);
            if (!ngayChinhKhoa.Contains(buoiUngVien.DayOfWeek))
            {
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR07", $"{HienThiNhanTiengViet.LayTenThu(buoiUngVien.DayOfWeek)} không nằm trong khung ngày học cho phép.", buoiUngVien.Id));
            }
        }

        // BR05: Sức chứa phòng học (số học viên có thể chứa) & loại phòng
        if (!boiCanh.DanhMucPhongHoc.TryGetValue(buoiUngVien.RoomId, out var phongHoc))
        {
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR03", "Phòng học không tồn tại.", buoiUngVien.Id));
        }
        else
        {
            if (!phongHoc.IsAvailable)
            {
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR03", $"Phòng {phongHoc.Code} đang ở trạng thái bảo trì/không sử dụng được.", buoiUngVien.Id));
            }

            int sucChuaYeuCau = 0;
            if (boiCanh.DanhMucLop.TryGetValue(buoiUngVien.ClassGroupId, out var lopHoc))
                sucChuaYeuCau = lopHoc.StudentCount;

            var phanCong = buoiUngVien.TeachingAssignmentId.HasValue
                ? boiCanh.DanhSachPhanCong.FirstOrDefault(pc => pc.Id == buoiUngVien.TeachingAssignmentId.Value)
                : null;
            if (phanCong is not null)
                sucChuaYeuCau = Math.Max(sucChuaYeuCau, phanCong.RequiredRoomCapacity);

            if (phongHoc.Capacity < sucChuaYeuCau)
            {
                var maLop = lopHoc?.Code ?? $"Lớp#{buoiUngVien.ClassGroupId}";
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                    "BR05",
                    $"Phòng {phongHoc.Code} (sức chứa {phongHoc.Capacity}) không đủ cho yêu cầu {sucChuaYeuCau} học viên của lớp {maLop}.",
                    buoiUngVien.Id
                ));
            }

            var loaiPhongYeuCau = phanCong?.RequiredRoomType
                ?? (boiCanh.DanhMucMonHoc.TryGetValue(buoiUngVien.SubjectId, out var monHoc) ? monHoc.DefaultRoomType : RoomType.LyThuyet);

            if (!buoiUngVien.IsExam && !DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(loaiPhongYeuCau, phongHoc.RoomType))
            {
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                    "BR05",
                    $"Phòng {phongHoc.Code} ({phongHoc.RoomType.ToLabel()}) không phù hợp yêu cầu '{loaiPhongYeuCau.ToLabel()}'.",
                    buoiUngVien.Id
                ));
            }
        }

        // BR06: Kiểm tra lịch bận giáo viên
        var lichBanTrung = boiCanh.DanhSachLichBan.FirstOrDefault(lb =>
            lb.TeacherId == buoiUngVien.TeacherId &&
            lb.IsApproved &&
            KhopLichBan(lb, boiCanh.NamHoc, buoiUngVien.WeekNumber, buoiUngVien.DayOfWeek, buoiUngVien.StartPeriod, buoiUngVien.PeriodCount));

        if (lichBanTrung is not null)
        {
            var tenGiaoVien = boiCanh.DanhMucGiaoVien.TryGetValue(buoiUngVien.TeacherId, out var gv) ? gv.FullName : $"GV#{buoiUngVien.TeacherId}";
            var moc = lichBanTrung.SpecificDate.HasValue
                ? $"ngày {lichBanTrung.SpecificDate.Value:dd/MM/yyyy}"
                : HienThiNhanTiengViet.LayTenThu(lichBanTrung.DayOfWeek);
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                "BR06",
                $"Giáo viên {tenGiaoVien} đã báo bận {moc} (tiết {lichBanTrung.StartPeriod}–{lichBanTrung.EndPeriod}): {lichBanTrung.Reason}.",
                buoiUngVien.Id
            ));
        }

        // BR01, BR02, BR03: Kiểm tra trùng lớp, trùng giáo viên, trùng phòng trong cùng Tuần - Thứ - Tiết
        foreach (var buoiKhac in danhSachBuoiHienCo)
        {
            if (ReferenceEquals(buoiKhac, buoiUngVien)) continue;
            if (buoiUngVien.Id != 0 && buoiKhac.Id == buoiUngVien.Id) continue;
            if (buoiKhac.Status == SlotStatus.CancelledByEvent) continue;
            if (buoiKhac.WeekNumber != buoiUngVien.WeekNumber || buoiKhac.DayOfWeek != buoiUngVien.DayOfWeek) continue;
            if (!KiemTraTrungKhoangTiet(buoiUngVien.StartPeriod, buoiUngVien.PeriodCount, buoiKhac.StartPeriod, buoiKhac.PeriodCount)) continue;

            if (buoiKhac.ClassGroupId == buoiUngVien.ClassGroupId)
            {
                var maLop = boiCanh.DanhMucLop.TryGetValue(buoiUngVien.ClassGroupId, out var lop) ? lop.Code : $"Lớp#{buoiUngVien.ClassGroupId}";
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                    "BR01",
                    $"Trùng lịch lớp {maLop} vào Tuần {buoiUngVien.WeekNumber}, {HienThiNhanTiengViet.LayTenThu(buoiUngVien.DayOfWeek)} tiết {buoiKhac.StartPeriod}–{buoiKhac.StartPeriod + buoiKhac.PeriodCount - 1}.",
                    buoiUngVien.Id
                ));
            }

            if (buoiKhac.TeacherId == buoiUngVien.TeacherId)
            {
                var tenGv = boiCanh.DanhMucGiaoVien.TryGetValue(buoiUngVien.TeacherId, out var gv) ? gv.FullName : $"GV#{buoiUngVien.TeacherId}";
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                    "BR02",
                    $"Trùng lịch giáo viên {tenGv} vào Tuần {buoiUngVien.WeekNumber}, {HienThiNhanTiengViet.LayTenThu(buoiUngVien.DayOfWeek)} tiết {buoiKhac.StartPeriod}–{buoiKhac.StartPeriod + buoiKhac.PeriodCount - 1}.",
                    buoiUngVien.Id
                ));
            }

            if (buoiKhac.RoomId == buoiUngVien.RoomId)
            {
                var maPhong = boiCanh.DanhMucPhongHoc.TryGetValue(buoiUngVien.RoomId, out var phong) ? phong.Code : $"Phòng#{buoiUngVien.RoomId}";
                baoCao.DanhSachXungDotCung.Add(new VanDeXungDot(
                    "BR03",
                    $"Trùng phòng {maPhong} vào Tuần {buoiUngVien.WeekNumber}, {HienThiNhanTiengViet.LayTenThu(buoiUngVien.DayOfWeek)} tiết {buoiKhac.StartPeriod}–{buoiKhac.StartPeriod + buoiKhac.PeriodCount - 1}.",
                    buoiUngVien.Id
                ));
            }
        }

        return baoCao;
    }

    /// <summary>
    /// Đánh giá toàn bộ một phiên bản thời khóa biểu (toàn bộ ràng buộc cứng BR01–BR07 + điểm phạt mềm).
    /// </summary>
    public BaoCaoXungDot DanhGiaToanBoThoiKhoaBieu(
        List<ScheduleSlot> danhSachBuoiHoc,
        BoiCanhXepLich boiCanh,
        bool kiemTraDuTongSoTiet = true)
    {
        var baoCaoTong = new BaoCaoXungDot();
        var cacBuoiDangHieuLuc = danhSachBuoiHoc.Where(buoi => buoi.Status != SlotStatus.CancelledByEvent).ToList();

        // Nhóm theo (Tuần, Thứ) giúp kiểm tra toàn bộ >2.500 buổi trong O(N) thay vì O(N^2)
        var buoiTheoTuanVaThu = cacBuoiDangHieuLuc
            .GroupBy(buoi => (buoi.WeekNumber, buoi.DayOfWeek))
            .ToDictionary(nhom => nhom.Key, nhom => nhom.ToList());

        foreach (var buoiHoc in cacBuoiDangHieuLuc)
        {
            var cacBuoiCungNgay = buoiTheoTuanVaThu[(buoiHoc.WeekNumber, buoiHoc.DayOfWeek)];
            var ketQuaBuoi = KiemTraMotBuoiHoc(buoiHoc, cacBuoiCungNgay, boiCanh, laLichHocBu: buoiHoc.IsMakeup);
            foreach (var vanDe in ketQuaBuoi.DanhSachXungDotCung)
            {
                if (!baoCaoTong.DanhSachXungDotCung.Any(x => x.MaQuyTac == vanDe.MaQuyTac && x.MoTaChiTiet == vanDe.MoTaChiTiet))
                    baoCaoTong.DanhSachXungDotCung.Add(vanDe);
            }
        }

        // BR04: Kiểm tra đủ tổng số tiết cả năm cho từng phân công (không tính tiết thi)
        if (kiemTraDuTongSoTiet && boiCanh.DanhSachPhanCong.Count > 0)
        {
            var tongTietDaXepTheoPhanCong = cacBuoiDangHieuLuc
                .Where(buoi => !buoi.IsExam && buoi.TeachingAssignmentId.HasValue)
                .GroupBy(buoi => buoi.TeachingAssignmentId!.Value)
                .ToDictionary(nhom => nhom.Key, nhom => nhom.Sum(buoi => buoi.PeriodCount));

            foreach (var phanCong in boiCanh.DanhSachPhanCong)
            {
                int soTietDaXep = tongTietDaXepTheoPhanCong.TryGetValue(phanCong.Id, out var tong) ? tong : 0;
                if (soTietDaXep != phanCong.TotalPeriods)
                {
                    var maLop = boiCanh.DanhMucLop.TryGetValue(phanCong.ClassGroupId, out var lop) ? lop.Code : $"Lớp#{phanCong.ClassGroupId}";
                    var tenMon = boiCanh.DanhMucMonHoc.TryGetValue(phanCong.SubjectId, out var mon) ? mon.Name : $"Môn#{phanCong.SubjectId}";
                    baoCaoTong.DanhSachXungDotCung.Add(new VanDeXungDot(
                        "BR04",
                        $"Phân công {maLop} - {tenMon}: đã xếp {soTietDaXep}/{phanCong.TotalPeriods} tiết cả năm."
                    ));
                }
            }
        }

        var (soTietTrong, phuongSaiGiaoVien, diemPhatMem) = TinhChiSoRangBuocMem(cacBuoiDangHieuLuc, boiCanh.CauHinhLich);
        baoCaoTong.SoTietTrong = soTietTrong;
        baoCaoTong.PhuongSaiTaiGiaoVien = phuongSaiGiaoVien;
        baoCaoTong.DiemPhatRangBuocMem = diemPhatMem;

        return baoCaoTong;
    }

    /// <summary>
    /// Tính điểm phạt ràng buộc mềm: tiết trống giữa ngày (BR13) và độ lệch tải giảng dạy (BR15).
    /// </summary>
    public static (int SoTietTrong, double PhuongSaiTaiGiaoVien, int DiemPhatMem) TinhChiSoRangBuocMem(
        List<ScheduleSlot> cacBuoiDangHieuLuc,
        ScheduleConfig cauHinh)
    {
        int tongSoTietTrong = 0;
        foreach (var nhomLopTheoNgay in cacBuoiDangHieuLuc.Where(b => !b.IsExam).GroupBy(b => (b.WeekNumber, b.ClassGroupId, b.DayOfWeek)))
        {
            var cacTietDaHoc = new SortedSet<int>();
            foreach (var buoi in nhomLopTheoNgay)
            {
                for (int tiet = buoi.StartPeriod; tiet < buoi.StartPeriod + buoi.PeriodCount; tiet++)
                    cacTietDaHoc.Add(tiet);
            }

            if (cacTietDaHoc.Count > 1)
            {
                int khoangBao = cacTietDaHoc.Max - cacTietDaHoc.Min + 1;
                tongSoTietTrong += khoangBao - cacTietDaHoc.Count;
            }
        }

        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cauHinh.AllowedRegularDays);
        double tongPhuongSai = 0;
        int diemPhatQuaTai = 0;

        foreach (var nhomGiaoVienTheoTuan in cacBuoiDangHieuLuc.Where(b => !b.IsExam).GroupBy(b => (b.WeekNumber, b.TeacherId)))
        {
            var taiTheoNgay = cacThuChinhKhoa
                .Select(thu => nhomGiaoVienTheoTuan.Where(b => b.DayOfWeek == thu).Sum(b => b.PeriodCount))
                .ToList();

            if (taiTheoNgay.Count > 0)
            {
                double trungBinh = taiTheoNgay.Average();
                tongPhuongSai += taiTheoNgay.Sum(tai => (tai - trungBinh) * (tai - trungBinh)) / taiTheoNgay.Count;
                foreach (var taiNgay in taiTheoNgay)
                {
                    if (taiNgay > cauHinh.MaxPeriodsPerDayPerTeacher)
                        diemPhatQuaTai += (taiNgay - cauHinh.MaxPeriodsPerDayPerTeacher) * 10;
                }
            }
        }

        int tongDiemPhat = tongSoTietTrong * cauHinh.SoftWeightMinimizeGaps
                         + (int)Math.Round(tongPhuongSai * cauHinh.SoftWeightBalanceTeacherLoad)
                         + diemPhatQuaTai;

        return (tongSoTietTrong, Math.Round(tongPhuongSai, 2), tongDiemPhat);
    }
}
