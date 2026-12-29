using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BaiTapLon.Models;

// ==================== 7 THỰC THỂ NGHIỆP VỤ QLXL (C500) ====================

/// <summary>Quan hệ lớp cha - con (ghép lớp học chung / tách nhóm thực hành) - bảng dbo.QuanHeLop.</summary>
[Table("QuanHeLop")]
public class ClassRelation
{
    public int Id { get; set; }

    [Column("LopChaId")]
    public int ParentClassId { get; set; }
    public ClassGroup? ParentClass { get; set; }

    [Column("LopConId")]
    public int ChildClassId { get; set; }
    public ClassGroup? ChildClass { get; set; }

    [Column("KieuQuanHe")]
    public ClassRelationType RelationType { get; set; } = ClassRelationType.GhepLop;
}

/// <summary>Bài học chi tiết trong môn học (Chương trình khung Mức 2) - bảng dbo.BaiHoc.</summary>
[Table("BaiHoc")]
public class Lesson
{
    public int Id { get; set; }

    [Column("MonHocId")]
    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }

    [Column("ThuTu")]
    public int OrderIndex { get; set; } = 1;

    [Required, MaxLength(200)]
    [Column("TenBai")]
    public string Title { get; set; } = string.Empty;

    [Column("SoTiet")]
    public int Periods { get; set; } = 5;

    [Column("LoaiPhong")]
    public RoomType RoomType { get; set; } = RoomType.LyThuyet;

    [Column("KhoaChuTriId")]
    public int? HostDepartmentId { get; set; }
    public Department? HostDepartment { get; set; }

    [MaxLength(250)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>Phân công chuyên môn giảng viên theo từng bài học - bảng dbo.GiaoVienBaiHoc.</summary>
[Table("GiaoVienBaiHoc")]
public class TeacherLesson
{
    public int Id { get; set; }

    [Column("GiaoVienId")]
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    [Column("BaiHocId")]
    public int LessonId { get; set; }
    public Lesson? Lesson { get; set; }

    [Column("LaChinh")]
    public bool IsPrimary { get; set; } = true;
}

/// <summary>Sự kiện nghỉ học riêng theo nhóm lớp (dân vận, thực tế cơ sở, huấn luyện) - bảng dbo.SuKienNghiRiengLop.</summary>
[Table("SuKienNghiRiengLop")]
public class ClassLeaveEvent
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

    [Column("NgayBatDau")]
    public DateTime StartDate { get; set; } = DateTime.Today;

    [Column("NgayKetThuc")]
    public DateTime EndDate { get; set; } = DateTime.Today;

    [Column("DanhSachLopIdJson")]
    public string ClassIdsJson { get; set; } = "[]";

    [Column("DaDuyet")]
    public bool IsApproved { get; set; } = true;

    [Column("NguoiTaoId")]
    public int CreatedByUserId { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Đợt xếp thời khóa biểu 7 bước theo mô hình TienTrinh / TaoTkb của QLXL - bảng dbo.DotXepThoiKhoaBieu.</summary>
[Table("DotXepThoiKhoaBieu")]
public class TimetablePlan
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }

    [Required, MaxLength(180)]
    [Column("TenDot")]
    public string Name { get; set; } = string.Empty;

    [Column("BuocHienTai")]
    public WorkflowStep CurrentStep { get; set; } = WorkflowStep.KhoiTao;

    [Column("Hk1TuNgay")]
    public DateTime? Semester1Start { get; set; }

    [Column("Hk1DenNgay")]
    public DateTime? Semester1End { get; set; }

    [Column("ThiHk1TuNgay")]
    public DateTime? Exam1Start { get; set; }

    [Column("ThiHk1DenNgay")]
    public DateTime? Exam1End { get; set; }

    [Column("Hk2TuNgay")]
    public DateTime? Semester2Start { get; set; }

    [Column("Hk2DenNgay")]
    public DateTime? Semester2End { get; set; }

    [Column("ThiHk2TuNgay")]
    public DateTime? Exam2Start { get; set; }

    [Column("ThiHk2DenNgay")]
    public DateTime? Exam2End { get; set; }

    [MaxLength(200)]
    [Column("CanBoPhuTrach")]
    public string Coordinators { get; set; } = string.Empty;

    [Column("DanhSachLopIdJson")]
    public string ClassIdsJson { get; set; } = "[]";

    [Column("DaKhoaPhanGiaoVien")]
    public bool IsTeacherAssignmentLocked { get; set; }

    [Column("PhienBanThoiKhoaBieuId")]
    public int? TimetableVersionId { get; set; }
    public TimetableVersion? TimetableVersion { get; set; }

    [MaxLength(400)]
    [Column("GhiChu")]
    public string Notes { get; set; } = string.Empty;

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("NgayCapNhat")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Phiếu đề xuất đổi lịch giảng dạy 2 cấp (GV -> Khoa -> Phòng QLĐT) - bảng dbo.YeuCauDoiLich.</summary>
[Table("YeuCauDoiLich")]
public class ScheduleChangeRequest
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }

    [Column("PhienBanThoiKhoaBieuId")]
    public int TimetableVersionId { get; set; }

    [Column("LoaiYeuCau")]
    public ScheduleChangeType RequestType { get; set; } = ScheduleChangeType.DoiCaTrong;

    [Column("BuoiHocGocId")]
    public int SourceSlotId { get; set; }

    [Column("BuoiHocBiDoiId")]
    public int? TargetSlotId { get; set; }

    [Column("RevisionBuoiGoc")]
    public int? SourceRevision { get; set; }

    [Column("RevisionBuoiDich")]
    public int? TargetRevision { get; set; }

    [Column("PhienBanApDungId")]
    public int? AppliedVersionId { get; set; }

    [Column("NguoiDeXuatId")]
    public int RequestedByUserId { get; set; }

    [Column("KhoaDeXuatId")]
    public int? SourceDepartmentId { get; set; }

    [Column("KhoaBiDoiId")]
    public int? TargetDepartmentId { get; set; }

    [Column("TuanMoi")]
    public int NewWeekNumber { get; set; }

    [Column("ThuMoi")]
    public int NewDayOfWeek { get; set; }

    [Column("TietBatDauMoi")]
    public int NewStartPeriod { get; set; }

    [Column("PhongMoiId")]
    public int NewRoomId { get; set; }

    [MaxLength(400)]
    [Column("LyDo")]
    public string Reason { get; set; } = string.Empty;

    [Column("TrangThaiKhoaNguon")]
    public ApprovalStepStatus SourceDeptStatus { get; set; } = ApprovalStepStatus.Pending;

    [Column("TrangThaiKhoaDich")]
    public ApprovalStepStatus TargetDeptStatus { get; set; } = ApprovalStepStatus.NotRequired;

    [Column("TrangThaiDaoTao")]
    public ApprovalStepStatus TrainingDeptStatus { get; set; } = ApprovalStepStatus.Pending;

    [MaxLength(400)]
    [Column("LyDoTuChoi")]
    public string RejectReason { get; set; } = string.Empty;

    [MaxLength(150)]
    [Column("NguoiDuyetKhoa")]
    public string? ApprovedByDeptName { get; set; }

    [MaxLength(150)]
    [Column("NguoiDuyetKhoaDich")]
    public string? ApprovedByTargetDeptName { get; set; }

    [MaxLength(150)]
    [Column("NguoiDuyetDaoTao")]
    public string? ApprovedByTrainingName { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("NgayCapNhat")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Phiếu đăng ký mượn phòng học 2 cấp (GV -> Khoa -> Phòng QLĐT) - bảng dbo.YeuCauMuonPhong.</summary>
[Table("YeuCauMuonPhong")]
public class RoomBookingRequest
{
    public int Id { get; set; }

    [Column("NamHocId")]
    public int AcademicTermId { get; set; }

    [Column("PhongHocId")]
    public int RoomId { get; set; }

    [Column("NguoiMuonId")]
    public int RequestedByUserId { get; set; }

    [Column("GiaoVienId")]
    public int? TeacherId { get; set; }

    [Column("KhoaDonViId")]
    public int? DepartmentId { get; set; }

    [Column("LopHocId")]
    public int? ClassGroupId { get; set; }

    [Column("MonHocId")]
    public int? SubjectId { get; set; }

    [Column("TuNgay")]
    public DateTime FromDate { get; set; } = DateTime.Today;

    [Column("DenNgay")]
    public DateTime ToDate { get; set; } = DateTime.Today;

    [Column("TuTiet")]
    public int FromPeriod { get; set; } = 1;

    [Column("DenTiet")]
    public int ToPeriod { get; set; } = 4;

    [Column("SoLuongNguoi")]
    public int AttendeeCount { get; set; } = 30;

    [MaxLength(400)]
    [Column("LyDo")]
    public string Reason { get; set; } = string.Empty;

    [Column("TrangThaiKhoa")]
    public ApprovalStepStatus DeptStatus { get; set; } = ApprovalStepStatus.Pending;

    [Column("TrangThaiDaoTao")]
    public ApprovalStepStatus TrainingStatus { get; set; } = ApprovalStepStatus.Pending;

    [MaxLength(400)]
    [Column("LyDoTuChoi")]
    public string RejectReason { get; set; } = string.Empty;

    [MaxLength(150)]
    [Column("NguoiDuyetKhoa")]
    public string? ApprovedByDeptName { get; set; }

    [MaxLength(150)]
    [Column("NguoiDuyetDaoTao")]
    public string? ApprovedByTrainingName { get; set; }

    [Column("RoomClosureId")]
    public int? RoomClosureId { get; set; }

    [Column("NgayTao")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("NgayCapNhat")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ==================== DTO ĐÁNH GIÁ ĐỘ KHẢ THI, VẬN HÀNH & THỐNG KÊ QLXL ====================

public class ChiTietKhaThiLop
{
    public int ClassGroupId { get; set; }
    public string MaLop { get; set; } = "";
    public string TenLop { get; set; } = "";
    public int TongTietYeuCau { get; set; }
    public int QuyTietKhaDung { get; set; }
    public int SoNgayNghiChung { get; set; }
    public int SoNgayNghiRieng { get; set; }
    public double TyLePhanTram { get; set; }
    public string TrangThai { get; set; } = "KhaThi";
}

public class ChiTietKhaThiPhong
{
    public RoomType LoaiPhong { get; set; }
    public string TenLoaiPhong { get; set; } = "";
    public int SoPhongKhaDung { get; set; }
    public int TongTietYeuCau { get; set; }
    public int TongSucChuaTiet { get; set; }
    public double TyLePhanTram { get; set; }
    public string TrangThai { get; set; } = "KhaThi";
}

public class ChiTietKhaThiGiaoVien
{
    public int TeacherId { get; set; }
    public string MaGiaoVien { get; set; } = "";
    public string HoTen { get; set; } = "";
    public string TenKhoa { get; set; } = "";
    public int TongTietPhanCong { get; set; }
    public int QuyTietKhaDung { get; set; }
    public double TyLePhanTram { get; set; }
    public string TrangThai { get; set; } = "KhaThi";
}

public class ChiTietKhaThiDot
{
    public int PhaseNumber { get; set; }
    public string TenDot { get; set; } = "";
    public int TuanBatDau { get; set; }
    public int TuanKetThuc { get; set; }
    public string DoiTuong { get; set; } = ""; // Lop | LoaiPhong | GiaoVien
    public string TenDoiTuong { get; set; } = "";
    public int TongTietYeuCau { get; set; }
    public int QuyTietKhaDung { get; set; }
    public double TyLePhanTram { get; set; }
    public string TrangThai { get; set; } = "KhaThi";
}

public class BaoCaoDoKhaThi
{
    public bool DuDuLieuKiemTra { get; set; } = true;
    public int AcademicTermId { get; set; }
    public int? PlanId { get; set; }
    public string KetLuanChung { get; set; } = "KhaThi";
    public string NhanKetLuan { get; set; } = "Khả thi";
    public double TyLeLapDayLopMax { get; set; }
    public double TyLeTaiPhongMax { get; set; }
    public double TyLeTaiGiaoVienMax { get; set; }
    public int TongPhanCong { get; set; }
    public int SoPhanCongChuaGv { get; set; }
    public List<string> DiemNghen { get; set; } = new();
    public List<string> KhuyenNghi { get; set; } = new();
    public List<ChiTietKhaThiLop> DanhSachLop { get; set; } = new();
    public List<ChiTietKhaThiPhong> DanhSachLoaiPhong { get; set; } = new();
    public List<ChiTietKhaThiGiaoVien> DanhSachGiaoVien { get; set; } = new();
    public List<ChiTietKhaThiDot> DanhSachTheoDot { get; set; } = new();
}

public class SwapCandidateDto
{
    public int SlotId { get; set; }
    public int WeekNumber { get; set; }
    public int DayOfWeek { get; set; }
    public int StartPeriod { get; set; }
    public int PeriodCount { get; set; }
    public int RoomId { get; set; }
    public string RoomCode { get; set; } = "";
    public int ClassGroupId { get; set; }
    public string ClassCode { get; set; } = "";
    public int SubjectId { get; set; }
    public string SubjectShortCode { get; set; } = "";
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = "";
    public int? DepartmentId { get; set; }
    public bool IsExam { get; set; }
    public string Label { get; set; } = "";
}

public record XacNhanThucHienBuoiDto(SlotExecutionStatus ExecutionStatus, string? Note = null);

public class ThongBaoPhanTrangDto
{
    public List<SystemNotification> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int UnreadCount { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 30;
}

public class KetQuaKiemTraDauVaoDot
{
    public int PlanId { get; set; }
    public int SoLopThamGia { get; set; }
    public int SoLopCoCtk { get; set; }
    public int SoSuKienNghiChung { get; set; }
    public int SoSuKienNghiRieng { get; set; }
    public int SoPhanCongNam { get; set; }
    public int SoPhanCongChuaGv { get; set; }
    public int SoHocPhanDuKien { get; set; }
    public int SoHocPhanThieuPhanNam { get; set; }
    public int SoHocPhanThieuTiet { get; set; }
    public int SoHocPhanTrungLap { get; set; }
    public List<string> DanhSachThieuChiTiet { get; set; } = new();
    public List<string> CanhBao { get; set; } = new();
    public bool SanSang => CanhBao.Count == 0;
}

public class TienDoPhanCongKhoaDto
{
    public int DepartmentId { get; set; }
    public string MaKhoa { get; set; } = "";
    public string TenKhoa { get; set; } = "";
    public int TongPhanCong { get; set; }
    public int DaPhanGiaoVien { get; set; }
    public int ChuaPhanGiaoVien { get; set; }
    public double TyLeHoanThanh { get; set; }
    public int SoHocPhanDuKien { get; set; }
    public string TrangThaiTienDo { get; set; } = "KhongThamGia";
}

public record TrangThaiKhoaPhanCongDto(
    int AssignmentId,
    bool DaKhoa,
    string LyDoKhoa,
    string TenDotKhoa,
    string LopGocGayKhoa);

public class TanSuatDonViChiTietDto
{
    public string MaLop { get; set; } = "";
    public string TenLop { get; set; } = "";
    public string MaMon { get; set; } = "";
    public string TenMon { get; set; } = "";
    public int SoTiet { get; set; }
    public int SoTinChi { get; set; }
    public int TeacherId { get; set; }
    public string MaGiaoVien { get; set; } = "";
    public string HoTen { get; set; } = "";
}

public class TanSuatGiaoVienTongHopDto
{
    public int TeacherId { get; set; }
    public string MaGiaoVien { get; set; } = "";
    public string HoTen { get; set; } = "";
    public int TongTiet { get; set; }
    public int TongTinChi { get; set; }
    public int SoHocPhan { get; set; }
    public int SoLop { get; set; }
}

public class KetQuaTanSuatDonViDto
{
    public List<TanSuatDonViChiTietDto> ChiTiet { get; set; } = new();
    public List<TanSuatGiaoVienTongHopDto> TongHopGiaoVien { get; set; } = new();
}

public class OMatDoLichDto
{
    public int WeekNumber { get; set; }
    public int DayOfWeek { get; set; }
    public int SessionBlock { get; set; }
    public int SoBuoi { get; set; }
    public int TongTiet { get; set; }
    public string MoTa { get; set; } = "";
}

public class PhongTrongToaNhaDto
{
    public int RoomId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Building { get; set; } = "";
    public int Capacity { get; set; }
    public RoomType RoomType { get; set; }
    public bool ConTrong { get; set; }
    public bool DuSucChua { get; set; }
    public string LyDoBan { get; set; } = "";
}

public class YeuCauDoiLichViewDto
{
    public ScheduleChangeRequest Request { get; set; } = new();
    public string ClassCode { get; set; } = "";
    public string SubjectName { get; set; } = "";
    public string SourceTeacherName { get; set; } = "";
    public string TargetTeacherName { get; set; } = "";
    public string SourceDeptName { get; set; } = "";
    public string TargetDeptName { get; set; } = "";
    public string OldSlotLabel { get; set; } = "";
    public string NewSlotLabel { get; set; } = "";
    public string RequestedByName { get; set; } = "";
    public bool IsExam { get; set; }
    public string SecondProctorName { get; set; } = "";
    public string RequestedByRoleLabel { get; set; } = "";
}

public class YeuCauMuonPhongViewDto
{
    public RoomBookingRequest Request { get; set; } = new();
    public string RoomCode { get; set; } = "";
    public string RoomName { get; set; } = "";
    public string Building { get; set; } = "";
    public string DepartmentName { get; set; } = "";
    public string RequesterName { get; set; } = "";
    public string ClassCode { get; set; } = "";
    public string SubjectName { get; set; } = "";
    public string RequesterRoleLabel { get; set; } = "";
    public string? LyDoKhongTheDuyet { get; set; }
}

public record SoLuongChoDuyetDto(int ChoDuyetDoiLichHoc, int ChoDuyetDoiLichThi, int ChoDuyetMuonPhong)
{
    public int Tong => ChoDuyetDoiLichHoc + ChoDuyetDoiLichThi + ChoDuyetMuonPhong;
}

public class HocVienTraCuuDto
{
    public int UserId { get; set; }
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public int? ClassGroupId { get; set; }
    public string ClassCode { get; set; } = "";
}

// Request DTOs
public record KeoPhanNamDto(int AcademicTermId, int? ClassGroupId = null, int? PlanId = null, bool ChiLayDaChot = false);
public record XemTruocKeHoachLop(int SoLop, int SoDongMoi, string? Loi = null);
public record GhepLopHocChungDto(int AcademicTermId, List<int> ChildClassIds, List<int> SubjectIds, string MergedClassCode, string MergedClassName, string? ConfirmRemoval = null, int? PlanId = null);
public record TachLopThucHanhDto(int AcademicTermId, int ParentClassId, int SubjectId, int SplitCount = 2, string? ConfirmRemoval = null, int? PlanId = null);
public record CapNhatCauHinhMonItem(int AssignmentId, bool IsManualOnly, int Priority, int SessionLength, int PreferredPhase, string Semester, bool IsYearPlanLocked);
public record PhanCongGiaoVienKhoaDto(int AssignmentId, int TeacherId);
public record TaoYeuCauDoiLichDto(
    int AcademicTermId,
    int TimetableVersionId,
    ScheduleChangeType RequestType,
    int SourceSlotId,
    int? TargetSlotId,
    int NewWeekNumber,
    int NewDayOfWeek,
    int NewStartPeriod,
    int NewRoomId,
    string Reason,
    bool ReplaceExisting = false);
public record DuyetHaiCapDto(bool Approved, [MaxLength(400, ErrorMessage = "Lý do từ chối tối đa 400 ký tự.")] string? RejectReason = null);
public record TaoYeuCauMuonPhongDto(
    int AcademicTermId,
    int RoomId,
    int? ClassGroupId,
    int? SubjectId,
    DateTime FromDate,
    DateTime ToDate,
    int FromPeriod,
    int ToPeriod,
    int AttendeeCount,
    string Reason);
public record GanGvBaiHocDto(int TeacherId, int LessonId, bool IsPrimary = true);

public record KiemTraGhepTach(int AcademicTermId, List<int> ClassIds, List<int> SubjectIds, int? PlanId = null);
public record LichGhepTach(int VersionId, string VersionName, string? PlanName, TimetableStatus Status,
    string ClassCode, string Subject, int Lessons, int Exams);
public record AnhHuongGhepTach(List<LichGhepTach> Rows, string? Error = null, string? RemovalToken = null);
