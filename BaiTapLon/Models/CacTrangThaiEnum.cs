namespace BaiTapLon.Models;

/// <summary>
/// 3 vai trò phân quyền trong hệ thống (đã gộp Admin & Phòng đào tạo, bỏ vai trò Lớp trưởng).
/// </summary>
public enum UserRole
{
    Admin = 1,        // Quản trị viên & Phòng Quản lý đào tạo
    GiaoVien = 3,     // Giảng viên (chỉ xem/xuất lịch dạy cá nhân)
    SinhVien = 4      // Sinh viên / Học viên (xem TKB học + lịch thi của lớp mình)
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
