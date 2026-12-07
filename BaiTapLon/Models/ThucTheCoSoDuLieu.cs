using System.ComponentModel.DataAnnotations;

namespace BaiTapLon.Models;

// =========================================================================
// TỆP ĐỊNH NGHĨA 19 THỰC THỂ (ÁNH XẠ 1-1 VỚI 19 BẢNG TRONG SQL SERVER / SSMS)
// Lưu ý: Tên lớp và tên thuộc tính giữ khớp với Database/01_CreateSchema.sql
// để đồng bộ hai chiều giữa giao diện Web và thao tác SQL trong SSMS.
// =========================================================================

// ==================== NHÓM D1: DANH MỤC NỀN ====================

/// <summary>Khoa / Đơn vị quản lý đào tạo (bảng dbo.Departments).</summary>
public class Department
{
    public int Id { get; set; }

    [Required, MaxLength(20)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string Description { get; set; } = string.Empty;
}

/// <summary>Năm học / Học kỳ (bảng dbo.AcademicTerms, chuẩn 52 tuần).</summary>
public class AcademicTerm
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string AcademicYear { get; set; } = string.Empty; // Ví dụ: 2026-2027

    [Required, MaxLength(80)]
    public string Name { get; set; } = string.Empty;         // Ví dụ: Cả năm học (52 tuần)

    public DateTime StartDate { get; set; } = new DateTime(2026, 8, 3);
    public DateTime EndDate { get; set; } = new DateTime(2027, 8, 1);
    public int TotalWeeks { get; set; } = 52;
    public bool IsCurrent { get; set; }
}

/// <summary>Lớp học (bảng dbo.ClassGroups).</summary>
public class ClassGroup
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;         // Ví dụ: D56.B8.ANM

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    public int StudentCount { get; set; } = 45;              // Sĩ số học viên
    public int CohortYear { get; set; } = 2026;              // Khóa học

    public int DepartmentId { get; set; }
    public Department? Department { get; set; }

    [MaxLength(30)]
    public string MajorCode { get; set; } = "ANM";

    [MaxLength(150)]
    public string MajorName { get; set; } = "An ninh mạng và phòng chống tội phạm";

    [MaxLength(30)]
    public string CohortName { get; set; } = "D56";
}

/// <summary>Giảng viên (bảng dbo.Teachers — tự động cấp tài khoản đăng nhập riêng).</summary>
public class Teacher
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;         // Ví dụ: GV01..GV27

    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Phone { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Specialization { get; set; } = string.Empty;

    public int DepartmentId { get; set; }
    public Department? Department { get; set; }
}

/// <summary>Môn học (bảng dbo.Subjects).</summary>
public class Subject
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string ShortCode { get; set; } = string.Empty;    // Viết tắt hiển thị trên TKB: NN3, VÕ, QP, CSDL...

    [Required, MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    public int Credits { get; set; } = 2;                    // Số tín chỉ
    public int DefaultTotalPeriods { get; set; } = 42;       // Tổng tiết mặc định cả năm
    public RoomType DefaultRoomType { get; set; } = RoomType.LyThuyet;
    public bool HasFinalExam { get; set; } = true;           // Có lịch thi kết thúc học phần

    public int DepartmentId { get; set; }
    public Department? Department { get; set; }
}

/// <summary>Phòng học / Giảng đường / Sân tập (bảng dbo.Rooms).</summary>
public class Room
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    public int Capacity { get; set; } = 50;                  // Sức chứa (số học viên tối đa)
    public RoomType RoomType { get; set; } = RoomType.LyThuyet;

    [MaxLength(100)]
    public string Building { get; set; } = string.Empty;

    public bool IsAvailable { get; set; } = true;
}

// ==================== NHÓM D2: ĐÀO TẠO & RÀNG BUỘC ====================

/// <summary>Chương trình đào tạo dùng chung theo Chuyên ngành + Khóa đào tạo (bảng dbo.TrainingPrograms).</summary>
public class TrainingProgram
{
    public int Id { get; set; }

    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    public string MajorCode { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string MajorName { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    public string CohortName { get; set; } = "D56";

    [Required, MaxLength(120)]
    public string VersionName { get; set; } = "Phiên bản 1 – Đang áp dụng";

    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    public bool IsActive { get; set; } = true;

    public List<CurriculumItem> Items { get; set; } = new();
}

/// <summary>Hạng mục Chương trình đào tạo (bảng dbo.CurriculumItems).</summary>
public class CurriculumItem
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    public int? TrainingProgramId { get; set; }
    public TrainingProgram? TrainingProgram { get; set; }

    public int? ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    [MaxLength(20)]
    public string Semester { get; set; } = "HK1";

    public int Credits { get; set; } = 2;
    public int PlannedTotalPeriods { get; set; } = 42;
    public int PeriodsPerWeek { get; set; } = 8;
    public RoomType RoomType { get; set; } = RoomType.LyThuyet;
    public bool IsRequired { get; set; } = true;

    [MaxLength(250)]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>Phân công giảng dạy + Sức chứa phòng yêu cầu (bảng dbo.TeachingAssignments).</summary>
public class TeachingAssignment
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    public int ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    public int PeriodsPerWeek { get; set; } = 8;
    public int TotalPeriods { get; set; } = 42;
    public int SessionLength { get; set; } = 2;              // 2 tiết/ca (S1,S2,C1,C2) hoặc 3 tiết (VÕ)
    public RoomType RequiredRoomType { get; set; } = RoomType.LyThuyet;

    /// <summary>Sức chứa phòng yêu cầu (số lượng học viên phòng có thể chứa).</summary>
    public int RequiredRoomCapacity { get; set; } = 45;

    /// <summary>Đợt học trong năm (1..8 tương ứng các giai đoạn tuần trong năm học 52 tuần).</summary>
    public int PreferredPhase { get; set; } = 1;
}

/// <summary>Lịch bận của giáo viên (bảng dbo.TeacherUnavailabilities).</summary>
public class TeacherUnavailability
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    public int DayOfWeek { get; set; } = 2;                  // 2..7
    public int StartPeriod { get; set; } = 1;
    public int EndPeriod { get; set; } = 4;

    [MaxLength(250)]
    public string Reason { get; set; } = string.Empty;

    public bool IsApproved { get; set; } = true;
}

/// <summary>Mốc nghỉ lễ, Tết, nghỉ hè theo khoảng ngày trong năm học (bảng dbo.AnnualCalendarEvents).</summary>
public class AnnualCalendarEvent
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    public DateTime StartDate { get; set; } = new DateTime(2026, 8, 3);
    public DateTime EndDate { get; set; } = new DateTime(2026, 8, 3);

    [Required, MaxLength(180)]
    public string Title { get; set; } = string.Empty;

    public bool BlocksClasses { get; set; } = true;
}

/// <summary>Cấu hình khung giờ & trọng số ràng buộc mềm cho năm học (bảng dbo.ScheduleConfigs).</summary>
public class ScheduleConfig
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    public int MorningPeriods { get; set; } = 4;             // 4 tiết sáng: S1(1-2), S2(3-4)
    public int AfternoonPeriods { get; set; } = 4;           // 4 tiết chiều: C1(5-6), C2(7-8)

    [MaxLength(30)]
    public string AllowedRegularDays { get; set; } = "2,3,4,5,6";

    public bool AllowSaturdayMakeup { get; set; } = true;

    [MaxLength(30)]
    public string SaturdayAllowedSessions { get; set; } = "Sang";

    public bool AllowSunday { get; set; } = false;
    public int MaxPeriodsPerDayPerTeacher { get; set; } = 6;
    public int SoftWeightMinimizeGaps { get; set; } = 10;
    public int SoftWeightBalanceTeacherLoad { get; set; } = 8;
    public int SoftWeightMinimalDisruption { get; set; } = 15;
}

// ==================== NHÓM D3: THỜI KHÓA BIỂU 52 TUẦN ====================

/// <summary>Phiên bản thời khóa biểu (bảng dbo.TimetableVersions).</summary>
public class TimetableVersion
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    public TimetableStatus Status { get; set; } = TimetableStatus.Draft;

    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public double SolverElapsedMs { get; set; }
    public int InitialSoftScore { get; set; }
    public int OptimizedSoftScore { get; set; }

    [MaxLength(300)]
    public string Notes { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? DigitalSignaturePath { get; set; }

    [MaxLength(150)]
    public string? SignedByName { get; set; }

    [MaxLength(150)]
    public string? SignedByTitle { get; set; }

    public DateTime? SignedAt { get; set; }

    [MaxLength(128)]
    public string? SignatureHash { get; set; }

    public List<ScheduleSlot> Slots { get; set; } = new();
}

/// <summary>Một buổi / ca học hoặc buổi thi trên ma trận 52 tuần (bảng dbo.ScheduleSlots).</summary>
public class ScheduleSlot
{
    public int Id { get; set; }
    public int TimetableVersionId { get; set; }
    public TimetableVersion? TimetableVersion { get; set; }

    public int? TeachingAssignmentId { get; set; }
    public TeachingAssignment? TeachingAssignment { get; set; }

    public int ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    public int RoomId { get; set; }
    public Room? Room { get; set; }

    public int WeekNumber { get; set; } = 1;                 // Tuần 1..52
    public int DayOfWeek { get; set; }                       // Thứ 2..7
    public int SessionBlock { get; set; } = 1;               // 1=S1, 2=S2, 3=C1, 4=C2
    public int StartPeriod { get; set; }                     // Tiết bắt đầu 1..8
    public int PeriodCount { get; set; }                     // Số tiết: 1, 2 hoặc 3

    public bool IsExam { get; set; }
    public bool IsMakeup { get; set; }
    public int? ReplacedSlotId { get; set; }
    public int? EmergencyEventId { get; set; }
    public DateTime? SpecificDate { get; set; }

    public SlotStatus Status { get; set; } = SlotStatus.Active;

    [MaxLength(300)]
    public string Notes { get; set; } = string.Empty;
}

// ==================== NHÓM D4: SỰ KIỆN ĐỘT XUẤT & HỌC BÙ ====================

/// <summary>Sự kiện đột xuất làm gián đoạn lịch học (bảng dbo.EmergencyEvents).</summary>
public class EmergencyEvent
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Required, MaxLength(180)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(400)]
    public string Reason { get; set; } = string.Empty;

    public DateTime EventDate { get; set; } = new DateTime(2026, 8, 18);
    public int WeekNumber { get; set; } = 3;
    public int DayOfWeek { get; set; } = 2;
    public int StartPeriod { get; set; } = 1;
    public int EndPeriod { get; set; } = 4;

    public EventStatus Status { get; set; } = EventStatus.Recorded;

    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<EmergencyEventClass> AffectedClasses { get; set; } = new();
    public List<MakeupProposal> Proposals { get; set; } = new();
}

/// <summary>Bảng trung gian danh sách lớp bị huy động bởi sự kiện đột xuất (bảng dbo.EmergencyEventClasses).</summary>
public class EmergencyEventClass
{
    public int Id { get; set; }
    public int EmergencyEventId { get; set; }
    public EmergencyEvent? EmergencyEvent { get; set; }

    public int ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }
}

/// <summary>Phương án đề xuất học bù cho tiết bị ảnh hưởng (bảng dbo.MakeupProposals).</summary>
public class MakeupProposal
{
    public int Id { get; set; }
    public int EmergencyEventId { get; set; }
    public EmergencyEvent? EmergencyEvent { get; set; }

    public int AffectedSlotId { get; set; }
    public ScheduleSlot? AffectedSlot { get; set; }

    public int ProposedWeekNumber { get; set; } = 3;
    public int ProposedDayOfWeek { get; set; }
    public int ProposedSessionBlock { get; set; } = 1;
    public int ProposedStartPeriod { get; set; }
    public int PeriodCount { get; set; }

    public int ProposedRoomId { get; set; }
    public Room? ProposedRoom { get; set; }

    public bool IsSaturday { get; set; }
    public int Score { get; set; }
    public ProposalStatus Status { get; set; } = ProposalStatus.Proposed;

    [MaxLength(300)]
    public string Notes { get; set; } = string.Empty;
}

// ==================== NHÓM D5: LƯU VẾT & THÔNG BÁO ====================

/// <summary>Nhật ký lưu vết mọi điều chỉnh thời khóa biểu (bảng dbo.ScheduleAuditLogs - BR12).</summary>
public class ScheduleAuditLog
{
    public int Id { get; set; }
    public int? AcademicTermId { get; set; }

    [Required, MaxLength(80)]
    public string EntityType { get; set; } = string.Empty;

    public int EntityId { get; set; }

    [Required, MaxLength(80)]
    public string ActionType { get; set; } = string.Empty;

    public string OldValueJson { get; set; } = string.Empty;
    public string NewValueJson { get; set; } = string.Empty;

    [MaxLength(400)]
    public string Reason { get; set; } = string.Empty;

    public int PerformedByUserId { get; set; }

    [MaxLength(150)]
    public string PerformedByName { get; set; } = string.Empty;

    public int? ApprovedByUserId { get; set; }

    [MaxLength(150)]
    public string? ApprovedByName { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

/// <summary>Thông báo hệ thống gửi tới người dùng / lớp (bảng dbo.SystemNotifications).</summary>
public class SystemNotification
{
    public int Id { get; set; }

    [Required, MaxLength(180)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    public UserRole? TargetRole { get; set; }
    public int? TargetUserId { get; set; }
    public int? TargetClassGroupId { get; set; }

    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ==================== NHÓM D6: TÀI KHOẢN & PHÂN QUYỀN ====================

/// <summary>Tài khoản đăng nhập hệ thống (bảng dbo.Users).</summary>
public class AppUser
{
    public int Id { get; set; }

    [Required, MaxLength(60)]
    public string Username { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    public string PasswordHash { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Phone { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.SinhVien;
    public bool IsActive { get; set; } = true;

    public int? TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    public int? ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}
