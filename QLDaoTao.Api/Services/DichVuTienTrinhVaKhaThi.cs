using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ điều phối Tiến trình xếp TKB 7 bước (QLXL), Phân năm từ CTK, Ghép/Tách lớp, Khoa phân công GV và Đánh giá Độ khả thi (DoKhaThi).
/// </summary>
public class DichVuTienTrinhVaKhaThi(IDbContextFactory<UngDungDbContext> nhaMayDb)
{
    internal static async Task<HashSet<int>> MoRongTapLopLienQuanBacCauAsync(UngDungDbContext csdl, int classId)
    {
        var result = new HashSet<int> { classId };
        var classes = await csdl.ClassGroups.AsNoTracking().ToListAsync();
        var relations = await csdl.ClassRelations.AsNoTracking().ToListAsync();

        var childToParents = new Dictionary<int, HashSet<int>>();
        var parentToSplitChildren = new Dictionary<int, HashSet<int>>();
        static void AddDir(Dictionary<int, HashSet<int>> map, int from, int to)
        {
            if (from == to || from <= 0 || to <= 0) return;
            if (!map.TryGetValue(from, out var set)) map[from] = set = new HashSet<int>();
            set.Add(to);
        }

        foreach (var lop in classes)
        {
            if (lop.ParentClassId.HasValue)
            {
                AddDir(childToParents, lop.Id, lop.ParentClassId.Value);
                AddDir(parentToSplitChildren, lop.ParentClassId.Value, lop.Id);
            }
        }
        foreach (var qh in relations)
        {
            AddDir(childToParents, qh.ChildClassId, qh.ParentClassId);
            if (qh.RelationType == ClassRelationType.TachNhom)
                AddDir(parentToSplitChildren, qh.ParentClassId, qh.ChildClassId);
        }

        // Đi LÊN: lấy tất cả lớp cha / lớp ghép chứa classId
        var upQueue = new Queue<int>();
        upQueue.Enqueue(classId);
        while (upQueue.TryDequeue(out var cur))
        {
            if (!childToParents.TryGetValue(cur, out var parents)) continue;
            foreach (var p in parents)
                if (result.Add(p)) upQueue.Enqueue(p);
        }

        // Đi XUỐNG (chỉ theo tách nhóm): lấy tất cả nhóm tách thuộc classId
        var downQueue = new Queue<int>();
        downQueue.Enqueue(classId);
        while (downQueue.TryDequeue(out var cur))
        {
            if (!parentToSplitChildren.TryGetValue(cur, out var children)) continue;
            foreach (var ch in children)
                if (result.Add(ch)) downQueue.Enqueue(ch);
        }

        return result;
    }

    internal static async Task<bool> PhanCongDaKhoaAsync(UngDungDbContext csdl, int termId, int classId)
    {
        var lockedPlans = await csdl.TimetablePlans.AsNoTracking()
            .Where(p => p.AcademicTermId == termId && p.IsTeacherAssignmentLocked)
            .ToListAsync();
        if (lockedPlans.Count == 0) return false;
        foreach (var p in lockedPlans)
        {
            var raw = BoiCanhXepLich.TachDanhSachLopId(p.ClassIdsJson);
            if (raw.Count == 0) return true;
            var scope = await LayPhamViLopAsync(csdl, p);
            if (scope.Contains(classId)) return true;
        }
        return false;
    }

    internal static async Task<HashSet<int>> LayPhamViLopAsync(UngDungDbContext csdl, TimetablePlan plan)
    {
        var initial = BoiCanhXepLich.TachDanhSachLopId(plan.ClassIdsJson).ToHashSet();
        var selected = new HashSet<int>(initial);
        var classes = await csdl.ClassGroups.AsNoTracking().ToListAsync();
        var derived = classes.Where(c => c.ClassType != ClassType.Thuong).Select(c => c.Id).ToHashSet();
        var relations = await csdl.ClassRelations.AsNoTracking().ToListAsync();
        var neighbors = DichVuXepLichTuDong.XayDungTapLopXungDot(classes, relations);
        foreach (var id in initial)
            if (neighbors.TryGetValue(id, out var related))
                foreach (var other in related)
                    if (derived.Contains(other)) selected.Add(other);
        return selected;
    }
    // ==================== 1. ĐỢT XẾP THỜI KHÓA BIỂU 7 BƯỚC ====================

    public async Task<HashSet<int>?> LayPhamViLopCuaDotAsync(int academicTermId, int planId)
    {
        await using var db = await nhaMayDb.CreateDbContextAsync();
        var plan = await db.TimetablePlans.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == planId && p.AcademicTermId == academicTermId);
        return plan is null ? null : await LayPhamViLopAsync(db, plan);
    }

    public async Task<List<TimetablePlan>> LayDanhSachDotAsync(int academicTermId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        return await csdl.TimetablePlans
            .AsNoTracking()
            .Include(p => p.TimetableVersion)
            .Where(p => p.AcademicTermId == academicTermId)
            .OrderByDescending(p => p.Id)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuDotAsync(TimetablePlan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.Name))
            return KetQuaXuLy.Loi("Tên đợt xếp thời khóa biểu không được để trống.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        if (plan.Id > 0) await KhoaDotAsync(csdl, plan.Id);
        var term = await csdl.AcademicTerms.FindAsync(plan.AcademicTermId);
        if (term is null) return KetQuaXuLy.Loi("Không tìm thấy năm học.");
        List<int> classIds;
        try { classIds = JsonSerializer.Deserialize<List<int>>(plan.ClassIdsJson ?? "[]") ?? new(); }
        catch (JsonException) { return KetQuaXuLy.Loi("Danh sách lớp không hợp lệ."); }
        classIds = classIds.Distinct().Order().ToList();
        if (classIds.Count == 0)
            return KetQuaXuLy.Loi("Chọn ít nhất một lớp cho đợt xếp lịch.");
        if (await csdl.ClassGroups.CountAsync(c => classIds.Contains(c.Id) && c.ClassType == ClassType.Thuong) != classIds.Count)
            return KetQuaXuLy.Loi("Chỉ chọn các lớp gốc đang có trong danh mục.");
        plan.ClassIdsJson = JsonSerializer.Serialize(classIds);
        var dates = new[] { plan.Semester1Start, plan.Semester1End, plan.Exam1Start, plan.Exam1End,
            plan.Semester2Start, plan.Semester2End, plan.Exam2Start, plan.Exam2End }.Where(d => d.HasValue).Select(d => d!.Value.Date).ToArray();
        if (dates.Length != 8 && (plan.Id == 0 || dates.Length > 0))
            return KetQuaXuLy.Loi("Cần nhập đủ ngày bắt đầu và kết thúc cho hai kỳ học và kỳ thi.");
        if (dates.Any(d => d < term.StartDate.Date || d > term.EndDate.Date) ||
            dates.Zip(dates.Skip(1)).Any(pair => pair.First > pair.Second))
            return KetQuaXuLy.Loi("Mốc học kỳ và thi phải theo thứ tự, nằm trong năm học.");
        if (plan.Id == 0 || plan.CurrentStep == WorkflowStep.KhoiTao)
        {
            var selected = await csdl.ClassGroups.AsNoTracking()
                .Where(c => classIds.Contains(c.Id)).ToListAsync();
            var programs = await csdl.TrainingPrograms.AsNoTracking()
                .Where(p => p.AcademicTermId == plan.AcademicTermId && p.IsActive && p.Items.Any())
                .Select(p => new { p.MajorCode, p.CohortName }).ToListAsync();
            var missing = selected.Where(c => !programs.Any(p => p.MajorCode == c.MajorCode && p.CohortName == c.CohortName))
                .Select(c => c.Code).Order().ToList();
            if (missing.Count > 0)
                return KetQuaXuLy.Loi($"Các lớp chưa có chương trình năm: {string.Join(", ", missing)}.");
        }
        plan.Name = plan.Name.Trim();
        plan.Coordinators = plan.Coordinators?.Trim() ?? "";
        plan.Notes = plan.Notes?.Trim() ?? "";
        plan.AcademicTerm = null;
        plan.TimetableVersion = null;
        plan.UpdatedAt = DateTime.UtcNow;

        if (plan.Id == 0)
        {
            var resource = $"BaiTapLon:TaoDot:{plan.AcademicTermId}";
            await csdl.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51012, N'Năm học đang được cập nhật đợt.', 1;");
            var sameDates = await csdl.TimetablePlans.AsNoTracking().Where(p =>
                p.AcademicTermId == plan.AcademicTermId &&
                p.Semester1Start == plan.Semester1Start && p.Semester1End == plan.Semester1End &&
                p.Exam1Start == plan.Exam1Start && p.Exam1End == plan.Exam1End &&
                p.Semester2Start == plan.Semester2Start && p.Semester2End == plan.Semester2End &&
                p.Exam2Start == plan.Exam2Start && p.Exam2End == plan.Exam2End).ToListAsync();
            var duplicate = sameDates.FirstOrDefault(p => BoiCanhXepLich.TachDanhSachLopId(p.ClassIdsJson).ToHashSet().SetEquals(classIds));
            if (duplicate is not null)
                return KetQuaXuLy.Loi($"Đã có đợt '{duplicate.Name}' với cùng lớp và mốc thời gian. Hãy mở đợt này trong danh sách.");
            plan.CurrentStep = WorkflowStep.KhoiTao;
            plan.IsTeacherAssignmentLocked = false;
            plan.TimetableVersionId = null;
            plan.CreatedAt = DateTime.UtcNow;
            csdl.TimetablePlans.Add(plan);
        }
        else
        {
            var existing = await csdl.TimetablePlans.FindAsync(plan.Id);
            if (existing is null) return KetQuaXuLy.Loi("Không tìm thấy đợt xếp TKB.");
            if (existing.AcademicTermId != plan.AcademicTermId)
                return KetQuaXuLy.Loi("Không được đổi năm học của đợt đã tạo.");
            if (existing.CurrentStep != plan.CurrentStep || existing.IsTeacherAssignmentLocked != plan.IsTeacherAssignmentLocked ||
                existing.TimetableVersionId != plan.TimetableVersionId)
                return KetQuaXuLy.Loi("Trạng thái tiến trình đã thay đổi. Hãy tải lại và dùng thao tác chuyển bước riêng.");
            bool inputsChanged = existing.ClassIdsJson != plan.ClassIdsJson ||
                existing.Semester1Start != plan.Semester1Start || existing.Semester1End != plan.Semester1End ||
                existing.Exam1Start != plan.Exam1Start || existing.Exam1End != plan.Exam1End ||
                existing.Semester2Start != plan.Semester2Start || existing.Semester2End != plan.Semester2End ||
                existing.Exam2Start != plan.Exam2Start || existing.Exam2End != plan.Exam2End;
            if (inputsChanged && existing.CurrentStep > WorkflowStep.KhoiTao)
                return KetQuaXuLy.Loi("Hãy mở lại bước Khởi tạo trước khi thay đổi lớp hoặc mốc thời gian.");
            existing.Name = plan.Name;
            existing.Semester1Start = plan.Semester1Start;
            existing.Semester1End = plan.Semester1End;
            existing.Exam1Start = plan.Exam1Start;
            existing.Exam1End = plan.Exam1End;
            existing.Semester2Start = plan.Semester2Start;
            existing.Semester2End = plan.Semester2End;
            existing.Exam2Start = plan.Exam2Start;
            existing.Exam2End = plan.Exam2End;
            existing.Coordinators = plan.Coordinators;
            existing.ClassIdsJson = string.IsNullOrWhiteSpace(plan.ClassIdsJson) ? "[]" : plan.ClassIdsJson;
            existing.Notes = plan.Notes;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã lưu đợt xếp TKB '{plan.Name}'.");
    }

    public async Task<KetQuaXuLy> XoaDotAsync(int id)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        await KhoaDotAsync(csdl, id);
        var plan = await csdl.TimetablePlans.FindAsync(id);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy đợt xếp TKB.");
        if (plan.CurrentStep != WorkflowStep.KhoiTao || plan.TimetableVersionId.HasValue)
            return KetQuaXuLy.Loi("Chỉ được xóa đợt còn ở bước Khởi tạo và chưa gắn phiên bản.");
        csdl.TimetablePlans.Remove(plan);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã xóa đợt xếp TKB.");
    }

    public async Task<KetQuaXuLy> ChuyenBuocAsync(int planId, WorkflowStep step, int? versionId = null, int userId = 0, string? reason = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        await KhoaDotAsync(csdl, planId);
        var plan = await csdl.TimetablePlans.FindAsync(planId);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy đợt xếp TKB.");
        if (!Enum.IsDefined(step) || (int)step > (int)plan.CurrentStep + 1)
            return KetQuaXuLy.Loi("Chỉ được chuyển sang bước ngay tiếp theo.");
        var oldStep = plan.CurrentStep;
        if (step < oldStep)
        {
            if (string.IsNullOrWhiteSpace(reason)) return KetQuaXuLy.Loi("Cần nhập lý do mở lại bước trước.");
            if (step <= WorkflowStep.XepTuDong && plan.TimetableVersionId.HasValue)
            {
                var curVer = await csdl.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == plan.TimetableVersionId.Value);
                if (curVer is { Status: TimetableStatus.Published })
                    return KetQuaXuLy.Loi("Không thể lùi đợt về bước Xếp tự động khi phiên bản lịch liên kết đã được Công bố. Vui lòng tạo bản sửa đổi hoặc lưu trữ phiên bản trước.");
            }
            if (step <= WorkflowStep.KhoaPhanGiaoVien) plan.IsTeacherAssignmentLocked = false;
            if (step <= WorkflowStep.XepTuDong) plan.TimetableVersionId = null;
        }
        else if (step > oldStep)
        {
            var input = await KiemTraDauVaoDotAsync(planId);
            if (input.SoLopThamGia == 0 || input.SoLopCoCtk < input.SoLopThamGia)
                return KetQuaXuLy.Loi("Đợt phải có lớp và chương trình đào tạo hợp lệ.");
            if (step >= WorkflowStep.KhoaPhanGiaoVien && input.SoPhanCongNam == 0)
                return KetQuaXuLy.Loi("Cần hoàn tất phân năm trước khi phân công giảng viên.");
            if (step == WorkflowStep.KhoaPhanGiaoVien)
            {
                var selected = BoiCanhXepLich.TachDanhSachLopId(plan.ClassIdsJson);
                var classes = await csdl.ClassGroups.Where(c => selected.Contains(c.Id)).ToListAsync();
                var lockedPrograms = await csdl.TrainingPrograms.Where(p => p.AcademicTermId == plan.AcademicTermId && p.IsActive && p.IsLocked)
                    .Select(p => new { p.MajorCode, p.CohortName }).ToListAsync();
                if (classes.Any(c => !lockedPrograms.Any(p => p.MajorCode == c.MajorCode && p.CohortName == c.CohortName)))
                    return KetQuaXuLy.Loi("Cần chốt chương trình khung áp dụng cho các lớp trong đợt.");
            }
            if (step >= WorkflowStep.DanhGiaKhaThi && (!plan.IsTeacherAssignmentLocked || input.SoPhanCongChuaGv > 0))
                return KetQuaXuLy.Loi("Cần hoàn tất và khóa phân công giảng viên.");
            if (step == WorkflowStep.XepTuDong)
            {
                var feasibility = await DanhGiaDoKhaThiAsync(plan.AcademicTermId, plan.Id);
                if (!feasibility.DuDuLieuKiemTra || feasibility.KetLuanChung is "KhongKhaThi" or "ThieuDuLieu")
                    return KetQuaXuLy.Loi(feasibility.KetLuanChung == "ThieuDuLieu"
                        ? "Chưa đủ dữ liệu để đánh giá khả thi. Hãy bổ sung CTK và phân năm trước khi xếp tự động."
                        : "Đợt còn điểm nghẽn không khả thi. Hãy xử lý trước khi xếp tự động.");
            }
            if (step >= WorkflowStep.XepThuCong)
            {
                var selectedVersion = plan.TimetableVersionId;
                var ver = selectedVersion.HasValue ? await csdl.TimetableVersions.FindAsync(selectedVersion.Value) : null;
                if (ver is null || ver.AcademicTermId != plan.AcademicTermId || ver.Status is TimetableStatus.Archived or TimetableStatus.Rejected)
                    return KetQuaXuLy.Loi("Cần gắn phiên bản lịch hợp lệ của đợt xếp.");
                if (step == WorkflowStep.HieuChinhCongBo && ver.Status != TimetableStatus.Published)
                    return KetQuaXuLy.Loi("Chỉ được chuyển sang Bước 7 khi phiên bản lịch liên kết đã được Công bố.");
                plan.TimetableVersionId = ver.Id;
            }
        }
        if (versionId.HasValue && plan.TimetableVersionId != versionId && step >= oldStep)
            return KetQuaXuLy.Loi("Phiên bản phải được tạo và gắn từ thao tác xếp lịch của đợt.");
        plan.CurrentStep = step;
        plan.UpdatedAt = DateTime.UtcNow;
        if (oldStep != step && userId > 0)
            csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = plan.AcademicTermId, EntityType = nameof(TimetablePlan), EntityId = plan.Id,
                ActionType = "WorkflowStep", OldValueJson = JsonSerializer.Serialize(oldStep),
                NewValueJson = JsonSerializer.Serialize(step), Reason = reason ?? "",
                PerformedByUserId = userId, Timestamp = DateTime.UtcNow
            });
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã chuyển đợt '{plan.Name}' sang {step.ToLabel()}.");
    }

    public async Task<KetQuaXuLy> KhoaMoPhanGiaoVienAsync(int planId, bool locked, int userId = 0, string? reason = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        await KhoaDotAsync(csdl, planId);
        var plan = await csdl.TimetablePlans.FindAsync(planId);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy đợt xếp TKB.");

        if (locked)
        {
            if (plan.IsTeacherAssignmentLocked) return KetQuaXuLy.Ok("Phân công đã khóa.");
            if (plan.CurrentStep != WorkflowStep.KhoaPhanGiaoVien)
                return KetQuaXuLy.Loi("Chỉ được khóa phân công ở bước Khoa phân công giảng viên.");
            var input = await KiemTraDauVaoDotAsync(planId);
            if (input.SoPhanCongNam == 0 || input.SoPhanCongChuaGv > 0 ||
                input.SoHocPhanThieuPhanNam > 0 || input.SoHocPhanThieuTiet > 0 || input.SoHocPhanTrungLap > 0)
            {
                var lyDo = new List<string>();
                if (input.SoPhanCongNam == 0) lyDo.Add("chưa có dòng phân năm nào");
                if (input.SoHocPhanThieuPhanNam > 0) lyDo.Add($"thiếu {input.SoHocPhanThieuPhanNam} học phần theo CTK");
                if (input.SoHocPhanThieuTiet > 0) lyDo.Add($"{input.SoHocPhanThieuTiet} học phần thiếu số tiết");
                if (input.SoHocPhanTrungLap > 0) lyDo.Add($"{input.SoHocPhanTrungLap} học phần bị trùng dòng phân năm");
                if (input.SoPhanCongChuaGv > 0) lyDo.Add($"{input.SoPhanCongChuaGv} học phần chưa phân công GV");
                var chiTiet = input.DanhSachThieuChiTiet.Count > 0
                    ? " Chi tiết: " + string.Join("; ", input.DanhSachThieuChiTiet.Take(5))
                    : "";
                return KetQuaXuLy.Loi($"Chưa thể khóa phân công ({string.Join(", ", lyDo)}).{chiTiet}");
            }
        }
        else if (plan.IsTeacherAssignmentLocked)
        {
            if (string.IsNullOrWhiteSpace(reason)) return KetQuaXuLy.Loi("Cần nhập lý do mở khóa phân công.");
            if (plan.TimetableVersionId.HasValue)
            {
                var curVer = await csdl.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == plan.TimetableVersionId.Value);
                if (curVer is { Status: TimetableStatus.Published })
                    return KetQuaXuLy.Loi("Không thể mở khóa phân công khi phiên bản lịch liên kết đã được Công bố.");
            }
            plan.CurrentStep = WorkflowStep.KhoaPhanGiaoVien;
            plan.TimetableVersionId = null;
        }
        var oldLock = plan.IsTeacherAssignmentLocked;
        plan.IsTeacherAssignmentLocked = locked;
        plan.UpdatedAt = DateTime.UtcNow;
        if (oldLock != locked && userId > 0)
            csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = plan.AcademicTermId, EntityType = nameof(TimetablePlan), EntityId = plan.Id,
                ActionType = "TeacherAssignmentLock", OldValueJson = JsonSerializer.Serialize(oldLock),
                NewValueJson = JsonSerializer.Serialize(locked), Reason = reason ?? "",
                PerformedByUserId = userId, Timestamp = DateTime.UtcNow
            });
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok(locked ? "Đã khóa phân công giáo viên của các Khoa." : "Đã mở khóa phân công giáo viên.");
    }

    internal static Task KhoaDotAsync(UngDungDbContext db, int planId)
    {
        var resource = $"BaiTapLon:DotXep:{planId}";
        return db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51003, N'Đợt đang được cập nhật.', 1;");
    }

    public async Task<KetQuaKiemTraDauVaoDot> KiemTraDauVaoDotAsync(int planId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var plan = await csdl.TimetablePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId);
        if (plan is null)
            return new KetQuaKiemTraDauVaoDot { PlanId = planId, CanhBao = ["Không tìm thấy đợt xếp TKB."] };

        var classIds = BoiCanhXepLich.TachDanhSachLopId(plan.ClassIdsJson);
        var scopeIds = await LayPhamViLopAsync(csdl, plan);
        var classes = classIds.Count > 0
            ? await csdl.ClassGroups.AsNoTracking().Where(c => classIds.Contains(c.Id)).ToListAsync()
            : new List<ClassGroup>();
        var scopeClasses = scopeIds.Count > 0
            ? await csdl.ClassGroups.AsNoTracking().Where(c => scopeIds.Contains(c.Id)).ToListAsync()
            : new List<ClassGroup>();

        var programs = await csdl.TrainingPrograms.AsNoTracking()
            .Include(p => p.Items)
            .Where(p => p.AcademicTermId == plan.AcademicTermId && p.IsActive)
            .ToListAsync();

        var allClasses = await csdl.ClassGroups.AsNoTracking().ToListAsync();
        var allRelations = await csdl.ClassRelations.AsNoTracking().ToListAsync();
        var subjectsById = await csdl.Subjects.AsNoTracking()
            .Include(s => s.Department)
            .ToDictionaryAsync(s => s.Id);
        var adjMap = DichVuXepLichTuDong.XayDungTapLopXungDot(allClasses, allRelations);
        var classByIdAll = allClasses.ToDictionary(c => c.Id);

        int lopCoCtk = classes.Count(c => programs.Any(p => p.MajorCode == c.MajorCode && p.CohortName == c.CohortName && p.Items.Count > 0));
        int lopCtkChuaChot = classes.Count(c =>
            programs.Any(p => p.MajorCode == c.MajorCode && p.CohortName == c.CohortName && p.Items.Count > 0) &&
            !programs.Any(p => p.MajorCode == c.MajorCode && p.CohortName == c.CohortName && p.IsLocked));
        var assignments = await csdl.TeachingAssignments.AsNoTracking()
            .Where(a => a.AcademicTermId == plan.AcademicTermId &&
                        scopeIds.Contains(a.ClassGroupId))
            .ToListAsync();

        int chuaGv = assignments.Count(a => !a.IsTeacherAssigned || a.TeacherId <= 0);
        var rooms = await csdl.Rooms.AsNoTracking().Where(r => r.IsAvailable).ToListAsync();
        var classById = scopeClasses.ToDictionary(c => c.Id);
        var maxCapByRoomType = rooms.GroupBy(r => r.RoomType).ToDictionary(g => g.Key, g => g.Max(r => r.Capacity));

        var skChung = await csdl.AnnualCalendarEvents.CountAsync(x => x.AcademicTermId == plan.AcademicTermId && x.IsApproved);
        var skRieng = await csdl.ClassLeaveEvents.CountAsync(x => x.AcademicTermId == plan.AcademicTermId && x.IsApproved);

        var canhBao = new List<string>();
        var thieuChiTiet = new List<string>();
        int soHpDuKien = 0, soHpThieu = 0, soHpThieuTiet = 0, soHpTrung = 0;

        if (classes.Count == 0) canhBao.Add("Chưa có lớp học nào được gắn vào đợt xếp TKB.");
        if (lopCoCtk < classes.Count) canhBao.Add($"Còn {classes.Count - lopCoCtk} lớp chưa có Chương trình đào tạo (CTK) đang áp dụng.");
        if (lopCtkChuaChot > 0) canhBao.Add($"Còn {lopCtkChuaChot} lớp có CTK chưa chốt (cần chốt CTK trước khi sang Bước 3 - Khoa phân công GV).");
        if (assignments.Count == 0) canhBao.Add("Chưa có dữ liệu Phân năm (TeachingAssignment). Hãy kéo phân năm từ CTK ở Bước 2.");

        // DT02: Đối chiếu từng lớp thường và từng học phần dự kiến trong CTK với phân năm (hỗ trợ ghép/tách lớp).
        var checkedDuplicates = new HashSet<(int ClassId, int SubjectId)>();
        foreach (var lop in classes.Where(c => c.ClassType == ClassType.Thuong).OrderBy(c => c.Code))
        {
            var ct = programs.FirstOrDefault(p => p.MajorCode == lop.MajorCode && p.CohortName == lop.CohortName && p.IsLocked && p.Items.Count > 0)
                  ?? programs.FirstOrDefault(p => p.MajorCode == lop.MajorCode && p.CohortName == lop.CohortName && p.Items.Count > 0);
            if (ct is null) continue;

            var relatedDerivedIds = adjMap.TryGetValue(lop.Id, out var rel)
                ? rel.Where(id => classByIdAll.TryGetValue(id, out var rc) && rc.ClassType != ClassType.Thuong).ToHashSet()
                : new HashSet<int>();
            var relatedMergedIds = relatedDerivedIds
                .Where(id => classByIdAll.TryGetValue(id, out var rc) && rc.ClassType == ClassType.LopGhep).ToHashSet();
            var relatedSplitIds = relatedDerivedIds
                .Where(id => classByIdAll.TryGetValue(id, out var rc) && rc.ClassType == ClassType.LopTach).ToHashSet();

            foreach (var item in ct.Items)
            {
                soHpDuKien++;
                var sub = subjectsById.GetValueOrDefault(item.SubjectId);
                var subCode = sub?.Code ?? sub?.ShortCode ?? $"MH#{item.SubjectId}";
                var deptName = sub?.Department?.Name ?? "Chưa rõ khoa";

                var directRows = assignments.Where(a => a.ClassGroupId == lop.Id && a.SubjectId == item.SubjectId).ToList();
                var mergedRows = assignments.Where(a => relatedMergedIds.Contains(a.ClassGroupId) && a.SubjectId == item.SubjectId).ToList();
                var splitRows = assignments.Where(a => relatedSplitIds.Contains(a.ClassGroupId) && a.SubjectId == item.SubjectId).ToList();
                var allRows = directRows.Concat(mergedRows).Concat(splitRows).ToList();

                if (allRows.Count == 0)
                {
                    soHpThieu++;
                    var msg = $"Lớp {lop.Code} thiếu phân năm môn {subCode} ({item.Semester}, {item.PlannedTotalPeriods} tiết, {deptName}).";
                    thieuChiTiet.Add(msg);
                    canhBao.Add(msg);
                    continue;
                }

                bool hasDup = directRows.Count > 1
                    || (directRows.Count > 0 && mergedRows.Count > 0)
                    || mergedRows.GroupBy(r => r.ClassGroupId).Any(g => g.Count() > 1)
                    || splitRows.GroupBy(r => r.ClassGroupId).Any(g => g.Count() > 1);
                if (hasDup && checkedDuplicates.Add((lop.Id, item.SubjectId)))
                {
                    soHpTrung++;
                    var msg = $"Lớp {lop.Code} có dòng phân năm trùng lặp cho môn {subCode} ({allRows.Count} dòng, {deptName}).";
                    thieuChiTiet.Add(msg);
                    canhBao.Add(msg);
                }

                if (directRows.Count > 0)
                {
                    int tongTiet = directRows.Sum(r => r.TotalPeriods);
                    if (tongTiet < item.PlannedTotalPeriods)
                    {
                        soHpThieuTiet++;
                        var msg = $"Lớp {lop.Code} thiếu tiết môn {subCode} ({tongTiet}/{item.PlannedTotalPeriods} tiết, {deptName}).";
                        thieuChiTiet.Add(msg);
                        canhBao.Add(msg);
                    }
                }
                else if (mergedRows.Count > 0)
                {
                    int tongTietGhep = mergedRows.Sum(r => r.TotalPeriods);
                    if (tongTietGhep < item.PlannedTotalPeriods)
                    {
                        soHpThieuTiet++;
                        var msg = $"Lớp ghép của {lop.Code} thiếu tiết môn {subCode} ({tongTietGhep}/{item.PlannedTotalPeriods} tiết, {deptName}).";
                        thieuChiTiet.Add(msg);
                        canhBao.Add(msg);
                    }
                }
                else if (splitRows.Count > 0)
                {
                    foreach (var sg in splitRows.GroupBy(r => r.ClassGroupId))
                    {
                        int tongTietTach = sg.Sum(r => r.TotalPeriods);
                        if (tongTietTach < item.PlannedTotalPeriods)
                        {
                            soHpThieuTiet++;
                            var splitCode = classByIdAll.GetValueOrDefault(sg.Key)?.Code ?? $"LopTach#{sg.Key}";
                            var msg = $"Nhóm tách {splitCode} (của {lop.Code}) thiếu tiết môn {subCode} ({tongTietTach}/{item.PlannedTotalPeriods} tiết, {deptName}).";
                            thieuChiTiet.Add(msg);
                            canhBao.Add(msg);
                        }
                    }
                }
            }
        }

        if (chuaGv > 0) canhBao.Add($"Còn {chuaGv} học phần chưa phân công giáo viên giảng dạy.");

        foreach (var pair in assignments.Select(a => (a.ClassGroupId, a.RequiredRoomType)).Distinct())
        {
            if (!classById.TryGetValue(pair.ClassGroupId, out var lop)) continue;
            maxCapByRoomType.TryGetValue(pair.RequiredRoomType, out int capLoai);
            if (lop.StudentCount > capLoai)
                canhBao.Add($"Lớp {lop.Code} ({lop.StudentCount} HV) vượt sức chứa phòng {pair.RequiredRoomType.ToLabel()} lớn nhất ({capLoai}).");
        }

        return new KetQuaKiemTraDauVaoDot
        {
            PlanId = planId,
            SoLopThamGia = classes.Count,
            SoLopCoCtk = lopCoCtk,
            SoSuKienNghiChung = skChung,
            SoSuKienNghiRieng = skRieng,
            SoPhanCongNam = assignments.Count,
            SoPhanCongChuaGv = chuaGv,
            SoHocPhanDuKien = soHpDuKien,
            SoHocPhanThieuPhanNam = soHpThieu,
            SoHocPhanThieuTiet = soHpThieuTiet,
            SoHocPhanTrungLap = soHpTrung,
            DanhSachThieuChiTiet = thieuChiTiet,
            CanhBao = canhBao
        };
    }

    // ==================== 2. PHÂN NĂM TỪ CTK & GHÉP/TÁCH LỚP ====================

    public async Task<KetQuaXuLy> KeoPhanNamTuCtkAsync(int academicTermId, int? classGroupId = null, int? planId = null, bool chiLayDaChot = false)
    {
        var result = await LapKeHoachLopAsync(academicTermId, classGroupId, planId, chiLayDaChot, luu: true);
        return result.Loi is not null ? KetQuaXuLy.Loi(result.Loi)
            : KetQuaXuLy.Ok($"Đã thêm {result.SoDongMoi} dòng kế hoạch cho phạm vi {result.SoLop} lớp.");
    }

    public Task<XemTruocKeHoachLop> XemTruocKeHoachLopAsync(int academicTermId, int? planId)
        => LapKeHoachLopAsync(academicTermId, null, planId, chiLayDaChot: true, luu: false);

    private async Task<XemTruocKeHoachLop> LapKeHoachLopAsync(
        int academicTermId, int? classGroupId, int? planId, bool chiLayDaChot, bool luu)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = luu ? await csdl.Database.BeginTransactionAsync() : null;
        if (luu)
        {
            var resource = $"BaiTapLon:KeHoachLop:{academicTermId}";
            await csdl.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51010, N'Kế hoạch lớp đang được cập nhật.', 1;");
            var planIds = await csdl.TimetablePlans.Where(p => p.AcademicTermId == academicTermId)
                .OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
            foreach (var id in planIds) await KhoaDotAsync(csdl, id);
        }

        if (!await csdl.AcademicTerms.AnyAsync(t => t.Id == academicTermId))
            return new(0, 0, "Không tìm thấy năm học.");
        var query = csdl.ClassGroups.AsNoTracking().Where(c => c.ClassType == ClassType.Thuong);
        if (planId.HasValue)
        {
            var plan = await csdl.TimetablePlans.AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == planId && p.AcademicTermId == academicTermId);
            if (plan is null) return new(0, 0, "Đợt đã chọn không thuộc năm học.");
            var ids = BoiCanhXepLich.TachDanhSachLopId(plan.ClassIdsJson);
            if (ids.Count == 0) return new(0, 0, "Đợt chưa có lớp. Hãy chọn lớp tại bước Tạo đợt.");
            query = query.Where(c => ids.Contains(c.Id));
        }
        if (classGroupId.HasValue) query = query.Where(c => c.Id == classGroupId);
        var classes = await query.OrderBy(c => c.Code).ToListAsync();
        if (classes.Count == 0) return new(0, 0, "Không tìm thấy lớp trong phạm vi đã chọn.");

        var programs = await csdl.TrainingPrograms
            .Include(p => p.Items)
            .Where(p => p.AcademicTermId == academicTermId && p.IsActive && (!chiLayDaChot || p.IsLocked))
            .ToListAsync();

        var existingAssignments = await csdl.TeachingAssignments
            .Where(a => a.AcademicTermId == academicTermId)
            .ToListAsync();

        var teacherSubjects = await csdl.TeacherSubjects.AsNoTracking().ToListAsync();
        var allTeachers = await csdl.Teachers.AsNoTracking().ToListAsync();
        var subjects = await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id);
        var allClasses = await csdl.ClassGroups.AsNoTracking().ToListAsync();
        var allRelations = await csdl.ClassRelations.AsNoTracking().ToListAsync();
        var adjMap = DichVuXepLichTuDong.XayDungTapLopXungDot(allClasses, allRelations);
        var derivedIds = allClasses.Where(c => c.ClassType != ClassType.Thuong).Select(c => c.Id).ToHashSet();

        var chonChuongTrinh = classes.ToDictionary(c => c.Id, c => programs
            .Where(p => p.MajorCode == c.MajorCode && p.CohortName == c.CohortName)
            .OrderByDescending(p => p.IsLocked).ThenByDescending(p => p.Id).FirstOrDefault());
        if (planId.HasValue)
        {
            var missing = classes.Where(c => chonChuongTrinh[c.Id] is not { IsLocked: true, Items.Count: > 0 })
                .Select(c => c.Code).ToList();
            if (missing.Count > 0)
                return new(classes.Count, 0, $"Các lớp chưa có chương trình năm đã chốt: {string.Join(", ", missing)}.");
        }

        if (chiLayDaChot)
        {
            classes = classes.Where(c => chonChuongTrinh[c.Id] is { Items.Count: > 0 }).ToList();
            if (classes.Count == 0)
                return new(0, 0, "Chưa có lớp nào có chương trình năm đã chốt trong phạm vi đã chọn.");
        }
        if (allTeachers.Count == 0)
            return new(classes.Count, 0, "Danh mục chưa có giảng viên. Bổ sung giảng viên trước khi tạo kế hoạch lớp.");

        int added = 0;
        foreach (var lop in classes)
        {
            if (await PhanCongDaKhoaAsync(csdl, academicTermId, lop.Id))
                continue;
            var ct = chonChuongTrinh[lop.Id];
            if (ct is null || ct.Items.Count == 0) continue;

            var relatedDerivedIds = adjMap.TryGetValue(lop.Id, out var rel)
                ? rel.Where(id => derivedIds.Contains(id)).ToHashSet()
                : new HashSet<int>();

            foreach (var item in ct.Items)
            {
                // Chống nhân đôi khi lớp đã được ghép/tách cho cùng môn học
                bool daCo = existingAssignments.Any(a =>
                    (a.ClassGroupId == lop.Id || relatedDerivedIds.Contains(a.ClassGroupId)) &&
                    a.SubjectId == item.SubjectId);
                if (daCo) continue;

                var subDeptId = subjects.TryGetValue(item.SubjectId, out var sub) ? sub.DepartmentId : 0;
                int? gvId = teacherSubjects
                    .Where(ts => ts.SubjectId == item.SubjectId)
                    .OrderByDescending(ts => ts.IsPrimary)
                    .Select(ts => (int?)ts.TeacherId)
                    .FirstOrDefault()
                    ?? allTeachers.FirstOrDefault(t => t.DepartmentId == subDeptId)?.Id
                    ?? allTeachers.FirstOrDefault()?.Id;

                if (!gvId.HasValue) continue;

                var pc = new TeachingAssignment
                {
                    AcademicTermId = academicTermId,
                    ClassGroupId = lop.Id,
                    SubjectId = item.SubjectId,
                    TeacherId = gvId.Value,
                    PeriodsPerWeek = item.PeriodsPerWeek,
                    TotalPeriods = item.PlannedTotalPeriods,
                    SessionLength = item.RoomType == RoomType.ThucHanh && item.PeriodsPerWeek >= 3 ? 3 : 2,
                    RequiredRoomType = item.RoomType,
                    RequiredRoomCapacity = lop.StudentCount,
                    PreferredPhase = item.Semester.Equals("HK2", StringComparison.OrdinalIgnoreCase) ? 5 : 1,
                    Semester = item.Semester,
                    IsTeacherAssigned = false
                };
                if (luu) csdl.TeachingAssignments.Add(pc);
                existingAssignments.Add(pc);
                added++;
            }
        }

        if (tx is not null)
        {
            await csdl.SaveChangesAsync();
            await tx.CommitAsync();
        }
        return new(classes.Count, added);
    }

    public async Task<KetQuaXuLy> GhepLopHocChungAsync(GhepLopHocChungDto dto)
    {
        if (dto.ChildClassIds.Count < 2)
            return KetQuaXuLy.Loi("Cần chọn ít nhất 2 lớp để ghép học chung.");
        if (dto.SubjectIds.Count == 0)
            return KetQuaXuLy.Loi("Cần chọn ít nhất 1 môn học để ghép.");
        if (string.IsNullOrWhiteSpace(dto.MergedClassCode) || string.IsNullOrWhiteSpace(dto.MergedClassName))
            return KetQuaXuLy.Loi("Mã và tên lớp ghép không được để trống.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        foreach (var classId in dto.ChildClassIds)
            if (await PhanCongDaKhoaAsync(csdl, dto.AcademicTermId, classId))
                return KetQuaXuLy.Loi("Không thể ghép lớp thuộc đợt phân công đã khóa.");
        if (await csdl.ScheduleSlots.AnyAsync(s => dto.ChildClassIds.Contains(s.ClassGroupId) && dto.SubjectIds.Contains(s.SubjectId) &&
            s.TimetableVersion != null && s.TimetableVersion.AcademicTermId == dto.AcademicTermId))
            return KetQuaXuLy.Loi("Đã có lịch cho môn cần ghép. Hãy lập kế hoạch điều chỉnh để giữ lịch sử.");
        var childClasses = await csdl.ClassGroups
            .Where(c => dto.ChildClassIds.Contains(c.Id))
            .ToListAsync();
        if (childClasses.Count < 2 || childClasses.Count != dto.ChildClassIds.Distinct().Count())
            return KetQuaXuLy.Loi("Không tìm đủ các lớp con cần ghép.");
        if (childClasses.Any(c => c.ClassType != ClassType.Thuong))
            return KetQuaXuLy.Loi("Chỉ được ghép các lớp học thông thường.");

        var code = dto.MergedClassCode.Trim().ToUpperInvariant();
        var merged = await csdl.ClassGroups.FirstOrDefaultAsync(c => c.Code == code);
        if (merged is not null && merged.ClassType != ClassType.LopGhep)
            return KetQuaXuLy.Loi("Mã lớp ghép đang được một lớp khác sử dụng.");
        if (merged is not null && await csdl.ScheduleSlots.AnyAsync(s => s.ClassGroupId == merged.Id))
            return KetQuaXuLy.Loi("Lớp ghép đã có lịch. Không thể thay đổi thành viên bằng thao tác này.");
        int tongSiSo = childClasses.Sum(c => c.StudentCount);
        var first = childClasses[0];
        if (merged is not null)
        {
            var relations = await csdl.ClassRelations.AsNoTracking()
                .Where(r => r.ParentClassId == merged.Id).ToListAsync();
            var members = relations.Where(r => r.RelationType == ClassRelationType.GhepLop)
                .Select(r => r.ChildClassId).ToHashSet();
            var hasAssignments = await csdl.TeachingAssignments.AnyAsync(a => a.ClassGroupId == merged.Id);
            if (relations.Any(r => r.RelationType != ClassRelationType.GhepLop) ||
                ((relations.Count > 0 || hasAssignments) && !members.SetEquals(dto.ChildClassIds)))
                return KetQuaXuLy.Loi("Mã lớp ghép đã có thành viên khác. Hãy dùng mã lớp ghép mới.");
            if (hasAssignments && merged.StudentCount != tongSiSo)
                return KetQuaXuLy.Loi("Sĩ số lớp ghép đã có phân công bị thay đổi. Hãy dùng mã lớp ghép mới để giữ lại phân công cũ.");
            if (await PhanCongDaKhoaAsync(csdl, dto.AcademicTermId, merged.Id))
                return KetQuaXuLy.Loi("Không thể sửa lớp ghép thuộc đợt phân công đã khóa.");
        }

        if (merged is null)
        {
            merged = new ClassGroup
            {
                Code = code,
                Name = dto.MergedClassName.Trim(),
                StudentCount = tongSiSo,
                CohortYear = first.CohortYear,
                DepartmentId = first.DepartmentId,
                MajorCode = first.MajorCode,
                MajorName = first.MajorName,
                CohortName = first.CohortName,
                ClassType = ClassType.LopGhep,
                Notes = $"Ghép từ: {string.Join(", ", childClasses.Select(c => c.Code))}"
            };
            csdl.ClassGroups.Add(merged);
            await csdl.SaveChangesAsync();
        }
        else
        {
            merged.Name = dto.MergedClassName.Trim();
            merged.StudentCount = tongSiSo;
            merged.ClassType = ClassType.LopGhep;
        }

        foreach (var child in childClasses)
        {
            bool hasRel = await csdl.ClassRelations.AnyAsync(r => r.ParentClassId == merged.Id && r.ChildClassId == child.Id);
            if (!hasRel)
            {
                csdl.ClassRelations.Add(new ClassRelation
                {
                    ParentClassId = merged.Id,
                    ChildClassId = child.Id,
                    RelationType = ClassRelationType.GhepLop
                });
            }
        }

        var subjectsById = await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id);
        var activeProgramItems = await csdl.CurriculumItems
            .AsNoTracking()
            .Include(ci => ci.TrainingProgram)
            .Where(ci => ci.AcademicTermId == dto.AcademicTermId && ci.TrainingProgram != null && ci.TrainingProgram.IsActive)
            .ToListAsync();
        var teacherSubjects = await csdl.TeacherSubjects.AsNoTracking().ToListAsync();
        var teachersByDept = await csdl.Teachers.AsNoTracking().ToListAsync();

        int mergedCount = 0;
        var skippedSubjects = new List<string>();
        foreach (var subId in dto.SubjectIds.Distinct())
        {
            var childAssignments = await csdl.TeachingAssignments
                .Where(a => a.AcademicTermId == dto.AcademicTermId &&
                            a.SubjectId == subId &&
                            dto.ChildClassIds.Contains(a.ClassGroupId))
                .ToListAsync();

            var template = childAssignments.FirstOrDefault();
            var existingMerged = await csdl.TeachingAssignments
                .FirstOrDefaultAsync(a => a.AcademicTermId == dto.AcademicTermId &&
                                          a.ClassGroupId == merged.Id &&
                                          a.SubjectId == subId);
            if (childAssignments.Any(a => a.IsYearPlanLocked) || existingMerged?.IsYearPlanLocked == true)
                return KetQuaXuLy.Loi("Phân công môn cần ghép đã khóa. Hãy mở khóa trước khi ghép lớp.");
            if (existingMerged is not null)
            {
                existingMerged.RequiredRoomCapacity = tongSiSo;
                existingMerged.Notes = $"Ghép lớp từ {string.Join("+", childClasses.Select(c => c.Code))}";
                mergedCount++;
            }
            else if (template is not null)
            {
                csdl.TeachingAssignments.Add(new TeachingAssignment
                {
                    AcademicTermId = dto.AcademicTermId,
                    ClassGroupId = merged.Id,
                    SubjectId = subId,
                    TeacherId = template.TeacherId,
                    PeriodsPerWeek = template.PeriodsPerWeek,
                    TotalPeriods = template.TotalPeriods,
                    SessionLength = template.SessionLength,
                    RequiredRoomType = template.RequiredRoomType,
                    RequiredRoomCapacity = tongSiSo,
                    PreferredPhase = template.PreferredPhase,
                    Semester = template.Semester,
                    IsManualOnly = template.IsManualOnly,
                    Priority = template.Priority,
                    IsTeacherAssigned = template.IsTeacherAssigned,
                    Notes = $"Ghép lớp từ {string.Join("+", childClasses.Select(c => c.Code))}"
                });
                mergedCount++;
            }
            else if (subjectsById.TryGetValue(subId, out var sub))
            {
                var curItem = activeProgramItems.FirstOrDefault(ci =>
                    ci.SubjectId == subId &&
                    childClasses.Any(c => c.MajorCode == ci.TrainingProgram!.MajorCode && c.CohortName == ci.TrainingProgram.CohortName))
                    ?? activeProgramItems.FirstOrDefault(ci => ci.SubjectId == subId);

                int? fallbackTeacherId = teacherSubjects
                    .Where(ts => ts.SubjectId == subId)
                    .OrderByDescending(ts => ts.IsPrimary)
                    .Select(ts => (int?)ts.TeacherId)
                    .FirstOrDefault()
                    ?? teachersByDept.FirstOrDefault(t => t.DepartmentId == sub.DepartmentId)?.Id
                    ?? teachersByDept.FirstOrDefault()?.Id;

                if (fallbackTeacherId.HasValue)
                {
                    int periodsPerWeek = curItem?.PeriodsPerWeek ?? 4;
                    int totalPeriods = curItem?.PlannedTotalPeriods ?? sub.DefaultTotalPeriods;
                    RoomType roomType = curItem?.RoomType ?? sub.DefaultRoomType;
                    string sem = curItem?.Semester ?? "HK1";
                    csdl.TeachingAssignments.Add(new TeachingAssignment
                    {
                        AcademicTermId = dto.AcademicTermId,
                        ClassGroupId = merged.Id,
                        SubjectId = subId,
                        TeacherId = fallbackTeacherId.Value,
                        PeriodsPerWeek = periodsPerWeek,
                        TotalPeriods = totalPeriods,
                        SessionLength = roomType == RoomType.ThucHanh && periodsPerWeek >= 3 ? 3 : 2,
                        RequiredRoomType = roomType,
                        RequiredRoomCapacity = tongSiSo,
                        PreferredPhase = sem.Equals("HK2", StringComparison.OrdinalIgnoreCase) ? 5 : 1,
                        Semester = sem,
                        IsTeacherAssigned = teacherSubjects.Any(ts => ts.SubjectId == subId && ts.TeacherId == fallbackTeacherId.Value),
                        Notes = $"Ghép lớp từ {string.Join("+", childClasses.Select(c => c.Code))}"
                    });
                    mergedCount++;
                }
                else
                {
                    skippedSubjects.Add(sub.ShortCode);
                    continue;
                }
            }

            if (childAssignments.Count > 0)
            {
                var childAssignIds = childAssignments.Select(a => a.Id).ToList();
                if (await csdl.ScheduleSlots.AnyAsync(s => s.TeachingAssignmentId.HasValue && childAssignIds.Contains(s.TeachingAssignmentId.Value)))
                    return KetQuaXuLy.Loi("Phân công gốc đã có lịch.");
                csdl.TeachingAssignments.RemoveRange(childAssignments);
            }
        }

        if (mergedCount == 0)
            return KetQuaXuLy.Loi($"Không thể gộp môn học nào cho lớp ghép '{merged.Code}'. Hãy kéo phân năm từ CTK trước hoặc kiểm tra môn đã chọn{(skippedSubjects.Count > 0 ? $" (thiếu GV: {string.Join(", ", skippedSubjects)})" : "")}.");

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã tạo/cập nhật lớp ghép '{merged.Code}' (sĩ số {tongSiSo}) và gộp {mergedCount} môn học chung.");
    }

    public async Task<KetQuaXuLy> TachLopThucHanhAsync(TachLopThucHanhDto dto)
    {
        if (dto.ParentClassId <= 0 || dto.SubjectId <= 0)
            return KetQuaXuLy.Loi("Vui lòng chọn đầy đủ lớp gốc và môn học cần tách nhóm.");
        if (dto.SplitCount < 2 || dto.SplitCount > 6)
            return KetQuaXuLy.Loi("Số nhóm tách phải từ 2 đến 6.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var parent = await csdl.ClassGroups.FindAsync(dto.ParentClassId);
        if (parent is null) return KetQuaXuLy.Loi("Không tìm thấy lớp gốc để tách.");

        var parentAssign = await csdl.TeachingAssignments
            .FirstOrDefaultAsync(a => a.AcademicTermId == dto.AcademicTermId &&
                                      a.ClassGroupId == dto.ParentClassId &&
                                      a.SubjectId == dto.SubjectId);
        if (parentAssign is null)
            return KetQuaXuLy.Loi("Lớp gốc chưa có phân công cho môn học này để tách nhóm.");

        if (parent.StudentCount < dto.SplitCount) return KetQuaXuLy.Loi("Số nhóm vượt sĩ số lớp.");
        if (parentAssign.IsYearPlanLocked || await PhanCongDaKhoaAsync(csdl, dto.AcademicTermId, parent.Id))
            return KetQuaXuLy.Loi("Phân công lớp đã khóa.");
        if (await csdl.ScheduleSlots.AnyAsync(s => s.TeachingAssignmentId == parentAssign.Id))
            return KetQuaXuLy.Loi("Phân công đã có lịch. Hãy lập kế hoạch điều chỉnh để giữ lịch sử.");
        int baseSize = parent.StudentCount / dto.SplitCount;
        int extra = parent.StudentCount % dto.SplitCount;
        var groupSizes = Enumerable.Range(1, dto.SplitCount).ToDictionary(
            i => $"{parent.Code}.{i}", i => baseSize + (i <= extra ? 1 : 0), StringComparer.OrdinalIgnoreCase);
        var groupCodes = groupSizes.Keys.ToList();
        var relatedGroupIds = await csdl.ClassRelations
            .Where(r => r.ParentClassId == parent.Id && r.RelationType == ClassRelationType.TachNhom)
            .Select(r => r.ChildClassId).ToListAsync();
        var existingGroups = await csdl.ClassGroups
            .Where(c => (c.ParentClassId == parent.Id && c.ClassType == ClassType.LopTach) ||
                        relatedGroupIds.Contains(c.Id) || groupCodes.Contains(c.Code))
            .ToListAsync();
        if (existingGroups.Any(c => c.ClassType != ClassType.LopTach ||
                !groupSizes.ContainsKey(c.Code) ||
                (c.ParentClassId != parent.Id && !(c.ParentClassId is null && relatedGroupIds.Contains(c.Id)))))
            return KetQuaXuLy.Loi("Cấu trúc nhóm tách đã tồn tại khác với yêu cầu. Hãy giữ nguyên cấu trúc nhóm hiện có.");
        var existingGroupIds = existingGroups.Select(c => c.Id).ToList();
        if (await csdl.ClassRelations.AnyAsync(r => existingGroupIds.Contains(r.ChildClassId) &&
                r.RelationType == ClassRelationType.TachNhom && r.ParentClassId != parent.Id) ||
            await csdl.ClassRelations.AnyAsync(r => r.ParentClassId == parent.Id &&
                existingGroupIds.Contains(r.ChildClassId) && r.RelationType != ClassRelationType.TachNhom))
            return KetQuaXuLy.Loi("Nhóm tách đã có quan hệ với lớp khác hoặc kiểu quan hệ khác.");
        if (existingGroups.Count != dto.SplitCount ||
            existingGroups.Any(c => c.StudentCount != groupSizes[c.Code]))
        {
            if (await csdl.TeachingAssignments.AnyAsync(a => existingGroupIds.Contains(a.ClassGroupId)) ||
                await csdl.ScheduleSlots.AnyAsync(s => existingGroupIds.Contains(s.ClassGroupId)))
                return KetQuaXuLy.Loi("Các nhóm đã có phân công hoặc lịch. Hãy giữ nguyên số nhóm và sĩ số để bảo toàn dữ liệu.");
        }
        var createdSubs = new List<ClassGroup>();
        for (int i = 1; i <= dto.SplitCount; i++)
        {
            int groupSize = baseSize + (i <= extra ? 1 : 0);
            var code = $"{parent.Code}.{i}";
            var subClass = existingGroups.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));
            if (subClass is null)
            {
                subClass = new ClassGroup
                {
                    Code = code,
                    Name = $"{parent.Name} (Nhóm {i})",
                    StudentCount = groupSize,
                    CohortYear = parent.CohortYear,
                    DepartmentId = parent.DepartmentId,
                    MajorCode = parent.MajorCode,
                    MajorName = parent.MajorName,
                    CohortName = parent.CohortName,
                    ClassType = ClassType.LopTach,
                    ParentClassId = parent.Id,
                    Notes = $"Tách nhóm {i}/{dto.SplitCount} từ {parent.Code}"
                };
                csdl.ClassGroups.Add(subClass);
                await csdl.SaveChangesAsync();
            }
            else
            {
                subClass.StudentCount = groupSize;
                subClass.ClassType = ClassType.LopTach;
                subClass.ParentClassId = parent.Id;
                subClass.Notes = $"Tách nhóm {i}/{dto.SplitCount} từ {parent.Code}";
            }

            if (!await csdl.ClassRelations.AnyAsync(r => r.ParentClassId == parent.Id && r.ChildClassId == subClass.Id))
            {
                csdl.ClassRelations.Add(new ClassRelation
                {
                    ParentClassId = parent.Id,
                    ChildClassId = subClass.Id,
                    RelationType = ClassRelationType.TachNhom
                });
            }
            createdSubs.Add(subClass);
        }

        foreach (var sc in createdSubs)
        {
            if (await PhanCongDaKhoaAsync(csdl, dto.AcademicTermId, sc.Id))
                return KetQuaXuLy.Loi("Nhóm tách thuộc đợt phân công đã khóa.");
            var existingSub = await csdl.TeachingAssignments.FirstOrDefaultAsync(a =>
                a.AcademicTermId == dto.AcademicTermId && a.ClassGroupId == sc.Id && a.SubjectId == dto.SubjectId);
            if (existingSub is null)
            {
                csdl.TeachingAssignments.Add(new TeachingAssignment
                {
                    AcademicTermId = dto.AcademicTermId,
                    ClassGroupId = sc.Id,
                    SubjectId = dto.SubjectId,
                    TeacherId = parentAssign.TeacherId,
                    PeriodsPerWeek = parentAssign.PeriodsPerWeek,
                    TotalPeriods = parentAssign.TotalPeriods,
                    SessionLength = parentAssign.SessionLength,
                    RequiredRoomType = parentAssign.RequiredRoomType,
                    RequiredRoomCapacity = sc.StudentCount,
                    PreferredPhase = parentAssign.PreferredPhase,
                    Semester = parentAssign.Semester,
                    IsManualOnly = parentAssign.IsManualOnly,
                    Priority = parentAssign.Priority,
                    IsTeacherAssigned = parentAssign.IsTeacherAssigned,
                    Notes = $"Nhóm tách từ {parent.Code}"
                });
            }
            else
            {
                if (existingSub.IsYearPlanLocked && existingSub.RequiredRoomCapacity != sc.StudentCount)
                    return KetQuaXuLy.Loi("Phân công nhóm đã khóa. Hãy mở khóa trước khi đổi sức chứa phòng.");
                existingSub.RequiredRoomCapacity = sc.StudentCount;
            }
        }

        csdl.TeachingAssignments.Remove(parentAssign);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã tách lớp '{parent.Code}' thành {dto.SplitCount} nhóm cho môn học đã chọn.");
    }

    public async Task<KetQuaXuLy> CapNhatCauHinhPhanNamAsync(List<CapNhatCauHinhMonItem> items)
    {
        if (items.Count == 0) return KetQuaXuLy.Loi("Không có mục nào để cập nhật.");
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var ids = items.Select(i => i.AssignmentId).ToList();
        var rows = await csdl.TeachingAssignments.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);

        int updated = 0;
        foreach (var item in items)
        {
            if (!rows.TryGetValue(item.AssignmentId, out var pc)) continue;
            if (await PhanCongDaKhoaAsync(csdl, pc.AcademicTermId, pc.ClassGroupId))
                return KetQuaXuLy.Loi("Đợt đã khóa phân công. Hãy mở lại trước khi chỉnh cấu hình.");
            if (pc.IsYearPlanLocked && (pc.IsManualOnly != item.IsManualOnly || pc.Priority != item.Priority ||
                pc.SessionLength != item.SessionLength || pc.PreferredPhase != item.PreferredPhase || pc.Semester != item.Semester))
                return KetQuaXuLy.Loi("Hãy mở khóa học phần trước khi chỉnh cấu hình phân năm.");
            pc.IsManualOnly = item.IsManualOnly;
            pc.Priority = Math.Clamp(item.Priority, 1, 5);
            pc.SessionLength = Math.Clamp(item.SessionLength, 1, 4);
            pc.PreferredPhase = Math.Clamp(item.PreferredPhase, 1, 9);
            pc.Semester = string.IsNullOrWhiteSpace(item.Semester) ? "HK1" : item.Semester.Trim();
            pc.IsYearPlanLocked = item.IsYearPlanLocked;
            updated++;
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã lưu cấu hình môn TKB cho {updated} học phần.");
    }

    // ==================== 3. KHOA PHÂN CÔNG GIÁO VIÊN ====================

    public async Task<List<TienDoPhanCongKhoaDto>> LayTienDoPhanCongKhoaAsync(int academicTermId, int? planId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var depts = await csdl.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var subjectsById = await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id);
        HashSet<int>? scopeClassIds = null;
        List<ClassGroup> scopeClasses = new();

        if (planId.HasValue)
        {
            var plan = await csdl.TimetablePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId.Value && p.AcademicTermId == academicTermId);
            if (plan is not null)
            {
                scopeClassIds = await LayPhamViLopAsync(csdl, plan);
                scopeClasses = await csdl.ClassGroups.AsNoTracking().Where(c => scopeClassIds.Contains(c.Id)).ToListAsync();
            }
        }
        else
        {
            scopeClasses = await csdl.ClassGroups.AsNoTracking().Where(c => c.ClassType == ClassType.Thuong).ToListAsync();
        }

        var assignments = await csdl.TeachingAssignments
            .AsNoTracking()
            .Include(a => a.Subject)
            .Where(a => a.AcademicTermId == academicTermId && (scopeClassIds == null || scopeClassIds.Contains(a.ClassGroupId)))
            .ToListAsync();

        var programs = await csdl.TrainingPrograms.AsNoTracking()
            .Include(p => p.Items)
            .Where(p => p.AcademicTermId == academicTermId && p.IsActive)
            .ToListAsync();

        var expectedByDept = new Dictionary<int, int>();
        foreach (var lop in scopeClasses.Where(c => c.ClassType == ClassType.Thuong))
        {
            var ct = programs.FirstOrDefault(p => p.MajorCode == lop.MajorCode && p.CohortName == lop.CohortName && p.IsLocked && p.Items.Count > 0)
                  ?? programs.FirstOrDefault(p => p.MajorCode == lop.MajorCode && p.CohortName == lop.CohortName && p.Items.Count > 0);
            if (ct is null) continue;
            foreach (var item in ct.Items)
            {
                if (subjectsById.TryGetValue(item.SubjectId, out var sub) && sub.DepartmentId > 0)
                    expectedByDept[sub.DepartmentId] = expectedByDept.GetValueOrDefault(sub.DepartmentId) + 1;
            }
        }

        var result = new List<TienDoPhanCongKhoaDto>();
        foreach (var d in depts)
        {
            var list = assignments.Where(a => a.Subject?.DepartmentId == d.Id).ToList();
            int tong = list.Count;
            int duKien = expectedByDept.GetValueOrDefault(d.Id);
            int daPhan = list.Count(a => a.IsTeacherAssigned && a.TeacherId > 0);
            string trangThai;
            double tyLe;
            if (tong == 0 && duKien == 0)
            {
                trangThai = "KhongThamGia";
                tyLe = 0;
            }
            else if (tong == 0 && duKien > 0)
            {
                trangThai = "ChuaNhanPhanNam";
                tyLe = 0;
            }
            else
            {
                int mau = Math.Max(tong, duKien);
                tyLe = Math.Round(daPhan * 100.0 / mau, 1);
                trangThai = daPhan >= mau ? "HoanThanh" : "DangPhanCong";
            }

            result.Add(new TienDoPhanCongKhoaDto
            {
                DepartmentId = d.Id,
                MaKhoa = d.Code,
                TenKhoa = d.Name,
                TongPhanCong = tong,
                DaPhanGiaoVien = daPhan,
                ChuaPhanGiaoVien = Math.Max(0, Math.Max(tong, duKien) - daPhan),
                TyLeHoanThanh = tyLe,
                SoHocPhanDuKien = duKien,
                TrangThaiTienDo = trangThai
            });
        }
        return result;
    }

    // K05: Tính trạng thái khóa hiệu lực từng phân công (bao gồm lớp ghép / tách liên quan) bằng chính phép tính của máy chủ khi lưu.
    public async Task<List<TrangThaiKhoaPhanCongDto>> LayTrangThaiKhoaPhanCongAsync(int academicTermId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var assignments = await csdl.TeachingAssignments.AsNoTracking()
            .Include(a => a.ClassGroup)
            .Where(a => a.AcademicTermId == academicTermId)
            .ToListAsync();
        var lockedPlans = await csdl.TimetablePlans.AsNoTracking()
            .Where(p => p.AcademicTermId == academicTermId && p.IsTeacherAssignmentLocked)
            .OrderBy(p => p.Id)
            .ToListAsync();
        var allClasses = await csdl.ClassGroups.AsNoTracking().ToDictionaryAsync(c => c.Id);

        var planScopes = new List<(TimetablePlan Plan, bool LockAll, HashSet<int> RawIds, HashSet<int> ScopeIds)>();
        foreach (var p in lockedPlans)
        {
            var raw = BoiCanhXepLich.TachDanhSachLopId(p.ClassIdsJson).ToHashSet();
            var scope = raw.Count == 0 ? new HashSet<int>() : await LayPhamViLopAsync(csdl, p);
            planScopes.Add((p, raw.Count == 0, raw, scope));
        }

        var result = new List<TrangThaiKhoaPhanCongDto>();
        foreach (var a in assignments)
        {
            if (a.IsYearPlanLocked)
            {
                result.Add(new(a.Id, true, "Đã khóa ở bước Phân năm (Bước 2). Liên hệ Phòng QLĐT để mở lại.", "", a.ClassGroup?.Code ?? ""));
                continue;
            }
            var hit = planScopes.FirstOrDefault(ps => ps.LockAll || ps.ScopeIds.Contains(a.ClassGroupId));
            if (hit.Plan is not null)
            {
                string lopGoc = hit.LockAll
                    ? "Toàn bộ lớp trong năm học"
                    : (hit.RawIds.Contains(a.ClassGroupId)
                        ? (a.ClassGroup?.Code ?? $"Lớp#{a.ClassGroupId}")
                        : string.Join(", ", hit.RawIds.Select(id => allClasses.GetValueOrDefault(id)?.Code ?? $"#{id}")));
                string loai = hit.RawIds.Contains(a.ClassGroupId) || hit.LockAll
                    ? $"Đợt '{hit.Plan.Name}' đã khóa phân công GV."
                    : $"Bị khóa theo quan hệ lớp ghép/tách thuộc đợt '{hit.Plan.Name}' (lớp gốc: {lopGoc}).";
                result.Add(new(a.Id, true, loai + " Đề nghị Phòng QLĐT mở khóa ở Bước 1 nếu cần sửa.", hit.Plan.Name, lopGoc));
            }
            else
            {
                result.Add(new(a.Id, false, "", "", ""));
            }
        }
        return result;
    }

    public async Task<KetQuaXuLy> LuuPhanCongGiaoVienKhoaAsync(int assignmentId, int teacherId, int? departmentScopeId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        var pc = await csdl.TeachingAssignments
            .Include(a => a.Subject)
            .Include(a => a.ClassGroup)
            .FirstOrDefaultAsync(a => a.Id == assignmentId);
        if (pc is null) return KetQuaXuLy.Loi("Không tìm thấy phân công giảng dạy.");

        if (departmentScopeId.HasValue && pc.Subject?.DepartmentId != departmentScopeId.Value)
            return KetQuaXuLy.Loi("Khoa chỉ được phân công giáo viên cho môn học thuộc Khoa mình.");

        // Khóa theo các đợt liên quan của năm học để tránh TOCTOU với thao tác khóa phân công
        var relatedPlans = await csdl.TimetablePlans.AsNoTracking()
            .Where(p => p.AcademicTermId == pc.AcademicTermId)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync();
        foreach (var pid in relatedPlans)
            await KhoaDotAsync(csdl, pid);

        if (pc.IsYearPlanLocked || await PhanCongDaKhoaAsync(csdl, pc.AcademicTermId, pc.ClassGroupId))
            return KetQuaXuLy.Loi("Phòng QLĐT đã khóa phân công giáo viên cho lớp này.");

        var gv = await csdl.Teachers.FindAsync(teacherId);
        if (gv is null) return KetQuaXuLy.Loi("Không tìm thấy giáo viên.");
        if (departmentScopeId.HasValue && gv.DepartmentId != departmentScopeId.Value)
            return KetQuaXuLy.Loi("Khoa chỉ được phân công giảng viên thuộc đơn vị mình.");

        bool dungChuyenMon = await csdl.TeacherSubjects.AnyAsync(ts => ts.TeacherId == teacherId && ts.SubjectId == pc.SubjectId);
        int oldTeacherId = pc.TeacherId;
        var oldGvName = oldTeacherId > 0
            ? (await csdl.Teachers.AsNoTracking().Where(t => t.Id == oldTeacherId).Select(t => t.FullName).FirstOrDefaultAsync() ?? $"GV#{oldTeacherId}")
            : "Chưa phân";
        var publishedFutureSlots = await csdl.ScheduleSlots.AsNoTracking()
            .Include(s => s.TimetableVersion)
            .Where(s => s.TeachingAssignmentId == pc.Id &&
                        s.Status != SlotStatus.CancelledByEvent &&
                        s.TimetableVersion != null &&
                        s.TimetableVersion.Status == TimetableStatus.Published &&
                        (!s.SpecificDate.HasValue || s.SpecificDate.Value.Date >= DateTime.Today))
            .CountAsync();
        bool coBuoiHoc = publishedFutureSlots > 0 || await csdl.ScheduleSlots.AnyAsync(s => s.TeachingAssignmentId == pc.Id);

        pc.TeacherId = teacherId;
        pc.IsTeacherAssigned = true;

        // K02: Đổi GV trên học phần đã có lịch công bố -> tạo thông báo/nhiệm vụ "Chờ điều chỉnh lịch" cho Phòng QLĐT (không tự sửa lịch công bố).
        if (publishedFutureSlots > 0 && oldTeacherId != teacherId)
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = $"Chờ điều chỉnh lịch: {pc.ClassGroup?.Code} - {pc.Subject?.ShortCode}",
                Message = $"Khoa đã đổi giảng viên phân công từ {oldGvName} sang {gv.FullName}. Có {publishedFutureSlots} buổi tương lai trên lịch đã công bố cần Phòng QLĐT lập bản điều chỉnh và duyệt (lịch công bố hiện tại vẫn giữ nguyên).",
                TargetRole = UserRole.Admin,
                RequiresConfirmation = true,
                CreatedAt = DateTime.UtcNow
            });
        }

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();

        var canhBao = dungChuyenMon ? "" : " (Lưu ý: GV chưa được khai báo chuyên môn chính thức của môn này)";
        if (publishedFutureSlots > 0 && oldTeacherId != teacherId)
            canhBao += $" (Đã gửi việc 'Chờ điều chỉnh lịch' cho Phòng QLĐT — {publishedFutureSlots} buổi tương lai trên lịch công bố vẫn giữ GV cũ cho đến khi duyệt bản điều chỉnh)";
        else if (coBuoiHoc)
            canhBao += " (Lưu ý: Học phần đã có buổi học trên TKB, hãy cập nhật/xếp lại để đồng bộ giảng viên trên lịch)";
        return KetQuaXuLy.Ok($"Đã phân công {gv.FullName} dạy {pc.Subject?.ShortCode} lớp {pc.ClassGroup?.Code}.{canhBao}");
    }

    // ==================== 4. ĐÁNH GIÁ ĐỘ KHẢ THI TKB (DoKhaThi) ====================

    public async Task<BaoCaoDoKhaThi> DanhGiaDoKhaThiAsync(int academicTermId, int? planId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == academicTermId)
                   ?? new AcademicTerm { Id = academicTermId, TotalWeeks = 52 };
        var cfg = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == academicTermId)
                  ?? new ScheduleConfig { AcademicTermId = academicTermId };

        var plan = planId.HasValue
            ? await csdl.TimetablePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId.Value && p.AcademicTermId == academicTermId)
            : null;
        if (planId.HasValue && plan is null)
            return new BaoCaoDoKhaThi { AcademicTermId = academicTermId, PlanId = planId, KetLuanChung = "KhongKhaThi", NhanKetLuan = "Đợt không thuộc năm học", DiemNghen = ["Không tìm thấy đợt hợp lệ."] };

        var selectedClassIds = plan is not null ? await LayPhamViLopAsync(csdl, plan) : null;

        var allClasses = await csdl.ClassGroups.AsNoTracking().ToListAsync();
        var classes = selectedClassIds is not null
            ? allClasses.Where(c => selectedClassIds.Contains(c.Id)).ToList()
            : allClasses;

        var assignments = await csdl.TeachingAssignments
            .AsNoTracking()
            .Include(a => a.Subject)
            .Include(a => a.Teacher).ThenInclude(t => t!.Department)
            .Where(a => a.AcademicTermId == academicTermId && (selectedClassIds == null || selectedClassIds.Contains(a.ClassGroupId)))
            .ToListAsync();

        var rooms = await csdl.Rooms.AsNoTracking().Where(r => r.IsAvailable).ToListAsync();
        var teachers = await csdl.Teachers.AsNoTracking().Include(t => t.Department).ToListAsync();
        var holidays = await csdl.AnnualCalendarEvents.AsNoTracking()
            .Where(h => h.AcademicTermId == academicTermId && h.BlocksClasses && h.IsApproved)
            .ToListAsync();
        var classLeaves = await csdl.ClassLeaveEvents.AsNoTracking()
            .Where(l => l.AcademicTermId == academicTermId && l.IsApproved)
            .ToListAsync();
        var roomClosures = await csdl.RoomClosures.AsNoTracking()
            .Where(r => r.AcademicTermId == academicTermId)
            .ToListAsync();
        var teacherBusy = await csdl.TeacherUnavailabilities.AsNoTracking()
            .Where(b => b.AcademicTermId == academicTermId && b.IsApproved)
            .ToListAsync();
        var relations = await csdl.ClassRelations.AsNoTracking().ToListAsync();
        var conflictMap = DichVuXepLichTuDong.XayDungTapLopXungDot(allClasses, relations);

        var regularDays = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(cfg.AllowedRegularDays);
        int periodsPerDay = Math.Max(1, cfg.MorningPeriods + cfg.AfternoonPeriods);

        // Xác định tập ngày hợp lệ trong năm học (trừ T7/CN nếu không nằm trong AllowedRegularDays, và trừ ngày nghỉ chung)
        var validDates = new List<DateTime>();
        int globalHolidayDays = 0;
        for (var d = term.StartDate.Date; d <= term.EndDate.Date; d = d.AddDays(1))
        {
            int thu = d.DayOfWeek == DayOfWeek.Sunday ? 8 : (int)d.DayOfWeek + 1;
            if (!regularDays.Contains(thu)) continue;
            bool isGlobalHoliday = holidays.Any(h => d >= h.StartDate.Date && d <= h.EndDate.Date);
            if (isGlobalHoliday)
            {
                globalHolidayDays++;
                continue;
            }
            validDates.Add(d);
        }

        var report = new BaoCaoDoKhaThi
        {
            AcademicTermId = academicTermId,
            PlanId = plan?.Id,
            TongPhanCong = assignments.Count,
            SoPhanCongChuaGv = assignments.Count(a => !a.IsTeacherAssigned || a.TeacherId <= 0)
        };

        // DT03: Chỉ kết luận khả thi khi có đủ dữ liệu kiểm tra (lớp, CTK, phân năm khớp CTK).
        if (classes.Count == 0)
        {
            report.DuDuLieuKiemTra = false;
            report.DiemNghen.Add("Chưa có lớp học nào trong phạm vi đánh giá.");
        }
        if (assignments.Count == 0)
        {
            report.DuDuLieuKiemTra = false;
            report.DiemNghen.Add("Chưa có dữ liệu phân năm (TeachingAssignment) để đánh giá độ khả thi.");
        }
        if (plan is not null)
        {
            var inputCheck = await KiemTraDauVaoDotAsync(plan.Id);
            if (inputCheck.SoLopCoCtk < inputCheck.SoLopThamGia ||
                inputCheck.SoHocPhanThieuPhanNam > 0 ||
                inputCheck.SoHocPhanThieuTiet > 0 ||
                inputCheck.SoHocPhanTrungLap > 0)
            {
                report.DuDuLieuKiemTra = false;
                foreach (var w in inputCheck.CanhBao)
                    if (!report.DiemNghen.Contains(w)) report.DiemNghen.Add(w);
            }
        }

        int SoTietTrongNgay(DateTime d)
        {
            if (d.DayOfWeek == DayOfWeek.Saturday && cfg.SaturdayAllowedSessions is { Length: > 0 } satCfg)
            {
                bool s = satCfg.Contains("Sang", StringComparison.OrdinalIgnoreCase) || satCfg.Contains("CaNgay", StringComparison.OrdinalIgnoreCase);
                bool c = satCfg.Contains("Chieu", StringComparison.OrdinalIgnoreCase) || satCfg.Contains("CaNgay", StringComparison.OrdinalIgnoreCase);
                return (s ? cfg.MorningPeriods : 0) + (c ? cfg.AfternoonPeriods : 0);
            }
            return periodsPerDay;
        }
        int tongTietNgayHopLe = validDates.Sum(SoTietTrongNgay);

        // 1. Đánh giá quỹ tiết từng lớp
        foreach (var lop in classes.OrderBy(c => c.Code))
        {
            var relatedIds = new HashSet<int> { lop.Id };
            if (conflictMap.TryGetValue(lop.Id, out var rel))
                foreach (var rId in rel) relatedIds.Add(rId);

            int tongTietLop = assignments
                .Where(a => a.ClassGroupId == lop.Id)
                .Sum(a => a.TotalPeriods);
            if (tongTietLop == 0 && lop.ClassType != ClassType.Thuong) continue;

            // Cộng cả tiết của lớp ghép/cha nếu lớp này là lớp thường tham gia lớp ghép
            if (lop.ClassType == ClassType.Thuong && conflictMap.TryGetValue(lop.Id, out var parentIds))
            {
                tongTietLop += assignments
                    .Where(a => parentIds.Contains(a.ClassGroupId) &&
                                allClasses.Any(c => c.Id == a.ClassGroupId && c.ClassType == ClassType.LopGhep))
                    .Sum(a => a.TotalPeriods);
            }

            int ngayNghiRieng = 0;
            foreach (var d in validDates)
            {
                bool blocked = classLeaves.Any(lv =>
                    d >= lv.StartDate.Date && d <= lv.EndDate.Date &&
                    BoiCanhXepLich.TachDanhSachLopId(lv.ClassIdsJson).Any(id => relatedIds.Contains(id)));
                if (blocked) ngayNghiRieng++;
            }

            int quyTiet = Math.Max(0, validDates.Where(d => !classLeaves.Any(lv =>
                d >= lv.StartDate.Date && d <= lv.EndDate.Date &&
                BoiCanhXepLich.TachDanhSachLopId(lv.ClassIdsJson).Any(id => relatedIds.Contains(id)))).Sum(SoTietTrongNgay));
            double tyLe = quyTiet == 0 ? (tongTietLop > 0 ? 999 : 0) : Math.Round(tongTietLop * 100.0 / quyTiet, 1);
            string tt = tyLe > 100 ? "KhongKhaThi" : (tyLe >= 85 ? "CanhBao" : "KhaThi");

            report.DanhSachLop.Add(new ChiTietKhaThiLop
            {
                ClassGroupId = lop.Id,
                MaLop = lop.Code,
                TenLop = lop.Name,
                TongTietYeuCau = tongTietLop,
                QuyTietKhaDung = quyTiet,
                SoNgayNghiChung = globalHolidayDays,
                SoNgayNghiRieng = ngayNghiRieng,
                TyLePhanTram = tyLe,
                TrangThai = tt
            });
            if (tyLe > report.TyLeLapDayLopMax) report.TyLeLapDayLopMax = tyLe;
            if (tt == "KhongKhaThi")
                report.DiemNghen.Add($"Lớp {lop.Code} vượt quỹ tiết ({tongTietLop}/{quyTiet} tiết, {tyLe}%).");
        }

        // 2. Đánh giá theo Loại phòng học
        foreach (RoomType rt in Enum.GetValues<RoomType>())
        {
            var roomsOfType = rooms.Where(r => DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(rt, r.RoomType)).ToList();
            int tongTietYeuCau = assignments.Where(a => a.RequiredRoomType == rt).Sum(a => a.TotalPeriods);
            if (tongTietYeuCau == 0 && roomsOfType.Count == 0) continue;

            int blockedRoomPeriods = 0;
            foreach (var rc in roomClosures.Where(c => roomsOfType.Any(r => r.Id == c.RoomId)))
            {
                var overlapDays = validDates.Count(d => d >= rc.FromDate.Date && d <= rc.ToDate.Date);
                if (overlapDays <= 0) continue;
                int pStart = Math.Max(1, rc.FromPeriod);
                int pEnd = Math.Min(periodsPerDay, rc.ToPeriod);
                int pCount = Math.Max(0, pEnd - pStart + 1);
                blockedRoomPeriods += overlapDays * pCount;
            }

            int sucChuaTiet = Math.Max(0, roomsOfType.Count * tongTietNgayHopLe - blockedRoomPeriods);
            double tyLe = sucChuaTiet == 0 ? (tongTietYeuCau > 0 ? 999 : 0) : Math.Round(tongTietYeuCau * 100.0 / sucChuaTiet, 1);
            string tt = tyLe > 100 ? "KhongKhaThi" : (tyLe >= 80 ? "CanhBao" : "KhaThi");

            report.DanhSachLoaiPhong.Add(new ChiTietKhaThiPhong
            {
                LoaiPhong = rt,
                TenLoaiPhong = rt.ToLabel(),
                SoPhongKhaDung = roomsOfType.Count,
                TongTietYeuCau = tongTietYeuCau,
                TongSucChuaTiet = sucChuaTiet,
                TyLePhanTram = tyLe,
                TrangThai = tt
            });
            if (tyLe > report.TyLeTaiPhongMax) report.TyLeTaiPhongMax = tyLe;
            if (tt == "KhongKhaThi")
                report.DiemNghen.Add($"Nhóm phòng {rt.ToLabel()} không đủ tải ({tongTietYeuCau}/{sucChuaTiet} tiết, {roomsOfType.Count} phòng).");
        }

        // 3. Đánh giá tải Giảng viên (tính chính xác theo từng ngày hợp lệ, không cộng trùng quá định mức ngày)
        int maxDayCap = Math.Min(periodsPerDay, Math.Max(1, cfg.MaxPeriodsPerDayPerTeacher));
        foreach (var gv in teachers.OrderBy(t => t.Code))
        {
            int tongTietGv = assignments.Where(a => a.TeacherId == gv.Id).Sum(a => a.TotalPeriods);
            if (tongTietGv == 0) continue;

            var gvBusyList = teacherBusy.Where(b => b.TeacherId == gv.Id).ToList();
            int quyGv = 0;
            if (gvBusyList.Count == 0)
            {
                quyGv = validDates.Count * maxDayCap;
            }
            else
            {
                foreach (var d in validDates)
                {
                    int thu = d.DayOfWeek == DayOfWeek.Sunday ? 8 : (int)d.DayOfWeek + 1;
                    var busyPeriodsOnDay = new HashSet<int>();
                    foreach (var lb in gvBusyList)
                    {
                        bool match = lb.SpecificDate.HasValue
                            ? lb.SpecificDate.Value.Date == d.Date
                            : lb.DayOfWeek == thu;
                        if (!match) continue;
                        for (int p = Math.Max(1, lb.StartPeriod); p <= Math.Min(periodsPerDay, lb.EndPeriod); p++)
                            busyPeriodsOnDay.Add(p);
                    }
                    int freeOnDay = Math.Max(0, periodsPerDay - busyPeriodsOnDay.Count);
                    quyGv += Math.Min(maxDayCap, freeOnDay);
                }
            }
            double tyLe = quyGv == 0 ? 999 : Math.Round(tongTietGv * 100.0 / quyGv, 1);
            string tt = tyLe > 100 ? "KhongKhaThi" : (tyLe >= 80 ? "CanhBao" : "KhaThi");

            report.DanhSachGiaoVien.Add(new ChiTietKhaThiGiaoVien
            {
                TeacherId = gv.Id,
                MaGiaoVien = gv.Code,
                HoTen = gv.FullName,
                TenKhoa = gv.Department?.Name ?? "",
                TongTietPhanCong = tongTietGv,
                QuyTietKhaDung = quyGv,
                TyLePhanTram = tyLe,
                TrangThai = tt
            });
            if (tyLe > report.TyLeTaiGiaoVienMax) report.TyLeTaiGiaoVienMax = tyLe;
            if (tt == "KhongKhaThi")
                report.DiemNghen.Add($"Giảng viên {gv.FullName} vượt định mức giờ ({tongTietGv}/{quyGv} tiết).");
        }

        // Kiểm tra sức chứa phòng theo từng loại phòng yêu cầu vs sĩ số lớp
        var classById = classes.ToDictionary(c => c.Id);
        foreach (var pair in assignments.Select(a => (a.ClassGroupId, a.RequiredRoomType)).Distinct())
        {
            if (!classById.TryGetValue(pair.ClassGroupId, out var lop)) continue;
            int capLoai = rooms.Where(r => DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(pair.RequiredRoomType, r.RoomType))
                .Select(r => r.Capacity).DefaultIfEmpty(0).Max();
            if (lop.StudentCount > capLoai)
                report.DiemNghen.Add($"Lớp {lop.Code} có sĩ số {lop.StudentCount}, vượt sức chứa phòng loại {pair.RequiredRoomType.ToLabel()} lớn nhất ({capLoai}).");
        }

        if (report.SoPhanCongChuaGv > 0)
            report.DiemNghen.Add($"Còn {report.SoPhanCongChuaGv} học phần chưa phân công giảng viên.");

        // 4. P1-09: Đánh giá tải & quỹ tiết theo từng đợt học (StudyPhase) để phát hiện nghẽn cục bộ
        var studyPhases = await csdl.StudyPhases.AsNoTracking()
            .Where(p => p.AcademicTermId == academicTermId)
            .OrderBy(p => p.PhaseNumber)
            .ToListAsync();
        if (studyPhases.Count > 0 && validDates.Count > 0)
        {
            foreach (var phase in studyPhases)
            {
                var phaseAssignments = assignments.Where(a => a.PreferredPhase == phase.PhaseNumber).ToList();
                if (phaseAssignments.Count == 0) continue;

                var pStart = term.StartDate.Date.AddDays((Math.Max(1, phase.StartWeek) - 1) * 7);
                var pEnd = term.StartDate.Date.AddDays(Math.Max(phase.StartWeek, phase.EndWeek) * 7 - 1);
                var phaseDates = validDates.Where(d => d >= pStart && d <= pEnd).ToList();

                // Theo lớp trong đợt
                foreach (var g in phaseAssignments.GroupBy(a => a.ClassGroupId))
                {
                    var lop = allClasses.FirstOrDefault(c => c.Id == g.Key);
                    if (lop is null) continue;
                    int req = g.Sum(a => a.TotalPeriods);
                    int cap = phaseDates.Count * periodsPerDay;
                    double pct = cap == 0 ? (req > 0 ? 999 : 0) : Math.Round(req * 100.0 / cap, 1);
                    string st = pct > 100 ? "KhongKhaThi" : (pct >= 85 ? "CanhBao" : "KhaThi");
                    report.DanhSachTheoDot.Add(new ChiTietKhaThiDot
                    {
                        PhaseNumber = phase.PhaseNumber, TenDot = phase.Name,
                        TuanBatDau = phase.StartWeek, TuanKetThuc = phase.EndWeek,
                        DoiTuong = "Lop", TenDoiTuong = lop.Code,
                        TongTietYeuCau = req, QuyTietKhaDung = cap, TyLePhanTram = pct, TrangThai = st
                    });
                    if (st == "KhongKhaThi")
                        report.DiemNghen.Add($"[Đợt {phase.PhaseNumber} · Tuần {phase.StartWeek}–{phase.EndWeek}] Lớp {lop.Code} quá tải cục bộ ({req}/{cap} tiết, {pct}%).");
                }

                // Theo loại phòng trong đợt (trừ RoomClosures giao với khoảng ngày của đợt)
                foreach (var g in phaseAssignments.GroupBy(a => a.RequiredRoomType))
                {
                    var rt = g.Key;
                    var rList = rooms.Where(r => r.RoomType == rt).ToList();
                    int req = g.Sum(a => a.TotalPeriods);
                    int blocked = 0;
                    foreach (var rc in roomClosures.Where(c => rList.Any(r => r.Id == c.RoomId)))
                    {
                        var oStart = rc.FromDate.Date < pStart ? pStart : rc.FromDate.Date;
                        var oEnd = rc.ToDate.Date > pEnd ? pEnd : rc.ToDate.Date;
                        if (oStart <= oEnd)
                        {
                            int days = phaseDates.Count(d => d >= oStart && d <= oEnd);
                            blocked += days * Math.Max(1, rc.ToPeriod - rc.FromPeriod + 1);
                        }
                    }
                    int cap = Math.Max(0, rList.Count * phaseDates.Count * periodsPerDay - blocked);
                    double pct = cap == 0 ? (req > 0 ? 999 : 0) : Math.Round(req * 100.0 / cap, 1);
                    string st = pct > 100 ? "KhongKhaThi" : (pct >= 80 ? "CanhBao" : "KhaThi");
                    report.DanhSachTheoDot.Add(new ChiTietKhaThiDot
                    {
                        PhaseNumber = phase.PhaseNumber, TenDot = phase.Name,
                        TuanBatDau = phase.StartWeek, TuanKetThuc = phase.EndWeek,
                        DoiTuong = "LoaiPhong", TenDoiTuong = rt.ToLabel(),
                        TongTietYeuCau = req, QuyTietKhaDung = cap, TyLePhanTram = pct, TrangThai = st
                    });
                    if (st == "KhongKhaThi")
                        report.DiemNghen.Add($"[Đợt {phase.PhaseNumber} · Tuần {phase.StartWeek}–{phase.EndWeek}] Nhóm {rt.ToLabel()} thiếu phòng cục bộ ({req}/{cap} tiết, {pct}%).");
                }
            }
        }

        bool coKhongKhaThi = report.DanhSachLop.Any(x => x.TrangThai == "KhongKhaThi")
                             || report.DanhSachLoaiPhong.Any(x => x.TrangThai == "KhongKhaThi")
                             || report.DanhSachGiaoVien.Any(x => x.TrangThai == "KhongKhaThi")
                             || report.DanhSachTheoDot.Any(x => x.TrangThai == "KhongKhaThi")
                             || report.DiemNghen.Any(m => m.Contains("vượt sức chứa"));

        bool coCanhBao = report.DiemNghen.Count > 0
                         || report.DanhSachLop.Any(x => x.TrangThai == "CanhBao")
                         || report.DanhSachLoaiPhong.Any(x => x.TrangThai == "CanhBao")
                         || report.DanhSachGiaoVien.Any(x => x.TrangThai == "CanhBao")
                         || report.DanhSachTheoDot.Any(x => x.TrangThai == "CanhBao");

        if (coKhongKhaThi)
        {
            report.KetLuanChung = "KhongKhaThi";
            report.NhanKetLuan = "Không khả thi (Cần điều chỉnh trước khi xếp lịch)";
            report.KhuyenNghi.Add("Giảm tải hoặc tách nhóm/ghép lớp phù hợp sức chứa phòng, hoặc bổ sung giảng viên/cho phép học Thứ Bảy.");
        }
        else if (!report.DuDuLieuKiemTra)
        {
            report.KetLuanChung = "ThieuDuLieu";
            report.NhanKetLuan = "Chưa đủ dữ liệu để đánh giá khả thi";
            report.KhuyenNghi.Add("Bổ sung lớp, chương trình đào tạo và đầy đủ dòng phân năm khớp CTK trước khi đánh giá độ khả thi.");
        }
        else if (coCanhBao)
        {
            report.KetLuanChung = "CanhBao";
            report.NhanKetLuan = "Khả thi có cảnh báo (Nên rà soát điểm nghẽn)";
            report.KhuyenNghi.Add(report.SoPhanCongChuaGv > 0
                ? "Hoàn tất phân công GV còn thiếu và cân bằng tải phòng chuyên dụng trước khi chạy Bước 5."
                : "Rà soát các cảnh báo tải lớp/giảng viên hoặc cân bằng phòng chuyên dụng trước khi chạy Bước 5.");
        }
        else
        {
            report.KetLuanChung = "KhaThi";
            report.NhanKetLuan = "Khả thi — Đủ điều kiện xếp Thời khóa biểu 52 tuần";
            report.KhuyenNghi.Add("Có thể chuyển sang Bước 5 (Xếp tự động) rồi Bước 6 (Xếp thủ công & Hiệu chỉnh).");
        }

        return report;
    }
}
