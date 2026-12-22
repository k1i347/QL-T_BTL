namespace BaiTapLon.Models;

public class RoomClosure
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public int RoomId { get; set; }
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public int FromPeriod { get; set; }
    public int ToPeriod { get; set; }
    public string Reason { get; set; } = "";
}

public class ScheduleChange
{
    public int Id { get; set; }
    public int VersionId { get; set; }
    public int SlotId { get; set; }
    public int? EventId { get; set; }
    public string ClassName { get; set; } = "";
    public string SubjectName { get; set; } = "";
    public string TeacherName { get; set; } = "";
    public DateTime EventDate { get; set; }
    public string Title { get; set; } = "";
    public string Details { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
    public string Operator { get; set; } = "";
    public bool RoomOnly { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class DongSuKienThongKe
{
    public bool IsTeacherBusy { get; set; }
    public int? ScheduleChangeId { get; set; }
    public int? EventId { get; set; }
    public int? UnavailabilityId { get; set; }
    public string Title { get; set; } = "";
    public string Details { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string SubjectName { get; set; } = "";
    public string TeacherName { get; set; } = "";
    public DateTime? EventDate { get; set; }
    public string DateLabel { get; set; } = "";
    public string PeriodText { get; set; } = "";
    public int DayOfWeek { get; set; }
    public bool IsApproved { get; set; }
    public int ConflictCount { get; set; }
    public DateTime SortKey { get; set; }
}