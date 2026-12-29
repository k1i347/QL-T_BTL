using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BaiTapLon.Models;

[Table("MonChuongTrinhKhung")]
public class MonChuongTrinhKhung
{
    public int Id { get; set; }
    [Required, MaxLength(30)] public string MajorCode { get; set; } = "";
    [Required, MaxLength(30)] public string CohortName { get; set; } = "";
    [Range(1, 8)] public int SemesterNumber { get; set; } = 1;
    [Range(1, int.MaxValue)] public int SubjectId { get; set; }
    [Range(1, int.MaxValue)] public int TotalPeriods { get; set; } = 45;
    [Range(1, 48)] public int PeriodsPerWeek { get; set; } = 4;
    public RoomType RoomType { get; set; } = RoomType.LyThuyet;
}

public record DongChuongTrinhNam(int SubjectId, string SubjectName, int SemesterNumber,
    int TotalPeriods, int PeriodsPerWeek, RoomType RoomType);
public record XemTruocChuongTrinhNam(int FirstSemester, int? IntakeYear, List<string> ClassCodes,
    List<DongChuongTrinhNam> Items, string? Error = null);
public record ChotChuongTrinhNamDto(int TermId, string MajorCode, string CohortName,
    int FirstSemester, List<DongChuongTrinhNam> Items);

public record PhanBoMonNam(int TermId, string MajorCode, string CohortName, int? ProgramId,
    string Semester, List<int> FrameworkIds);
public record XepThuTuMon(int ProgramId, int ItemId, int Direction);
public record ViTriMonNam(int SubjectId, int ProgramId, int TermId, string AcademicYear, string Semester, string Version);
