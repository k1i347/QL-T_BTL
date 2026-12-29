using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/curriculum-framework")]
public class CurriculumFrameworkController(IDbContextFactory<UngDungDbContext> factory) : ControllerBase
{
    [HttpGet]
    public async Task<List<MonChuongTrinhKhung>> List(string majorCode, string cohortName)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Framework(db, Normalize(majorCode), Normalize(cohortName))
            .OrderBy(x => x.SemesterNumber).ThenBy(x => x.SubjectId).ToListAsync();
    }

    [HttpPost]
    public async Task<IActionResult> Save(MonChuongTrinhKhung row)
    {
        row.MajorCode = Normalize(row.MajorCode);
        row.CohortName = Normalize(row.CohortName);
        if (row.MajorCode.Length == 0 || row.CohortName.Length == 0 ||
            !Enum.IsDefined(row.RoomType) || row.PeriodsPerWeek > row.TotalPeriods)
            return BadRequest(KetQuaXuLy.Loi("Kiểm tra ngành, khóa, loại phòng và số tiết của môn."));

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockFramework(db, row.MajorCode, row.CohortName);
        if (!await db.Subjects.AnyAsync(s => s.Id == row.SubjectId))
            return BadRequest(KetQuaXuLy.Loi("Môn học không tồn tại."));
        var rows = Framework(db, row.MajorCode, row.CohortName);
        if (await rows.AnyAsync(x => x.SubjectId == row.SubjectId && x.Id != row.Id))
            return BadRequest(KetQuaXuLy.Loi("Môn này đã có trong khung toàn khóa."));
        if (row.Id == 0) db.MonChuongTrinhKhung.Add(row);
        else
        {
            var existing = await rows.SingleOrDefaultAsync(x => x.Id == row.Id);
            if (existing is null) return NotFound(KetQuaXuLy.Loi("Không tìm thấy môn trong khung đã chọn."));
            if (existing.SubjectId != row.SubjectId && await InUse(db, existing))
                return BadRequest(KetQuaXuLy.Loi("Không thể đổi mã môn đã phân bổ. Hãy thêm môn mới."));
            db.Entry(existing).CurrentValues.SetValues(row);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(KetQuaXuLy.Ok("Đã lưu môn trong chương trình khung."));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.MonChuongTrinhKhung.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (row is null) return NotFound(KetQuaXuLy.Loi("Môn đã được xóa khỏi chương trình khung."));
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockFramework(db, row.MajorCode, row.CohortName);
        var existing = await db.MonChuongTrinhKhung.FindAsync(id);
        if (existing is not null)
        {
            if (await InUse(db, existing))
                return BadRequest(KetQuaXuLy.Loi("Môn đang có trong chương trình năm. Giữ môn trong khung để bảo toàn chương trình đã lập."));
            db.MonChuongTrinhKhung.Remove(existing);
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return Ok(KetQuaXuLy.Ok("Đã xóa môn khỏi chương trình khung."));
    }

    private static Task<bool> InUse(UngDungDbContext db, MonChuongTrinhKhung row)
        => db.CurriculumItems.AnyAsync(i => i.SubjectId == row.SubjectId &&
            i.TrainingProgram!.MajorCode == row.MajorCode && i.TrainingProgram.CohortName == row.CohortName);

    [HttpGet("allocations")]
    public async Task<List<ViTriMonNam>> Allocations(string majorCode, string cohortName)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.CurriculumItems.Where(i => i.TrainingProgram!.MajorCode == majorCode &&
            i.TrainingProgram.CohortName == cohortName && i.TrainingProgram.IsActive)
            .OrderBy(i => i.AcademicTerm!.StartDate).ThenBy(i => i.Semester)
            .Select(i => new ViTriMonNam(i.SubjectId, i.TrainingProgramId!.Value, i.AcademicTermId,
                i.AcademicTerm!.AcademicYear, i.Semester, i.TrainingProgram!.VersionName)).ToListAsync();
    }

    [HttpPost("allocate")]
    public async Task<IActionResult> Allocate(PhanBoMonNam req)
    {
        var major = Normalize(req.MajorCode);
        var cohort = Normalize(req.CohortName);
        if (req.Semester is not ("HK1" or "HK2" or "Cả năm") || req.FrameworkIds.Count == 0 ||
            major.Length is 0 or > 30 || cohort.Length is 0 or > 30)
            return BadRequest(KetQuaXuLy.Loi("Chọn ngành, khóa, học kỳ và môn cần phân bổ."));
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await LockFramework(db, major, cohort);
        var term = await db.AcademicTerms.FindAsync(req.TermId);
        var group = await db.ClassGroups.FirstOrDefaultAsync(c => c.ClassType == ClassType.Thuong &&
            c.MajorCode == major && c.CohortName == cohort);
        if (term == null || group == null || term.StartDate.Year < group.CohortYear)
            return BadRequest(KetQuaXuLy.Loi("Chọn lớp và năm học từ năm nhập học của khóa."));
        var programs = db.TrainingPrograms.Where(p => p.AcademicTermId == req.TermId &&
            p.MajorCode == major && p.CohortName == cohort && p.IsActive);
        var program = await programs.Include(p => p.Items).SingleOrDefaultAsync(p => p.Id == req.ProgramId);
        if (program == null)
        {
            if (req.ProgramId.HasValue || await programs.AnyAsync())
                return BadRequest(KetQuaXuLy.Loi("Chương trình năm đã thay đổi. Tải lại rồi chọn phiên bản cần bổ sung."));
            program = new TrainingProgram { AcademicTermId = req.TermId, MajorCode = major,
                MajorName = group.MajorName, CohortName = cohort, Code = $"CTN {cohort} – {major}",
                VersionName = $"Năm học {term.AcademicYear}", IsActive = true, IsLocked = false };
            db.TrainingPrograms.Add(program);
        }
        if (program.IsLocked)
            return BadRequest(KetQuaXuLy.Loi("Chương trình năm đã chốt. Mở chốt trước khi bổ sung môn."));
        var rows = await Framework(db, major, cohort).Where(r => req.FrameworkIds.Contains(r.Id)).ToListAsync();
        if (rows.Select(r => r.SubjectId).Distinct().Count() != req.FrameworkIds.Count ||
            rows.Any(r => program.Items.Any(i => i.SubjectId == r.SubjectId)))
            return BadRequest(KetQuaXuLy.Loi("Có môn trùng, đã phân bổ trong năm hoặc không thuộc khung. Hãy kiểm tra lại."));
        var subjectIds = rows.Select(r => r.SubjectId).ToArray();
        var credits = await db.Subjects.Where(x => subjectIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Credits);
        var order = NormalizeOrder(program, req.Semester).Count;
        foreach (var id in req.FrameworkIds)
        {
            var row = rows.Single(x => x.Id == id);
            program.Items.Add(new CurriculumItem {
                AcademicTermId = req.TermId, Semester = req.Semester, SubjectId = row.SubjectId,
                Credits = credits[row.SubjectId], SortOrder = ++order, PlannedTotalPeriods = row.TotalPeriods,
                PeriodsPerWeek = row.PeriodsPerWeek, RoomType = row.RoomType
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(KetQuaXuLy.Ok($"Đã thêm {rows.Count} môn vào {req.Semester} năm {term.AcademicYear}. Mở chương trình năm để chỉnh chi tiết và chốt."));
    }

    private static List<CurriculumItem> NormalizeOrder(TrainingProgram program, string semester)
    {
        string Key(string value) => value == "CaNam" ? "Cả năm" : value;
        var items = program.Items.Where(i => Key(i.Semester) == Key(semester))
            .OrderBy(i => i.SortOrder).ThenBy(i => i.Id).ToList();
        for (int i = 0; i < items.Count; i++) items[i].SortOrder = i + 1;
        return items;
    }

    [HttpPost("reorder")]
    public async Task<IActionResult> Reorder(XepThuTuMon req)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var program = await db.TrainingPrograms.Include(p => p.Items).SingleOrDefaultAsync(p => p.Id == req.ProgramId);
        var item = program?.Items.FirstOrDefault(i => i.Id == req.ItemId);
        if (program == null || item == null || program.IsLocked || req.Direction is not (-1 or 1))
            return BadRequest(KetQuaXuLy.Loi("Chọn một môn thuộc chương trình năm đang mở."));
        var items = NormalizeOrder(program, item.Semester);
        var index = items.IndexOf(item) + req.Direction;
        if (index < 0 || index >= items.Count)
            return BadRequest(KetQuaXuLy.Loi("Môn đã ở đầu hoặc cuối học kỳ."));
        var other = items[index];
        (item.SortOrder, other.SortOrder) = (other.SortOrder, item.SortOrder);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(KetQuaXuLy.Ok("Đã lưu thứ tự môn trong học kỳ."));
    }

    [HttpGet("annual-preview")]
    public async Task<XemTruocChuongTrinhNam> Preview(int termId, string majorCode, string cohortName)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await BuildPreview(db, termId, Normalize(majorCode), Normalize(cohortName));
    }

    [HttpPost("annual-confirm")]
    public async Task<IActionResult> Confirm(ChotChuongTrinhNamDto request)
    {
        var major = Normalize(request.MajorCode);
        var cohort = Normalize(request.CohortName);
        if (major.Length is 0 or > 30 || cohort.Length is 0 or > 30)
            return BadRequest(KetQuaXuLy.Loi("Ngành và khóa đào tạo không hợp lệ."));

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await LockFramework(db, major, cohort);
        var preview = await BuildPreview(db, request.TermId, major, cohort);
        if (preview.Error is not null) return BadRequest(KetQuaXuLy.Loi(preview.Error));
        if (preview.FirstSemester != request.FirstSemester || !preview.Items.SequenceEqual(request.Items))
            return BadRequest(KetQuaXuLy.Loi("Dữ liệu khung đã đổi. Hãy xem trước lại trước khi chốt."));

        var operatorName = User.Identity?.Name ?? "Phòng Quản lý đào tạo";
        var program = new TrainingProgram
        {
            AcademicTermId = request.TermId,
            MajorCode = major,
            MajorName = await db.ClassGroups.Where(c => c.MajorCode == major && c.CohortName == cohort)
                .OrderBy(c => c.Id).Select(c => c.MajorName).FirstOrDefaultAsync() ?? major,
            CohortName = cohort,
            Code = $"CTN {cohort} – {major}",
            VersionName = $"Từ khung HK{preview.FirstSemester}–HK{preview.FirstSemester + 1}",
            IsActive = true,
            IsLocked = true,
            LockedAt = DateTime.UtcNow,
            LockedBy = operatorName,
            Items = preview.Items.Select(row => new CurriculumItem
            {
                AcademicTermId = request.TermId,
                SubjectId = row.SubjectId,
                Semester = row.SemesterNumber == preview.FirstSemester ? "HK1" : "HK2",
                PlannedTotalPeriods = row.TotalPeriods,
                PeriodsPerWeek = row.PeriodsPerWeek,
                RoomType = row.RoomType
            }).ToList()
        };
        db.TrainingPrograms.Add(program);
        await db.SaveChangesAsync();
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = request.TermId,
            EntityType = nameof(TrainingProgram),
            EntityId = program.Id,
            ActionType = "LockCTK",
            NewValueJson = JsonSerializer.Serialize(new { program.IsLocked, preview.FirstSemester, preview.IntakeYear }),
            Reason = "Chốt chương trình năm từ chương trình khung",
            PerformedByUserId = ThongTinNguoiDungHelper.LayMaNguoiDung(User),
            PerformedByName = operatorName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(KetQuaXuLy.Ok("Đã chốt chương trình năm. Có thể chuyển sang tạo đợt xếp lịch."));
    }

    private static async Task<XemTruocChuongTrinhNam> BuildPreview(UngDungDbContext db, int termId,
        string major, string cohort)
    {
        var term = await db.AcademicTerms.FindAsync(termId);
        if (term is null) return new(0, null, [], [], "Chọn năm học hợp lệ.");
        var classes = await db.ClassGroups.Where(c => c.MajorCode == major && c.CohortName == cohort &&
            c.ClassType == ClassType.Thuong).OrderBy(c => c.Code)
            .Select(c => new { c.Code, c.CohortYear }).ToListAsync();
        var classCodes = classes.Select(c => c.Code).ToList();
        if (classes.Count == 0) return new(0, null, classCodes, [], "Chưa có lớp gốc thuộc ngành và khóa đã chọn.");
        var intakeYears = classes.Select(c => c.CohortYear).Distinct().ToList();
        if (intakeYears.Count != 1 || intakeYears[0] is < 1900 or > 9999)
            return new(0, null, classCodes, [], "Kiểm tra năm nhập học của các lớp trong danh mục.");
        var intakeYear = intakeYears[0];
        var offset = term.StartDate.Year - intakeYear;
        if (offset is < 0 or > 3)
            return new(0, intakeYear, classCodes, [], "Năm học đã chọn nằm ngoài bốn năm đào tạo của khóa.");
        var first = 2 * offset + 1;
        var rows = await (from row in Framework(db, major, cohort)
                          join subject in db.Subjects on row.SubjectId equals subject.Id
                          where row.SemesterNumber == first || row.SemesterNumber == first + 1
                          orderby row.SemesterNumber, row.SubjectId
                          select new DongChuongTrinhNam(subject.Id, subject.Name, row.SemesterNumber,
                              row.TotalPeriods, row.PeriodsPerWeek, row.RoomType)).ToListAsync();

        string? error = null;
        if (await db.TrainingPrograms.AnyAsync(p => p.AcademicTermId == termId && p.MajorCode == major &&
            p.CohortName == cohort && p.IsActive))
            error = "Đã có chương trình năm đang áp dụng cho ngành và khóa này. Mở chương trình năm hiện có.";
        else if (!rows.Any(r => r.SemesterNumber == first) || !rows.Any(r => r.SemesterNumber == first + 1))
            error = $"Kiểm tra lại khung: HK{first} hoặc HK{first + 1} chưa có môn.";
        else if (rows.GroupBy(r => r.SubjectId).Any(g => g.Count() > 1))
            error = "Một môn có ở cả hai kỳ. Hãy dùng mã học phần riêng cho từng kỳ.";
        return new(first, intakeYear, classCodes, rows, error);
    }

    private static IQueryable<MonChuongTrinhKhung> Framework(UngDungDbContext db, string major, string cohort)
        => db.MonChuongTrinhKhung.Where(x => x.MajorCode == major && x.CohortName == cohort);

    private static string Normalize(string text) => text.Trim().ToUpperInvariant();

    private static Task LockFramework(UngDungDbContext db, string major, string cohort)
    {
        var resource = $"BaiTapLon:ChuongTrinhKhung:{major}:{cohort}";
        return db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51011, N'Chương trình khung đang được cập nhật.', 1;");
    }
}
