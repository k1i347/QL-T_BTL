using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ quản lý CTK Mức 2 (Bài học & GV giảng dạy bài), Chốt/Mở chốt CTK, Quan hệ lớp (Ghép/Tách) và Sự kiện nghỉ riêng theo lớp.
/// </summary>
public class DichVuBaiHocVaLopMoRong(IDbContextFactory<UngDungDbContext> nhaMayDb)
{
    // ==================== CHỐT / MỞ CHỐT CHƯƠNG TRÌNH KHUNG ====================

    public async Task<KetQuaXuLy> ChotHoacMoChotCtkAsync(int programId, bool lockState, string operatorName, int operatorUserId = 0)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var ct = await csdl.TrainingPrograms.FindAsync(programId);
        if (ct is null) return KetQuaXuLy.Loi("Không tìm thấy chương trình đào tạo.");
        if (ct.IsLocked == lockState)
            return KetQuaXuLy.Loi(lockState
                ? $"CTĐT '{ct.Code}' đã ở trạng thái chốt khóa."
                : $"CTĐT '{ct.Code}' hiện chưa chốt khóa.");

        if (!lockState && ct.IsLocked)
        {
            bool blockedByPlan = await csdl.TimetablePlans.AsNoTracking()
                .AnyAsync(p => p.AcademicTermId == ct.AcademicTermId &&
                    (p.IsTeacherAssignmentLocked || p.CurrentStep >= WorkflowStep.DanhGiaKhaThi));
            if (blockedByPlan)
                return KetQuaXuLy.Loi("Không thể mở chốt CTĐT khi đã có đợt xếp khóa phân công giảng viên hoặc đã qua bước đánh giá khả thi.");
        }

        var oldLock = ct.IsLocked;
        ct.IsLocked = lockState;
        ct.LockedAt = lockState ? DateTime.UtcNow : null;
        ct.LockedBy = lockState ? operatorName : null;

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = ct.AcademicTermId,
            EntityType = nameof(TrainingProgram),
            EntityId = ct.Id,
            ActionType = lockState ? "LockCTK" : "UnlockCTK",
            OldValueJson = JsonSerializer.Serialize(new { IsLocked = oldLock }),
            NewValueJson = JsonSerializer.Serialize(new { IsLocked = lockState }),
            Reason = lockState ? $"Chốt CTĐT '{ct.Code}'" : $"Mở chốt CTĐT '{ct.Code}'",
            PerformedByUserId = operatorUserId,
            PerformedByName = operatorName,
            Timestamp = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();

        return KetQuaXuLy.Ok(lockState
            ? $"Đã chốt khóa CTĐT '{ct.Code}'."
            : $"Đã mở chốt CTĐT '{ct.Code}'.");
    }

    // ==================== BÀI HỌC (CTK MỨC 2) & GV DẠY BÀI ====================

    public async Task<List<int>> LayDanhSachMonBiKhoaCtkAsync(int? academicTermId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var q = csdl.TrainingPrograms.AsNoTracking().Where(p => p.IsActive && p.IsLocked);
        if (academicTermId.HasValue && academicTermId.Value > 0)
            q = q.Where(p => p.AcademicTermId == academicTermId.Value);
        return await q.SelectMany(p => p.Items.Select(i => i.SubjectId)).Distinct().ToListAsync();
    }

    public async Task<List<Lesson>> LayDanhSachBaiHocAsync(int? subjectId = null, int? departmentScopeId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var q = csdl.Lessons
            .AsNoTracking()
            .Include(l => l.Subject).ThenInclude(s => s!.Department)
            .Include(l => l.HostDepartment)
            .AsQueryable();

        if (subjectId.HasValue) q = q.Where(l => l.SubjectId == subjectId.Value);
        if (departmentScopeId.HasValue)
            q = q.Where(l => l.HostDepartmentId == departmentScopeId.Value ||
                             (l.Subject != null && l.Subject.DepartmentId == departmentScopeId.Value));

        return await q.OrderBy(l => l.SubjectId).ThenBy(l => l.OrderIndex).ThenBy(l => l.Id).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuBaiHocAsync(Lesson lesson, int? departmentScopeId = null)
    {
        if (string.IsNullOrWhiteSpace(lesson.Title))
            return KetQuaXuLy.Loi("Tên bài học không được để trống.");
        if (lesson.Title.Trim().Length > 200)
            return KetQuaXuLy.Loi("Tên bài học tối đa 200 ký tự.");
        if ((lesson.Notes ?? "").Trim().Length > 500)
            return KetQuaXuLy.Loi("Ghi chú bài học tối đa 500 ký tự.");
        if (lesson.OrderIndex < 1)
            return KetQuaXuLy.Loi("Thứ tự bài học phải lớn hơn hoặc bằng 1.");
        if (lesson.Periods <= 0)
            return KetQuaXuLy.Loi("Số tiết bài học phải lớn hơn 0.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var subject = await csdl.Subjects.AsNoTracking().FirstOrDefaultAsync(s => s.Id == lesson.SubjectId);
        if (subject is null) return KetQuaXuLy.Loi("Không tìm thấy môn học.");
        if (await csdl.Lessons.AsNoTracking().AnyAsync(l => l.SubjectId == lesson.SubjectId && l.OrderIndex == lesson.OrderIndex && l.Id != lesson.Id))
            return KetQuaXuLy.Loi($"Môn học đã có bài học thứ {lesson.OrderIndex}.");

        var existing = lesson.Id == 0 ? null : await csdl.Lessons.Include(l => l.Subject).FirstOrDefaultAsync(l => l.Id == lesson.Id);
        if (lesson.Id != 0 && existing is null) return KetQuaXuLy.Loi("Không tìm thấy bài học.");

        bool ctkLocked = await csdl.TrainingPrograms.AsNoTracking()
            .AnyAsync(p => p.IsActive && p.IsLocked && p.Items.Any(i => i.SubjectId == lesson.SubjectId));
        if (ctkLocked && departmentScopeId.HasValue)
            return KetQuaXuLy.Loi("Chương trình khung chứa môn học này đã chốt, Khoa không được sửa bài học.");

        if (departmentScopeId.HasValue)
        {
            if (existing is not null)
            {
                int ownerDept = existing.HostDepartmentId ?? existing.Subject?.DepartmentId ?? 0;
                if (ownerDept != departmentScopeId.Value)
                    return KetQuaXuLy.Loi("Bài học này do Khoa khác chủ trì, bạn chỉ có quyền xem.");
            }
            if (subject.DepartmentId != departmentScopeId.Value)
                return KetQuaXuLy.Loi("Khoa chỉ được thêm hoặc gán bài học cho môn học thuộc Khoa mình.");
            lesson.HostDepartmentId = existing?.HostDepartmentId ?? subject.DepartmentId;
        }

        lesson.Subject = null;
        lesson.HostDepartment = null;
        lesson.Title = lesson.Title.Trim();
        lesson.Notes = lesson.Notes?.Trim() ?? "";
        if (!lesson.HostDepartmentId.HasValue)
            lesson.HostDepartmentId = subject.DepartmentId;

        if (lesson.Id == 0) csdl.Lessons.Add(lesson);
        else
        {
            existing!.SubjectId = lesson.SubjectId;
            existing.OrderIndex = lesson.OrderIndex;
            existing.Title = lesson.Title;
            existing.Periods = lesson.Periods;
            existing.RoomType = lesson.RoomType;
            existing.HostDepartmentId = lesson.HostDepartmentId;
            existing.Notes = lesson.Notes;
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã lưu bài học '{lesson.Title}'.");
    }

    public async Task<KetQuaXuLy> XoaBaiHocAsync(int id, int? departmentScopeId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var lesson = await csdl.Lessons.Include(l => l.Subject).FirstOrDefaultAsync(l => l.Id == id);
        if (lesson is null) return KetQuaXuLy.Loi("Không tìm thấy bài học.");

        if (departmentScopeId.HasValue)
        {
            int ownerDept = lesson.HostDepartmentId ?? lesson.Subject?.DepartmentId ?? 0;
            if (ownerDept != departmentScopeId.Value)
                return KetQuaXuLy.Loi("Chỉ Khoa chủ trì bài học hoặc Phòng QLĐT mới được xóa bài học này.");
            bool ctkLocked = await csdl.TrainingPrograms.AsNoTracking()
                .AnyAsync(p => p.IsActive && p.IsLocked && p.Items.Any(i => i.SubjectId == lesson.SubjectId));
            if (ctkLocked)
                return KetQuaXuLy.Loi("Chương trình khung đã chốt, không thể xóa bài học.");
        }

        if (await csdl.ScheduleSlots.AnyAsync(s => s.LessonId == id) ||
            await csdl.TeacherLessons.AnyAsync(tl => tl.LessonId == id) ||
            await csdl.TeachingAssignments.AnyAsync(pc => pc.LessonId == id))
            return KetQuaXuLy.Loi("Bài học đang được gắn với buổi học, phân công hoặc giảng viên phụ trách, không thể xóa.");

        csdl.Lessons.Remove(lesson);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa bài học.");
    }

    public async Task<List<TeacherLesson>> LayDanhSachGvBaiHocAsync(int? lessonId = null, int? subjectId = null, int? departmentScopeId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var q = csdl.TeacherLessons
            .AsNoTracking()
            .Include(x => x.Teacher).ThenInclude(t => t!.Department)
            .Include(x => x.Lesson).ThenInclude(l => l!.Subject)
            .AsQueryable();

        if (lessonId.HasValue) q = q.Where(x => x.LessonId == lessonId.Value);
        if (subjectId.HasValue) q = q.Where(x => x.Lesson != null && x.Lesson.SubjectId == subjectId.Value);
        if (departmentScopeId.HasValue)
            q = q.Where(x => x.Lesson != null && (x.Lesson.HostDepartmentId == departmentScopeId.Value ||
                (x.Lesson.Subject != null && x.Lesson.Subject.DepartmentId == departmentScopeId.Value)));

        return await q.OrderBy(x => x.LessonId).ThenByDescending(x => x.IsPrimary).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuGvBaiHocAsync(GanGvBaiHocDto dto, int? departmentScopeId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var lesson = await csdl.Lessons.Include(l => l.Subject).FirstOrDefaultAsync(l => l.Id == dto.LessonId);
        if (lesson is null) return KetQuaXuLy.Loi("Không tìm thấy bài học.");
        if (departmentScopeId.HasValue)
        {
            int ownerDept = lesson.HostDepartmentId ?? lesson.Subject?.DepartmentId ?? 0;
            if (ownerDept != departmentScopeId.Value)
                return KetQuaXuLy.Loi("Chỉ Khoa chủ trì bài học mới được phân công GV cho bài học này.");
            bool ctkLocked = await csdl.TrainingPrograms.AsNoTracking()
                .AnyAsync(p => p.IsActive && p.IsLocked && p.Items.Any(i => i.SubjectId == lesson.SubjectId));
            if (ctkLocked)
                return KetQuaXuLy.Loi("Chương trình khung chứa môn học này đã chốt, Khoa không được thay đổi giảng viên bài học.");
            var curTermId = await csdl.AcademicTerms.AsNoTracking()
                .Where(t => t.IsCurrent).Select(t => (int?)t.Id).FirstOrDefaultAsync();
            bool lockedPlan = await csdl.TimetablePlans.AsNoTracking()
                .AnyAsync(p => p.IsTeacherAssignmentLocked && (!curTermId.HasValue || p.AcademicTermId == curTermId.Value));
            if (lockedPlan)
                return KetQuaXuLy.Loi("Đợt xếp hiện hành đang khóa phân công giảng viên.");
        }

        var gv = await csdl.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == dto.TeacherId);
        if (gv is null) return KetQuaXuLy.Loi("Không tìm thấy giảng viên.");
        if (departmentScopeId.HasValue && gv.DepartmentId != departmentScopeId.Value)
            return KetQuaXuLy.Loi("Khoa chỉ được phân công giảng viên thuộc đơn vị mình.");

        var existing = await csdl.TeacherLessons.FirstOrDefaultAsync(x => x.TeacherId == dto.TeacherId && x.LessonId == dto.LessonId);
        if (existing is null)
        {
            csdl.TeacherLessons.Add(new TeacherLesson
            {
                TeacherId = dto.TeacherId,
                LessonId = dto.LessonId,
                IsPrimary = dto.IsPrimary
            });
        }
        else
        {
            existing.IsPrimary = dto.IsPrimary;
        }
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật giảng viên phụ trách bài học.");
    }

    public async Task<KetQuaXuLy> XoaGvBaiHocAsync(int id, int? departmentScopeId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var item = await csdl.TeacherLessons.Include(x => x.Lesson).ThenInclude(l => l!.Subject).FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return KetQuaXuLy.Loi("Không tìm thấy phân công bài học.");
        if (departmentScopeId.HasValue)
        {
            int ownerDept = item.Lesson?.HostDepartmentId ?? item.Lesson?.Subject?.DepartmentId ?? 0;
            if (ownerDept != departmentScopeId.Value)
                return KetQuaXuLy.Loi("Không có quyền xóa phân công bài học do Khoa khác chủ trì.");
            var subjectId = item.Lesson?.SubjectId ?? 0;
            if (subjectId > 0)
            {
                bool ctkLocked = await csdl.TrainingPrograms.AsNoTracking()
                    .AnyAsync(p => p.IsActive && p.IsLocked && p.Items.Any(i => i.SubjectId == subjectId));
                if (ctkLocked)
                    return KetQuaXuLy.Loi("Chương trình khung chứa môn học này đã chốt, Khoa không được gỡ giảng viên bài học.");
            }
            var curTermId = await csdl.AcademicTerms.AsNoTracking()
                .Where(t => t.IsCurrent).Select(t => (int?)t.Id).FirstOrDefaultAsync();
            bool lockedPlan = await csdl.TimetablePlans.AsNoTracking()
                .AnyAsync(p => p.IsTeacherAssignmentLocked && (!curTermId.HasValue || p.AcademicTermId == curTermId.Value));
            if (lockedPlan)
                return KetQuaXuLy.Loi("Đợt xếp hiện hành đang khóa phân công giảng viên.");
        }

        csdl.TeacherLessons.Remove(item);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã gỡ giảng viên khỏi bài học.");
    }

    // ==================== QUAN HỆ LỚP (GHÉP / TÁCH) ====================

    public async Task<List<ClassRelation>> LayDanhSachQuanHeLopAsync()
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        return await csdl.ClassRelations
            .AsNoTracking()
            .Include(q => q.ParentClass)
            .Include(q => q.ChildClass)
            .OrderBy(q => q.ParentClassId)
            .ThenBy(q => q.ChildClassId)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuQuanHeLopAsync(ClassRelation relation)
    {
        if (relation.ParentClassId <= 0 || relation.ChildClassId <= 0)
            return KetQuaXuLy.Loi("Phải chọn đủ lớp cha và lớp con.");
        if (relation.ParentClassId == relation.ChildClassId)
            return KetQuaXuLy.Loi("Lớp cha và lớp con không được trùng nhau.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var dup = await csdl.ClassRelations.AnyAsync(x =>
            x.ParentClassId == relation.ParentClassId &&
            x.ChildClassId == relation.ChildClassId &&
            x.Id != relation.Id);
        if (dup) return KetQuaXuLy.Loi("Quan hệ giữa 2 lớp này đã tồn tại.");

        var allEdges = await csdl.ClassRelations.AsNoTracking()
            .Where(x => x.Id != relation.Id)
            .Select(x => new { x.ParentClassId, x.ChildClassId })
            .ToListAsync();
        var adj = allEdges.GroupBy(e => e.ParentClassId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ChildClassId).ToList());
        var visited = new HashSet<int>();
        var queue = new Queue<int>();
        queue.Enqueue(relation.ChildClassId);
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            if (cur == relation.ParentClassId)
                return KetQuaXuLy.Loi("Không thể tạo vòng lặp quan hệ cha - con.");
            if (!visited.Add(cur) || !adj.TryGetValue(cur, out var nexts)) continue;
            foreach (var n in nexts) queue.Enqueue(n);
        }

        relation.ParentClass = null;
        relation.ChildClass = null;
        if (relation.Id == 0) csdl.ClassRelations.Add(relation);
        else csdl.ClassRelations.Update(relation);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu quan hệ lớp học.");
    }

    public async Task<KetQuaXuLy> XoaQuanHeLopAsync(int id)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var item = await csdl.ClassRelations.FindAsync(id);
        if (item is null) return KetQuaXuLy.Loi("Không tìm thấy quan hệ lớp.");
        csdl.ClassRelations.Remove(item);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa quan hệ lớp.");
    }

    // ==================== SỰ KIỆN NGHỈ RIÊNG THEO LỚP ====================

    public async Task<List<ClassLeaveEvent>> LayDanhSachNghiRiengLopAsync(int academicTermId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        return await csdl.ClassLeaveEvents
            .AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .OrderBy(x => x.StartDate)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuNghiRiengLopAsync(ClassLeaveEvent item, int userId)
    {
        if (string.IsNullOrWhiteSpace(item.Title))
            return KetQuaXuLy.Loi("Tiêu đề sự kiện nghỉ riêng không được để trống.");
        if (item.EndDate.Date < item.StartDate.Date)
            return KetQuaXuLy.Loi("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        var ids = BoiCanhXepLich.TachDanhSachLopId(item.ClassIdsJson);
        if (ids.Count == 0)
            return KetQuaXuLy.Loi("Phải chọn ít nhất 1 lớp học áp dụng nghỉ riêng.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == item.AcademicTermId);
        if (term is null) return KetQuaXuLy.Loi("Không tìm thấy năm học.");
        if (item.StartDate.Date < term.StartDate.Date || item.EndDate.Date > term.EndDate.Date)
            return KetQuaXuLy.Loi($"Khoảng ngày nghỉ riêng phải nằm trong năm học ({term.StartDate:dd/MM/yyyy} – {term.EndDate:dd/MM/yyyy}).");
        var distinctIds = ids.Distinct().ToList();
        if (await csdl.ClassGroups.CountAsync(c => distinctIds.Contains(c.Id)) != distinctIds.Count)
            return KetQuaXuLy.Loi("Danh sách có lớp học không tồn tại.");

        if (item.Id == 0)
        {
            item.AcademicTerm = null;
            item.Title = item.Title.Trim();
            item.Reason = item.Reason?.Trim() ?? "";
            item.ClassIdsJson = JsonSerializer.Serialize(distinctIds);
            item.IsApproved = false;
            item.CreatedByUserId = userId;
            item.CreatedAt = DateTime.UtcNow;
            csdl.ClassLeaveEvents.Add(item);
        }
        else
        {
            var existing = await csdl.ClassLeaveEvents.FindAsync(item.Id);
            if (existing is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện nghỉ riêng.");
            existing.Title = item.Title.Trim();
            existing.Reason = item.Reason?.Trim() ?? "";
            existing.StartDate = item.StartDate;
            existing.EndDate = item.EndDate;
            existing.ClassIdsJson = JsonSerializer.Serialize(distinctIds);
            existing.IsApproved = item.IsApproved;
        }
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu sự kiện nghỉ riêng theo lớp.");
    }

    public async Task<KetQuaXuLy> DuyetNghiRiengLopAsync(int id, bool approved, int operatorUserId = 0, string operatorName = "")
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var item = await csdl.ClassLeaveEvents.FindAsync(id);
        if (item is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện nghỉ riêng.");
        if (item.IsApproved == approved)
            return KetQuaXuLy.Loi(approved ? "Sự kiện nghỉ riêng đã ở trạng thái đã duyệt." : "Sự kiện nghỉ riêng hiện chưa được duyệt.");
        var oldApproved = item.IsApproved;
        item.IsApproved = approved;
        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = item.AcademicTermId,
            EntityType = nameof(ClassLeaveEvent),
            EntityId = item.Id,
            ActionType = approved ? "ApproveClassLeave" : "RejectClassLeave",
            OldValueJson = JsonSerializer.Serialize(new { IsApproved = oldApproved }),
            NewValueJson = JsonSerializer.Serialize(new { IsApproved = approved }),
            Reason = item.Title,
            PerformedByUserId = operatorUserId,
            PerformedByName = operatorName,
            ApprovedByUserId = operatorUserId > 0 ? operatorUserId : null,
            ApprovedByName = string.IsNullOrWhiteSpace(operatorName) ? null : operatorName,
            Timestamp = DateTime.UtcNow
        });
        foreach (var cid in BoiCanhXepLich.TachDanhSachLopId(item.ClassIdsJson))
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = approved ? "Đã duyệt lịch nghỉ riêng của lớp" : "Đã hủy duyệt lịch nghỉ riêng của lớp",
                Message = $"Sự kiện '{item.Title}' ({item.StartDate:dd/MM/yyyy} – {item.EndDate:dd/MM/yyyy}) đã {(approved ? "được phê duyệt" : "được bỏ duyệt")}.",
                TargetClassGroupId = cid,
                CreatedAt = DateTime.UtcNow
            });
        }
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(approved ? "Đã phê duyệt sự kiện nghỉ riêng." : "Đã bỏ duyệt sự kiện nghỉ riêng.");
    }

    public async Task<KetQuaXuLy> XoaNghiRiengLopAsync(int id)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var item = await csdl.ClassLeaveEvents.FindAsync(id);
        if (item is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện nghỉ riêng.");
        csdl.ClassLeaveEvents.Remove(item);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa sự kiện nghỉ riêng.");
    }
}
