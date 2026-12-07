namespace BaiTapLon.Models;

/// <summary>
/// Các hàm tiện ích chuyển đổi giá trị Enum, Thứ, Ca học (S1/S2/C1/C2) và Ngày tuần sang nhãn tiếng Việt dễ đọc.
/// </summary>
public static class HienThiNhanTiengViet
{
    public static string ToLabel(this UserRole vaiTro) => vaiTro switch
    {
        UserRole.Admin => "Quản trị viên (Phòng ĐT)",
        UserRole.GiaoVien => "Giảng viên",
        UserRole.SinhVien => "Sinh viên",
        _ => vaiTro.ToString()
    };

    public static string ToLabel(this RoomType loaiPhong) => loaiPhong switch
    {
        RoomType.LyThuyet => "Phòng lý thuyết",
        RoomType.ThucHanh => "Phòng thực hành / Sân tập",
        RoomType.PhongMay => "Phòng máy tính",
        RoomType.HoiTruong => "Hội trường",
        _ => loaiPhong.ToString()
    };

    public static string ToLabel(this TimetableStatus trangThaiLich) => trangThaiLich switch
    {
        TimetableStatus.Draft => "Dự thảo",
        TimetableStatus.PendingApproval => "Chờ phê duyệt",
        TimetableStatus.Published => "Đã công bố",
        TimetableStatus.Rejected => "Từ chối / Cần sửa",
        TimetableStatus.Archived => "Lưu trữ",
        _ => trangThaiLich.ToString()
    };

    public static string ToLabel(this SlotStatus trangThaiBuoiHoc) => trangThaiBuoiHoc switch
    {
        SlotStatus.Active => "Đang áp dụng",
        SlotStatus.CancelledByEvent => "Hoãn do sự kiện",
        SlotStatus.MakeupApproved => "Học bù đã duyệt",
        _ => trangThaiBuoiHoc.ToString()
    };

    public static string ToLabel(this EventStatus trangThaiSuKien) => trangThaiSuKien switch
    {
        EventStatus.Recorded => "Đã ghi nhận",
        EventStatus.MakeupProposed => "Đã đề xuất học bù",
        EventStatus.PendingApproval => "Chờ phê duyệt",
        EventStatus.Approved => "Đã duyệt & công bố",
        _ => trangThaiSuKien.ToString()
    };

    public static string ToLabel(this ProposalStatus trangThaiDeXuat) => trangThaiDeXuat switch
    {
        ProposalStatus.Proposed => "Đề xuất",
        ProposalStatus.Selected => "Đã chọn",
        ProposalStatus.PendingApproval => "Chờ duyệt",
        ProposalStatus.Approved => "Đã duyệt",
        ProposalStatus.Rejected => "Từ chối",
        _ => trangThaiDeXuat.ToString()
    };

    public static string LayTenThu(int thuTrongTuan) => thuTrongTuan switch
    {
        0 => "Cả tuần",
        2 => "Thứ 2",
        3 => "Thứ 3",
        4 => "Thứ 4",
        5 => "Thứ 5",
        6 => "Thứ 6",
        7 => "Thứ 7",
        8 => "Chủ nhật",
        _ => $"Ngày {thuTrongTuan}"
    };

    public static string LayNhanCaHoc(int caHoc) => caHoc switch
    {
        1 => "S1",
        2 => "S2",
        3 => "C1",
        4 => "C2",
        _ => $"K{caHoc}"
    };

    /// <summary>
    /// Quy đổi tiết bắt đầu (1..8) sang mã ca học (1=S1, 2=S2, 3=C1, 4=C2).
    /// </summary>
    public static int QuyDoiTietSangCaHoc(int tietBatDau, int soTietBuoiSang = 4)
    {
        if (soTietBuoiSang <= 4)
        {
            return tietBatDau switch
            {
                <= 2 => 1,
                <= 4 => 2,
                <= 6 => 3,
                _ => 4
            };
        }

        return tietBatDau <= soTietBuoiSang
            ? (tietBatDau <= 3 ? 1 : 2)
            : (tietBatDau <= soTietBuoiSang + 3 ? 3 : 4);
    }

    /// <summary>
    /// Tạo chuỗi ngày "Từ - đến" cho 1 tuần học (ví dụ: 3/8-9/8) giống biểu mẫu 52 tuần.
    /// </summary>
    public static string DinhDangKhoangNgayTuan(DateTime ngayBatDauNamHoc, int soTuan)
    {
        var ngayDauTuan = ngayBatDauNamHoc.Date.AddDays((soTuan - 1) * 7);
        var ngayCuoiTuan = ngayDauTuan.AddDays(6);

        if (ngayDauTuan.Year != ngayCuoiTuan.Year)
            return $"{ngayDauTuan:dd/MM}-{ngayCuoiTuan:dd/MM/yyyy}";

        return $"{ngayDauTuan:dd/MM}-{ngayCuoiTuan:dd/MM}".Replace("/0", "/").TrimStart('0');
    }

    /// <summary>
    /// Quy đổi (Tuần 1..52, Thứ 2..7) sang ngày dương lịch cụ thể dựa trên ngày bắt đầu năm học.
    /// </summary>
    public static DateTime TinhNgayTuTuanVaThu(DateTime ngayBatDauNamHoc, int soTuan, int thuTrongTuan)
        => ngayBatDauNamHoc.Date.AddDays((soTuan - 1) * 7 + (thuTrongTuan - 2));

    /// <summary>
    /// Kiểm tra tuần học (Thứ 2 → Thứ 7) có nằm trọn trong một đợt nghỉ kéo dài hay không.
    /// </summary>
    public static AnnualCalendarEvent? TimSuKienNghiCaTuan(
        IEnumerable<AnnualCalendarEvent> danhSachSuKien,
        DateTime ngayBatDauNamHoc,
        int soTuan)
    {
        var ngayThuHai = ngayBatDauNamHoc.Date.AddDays((soTuan - 1) * 7);
        var ngayThuBay = ngayThuHai.AddDays(5);
        return danhSachSuKien.FirstOrDefault(sk =>
            sk.BlocksClasses &&
            sk.StartDate.Date <= ngayThuHai &&
            sk.EndDate.Date >= ngayThuBay);
    }

    /// <summary>
    /// Kiểm tra một ngày cụ thể (theo Tuần, Thứ) có nằm trong khoảng nghỉ (Từ ngày → Đến ngày) hay không.
    /// </summary>
    public static AnnualCalendarEvent? TimSuKienNghiTheoNgay(
        IEnumerable<AnnualCalendarEvent> danhSachSuKien,
        DateTime ngayBatDauNamHoc,
        int soTuan,
        int thuTrongTuan)
    {
        var ngayCanKiemTra = TinhNgayTuTuanVaThu(ngayBatDauNamHoc, soTuan, thuTrongTuan);
        return danhSachSuKien.FirstOrDefault(sk =>
            sk.BlocksClasses &&
            ngayCanKiemTra >= sk.StartDate.Date &&
            ngayCanKiemTra <= sk.EndDate.Date);
    }
}
