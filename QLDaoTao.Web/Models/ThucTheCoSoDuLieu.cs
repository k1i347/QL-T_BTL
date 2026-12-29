using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BaiTapLon.Models;

// =========================================================================
// TỆP ĐỊNH NGHĨA 20 THỰC THỂ (ÁNH XẠ 1-1 VỚI 20 BẢNG TIẾNG VIỆT TRONG SQL SERVER / SSMS)
// Tên bảng và tên cột khớp hoàn toàn với Database/01_TaoBangCoSoDuLieu.sql
// để đồng bộ hai chiều giữa giao diện Web và thao tác SQL trong SSMS.
// =========================================================================

// ==================== NHÓM D1: DANH MỤC NỀN ====================

/// <summary>Khoa / Đơn vị quản lý đào tạo (bảng dbo.KhoaDonVi).</summary>
[Table("KhoaDonVi")]
public class Department
{
    public int Id { get; set; }

    [Required, MaxLength(20)]
    [Column("MaKhoa")]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    [Column("TenKhoa")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    [Column("MoTa")]
    public string Description { get; set; } = string.Empty;
}

/// <summary>Năm học / Học kỳ (bảng dbo.NamHoc, chuẩn 52 tuần).</summary>
[Table("NamHoc")]
public class AcademicTerm
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    [Column("NienKhoa")]
    public string AcademicYear { get; set; } = string.Empty; // Ví dụ: 2026-2027

    [Required, MaxLength(80)]
    [Column("TenNamHoc")]
    public string Name { get; set; } = string.Empty;         // Ví dụ: Cả năm học (52 tuần)

    [Column("NgayBatDau")]
    public DateTime StartDate { get; set; } = new DateTime(2026, 8, 3);

    [Column("NgayKetThuc")]
    public DateTime EndDate { get; set; } = new DateTime(2027, 8, 1);

    [Column("TongSoTuan")]
    public int TotalWeeks { get; set; } = 52;

    [Column("LaHienHanh")]
    public bool IsCurrent { get; set; }

    [NotMapped, System.Text.Json.Serialization.JsonIgnore]
    public string TenHienThi => $"{AcademicYear} - {Name}";
}

/// <summary>Lớp học (bảng dbo.LopHoc).</summary>
[Table("LopHoc")]
public class ClassGroup
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    [Column("MaLop")]
    public string Code { get; set; } = string.Empty;         // Ví dụ: D56.B8.ANM

    [Required, MaxLength(150)]
    [Column("TenLop")]
    public string Name { get; set; } = string.Empty;

    [Column("SiSo")]
    public int StudentCount { get; set; } = 45;              // Sĩ số học viên

    [Column("NamNhapHoc")]
    public int CohortYear { get; set; } = 2026;              // Khóa học

    [Column("KhoaDonViId")]
    public int DepartmentId { get; set; }
    public Department? Department { get; set; }

    [MaxLength(30)]
    [Column("MaChuyenNganh")]
    public string MajorCode { get; set; } = "ANM";

    [MaxLength(150)]
    [Column("TenChuyenNganh")]
    public string MajorName { get; set; } = "An ninh mạng và phòng chống tội phạm";

    [MaxLength(30)]
    [Column("TenKhoaDaoTao")]
    public string CohortName { get; set; } = "D56";

    [Column("KieuLop")]
    public ClassType ClassType { get; set; } = ClassType.Thuong;

    [Column("LopChaId")]
    public int? ParentClassId { get; set; }

    [MaxLength(250)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>Giảng viên (bảng dbo.GiaoVien — tự động cấp tài khoản đăng nhập riêng).</summary>
[Table("GiaoVien")]
public class Teacher
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    [Column("MaGiaoVien")]
    public string Code { get; set; } = string.Empty;         // Ví dụ: GV01..GV30

    [Required, MaxLength(150)]
    [Column("HoTen")]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(150)]
    [Column("Email")]
    public string Email { get; set; } = string.Empty;

    [MaxLength(30)]
    [Column("SoDienThoai")]
    public string Phone { get; set; } = string.Empty;

    [MaxLength(150)]
    [Column("ChuyenMon")]
    public string Specialization { get; set; } = string.Empty;

    [Column("KhoaDonViId")]
    public int DepartmentId { get; set; }
    public Department? Department { get; set; }
}

/// <summary>Môn học (bảng dbo.MonHoc).</summary>
[Table("MonHoc")]
public class Subject
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    [Column("MaMonHoc")]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    [Column("VietTat")]
    public string ShortCode { get; set; } = string.Empty;    // Viết tắt hiển thị trên TKB: NN3, VÕ, QP, CSDL...

    [Required, MaxLength(180)]
    [Column("TenMonHoc")]
    public string Name { get; set; } = string.Empty;

    [Column("SoTinChi")]
    public int Credits { get; set; } = 2;                    // Số tín chỉ

    [Column("TongTietMacDinh")]
    public int DefaultTotalPeriods { get; set; } = 42;       // Tổng tiết mặc định cả năm

    [Column("LoaiPhongMacDinh")]
    public RoomType DefaultRoomType { get; set; } = RoomType.LyThuyet;

    [Column("CoThiKetThuc")]
    public bool HasFinalExam { get; set; } = true;           // Có lịch thi kết thúc học phần

    [Column("KhoaDonViId")]
    public int DepartmentId { get; set; }
    public Department? Department { get; set; }

    [Column("MonTienQuyetId")]
    public int? PrerequisiteSubjectId { get; set; }
    public Subject? PrerequisiteSubject { get; set; }

    [Column("SoTietThi")]
    public int ExamDurationPeriods { get; set; } = 2;

    [MaxLength(40)]
    [Column("HinhThucThi")]
    public string ExamFormat { get; set; } = "Thi viết";
}

/// <summary>Chuyên môn giảng dạy của giảng viên theo môn học (bảng dbo.GiaoVienMonHoc).</summary>
[Table("GiaoVienMonHoc")]
public class TeacherSubject
{
    public int Id { get; set; }

    [Column("GiaoVienId")]
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    [Column("MonHocId")]
    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    [Column("LaChinh")]
    public bool IsPrimary { get; set; } = true;
}

/// <summary>Phòng học / Giảng đường / Sân tập (bảng dbo.PhongHoc).</summary>
[Table("PhongHoc")]
public class Room
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    [Column("MaPhong")]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    [Column("TenPhong")]
    public string Name { get; set; } = string.Empty;

    [Column("SucChua")]
    public int Capacity { get; set; } = 50;                  // Sức chứa (số học viên tối đa)

    [Column("LoaiPhong")]
    public RoomType RoomType { get; set; } = RoomType.LyThuyet;

    [MaxLength(100)]
    [Column("ToaNha")]
    public string Building { get; set; } = string.Empty;

    [Column("DangHoatDong")]
    public bool IsAvailable { get; set; } = true;
}

// ==================== NHÓM D2: ĐÀO TẠO & RÀNG BUỘC ====================

/// <summary>Chương trình đào tạo dùng chung theo Chuyên ngành + Khóa đào tạo (bảng dbo.ChuongTrinhDaoTao).</summary>
[Table("ChuongTrinhDaoTao")]
public class TrainingProgram
{
    public int Id { get; set; }

    [MaxLength(80)]
    [Column("MaChuongTrinh")]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    [Column("MaChuyenNganh")]
    public string MajorCode { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    [Column("TenChuyenNganh")]
    public string MajorName { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    [Column("TenKhoaDaoTao")]
    public string CohortName { get; set; } = "D56";

    [MaxLength(120)]
    [Column("TenPhienBan")]
    public string VersionName { get; set; } = "Phiên bản 1 – Đang áp dụng";

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("DangApDung")]
    public bool IsActive { get; set; } = true;

    [Column("DaChot")]
    public bool IsLocked { get; set; }

    [Column("NgayChot")]
    public DateTime? LockedAt { get; set; }

    [MaxLength(150)]
    [Column("NguoiChot")]
    public string? LockedBy { get; set; }

    public List<CurriculumItem> Items { get; set; } = new();
}

/// <summary>Hạng mục Chương trình đào tạo (bảng dbo.ChiTietChuongTrinhDaoTao).</summary>
[Table("ChiTietChuongTrinhDaoTao")]
public class CurriculumItem
{
    [Column("ThuTuTrongKy")]
    public int SortOrder { get; set; }

    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("ChuongTrinhDaoTaoId")]
    public int? TrainingProgramId { get; set; }
    public TrainingProgram? TrainingProgram { get; set; }

    [Column("LopHocId")]
    public int? ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    [Column("KhoaDonViId")]
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }

    [Column("MonHocId")]
    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    [MaxLength(20)]
    [Column("HocKy")]
    public string Semester { get; set; } = "HK1";

    [Column("SoTinChi")]
    public int Credits { get; set; } = 2;

    [Column("TongTietKeHoach")]
    public int PlannedTotalPeriods { get; set; } = 42;

    [Column("SoTietMoiTuan")]
    public int PeriodsPerWeek { get; set; } = 8;

    [Column("LoaiPhong")]
    public RoomType RoomType { get; set; } = RoomType.LyThuyet;

    [Column("BatBuoc")]
    public bool IsRequired { get; set; } = true;

    [MaxLength(250)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>Phân công giảng dạy + Sức chứa phòng yêu cầu (bảng dbo.PhanCongGiangDay).</summary>
[Table("PhanCongGiangDay")]
public class TeachingAssignment
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("LopHocId")]
    public int ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    [Column("MonHocId")]
    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    [Column("GiaoVienId")]
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    [Column("SoTietMoiTuan")]
    public int PeriodsPerWeek { get; set; } = 8;

    [Column("TongSoTiet")]
    public int TotalPeriods { get; set; } = 42;

    [Column("SoTietMoiCa")]
    public int SessionLength { get; set; } = 2;              // 2 tiết/ca (S1,S2,C1,C2) hoặc 3 tiết (VÕ)

    [Column("LoaiPhongYeuCau")]
    public RoomType RequiredRoomType { get; set; } = RoomType.LyThuyet;

    /// <summary>Sức chứa phòng yêu cầu (số lượng học viên phòng có thể chứa).</summary>
    [Column("SucChuaPhongYeuCau")]
    public int RequiredRoomCapacity { get; set; } = 45;

    /// <summary>Đợt học trong năm (1..8 tương ứng các giai đoạn tuần trong năm học 52 tuần).</summary>
    [Column("DotHocUuTien")]
    public int PreferredPhase { get; set; } = 1;

    [MaxLength(20)]
    [Column("HocKy")]
    public string Semester { get; set; } = "HK1";

    [Column("XepThuCong")]
    public bool IsManualOnly { get; set; }

    [Column("DoUuTien")]
    public int Priority { get; set; } = 2;

    [Column("DaChotPhanNam")]
    public bool IsYearPlanLocked { get; set; }

    [Column("DaPhanGiaoVien")]
    public bool IsTeacherAssigned { get; set; } = true;

    [Column("BaiHocId")]
    public int? LessonId { get; set; }

    [MaxLength(250)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>Lịch bận của giáo viên (bảng dbo.LichBanGiaoVien).</summary>
[Table("LichBanGiaoVien")]
public class TeacherUnavailability
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("GiaoVienId")]
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    [Column("ThuTrongTuan")]
    public int DayOfWeek { get; set; } = 2;                  // 2..7

    [Column("TietBatDau")]
    public int StartPeriod { get; set; } = 1;

    [Column("TietKetThuc")]
    public int EndPeriod { get; set; } = 4;

    [MaxLength(250)]
    [Column("LyDo")]
    public string Reason { get; set; } = string.Empty;

    [Column("DaDuyet")]
    public bool IsApproved { get; set; } = true;

    [Column("NgayBan")]
    public DateTime? SpecificDate { get; set; }

    [NotMapped]
    public bool DaBiHuyDuyet { get; set; }

    [NotMapped]
    public string? LyDoHuyDuyet { get; set; }

    [NotMapped]
    public string? NguoiHuyDuyet { get; set; }

    [NotMapped]
    public DateTime? ThoiGianHuyDuyet { get; set; }
}

/// <summary>Mốc nghỉ lễ, Tết, nghỉ hè theo khoảng ngày trong năm học (bảng dbo.SuKienNamHoc).</summary>
[Table("SuKienNamHoc")]
public class AnnualCalendarEvent
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("NgayBatDau")]
    public DateTime StartDate { get; set; } = new DateTime(2026, 8, 3);

    [Column("NgayKetThuc")]
    public DateTime EndDate { get; set; } = new DateTime(2026, 8, 3);

    [Required, MaxLength(180)]
    [Column("TieuDe")]
    public string Title { get; set; } = string.Empty;

    [Column("ChanLichHoc")]
    public bool BlocksClasses { get; set; } = true;

    [Column("DaDuyet")]
    public bool IsApproved { get; set; } = true;
}

/// <summary>Cấu hình khung giờ & trọng số ràng buộc mềm cho năm học (bảng dbo.CauHinhLich).</summary>
[Table("CauHinhLich")]
public class ScheduleConfig
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("SoTietBuoiSang")]
    public int MorningPeriods { get; set; } = 4;             // 4 tiết sáng: S1(1-2), S2(3-4)

    [Column("SoTietBuoiChieu")]
    public int AfternoonPeriods { get; set; } = 4;           // 4 tiết chiều: C1(5-6), C2(7-8)

    [MaxLength(30)]
    [Column("CacThuHocChinh")]
    public string AllowedRegularDays { get; set; } = "2,3,4,5,6";

    [Column("ChoPhepHocBuThuBay")]
    public bool AllowSaturdayMakeup { get; set; } = true;

    [MaxLength(30)]
    [Column("CaChoPhepThuBay")]
    public string SaturdayAllowedSessions { get; set; } = "Sang";

    [Column("ChoPhepChuNhat")]
    public bool AllowSunday { get; set; } = false;

    [Column("SoTietToiDaMoiNgayGV")]
    public int MaxPeriodsPerDayPerTeacher { get; set; } = 6;

    [Column("TrongSoGiamTietTrong")]
    public int SoftWeightMinimizeGaps { get; set; } = 10;

    [Column("TrongSoCanBangTaiGV")]
    public int SoftWeightBalanceTeacherLoad { get; set; } = 8;

    [Column("TrongSoGiamXaoTron")]
    public int SoftWeightMinimalDisruption { get; set; } = 15;

    [Column("KhoangCachNgayThi")]
    public int MinDaysBetweenExams { get; set; } = 1;

    [Column("SoMonThiToiDaNgay")]
    public int MaxExamsPerDay { get; set; } = 1;
}

/// <summary>Cấu hình đợt học theo năm học (bảng dbo.DotHocNamHoc).</summary>
[Table("DotHocNamHoc")]
public class StudyPhase
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Column("SoDot")]
    public int PhaseNumber { get; set; } = 1;

    [Required, MaxLength(120)]
    [Column("TenDot")]
    public string Name { get; set; } = string.Empty;

    [Column("TuanBatDau")]
    public int StartWeek { get; set; } = 1;

    [Column("TuanKetThuc")]
    public int EndWeek { get; set; } = 15;

    [MaxLength(150)]
    [Column("PhamViApDung")]
    public string ScopeNote { get; set; } = "Toàn trường";
}

// ==================== NHÓM D3: THỜI KHÓA BIỂU 52 TUẦN ====================

/// <summary>Phiên bản thời khóa biểu (bảng dbo.PhienBanThoiKhoaBieu).</summary>
[Table("PhienBanThoiKhoaBieu")]
public class TimetableVersion
{
    public int? ParentVersionId { get; set; }
    public int? PlanId { get; set; }
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Required, MaxLength(150)]
    [Column("TenPhienBan")]
    public string Name { get; set; } = string.Empty;

    [Column("TrangThai")]
    public TimetableStatus Status { get; set; } = TimetableStatus.Draft;

    [Column("NguoiTaoId")]
    public int CreatedByUserId { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("NguoiDuyetId")]
    public int? ApprovedByUserId { get; set; }

    [Column("NgayDuyet")]
    public DateTime? ApprovedAt { get; set; }

    [Column("ThoiGianGiaiMs")]
    public double SolverElapsedMs { get; set; }

    [Column("DiemMemBanDau")]
    public int InitialSoftScore { get; set; }

    [Column("DiemMemToiUu")]
    public int OptimizedSoftScore { get; set; }

    [MaxLength(300)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;

    [MaxLength(300)]
    [Column("DuongDanChuKySo")]
    public string? DigitalSignaturePath { get; set; }

    [MaxLength(150)]
    [Column("TenNguoiKy")]
    public string? SignedByName { get; set; }

    [MaxLength(150)]
    [Column("ChucVuNguoiKy")]
    public string? SignedByTitle { get; set; }

    [Column("ThoiGianKy")]
    public DateTime? SignedAt { get; set; }

    [MaxLength(128)]
    [Column("MaBamChuKy")]
    public string? SignatureHash { get; set; }

    public List<ScheduleSlot> Slots { get; set; } = new();
}

/// <summary>Một buổi / ca học hoặc buổi thi trên ma trận 52 tuần (bảng dbo.BuoiHoc).</summary>
[Table("BuoiHoc")]
public class ScheduleSlot
{
    public int? OriginalWeek { get; set; }
    public int? OriginalDay { get; set; }
    public int? OriginalPeriod { get; set; }
    public int? OriginalRoom { get; set; }
    public int Revision { get; set; }
    [NotMapped] public bool IsOriginalPosition { get; set; }
    [NotMapped] public bool PositionChanged => OriginalWeek.HasValue &&
        (OriginalWeek != WeekNumber || OriginalDay != DayOfWeek || OriginalPeriod != StartPeriod || OriginalRoom != RoomId);
    public ScheduleSlot Copy() => (ScheduleSlot)MemberwiseClone();
    public int Id { get; set; }

    [Column("PhienBanThoiKhoaBieuId")]
    public int TimetableVersionId { get; set; }
    public TimetableVersion? TimetableVersion { get; set; }

    [Column("PhanCongGiangDayId")]
    public int? TeachingAssignmentId { get; set; }
    public TeachingAssignment? TeachingAssignment { get; set; }

    [Column("LopHocId")]
    public int ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    [Column("MonHocId")]
    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    [Column("GiaoVienId")]
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    [Column("GiamThi2Id")]
    public int? SecondProctorId { get; set; }
    public Teacher? SecondProctor { get; set; }

    [Column("PhongHocId")]
    public int RoomId { get; set; }
    public Room? Room { get; set; }

    [Column("SoTuan")]
    public int WeekNumber { get; set; } = 1;                 // Tuần 1..52

    [Column("ThuTrongTuan")]
    public int DayOfWeek { get; set; }                       // Thứ 2..7

    [Column("CaHoc")]
    public int SessionBlock { get; set; } = 1;               // 1=S1, 2=S2, 3=C1, 4=C2

    [Column("TietBatDau")]
    public int StartPeriod { get; set; }                     // Tiết bắt đầu 1..8

    [Column("SoTiet")]
    public int PeriodCount { get; set; }                     // Số tiết: 1, 2 hoặc 3

    [Column("LaLichThi")]
    public bool IsExam { get; set; }

    [Column("LaHocBu")]
    public bool IsMakeup { get; set; }

    [Column("BuoiHocBiThayTheId")]
    public int? ReplacedSlotId { get; set; }

    [Column("SuKienDotXuatId")]
    public int? EmergencyEventId { get; set; }

    [Column("NgayCuThe")]
    public DateTime? SpecificDate { get; set; }

    [Column("TrangThai")]
    public SlotStatus Status { get; set; } = SlotStatus.Active;

    [MaxLength(300)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;

    [Column("DaKhoa")]
    public bool IsLocked { get; set; }

    [Column("BaiHocId")]
    public int? LessonId { get; set; }

    [Column("TrangThaiThucHien")]
    public SlotExecutionStatus ExecutionStatus { get; set; } = SlotExecutionStatus.ChuaDay;

    [Column("ThoiGianXacNhanDay")]
    public DateTime? ExecutedAt { get; set; }

    [MaxLength(250)]
    [Column("GhiChuThucHien")]
    public string ExecutionNote { get; set; } = string.Empty;
}

// ==================== NHÓM D4: SỰ KIỆN ĐỘT XUẤT & HỌC BÙ ====================

/// <summary>Sự kiện đột xuất làm gián đoạn lịch học (bảng dbo.SuKienDotXuat).</summary>
[Table("SuKienDotXuat")]
public class EmergencyEvent
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Required, MaxLength(180)]
    [Column("TieuDe")]
    public string Title { get; set; } = string.Empty;

    [MaxLength(400)]
    [Column("LyDo")]
    public string Reason { get; set; } = string.Empty;

    [Column("NgaySuKien")]
    public DateTime EventDate { get; set; } = new DateTime(2026, 8, 18);

    [Column("SoTuan")]
    public int WeekNumber { get; set; } = 3;

    [Column("ThuTrongTuan")]
    public int DayOfWeek { get; set; } = 2;

    [Column("TietBatDau")]
    public int StartPeriod { get; set; } = 1;

    [Column("TietKetThuc")]
    public int EndPeriod { get; set; } = 4;

    [Column("TrangThai")]
    public EventStatus Status { get; set; } = EventStatus.Recorded;

    [Column("NguoiTaoId")]
    public int CreatedByUserId { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<EmergencyEventClass> AffectedClasses { get; set; } = new();
    public List<MakeupProposal> Proposals { get; set; } = new();
}

/// <summary>Bảng trung gian danh sách lớp bị huy động bởi sự kiện đột xuất (bảng dbo.LopAnhHuongSuKien).</summary>
[Table("LopAnhHuongSuKien")]
public class EmergencyEventClass
{
    public int Id { get; set; }

    [Column("SuKienDotXuatId")]
    public int EmergencyEventId { get; set; }
    public EmergencyEvent? EmergencyEvent { get; set; }

    [Column("LopHocId")]
    public int ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }
}

/// <summary>Phương án đề xuất học bù cho tiết bị ảnh hưởng (bảng dbo.DeXuatHocBu).</summary>
[Table("DeXuatHocBu")]
public class MakeupProposal
{
    public int Id { get; set; }

    [Column("SuKienDotXuatId")]
    public int EmergencyEventId { get; set; }
    public EmergencyEvent? EmergencyEvent { get; set; }

    [Column("BuoiHocBiAnhHuongId")]
    public int AffectedSlotId { get; set; }
    public ScheduleSlot? AffectedSlot { get; set; }

    [Column("TuanDeXuat")]
    public int ProposedWeekNumber { get; set; } = 3;

    [Column("ThuDeXuat")]
    public int ProposedDayOfWeek { get; set; }

    [Column("CaHocDeXuat")]
    public int ProposedSessionBlock { get; set; } = 1;

    [Column("TietBatDauDeXuat")]
    public int ProposedStartPeriod { get; set; }

    [Column("SoTiet")]
    public int PeriodCount { get; set; }

    [Column("PhongHocDeXuatId")]
    public int ProposedRoomId { get; set; }
    public Room? ProposedRoom { get; set; }

    [Column("LaThuBay")]
    public bool IsSaturday { get; set; }

    [Column("DiemDanhGia")]
    public int Score { get; set; }

    [Column("TrangThai")]
    public ProposalStatus Status { get; set; } = ProposalStatus.Proposed;

    [MaxLength(300)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;

    [Column("DaKhoa")]
    public bool IsLocked { get; set; }

    [Column("BaiHocId")]
    public int? LessonId { get; set; }
}

// ==================== NHÓM D5: LƯU VẾT & THÔNG BÁO ====================

/// <summary>Nhật ký lưu vết mọi điều chỉnh thời khóa biểu (bảng dbo.NhatKyLuuVet - BR12).</summary>
[Table("NhatKyLuuVet")]
public class ScheduleAuditLog
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int? AcademicTermId { get; set; }

    [Required, MaxLength(80)]
    [Column("LoaiDoiTuong")]
    public string EntityType { get; set; } = string.Empty;

    [Column("MaDoiTuong")]
    public int EntityId { get; set; }

    [Required, MaxLength(80)]
    [Column("LoaiHanhDong")]
    public string ActionType { get; set; } = string.Empty;

    [Column("GiaTriCuJson")]
    public string OldValueJson { get; set; } = string.Empty;

    [Column("GiaTriMoiJson")]
    public string NewValueJson { get; set; } = string.Empty;

    [MaxLength(400)]
    [Column("LyDo")]
    public string Reason { get; set; } = string.Empty;

    [Column("NguoiThucHienId")]
    public int PerformedByUserId { get; set; }

    [MaxLength(150)]
    [Column("TenNguoiThucHien")]
    public string PerformedByName { get; set; } = string.Empty;

    [Column("NguoiDuyetId")]
    public int? ApprovedByUserId { get; set; }

    [MaxLength(150)]
    [Column("TenNguoiDuyet")]
    public string? ApprovedByName { get; set; }

    [Column("ThoiGian")]
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

/// <summary>Thông báo hệ thống gửi tới người dùng / lớp (bảng dbo.ThongBaoHeThong).</summary>
[Table("ThongBaoHeThong")]
public class SystemNotification
{
    public int Id { get; set; }

    [Required, MaxLength(180)]
    [Column("TieuDe")]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    [Column("NoiDung")]
    public string Message { get; set; } = string.Empty;

    [Column("VaiTroNhan")]
    public UserRole? TargetRole { get; set; }

    [Column("NguoiNhanId")]
    public int? TargetUserId { get; set; }

    [Column("LopNhanId")]
    public int? TargetClassGroupId { get; set; }

    [Column("DaDoc")]
    public bool IsRead { get; set; }

    [Column("CanXacNhan")]
    public bool RequiresConfirmation { get; set; }

    [NotMapped]
    public bool IsConfirmedByCurrentUser { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Trạng thái đọc & xác nhận thông báo theo từng người dùng (bảng dbo.TrangThaiDocThongBao).</summary>
[Table("TrangThaiDocThongBao")]
public class NotificationReadState
{
    public int Id { get; set; }

    [Column("ThongBaoId")]
    public int NotificationId { get; set; }
    public SystemNotification? Notification { get; set; }

    [Column("NguoiDungId")]
    public int UserId { get; set; }
    public AppUser? User { get; set; }

    [Column("ThoiGianDoc")]
    public DateTime ReadAt { get; set; } = DateTime.UtcNow;

    [Column("DaXacNhan")]
    public bool IsConfirmed { get; set; }

    [Column("ThoiGianXacNhan")]
    public DateTime? ConfirmedAt { get; set; }
}

// ==================== NHÓM D6: TÀI KHOẢN & PHÂN QUYỀN ====================

/// <summary>Tài khoản đăng nhập hệ thống (bảng dbo.TaiKhoan).</summary>
[Table("TaiKhoan")]
public class AppUser
{
    public int Id { get; set; }

    [Required, MaxLength(60)]
    [Column("TenDangNhap")]
    public string Username { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    [Column("MatKhauBam")]
    public string PasswordHash { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    [Column("HoTen")]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(150)]
    [Column("Email")]
    public string Email { get; set; } = string.Empty;

    [MaxLength(30)]
    [Column("SoDienThoai")]
    public string Phone { get; set; } = string.Empty;

    [Column("VaiTro")]
    public UserRole Role { get; set; } = UserRole.SinhVien;

    [Column("DangHoatDong")]
    public bool IsActive { get; set; } = true;

    [Column("GiaoVienId")]
    public int? TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    [Column("LopHocId")]
    public int? ClassGroupId { get; set; }
    public ClassGroup? ClassGroup { get; set; }

    [Column("KhoaDonViId")]
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("LanDangNhapCuoi")]
    public DateTime? LastLoginAt { get; set; }

    [Column("BatBuocDoiMatKhau")]
    public bool MustChangePassword { get; set; }

    [MaxLength(64)]
    [Column("MaBaoMatPhien")]
    public string SecurityStamp { get; set; } = string.Empty;

    [Column("SoLanDangNhapSai")]
    public int FailedLoginCount { get; set; }

    [Column("KhoaDangNhapDenUtc")]
    public DateTime? LockoutEndUtc { get; set; }
}
