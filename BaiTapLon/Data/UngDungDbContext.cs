using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Data;

/// <summary>
/// Lớp DbContext kết nối Entity Framework Core với Cơ sở dữ liệu SQL Server (QuanLyThoiKhoaBieu).
/// </summary>
public class UngDungDbContext : DbContext
{
    public UngDungDbContext(DbContextOptions<UngDungDbContext> tuyChonKetNoi) : base(tuyChonKetNoi)
    {
    }

    // Nhóm D1: Danh mục nền
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<AcademicTerm> AcademicTerms => Set<AcademicTerm>();
    public DbSet<ClassGroup> ClassGroups => Set<ClassGroup>();
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<RoomClosure> RoomClosures => Set<RoomClosure>();
    public DbSet<ScheduleChange> ScheduleChanges => Set<ScheduleChange>();
    public DbSet<Room> Rooms => Set<Room>();

    // Nhóm D2: Đào tạo & Ràng buộc
    public DbSet<TrainingProgram> TrainingPrograms => Set<TrainingProgram>();
    public DbSet<CurriculumItem> CurriculumItems => Set<CurriculumItem>();
    public DbSet<TeachingAssignment> TeachingAssignments => Set<TeachingAssignment>();
    public DbSet<TeacherUnavailability> TeacherUnavailabilities => Set<TeacherUnavailability>();
    public DbSet<AnnualCalendarEvent> AnnualCalendarEvents => Set<AnnualCalendarEvent>();
    public DbSet<ScheduleConfig> ScheduleConfigs => Set<ScheduleConfig>();

    // Nhóm D3: Thời khóa biểu 52 tuần
    public DbSet<TimetableVersion> TimetableVersions => Set<TimetableVersion>();
    public DbSet<ScheduleSlot> ScheduleSlots => Set<ScheduleSlot>();

    // Nhóm D4: Sự kiện đột xuất & Học bù
    public DbSet<EmergencyEvent> EmergencyEvents => Set<EmergencyEvent>();
    public DbSet<EmergencyEventClass> EmergencyEventClasses => Set<EmergencyEventClass>();
    public DbSet<MakeupProposal> MakeupProposals => Set<MakeupProposal>();

    // Nhóm D5: Lưu vết & Thông báo
    public DbSet<ScheduleAuditLog> ScheduleAuditLogs => Set<ScheduleAuditLog>();
    public DbSet<SystemNotification> SystemNotifications => Set<SystemNotification>();

    // Nhóm D6: Tài khoản & Phân quyền
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void OnModelCreating(ModelBuilder boXayDungMoHinh)
    {
        base.OnModelCreating(boXayDungMoHinh);

        boXayDungMoHinh.Entity<ScheduleSlot>().Property(x=>x.Revision).HasDefaultValue(0);
        // Khai báo Trigger SQL Server để EF Core tương thích hoàn toàn khi INSERT/UPDATE (không dùng OUTPUT thiếu INTO)
        boXayDungMoHinh.Entity<Teacher>().ToTable("GiaoVien", tb => tb.HasTrigger("trg_GiaoVien_SauKhiThem_TuTaoTaiKhoan"));
        boXayDungMoHinh.Entity<ScheduleSlot>().ToTable("BuoiHoc", tb => tb.HasTrigger("trg_BuoiHoc_SauKhiSua_GhiNhatKy"));

        // Chỉ mục duy nhất cho các mã định danh
        boXayDungMoHinh.Entity<Department>().HasIndex(khoa => khoa.Code).IsUnique();
        boXayDungMoHinh.Entity<ClassGroup>().HasIndex(lop => lop.Code).IsUnique();
        boXayDungMoHinh.Entity<Teacher>().HasIndex(giaoVien => giaoVien.Code).IsUnique();
        boXayDungMoHinh.Entity<Subject>().HasIndex(monHoc => monHoc.Code).IsUnique();
        boXayDungMoHinh.Entity<Room>().HasIndex(phongHoc => phongHoc.Code).IsUnique();
        boXayDungMoHinh.Entity<AppUser>().HasIndex(taiKhoan => taiKhoan.Username).IsUnique();
        boXayDungMoHinh.Entity<ScheduleConfig>().HasIndex(cauHinh => cauHinh.AcademicTermId).IsUnique();

        // Chỉ mục tăng tốc truy vấn lịch theo Phiên bản - Tuần - Thứ - Tiết
        boXayDungMoHinh.Entity<ScheduleSlot>()
            .HasIndex(buoiHoc => new { buoiHoc.TimetableVersionId, buoiHoc.WeekNumber, buoiHoc.DayOfWeek, buoiHoc.StartPeriod })
            .HasDatabaseName("IX_BuoiHoc_PhienBan_Tuan_Thu_Tiet");

        // Các khóa ngoại sử dụng Restrict / NoAction để tránh lỗi Multiple Cascade Paths của SQL Server
        boXayDungMoHinh.Entity<TrainingProgram>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<CurriculumItem>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<CurriculumItem>().HasOne(x => x.TrainingProgram).WithMany(p => p.Items).HasForeignKey(x => x.TrainingProgramId).OnDelete(DeleteBehavior.Cascade);
        boXayDungMoHinh.Entity<CurriculumItem>().HasOne(x => x.ClassGroup).WithMany().HasForeignKey(x => x.ClassGroupId).IsRequired(false).OnDelete(DeleteBehavior.SetNull);
        boXayDungMoHinh.Entity<TeachingAssignment>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<TeacherUnavailability>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<AnnualCalendarEvent>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<ScheduleConfig>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<TimetableVersion>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<EmergencyEvent>().HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);

        boXayDungMoHinh.Entity<ScheduleSlot>().HasOne(x => x.TimetableVersion).WithMany(v => v.Slots).HasForeignKey(x => x.TimetableVersionId).OnDelete(DeleteBehavior.Cascade);
        boXayDungMoHinh.Entity<ScheduleSlot>().HasOne(x => x.TeachingAssignment).WithMany().HasForeignKey(x => x.TeachingAssignmentId).OnDelete(DeleteBehavior.NoAction);
        boXayDungMoHinh.Entity<ScheduleSlot>().HasOne(x => x.ClassGroup).WithMany().HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<ScheduleSlot>().HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<ScheduleSlot>().HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<ScheduleSlot>().HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);

        boXayDungMoHinh.Entity<EmergencyEventClass>().HasOne(x => x.EmergencyEvent).WithMany(e => e.AffectedClasses).HasForeignKey(x => x.EmergencyEventId).OnDelete(DeleteBehavior.Cascade);
        boXayDungMoHinh.Entity<EmergencyEventClass>().HasOne(x => x.ClassGroup).WithMany().HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Restrict);

        boXayDungMoHinh.Entity<MakeupProposal>().HasOne(x => x.EmergencyEvent).WithMany(e => e.Proposals).HasForeignKey(x => x.EmergencyEventId).OnDelete(DeleteBehavior.Cascade);
        boXayDungMoHinh.Entity<MakeupProposal>().HasOne(x => x.AffectedSlot).WithMany().HasForeignKey(x => x.AffectedSlotId).OnDelete(DeleteBehavior.NoAction);
        boXayDungMoHinh.Entity<MakeupProposal>().HasOne(x => x.ProposedRoom).WithMany().HasForeignKey(x => x.ProposedRoomId).OnDelete(DeleteBehavior.Restrict);

        boXayDungMoHinh.Entity<ClassGroup>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<Teacher>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<Subject>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);

        boXayDungMoHinh.Entity<TeachingAssignment>().HasOne(x => x.ClassGroup).WithMany().HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<TeachingAssignment>().HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        boXayDungMoHinh.Entity<TeachingAssignment>().HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);

        boXayDungMoHinh.Entity<AppUser>().HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.SetNull);
        boXayDungMoHinh.Entity<AppUser>().HasOne(x => x.ClassGroup).WithMany().HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.SetNull);
    }
}
