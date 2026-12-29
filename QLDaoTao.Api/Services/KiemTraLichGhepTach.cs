using System.Security.Cryptography;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public partial class DichVuTienTrinhVaKhaThi
{
    public async Task<AnhHuongGhepTach> XemTruocGhepTachAsync(KiemTraGhepTach request)
    {
        await using var db = await nhaMayDb.CreateDbContextAsync();
        return await KiemTraLichAsync(db, request, []);
    }

    // Dùng chung cho xem trước và kiểm tra lại trong giao dịch Serializable khi lưu.
    private static async Task<AnhHuongGhepTach> KiemTraLichAsync(UngDungDbContext db,
        KiemTraGhepTach req, List<int> remove)
    {
        var classes = req.ClassIds.Distinct().Order().ToArray();
        var subjects = req.SubjectIds.Distinct().Order().ToArray();
        var sourceClasses = await db.ClassGroups.AsNoTracking()
            .Where(c => classes.Contains(c.Id) && c.ClassType == ClassType.Thuong)
            .OrderBy(c => c.Id).Select(c => new { c.Id, c.Code, c.StudentCount }).ToListAsync();
        if (classes.Length == 0 || subjects.Length == 0 || classes.Length != req.ClassIds.Count ||
            subjects.Length != req.SubjectIds.Count || classes.Length == 1 && subjects.Length != 1 ||
            sourceClasses.Count != classes.Length)
            return new([], "Chọn lớp thường và môn học hợp lệ.");
        if (req.PlanId is int planId)
        {
            var plan = await db.TimetablePlans.AsNoTracking().SingleOrDefaultAsync(p =>
                p.Id == planId && p.AcademicTermId == req.AcademicTermId);
            if (plan is null || classes.Except(BoiCanhXepLich.TachDanhSachLopId(plan.ClassIdsJson)).Any())
                return new([], "Lớp không thuộc đợt đã chọn. Kiểm tra lại năm học và đợt.");
        }
        var assignments = await db.TeachingAssignments.AsNoTracking().Where(x =>
            x.AcademicTermId == req.AcademicTermId && classes.Contains(x.ClassGroupId) && subjects.Contains(x.SubjectId))
            .OrderBy(x => x.Id).ToListAsync();
        if (assignments.GroupBy(x => (x.ClassGroupId, x.SubjectId)).Any(g => g.Count() > 1))
            return new([], "Có nhiều phân công cho cùng lớp và môn. Kiểm tra lại trước khi ghép hoặc tách.");
        if (assignments.Count != classes.Length * subjects.Length)
            return new([], "Mỗi lớp cần có kế hoạch cho môn đã chọn. Kiểm tra bảng Danh sách môn theo lớp.");
        if (assignments.GroupBy(x => x.SubjectId).Any(g =>
            g.Select(x => (x.TotalPeriods, x.Semester == "CaNam" ? "Cả năm" : x.Semester, x.RequiredRoomType)).Distinct().Count() > 1))
            return new([], "Các lớp cần cùng học kỳ, tổng tiết và loại phòng cho mỗi môn học chung.");

        var assignmentIds = assignments.Select(x => x.Id).ToArray();
        if (await db.ScheduleSlots.AnyAsync(s => s.TeachingAssignmentId.HasValue &&
            assignmentIds.Contains(s.TeachingAssignmentId.Value) && s.TimetableVersion!.Status != TimetableStatus.Archived &&
            (s.TimetableVersion.AcademicTermId != req.AcademicTermId || !classes.Contains(s.ClassGroupId) || !subjects.Contains(s.SubjectId))))
            return new([], "Phân công được sử dụng trong lịch khác. Kiểm tra liên kết tại Bước 6.");
        var slots = await db.ScheduleSlots.AsNoTracking()
            .Where(s => s.TimetableVersion!.AcademicTermId == req.AcademicTermId &&
                classes.Contains(s.ClassGroupId) && subjects.Contains(s.SubjectId))
            .OrderBy(s => s.Id)
            .Select(s => new {
                s.Id, s.Revision, s.ClassGroupId, s.SubjectId, s.TeachingAssignmentId, s.TimetableVersionId,
                s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount, s.TeacherId, s.RoomId,
                s.IsExam, s.IsLocked, s.IsMakeup, s.Status, s.ExecutionStatus, s.ExecutedAt,
                s.ReplacedSlotId, s.EmergencyEventId, Code = s.ClassGroup!.Code, Subject = s.Subject!.ShortCode,
                s.TimetableVersion!.Name, s.TimetableVersion.PlanId, VersionStatus = s.TimetableVersion.Status,
                s.TimetableVersion.SignedAt, s.TimetableVersion.DigitalSignaturePath
            }).ToListAsync();
        var plans = await db.TimetablePlans.Where(p => p.AcademicTermId == req.AcademicTermId)
            .ToDictionaryAsync(p => p.Id, p => p.Name);
        var rows = slots.GroupBy(s => new { s.TimetableVersionId, s.Name, s.PlanId, s.VersionStatus, s.Code, s.Subject })
            .Select(g => new LichGhepTach(g.Key.TimetableVersionId, g.Key.Name,
                g.Key.PlanId is int id ? plans.GetValueOrDefault(id) ?? $"#{id}" : null,
                g.Key.VersionStatus, g.Key.Code, g.Key.Subject, g.Count(x => !x.IsExam), g.Count(x => x.IsExam))).ToList();
        var active = slots.Where(x => x.VersionStatus != TimetableStatus.Archived).ToList();
        if (active.Any(x => x.VersionStatus == TimetableStatus.Published))
            return new(rows, "Lịch đã công bố được giữ nguyên. Lập phương án điều chỉnh tại Điều chỉnh & học bù.");
        if (active.Any(x => x.VersionStatus == TimetableStatus.PendingApproval))
            return new(rows, "Lịch đang chờ duyệt. Tại Bước 7, chọn đúng phiên bản và bấm Trả lại nếu cần sửa. Sau đó xem lại ở Bước 2.");
        if (assignments.Any(x => x.IsYearPlanLocked))
            return new(rows, "Môn đã chốt. Bỏ chọn Chốt ở bảng bên dưới rồi bấm Lưu thay đổi.");
        foreach (var id in classes)
            if (await PhanCongDaKhoaAsync(db, req.AcademicTermId, id))
                return new(rows, "Đợt đã khóa phân công. Vào Bước 1, chọn đợt và bấm Mở khóa phân GV.");
        if (active.Count == 0) return new(rows);
        if (req.PlanId.HasValue && active.Any(x => x.PlanId.HasValue && x.PlanId != req.PlanId))
            return new(rows, "Có lịch thuộc đợt khác. Chọn Toàn năm để xem xét tất cả phiên bản liên quan trước khi gỡ.");
        foreach (var slot in active)
        {
            var label = $"{slot.Code} · {slot.Subject} · bản #{slot.TimetableVersionId} · tuần {slot.WeekNumber} · tiết {slot.StartPeriod}";
            if (slot.VersionStatus is not (TimetableStatus.Draft or TimetableStatus.Rejected) ||
                slot.SignedAt != null || !string.IsNullOrWhiteSpace(slot.DigitalSignaturePath))
                return new(rows, $"Bản #{slot.TimetableVersionId} đã ký hoặc không cho phép chỉnh sửa. Kiểm tra ở Bước 7.");
            if (slot.ExecutionStatus != SlotExecutionStatus.ChuaDay || slot.ExecutedAt != null)
                return new(rows, $"{label} đã ghi nhận thực hiện. Giữ nguyên lịch sử và lập phương án điều chỉnh.");
            if (slot.IsLocked)
                return new(rows, $"{label} đang bị khóa. Kiểm tra ở Bước 6 và mở khóa nếu được phép.");
            if (slot.IsMakeup || slot.Status != SlotStatus.Active || slot.ReplacedSlotId != null || slot.EmergencyEventId != null)
                return new(rows, $"{label} liên quan đến lịch hoãn hoặc học bù. Kiểm tra tại Điều chỉnh & học bù.");
        }

        var ids = active.Select(x => x.Id).ToList();
        if (await db.MakeupProposals.AnyAsync(x => ids.Contains(x.AffectedSlotId)) ||
            await db.ScheduleSlots.AnyAsync(x => x.ReplacedSlotId.HasValue && ids.Contains(x.ReplacedSlotId.Value)) ||
            await db.ScheduleChangeRequests.AnyAsync(x => ids.Contains(x.SourceSlotId) ||
                x.TargetSlotId.HasValue && ids.Contains(x.TargetSlotId.Value)))
            return new(rows, "Có đề xuất học bù hoặc đổi lịch liên quan. Không thể tự động gỡ các buổi này.");
        remove.AddRange(ids);
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { req.AcademicTermId, req.PlanId, sourceClasses, subjects, assignments, active })));
        return new(rows, null, token);
    }

    private static async Task<KetQuaXuLy?> XuLyLichAsync(UngDungDbContext db, KiemTraGhepTach req,
        string? confirmation, int userId, string? actor)
    {
        List<int> remove = [];
        var preview = await KiemTraLichAsync(db, req, remove);
        if (preview.Error != null) return KetQuaXuLy.Loi(preview.Error);
        if (confirmation != preview.RemovalToken)
            return KetQuaXuLy.Loi("Đã có lịch hoặc dữ liệu vừa thay đổi. Hãy xem trước và xác nhận lại các buổi cần gỡ.");
        if (remove.Count == 0) return null;
        if (userId <= 0) return KetQuaXuLy.Loi("Không xác định được người xác nhận gỡ lịch.");

        var slots = await db.ScheduleSlots.Where(x => remove.Contains(x.Id)).ToListAsync();
        foreach (var version in slots.GroupBy(x => x.TimetableVersionId))
            db.ScheduleAuditLogs.Add(new ScheduleAuditLog {
                AcademicTermId = req.AcademicTermId, EntityType = nameof(TimetableVersion), EntityId = version.Key,
                ActionType = req.ClassIds.Count == 1 ? "SplitClass" : "MergeClasses",
                OldValueJson = JsonSerializer.Serialize(version.ToList()), NewValueJson = JsonSerializer.Serialize(req),
                Reason = "Gỡ các buổi đã xác nhận ở Bước 2 để xếp lại sau khi ghép hoặc tách lớp",
                PerformedByUserId = userId, PerformedByName = actor ?? "Admin", Timestamp = DateTime.UtcNow
            });
        db.ScheduleSlots.RemoveRange(slots);
        await db.SaveChangesAsync();
        return null;
    }

    private static async Task ThayPhanCongAsync(UngDungDbContext db, List<TeachingAssignment> assignments)
    {
        foreach (var item in assignments)
        {
            if (await db.ScheduleSlots.AnyAsync(s => s.TeachingAssignmentId == item.Id))
                db.Entry(item).Property<bool>("DaLuuTru").CurrentValue = true;
            else db.TeachingAssignments.Remove(item);
        }
    }
}
