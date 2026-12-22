namespace BaiTapLon.Models;

/// <summary>
/// 4 vai trò phân quyền trong hệ thống (Quản trị viên, Lãnh đạo Phòng QLĐT, Giảng viên, Sinh viên).
/// </summary>
public enum UserRole
{
    Admin = 1,        // Quản trị viên & Chuyên viên Phòng Quản lý đào tạo
    LanhDao = 2,      // Lãnh đạo Phòng Quản lý đào tạo (ký số, phê duyệt lịch & lịch nghỉ)
    GiaoVien = 3,     // Giảng viên (chỉ xem/xuất lịch dạy cá nhân)
    SinhVien = 4,     // Sinh viên / Học viên (xem TKB học + lịch thi của lớp mình)
    Khoa = 5          // Khoa / Đơn vị giảng dạy (phân công GV, bài học, duyệt đổi lịch/mượn phòng cấp 1)
}

/// <summary>
/// Phân loại phòng học / giảng đường / sân bãi.
/// </summary>
public enum RoomType
{
    LyThuyet = 1,     // Phòng lý thuyết / Giảng đường
    ThucHanh = 2,     // Sân tập / Võ đường / Phòng thực hành
    PhongMay = 3,     // Phòng máy tính
    HoiTruong = 4     // Hội trường lớn
}

/// <summary>
/// Trạng thái vòng đời của một phiên bản thời khóa biểu.
/// </summary>
public enum TimetableStatus
{
    Draft = 1,            // Dự thảo (mới xếp tự động)
    PendingApproval = 2,  // Chờ phê duyệt
    Published = 3,        // Đã phê duyệt & công bố chính thức
    Rejected = 4,         // Bị trả lại / Cần sửa
    Archived = 5          // Lưu trữ (phiên bản cũ)
}

/// <summary>
/// Trạng thái của từng buổi/ca học trong thời khóa biểu.
/// </summary>
public enum SlotStatus
{
    Active = 1,           // Đang áp dụng bình thường
    CancelledByEvent = 2, // Hoãn do sự kiện đột xuất
    MakeupApproved = 3    // Lịch học bù đã được phê duyệt
}

/// <summary>
/// Trạng thái xử lý sự kiện đột xuất.
/// </summary>
public enum EventStatus
{
    Recorded = 1,         // Đã ghi nhận sự kiện
    MakeupProposed = 2,   // Đã tìm được phương án học bù
    PendingApproval = 3,  // Chờ phê duyệt phương án học bù
    Approved = 4          // Đã phê duyệt & cập nhật vào TKB chính thức
}

/// <summary>
/// Trạng thái của từng phương án đề xuất học bù.
/// </summary>
public enum ProposalStatus
{
    Proposed = 1,         // Đề xuất dự phòng
    Selected = 2,         // Được chọn để trình duyệt
    PendingApproval = 3,  // Đang chờ phê duyệt
    Approved = 4,         // Đã phê duyệt & áp dụng
    Rejected = 5          // Không chọn / Từ chối
}

/// <summary>
/// Trạng thái tổng thể của một lần chạy xếp lịch tự động.
/// </summary>
public enum ScheduleRunStatus
{
    Failed = 0,           // Thất bại (lỗi đầu vào hoặc xung đột cứng)
    PartialSuccess = 1,   // Hoàn thành một phần (đã lưu dự thảo nhưng còn thiếu tiết/thi)
    FullSuccess = 2       // Thành công hoàn toàn (đủ tiết học, lịch thi, 0 xung đột cứng)
}

/// <summary>Phân loại lớp học theo nghiệp vụ QLXL (thường, ghép, tách nhóm, tự do/tiếng Anh).</summary>
public enum ClassType
{
    Thuong = 1,
    LopGhep = 2,
    LopTach = 3,
    TuDo = 4
}

/// <summary>Kiểu quan hệ cha - con giữa 2 lớp học.</summary>
public enum ClassRelationType
{
    GhepLop = 1,
    TachNhom = 2
}

/// <summary>7 bước trong quy trình xếp thời khóa biểu chuẩn QLXL (C500).</summary>
public enum WorkflowStep
{
    KhoiTao = 1,
    PhanNam = 2,
    KhoaPhanGiaoVien = 3,
    DanhGiaKhaThi = 4,
    XepTuDong = 5,
    XepThuCong = 6,
    HieuChinhCongBo = 7
}

/// <summary>Loại yêu cầu đổi lịch giảng dạy.</summary>
public enum ScheduleChangeType
{
    DoiCaTrong = 1,
    DoiCheoGiaoVien = 2
}

/// <summary>Trạng thái phê duyệt từng cấp (Khoa / Phòng QLĐT).</summary>
public enum ApprovalStepStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    NotRequired = 3
}

/// <summary>Trạng thái thực hiện thực tế của từng buổi dạy (sổ thực hiện giờ giảng - P1-11).</summary>
public enum SlotExecutionStatus
{
    ChuaDay = 0,
    DaDay = 1,
    NghiBao = 2,
    DayBu = 3
}
