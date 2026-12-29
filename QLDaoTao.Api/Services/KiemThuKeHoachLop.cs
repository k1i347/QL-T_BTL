using BaiTapLon.Controllers;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

internal static class KiemThuKeHoachLop
{
    internal static async Task ChayAsync(IDbContextFactory<UngDungDbContext> factory, int admin,
        List<(string, bool, string)> results)
    {
        await using var db = await factory.CreateDbContextAsync();
        var workflow = new DichVuTienTrinhVaKhaThi(factory);
        var term = new AcademicTerm { AcademicYear = "AT100", Name = "AT100", StartDate = new(2033, 9, 1), EndDate = new(2034, 8, 31) };
        var teacher = await db.Teachers.FirstAsync();
        var room = await db.Rooms.FirstAsync();
        var subjects = await db.Subjects.OrderBy(s => s.Id).Take(3).ToListAsync();
        ClassGroup MakeClass(string code, int size) => new() {
            Code = code, Name = code, DepartmentId = teacher.DepartmentId, StudentCount = size,
            CohortYear = 2032, MajorCode = "AT100", MajorName = "AT100", CohortName = "AT100"
        };
        var a = MakeClass("AT100-A", 20);
        var b = MakeClass("AT100-B", 21);
        db.AddRange(term, a, b);
        await db.SaveChangesAsync();
        TeachingAssignment Plan(ClassGroup c, int i) => new() {
            AcademicTermId = term.Id, ClassGroupId = c.Id, TeacherId = teacher.Id, SubjectId = subjects[i].Id,
            RequiredRoomCapacity = c.StudentCount, TotalPeriods = 30, PeriodsPerWeek = 4
        };
        var x = Plan(a, 0);
        var y = Plan(b, 0);
        var z = Plan(b, 1);
        db.AddRange(x, y, z);
        await db.SaveChangesAsync();
        ScheduleSlot Slot(TeachingAssignment assignment, int week, bool exam = false) => new() {
            ClassGroupId = assignment.ClassGroupId, SubjectId = assignment.SubjectId, TeachingAssignmentId = assignment.Id,
            WeekNumber = week, TeacherId = teacher.Id, RoomId = room.Id, DayOfWeek = 2, IsExam = exam
        };
        var version = new TimetableVersion { Name = "AT100", AcademicTermId = term.Id, CreatedByUserId = admin,
            Status = TimetableStatus.PendingApproval, Slots = [Slot(x,1), Slot(y,2), Slot(y,3,true), Slot(z,4)] };
        var archived = new TimetableVersion { Name = "AT100-LT", AcademicTermId = term.Id, CreatedByUserId = admin,
            Status = TimetableStatus.Archived, Slots = [Slot(x,1)] };
        db.AddRange(version, archived);
        await db.SaveChangesAsync();

        var req = new KiemTraGhepTach(term.Id, [a.Id,b.Id], [x.SubjectId]);
        var dto = new GhepLopHocChungDto(term.Id, req.ClassIds, req.SubjectIds, "AT100-G", "AT100-G");
        var pending = await workflow.XemTruocGhepTachAsync(req);
        var denied = await workflow.GhepLopHocChungAsync(dto, admin);
        version.Status = TimetableStatus.Published;
        await db.SaveChangesAsync();
        var published = await workflow.XemTruocGhepTachAsync(req);
        version.Status = TimetableStatus.Rejected;
        version.Slots.First().IsLocked = true;
        await db.SaveChangesAsync();
        var locked = await workflow.XemTruocGhepTachAsync(req);
        results.Add(("AT100", pending.Error != null && pending.Rows.Sum(r => r.Exams) == 1 &&
            !denied.ThanhCong && published.Error != null && locked.Error != null,
            "Chặn lịch chờ duyệt, đã công bố và buổi khóa, thống kê cả ca thi."));
        version.Slots.First().IsLocked = false;
        await db.SaveChangesAsync();
        var preview = await workflow.XemTruocGhepTachAsync(req);
        var noConfirm = await workflow.GhepLopHocChungAsync(dto, admin);
        version.Slots.First().Revision++;
        await db.SaveChangesAsync();
        var stale = await workflow.GhepLopHocChungAsync(dto with { ConfirmRemoval = preview.RemovalToken }, admin);
        var current = await workflow.XemTruocGhepTachAsync(req);
        dto = dto with { ConfirmRemoval = current.RemovalToken };
        var badCode = await workflow.GhepLopHocChungAsync(dto with { MergedClassCode = a.Code }, admin);
        var originalCount = await db.ScheduleSlots.CountAsync(s => s.TimetableVersionId == version.Id);
        var merged = await workflow.GhepLopHocChungAsync(dto, admin);
        results.Add(("AT101", !noConfirm.ThanhCong && !stale.ThanhCong && !badCode.ThanhCong &&
            originalCount == 4 && merged.ThanhCong && await db.ScheduleSlots.CountAsync(s => s.TimetableVersionId == version.Id) == 1 &&
            await db.ScheduleSlots.AnyAsync(s => s.TimetableVersionId == archived.Id && s.TeachingAssignmentId == x.Id) &&
            !await db.TeachingAssignments.AnyAsync(t => t.Id == x.Id) &&
            await db.TeachingAssignments.AnyAsync(t => t.ClassGroup!.Code == "AT100-G" && t.RequiredRoomCapacity == 41),
            $"Xác nhận, chống dữ liệu cũ, rollback, bảo toàn lịch lưu trữ và môn khác. {merged.ThongBao}"));
        version.Status = TimetableStatus.Draft;
        await db.SaveChangesAsync();
        var splitPreview = await workflow.XemTruocGhepTachAsync(new(term.Id, [b.Id], [z.SubjectId]));
        var split = await workflow.TachLopThucHanhAsync(new(term.Id, b.Id, z.SubjectId, 2, splitPreview.RemovalToken), admin);
        results.Add(("AT102", split.ThanhCong && !await db.ScheduleSlots.AnyAsync(s => s.TimetableVersionId == version.Id) &&
            await db.TeachingAssignments.CountAsync(t => t.SubjectId == z.SubjectId && t.ClassGroup!.ParentClassId == b.Id && t.TotalPeriods == 30) == 2 &&
            await db.ScheduleAuditLogs.CountAsync(l => l.AcademicTermId == term.Id) == 2,
            $"Tách lớp dự thảo, giữ đủ tiết và ghi nhật ký. {split.ThongBao}"));

        var api = new CurriculumFrameworkController(factory);
        foreach (var sub in subjects)
            await api.Save(new MonChuongTrinhKhung { SubjectId = sub.Id, MajorCode = "AT100", CohortName = "AT100" });
        var rows = await api.List("AT100", "AT100");
        var first = new PhanBoMonNam(term.Id, "AT100", "AT100", null, "HK1", [rows[0].Id, rows[1].Id]);
        var created = await api.Allocate(first);
        var program = await db.TrainingPrograms.AsNoTracking().Include(p => p.Items).SingleAsync(p => p.AcademicTermId == term.Id);
        var second = await api.Allocate(first with { ProgramId = program.Id, Semester = "HK2", FrameworkIds = [rows[2].Id] });
        var duplicate = await api.Allocate(first with { ProgramId = program.Id });
        var moved = await api.Reorder(new(program.Id, program.Items.First(i => i.SortOrder == 2).Id, -1));
        var ordered = await db.CurriculumItems.AsNoTracking().Where(i => i.TrainingProgramId == program.Id)
            .OrderBy(i => i.Semester).ThenBy(i => i.SortOrder).ToListAsync();
        await db.TrainingPrograms.Where(p => p.Id == program.Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.IsLocked, true));
        var blocked = await api.Reorder(new(program.Id, ordered[0].Id, 1));
        results.Add(("AT103", created is OkObjectResult && second is OkObjectResult && duplicate is BadRequestObjectResult &&
            ordered.Count == 3 && ordered[0].SubjectId == rows[1].SubjectId && ordered[2].Semester == "HK2" &&
            moved is OkObjectResult && blocked is BadRequestObjectResult && await api.Delete(rows[0].Id) is BadRequestObjectResult,
            "Phân bổ hai kỳ, giữ thứ tự, chống trùng, chặn sửa khi chốt và xóa môn đang dùng."));
    }
}
