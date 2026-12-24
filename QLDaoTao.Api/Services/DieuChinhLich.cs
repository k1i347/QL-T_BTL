using System.Data;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public record DichDen(int SlotId, int Revision, int Week, int Day, int Period, int Room, int? TeacherId = null);

public class DieuChinhLich(IDbContextFactory<UngDungDbContext> factory, DichVuXepLichTuDong scheduler, BoKiemTraXungDotLich rules)
{
    internal static Task KhoaPhienBan(UngDungDbContext db, int version)
    {
        var resource = $"BaiTapLon:PhienBan:{version}";
        return db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51001, N'Phiên bản đang được cập nhật.', 1;");
    }

    public async Task<int> MoBanSua(int version, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        if (!await db.Users.AnyAsync(x => x.Id == userId && x.Role == UserRole.Admin)) throw new InvalidOperationException("Tài khoản thiếu quyền sửa lịch.");
        var source = await db.TimetableVersions.FirstOrDefaultAsync(x => x.Id == version);
        if (source is null) throw new InvalidOperationException("Không tìm thấy phiên bản lịch.");
        if (source.Status is TimetableStatus.Draft or TimetableStatus.Rejected) return version;
        if (source.Status != TimetableStatus.Published) throw new InvalidOperationException("Phiên bản này chỉ xem được.");
        var active = await db.TimetableVersions.FirstOrDefaultAsync(x => x.ParentVersionId == version &&
            (x.Status == TimetableStatus.Draft || x.Status == TimetableStatus.Rejected));
        if (active != null) return active.Id;
        if (await db.TimetableVersions.AnyAsync(x => x.ParentVersionId == version && x.Status == TimetableStatus.PendingApproval))
            throw new InvalidOperationException("Đã có bản điều chỉnh đang chờ phê duyệt từ phiên bản này.");
        var (draft, _) = await TaoBanDieuChinhAsync(db, source, userId, $"Bản điều chỉnh #{source.Id}");
        await tx.CommitAsync();
        return draft.Id;
    }

    internal static async Task<(TimetableVersion Version, Dictionary<int, ScheduleSlot> Slots)> TaoBanDieuChinhAsync(
        UngDungDbContext db, TimetableVersion source, int userId, string name)
    {
        var draft = new TimetableVersion
        {
            ParentVersionId = source.Id,
            PlanId = source.PlanId,
            AcademicTermId = source.AcademicTermId,
            CreatedByUserId = userId,
            Name = name,
            Status = TimetableStatus.Draft,
            CreatedAt = DateTime.UtcNow
        };
        db.TimetableVersions.Add(draft);
        var slots = await db.ScheduleSlots.AsNoTracking().Where(x => x.TimetableVersionId == source.Id).ToListAsync();
        var originals = slots.ToDictionary(x => x.Id);
        foreach (var slot in slots) { slot.Id = 0; draft.Slots.Add(slot); }
        await db.SaveChangesAsync();
        foreach (var slot in slots)
            if (slot.ReplacedSlotId is int old && originals.TryGetValue(old, out var replacement)) slot.ReplacedSlotId = replacement.Id;
        await db.SaveChangesAsync();
        return (draft, originals);
    }

    internal static async Task CongBoBanDieuChinhDaDuyetAsync(UngDungDbContext db, TimetableVersion source, TimetableVersion draft, int approverId)
    {
        source.Status = TimetableStatus.Archived;
        draft.Status = TimetableStatus.Published;
        draft.ApprovedByUserId = approverId;
        draft.ApprovedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(source.DigitalSignaturePath) && string.IsNullOrWhiteSpace(draft.DigitalSignaturePath))
        {
            draft.DigitalSignaturePath = source.DigitalSignaturePath;
            draft.SignedByName = source.SignedByName;
            draft.SignedByTitle = source.SignedByTitle;
            draft.SignedAt = source.SignedAt;
            var fileName = Path.GetFileName(source.DigitalSignaturePath);
            var fullPath = Path.Combine(DichVuQuyTrinhThoiKhoaBieu.TimThuMucWwwroot(), "uploads", "signatures", fileName);
            if (File.Exists(fullPath) && draft.SignedAt.HasValue)
            {
                var bytes = await File.ReadAllBytesAsync(fullPath);
                var bamAnh = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(bytes));
                draft.SignatureHash = DichVuQuyTrinhThoiKhoaBieu.TinhMaBamChuKy(draft, draft.SignedByName ?? "", draft.SignedAt.Value, bamAnh);
            }
        }
        var linkedPlans = await db.TimetablePlans.Where(p => p.TimetableVersionId == source.Id).ToListAsync();
        foreach (var plan in linkedPlans) { plan.TimetableVersionId = draft.Id; plan.UpdatedAt = DateTime.UtcNow; }
    }

    internal static Task KhoaNamCongBoAsync(UngDungDbContext db, int termId)
    {
        var resource = $"BaiTapLon:CongBoNamHoc:{termId}";
        return db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51004, N'Năm học đang được công bố.', 1;");
    }

    public static DateTime Ngay(AcademicTerm term, int week, int day) => term.StartDate.Date.AddDays((week - 1) * 7 + day - 2);
    public static string ViTri(ScheduleSlot s, BoiCanhXepLich ctx) =>
        $"{Ngay(ctx.NamHoc, s.WeekNumber, s.DayOfWeek):dd/MM/yyyy} · tiết {s.StartPeriod}–{s.StartPeriod + s.PeriodCount - 1} · {ctx.DanhMucPhongHoc.GetValueOrDefault(s.RoomId)?.Code}";
    public static ScheduleSlot Chuyen(ScheduleSlot source, DichDen to, BoiCanhXepLich ctx)
    {
        var candidate = source.Copy();
        candidate.WeekNumber = to.Week; candidate.DayOfWeek = to.Day; candidate.StartPeriod = to.Period;
        candidate.RoomId = to.Room;
        if (to.TeacherId is > 0)
        {
            candidate.TeacherId = to.TeacherId.Value;
            candidate.Teacher = null;
        }
        candidate.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(to.Period, ctx.CauHinhLich.MorningPeriods);
        candidate.SpecificDate = Ngay(ctx.NamHoc, to.Week, to.Day);
        return candidate;
    }

    public async Task<KetQuaXuLy> Luu(int version, List<DichDen> moves, string title, string detail, int userId, bool rooms)
    {
        if (moves.Count == 0 || moves.Select(x => x.SlotId).Distinct().Count() != moves.Count ||
            string.IsNullOrWhiteSpace(title) || title.Length > 180 || detail.Length > 400)
            return KetQuaXuLy.Loi("Kiểm tra danh sách buổi, tên sự kiện và nội dung.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        var draft = await db.TimetableVersions.FirstOrDefaultAsync(v => v.Id == version);
        if (draft is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        if (draft.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Phiên bản này hiện không thể chỉnh sửa.");
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền sửa lịch.");
        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(draft.AcademicTermId, draft.PlanId);
        ctx.RoomClosures.Clear();
        ctx.RoomClosures.AddRange(await db.RoomClosures.Where(x => x.AcademicTermId == draft.AcademicTermId).ToListAsync());
        var slots = await db.ScheduleSlots.Where(x => x.TimetableVersionId == version).ToDictionaryAsync(x => x.Id);
        var movedIds = moves.Select(x => x.SlotId).ToHashSet();
        var occupied = slots.Values.Where(x => !movedIds.Contains(x.Id)).ToList();
        var changes = new List<ScheduleChange>();
        EmergencyEvent? cause = null;
        foreach (var move in moves)
        {
            if (!slots.TryGetValue(move.SlotId, out var slot) || slot.Status == SlotStatus.CancelledByEvent || slot.Revision != move.Revision)
                return KetQuaXuLy.Loi("Buổi đã thay đổi. Hãy tải lại lịch và chọn lại.");
            if (slot.IsLocked)
                return KetQuaXuLy.Loi("Buổi học/thi này đang bị khóa (🔒). Hãy mở khóa trước khi điều chỉnh.");
            bool sameTime = slot.WeekNumber == move.Week && slot.DayOfWeek == move.Day && slot.StartPeriod == move.Period;
            if (rooms && !sameTime) return KetQuaXuLy.Loi("Đổi phòng phải giữ nguyên thời gian.");
            if (move.TeacherId is > 0 && move.TeacherId.Value != slot.TeacherId)
            {
                if (!ctx.DanhMucGiaoVien.TryGetValue(move.TeacherId.Value, out var gvMoi))
                    return KetQuaXuLy.Loi("Không tìm thấy giảng viên thay thế.");
                var coChuyenMon = await db.TeacherSubjects.AsNoTracking()
                    .AnyAsync(ts => ts.TeacherId == move.TeacherId.Value && ts.SubjectId == slot.SubjectId);
                if (!coChuyenMon)
                {
                    bool bangTrong = !await db.TeacherSubjects.AsNoTracking().AnyAsync(ts => ts.SubjectId == slot.SubjectId);
                    int khoaId = ctx.DanhMucMonHoc.GetValueOrDefault(slot.SubjectId)?.DepartmentId
                        ?? ctx.DanhMucGiaoVien.GetValueOrDefault(slot.TeacherId)?.DepartmentId ?? 0;
                    if (!bangTrong || (khoaId > 0 && gvMoi.DepartmentId != khoaId))
                        return KetQuaXuLy.Loi($"Giảng viên thay thế ({gvMoi.FullName}) chưa được phân công chuyên môn cho môn này.");
                }
            }
            var dest = Chuyen(slot, move, ctx);
            var report = rules.KiemTraMotBuoiHoc(dest, occupied, ctx, !sameTime || slot.IsMakeup);
            if (report.CoXungDotCung) return KetQuaXuLy.Loi(report.DanhSachXungDotCung[0].MoTaChiTiet);
            if (!rooms)
            {
                cause ??= new EmergencyEvent
                {
                    Title = title,
                    Reason = detail,
                    AcademicTermId = draft.AcademicTermId,
                    EventDate = Ngay(ctx.NamHoc, slot.WeekNumber, slot.DayOfWeek),
                    WeekNumber = slot.WeekNumber,
                    DayOfWeek = slot.DayOfWeek,
                    StartPeriod = slot.StartPeriod,
                    EndPeriod = slot.StartPeriod + slot.PeriodCount - 1,
                    CreatedByUserId = userId
                };
                if (!cause.AffectedClasses.Any(x => x.ClassGroupId == slot.ClassGroupId))
                    cause.AffectedClasses.Add(new EmergencyEventClass { ClassGroupId = slot.ClassGroupId });
            }
            changes.Add(new ScheduleChange
            {
                VersionId = version,
                SlotId = slot.Id,
                Title = title,
                Details = detail,
                RoomOnly = rooms,
                ClassName = ctx.DanhMucLop[slot.ClassGroupId].Code,
                SubjectName = ctx.DanhMucMonHoc[slot.SubjectId].Name,
                TeacherName = ctx.DanhMucGiaoVien.GetValueOrDefault(dest.TeacherId)?.FullName ?? ctx.DanhMucGiaoVien[slot.TeacherId].FullName,
                EventDate = Ngay(ctx.NamHoc, slot.WeekNumber, slot.DayOfWeek),
                Before = ViTri(slot, ctx),
                After = ViTri(dest, ctx),
                Operator = user.FullName,
                CreatedAt = DateTime.UtcNow
            });
            slot.OriginalWeek ??= slot.WeekNumber; slot.OriginalDay ??= slot.DayOfWeek;
            slot.OriginalPeriod ??= slot.StartPeriod; slot.OriginalRoom ??= slot.RoomId;
            slot.WeekNumber = dest.WeekNumber; slot.DayOfWeek = dest.DayOfWeek; slot.StartPeriod = dest.StartPeriod;
            slot.RoomId = dest.RoomId; slot.TeacherId = dest.TeacherId; slot.SessionBlock = dest.SessionBlock; slot.SpecificDate = dest.SpecificDate;
            if (!sameTime)
            {
                slot.IsMakeup = slot.ReplacedSlotId.HasValue || slot.OriginalWeek != slot.WeekNumber ||
                    slot.OriginalDay != slot.DayOfWeek || slot.OriginalPeriod != slot.StartPeriod;
                slot.Status = slot.IsMakeup ? SlotStatus.MakeupApproved : SlotStatus.Active;
            }
            slot.Revision++;
            occupied.Add(slot);
        }
        if (cause != null)
        {
            db.EmergencyEvents.Add(cause);
            await db.SaveChangesAsync();
            foreach (var change in changes) { change.EventId = cause.Id; slots[change.SlotId].EmergencyEventId = cause.Id; }
        }
        db.ScheduleChanges.AddRange(changes);
        draft.DigitalSignaturePath = null;
        draft.SignatureHash = null;
        draft.SignedAt = null;
        draft.SignedByName = null;
        draft.SignedByTitle = null;
        if (draft.Status == TimetableStatus.Published)
        {
            db.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = draft.AcademicTermId,
                EntityType = nameof(TimetableVersion),
                EntityId = version,
                ActionType = "ManualEditPublished",
                OldValueJson = System.Text.Json.JsonSerializer.Serialize(changes.Select(c => new { c.SlotId, c.Before })),
                NewValueJson = System.Text.Json.JsonSerializer.Serialize(changes.Select(c => new { c.SlotId, c.After })),
                Reason = title,
                PerformedByUserId = user.Id,
                PerformedByName = user.FullName,
                Timestamp = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        if (draft.Status == TimetableStatus.Published)
        {
            foreach (var ch in changes)
            {
                var sl = slots[ch.SlotId];
                var msg = $"Môn {ch.SubjectName} (lớp {ch.ClassName}) đổi từ [{ch.Before}] sang [{ch.After}]. Lý do: {title}{(string.IsNullOrWhiteSpace(detail) ? "" : $" ({detail})")}.";
                db.SystemNotifications.Add(new SystemNotification
                {
                    Title = $"Điều chỉnh lịch: {ch.ClassName} - {ch.SubjectName}",
                    Message = msg,
                    TargetClassGroupId = sl.ClassGroupId,
                    RequiresConfirmation = true,
                    CreatedAt = DateTime.UtcNow
                });
                var tkGv = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.TeacherId == sl.TeacherId);
                if (tkGv is not null)
                {
                    db.SystemNotifications.Add(new SystemNotification
                    {
                        Title = $"Điều chỉnh lịch dạy: {ch.ClassName} - {ch.SubjectName}",
                        Message = msg,
                        TargetUserId = tkGv.Id,
                        RequiresConfirmation = true,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return KetQuaXuLy.Ok(draft.Status == TimetableStatus.Published
            ? $"Đã cập nhật trực tiếp {moves.Count} buổi trên lịch đã công bố."
            : $"Đã lưu {moves.Count} buổi vào bản điều chỉnh.");
    }

    public async Task<KetQuaXuLy> BoSung(int version, int assignment, bool exam, int length, DichDen dest, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        var plan = await db.TimetableVersions.FirstOrDefaultAsync(v => v.Id == version);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin || plan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ cán bộ được bổ sung buổi vào bản dự thảo hoặc bản đã công bố.");
        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(plan.AcademicTermId, plan.PlanId);
        var pc = ctx.DanhSachPhanCong.SingleOrDefault(x => x.Id == assignment);
        if (pc == null) return KetQuaXuLy.Loi("Phân công đã thay đổi.");
        var slots = await db.ScheduleSlots.Where(x => x.TimetableVersionId == version && x.Status != SlotStatus.CancelledByEvent).ToListAsync();
        var assigned = slots.Where(x => x.TeachingAssignmentId == assignment).ToList();
        if (exam ? !ctx.DanhMucMonHoc[pc.SubjectId].HasFinalExam || assigned.Any(x => x.IsExam) || length != 2
            : length < 1 || length > pc.TotalPeriods - assigned.Where(x => !x.IsExam).Sum(x => x.PeriodCount))
            return KetQuaXuLy.Loi("Số tiết hoặc nhu cầu thi đã thay đổi.");
        var slot = Chuyen(new ScheduleSlot
        {
            TimetableVersionId = version,
            TeachingAssignmentId = assignment,
            ClassGroupId = pc.ClassGroupId,
            TeacherId = pc.TeacherId,
            SubjectId = pc.SubjectId,
            PeriodCount = length,
            IsExam = exam,
            OriginalWeek = 0
        }, dest with { TeacherId = null }, ctx);
        slot.Teacher = null;
        var check = rules.KiemTraMotBuoiHoc(slot, slots, ctx);
        if (check.CoXungDotCung) return KetQuaXuLy.Loi(check.DanhSachXungDotCung[0].MoTaChiTiet);
        plan.DigitalSignaturePath = null;
        plan.SignatureHash = null;
        plan.SignedAt = null;
        plan.SignedByName = null;
        plan.SignedByTitle = null;
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        db.ScheduleChanges.Add(new ScheduleChange
        {
            VersionId = version,
            SlotId = slot.Id,
            Title = "Bổ sung buổi còn thiếu",
            CreatedAt = DateTime.UtcNow,
            EventDate = slot.SpecificDate!.Value,
            ClassName = ctx.DanhMucLop[slot.ClassGroupId].Code,
            TeacherName = ctx.DanhMucGiaoVien[slot.TeacherId].FullName,
            SubjectName = ctx.DanhMucMonHoc[slot.SubjectId].Name,
            After = ViTri(slot, ctx),
            Operator = user.FullName
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã bổ sung buổi còn thiếu.");
    }

    public async Task<List<ScheduleChange>> LichSu(int version)
    {
        await using var db = await factory.CreateDbContextAsync();
        var chain = new List<int>();
        int? id = version;
        while (id.HasValue && !chain.Contains(id.Value))
        {
            chain.Add(id.Value);
            id = await db.TimetableVersions.Where(x => x.Id == id).Select(x => x.ParentVersionId).FirstOrDefaultAsync();
        }
        return await db.ScheduleChanges.Where(x => chain.Contains(x.VersionId)).OrderByDescending(x => x.Id).ToListAsync();
    }

    public async Task<KetQuaXuLy> DoiGiaoVienBuoi(int version, int slotId, int revision, int newTeacherId, string reason, int userId, bool laGiamThi2 = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        var plan = await db.TimetableVersions.SingleOrDefaultAsync(v => v.Id == version);
        var user = await db.Users.FindAsync(userId);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        if (user?.Role != UserRole.Admin || plan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ Admin được đổi giảng viên trên bản dự thảo hoặc bản đã công bố.");

        var slot = await db.ScheduleSlots
            .Include(x => x.ClassGroup).Include(x => x.Subject).Include(x => x.Teacher).Include(x => x.SecondProctor).Include(x => x.Room)
            .FirstOrDefaultAsync(x => x.Id == slotId && x.TimetableVersionId == version);
        if (slot is null || slot.Status == SlotStatus.CancelledByEvent || slot.Revision != revision)
            return KetQuaXuLy.Loi("Buổi đã thay đổi. Hãy tải lại lịch và chọn lại.");
        if (slot.IsLocked)
            return KetQuaXuLy.Loi("Buổi học/thi này đang bị khóa (🔒). Hãy mở khóa trước khi đổi giảng viên.");
        if (laGiamThi2 && !slot.IsExam)
            return KetQuaXuLy.Loi("Chỉ ca thi mới có Giám thị 2 (CBCT 2).");
        if (laGiamThi2 && slot.SecondProctorId == newTeacherId)
            return KetQuaXuLy.Loi("Giám thị 2 được chọn trùng với Giám thị 2 hiện tại.");
        if (!laGiamThi2 && slot.TeacherId == newTeacherId)
            return KetQuaXuLy.Loi("Giảng viên được chọn trùng với giảng viên hiện tại.");
        if (laGiamThi2 && slot.TeacherId == newTeacherId)
            return KetQuaXuLy.Loi("Giám thị 2 không được trùng với Giám thị 1 (CBCT 1).");
        if (!laGiamThi2 && slot.IsExam && slot.SecondProctorId == newTeacherId)
            return KetQuaXuLy.Loi("Giám thị 1 không được trùng với Giám thị 2 (CBCT 2).");

        var newTeacher = await db.Teachers.FindAsync(newTeacherId);
        if (newTeacher is null) return KetQuaXuLy.Loi("Không tìm thấy giảng viên thay thế.");

        if (!slot.IsExam)
        {
            var coChuyenMon = await db.TeacherSubjects.AsNoTracking()
                .AnyAsync(ts => ts.TeacherId == newTeacherId && ts.SubjectId == slot.SubjectId);
            if (!coChuyenMon)
            {
                bool bangChuyenMonTrong = !await db.TeacherSubjects.AsNoTracking().AnyAsync(ts => ts.SubjectId == slot.SubjectId);
                int khoaId = slot.Subject?.DepartmentId ?? slot.Teacher?.DepartmentId ?? 0;
                if (!bangChuyenMonTrong || (khoaId > 0 && newTeacher.DepartmentId != khoaId))
                    return KetQuaXuLy.Loi($"Giảng viên thay thế ({newTeacher.FullName}) chưa được phân công chuyên môn cho môn {slot.Subject?.Name}.");
            }
        }

        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(plan.AcademicTermId, plan.PlanId);
        var allBusy = await db.TeacherUnavailabilities.Where(x => x.AcademicTermId == plan.AcademicTermId && x.IsApproved).ToListAsync();
        if (allBusy.Any(lb => lb.TeacherId == newTeacherId &&
                BoKiemTraXungDotLich.KhopLichBan(lb, ctx.NamHoc, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, slot.PeriodCount)))
            return KetQuaXuLy.Loi($"Giảng viên {newTeacher.FullName} đã báo bận vào thời gian này.");

        var allSlots = await db.ScheduleSlots.Where(x => x.TimetableVersionId == version).ToListAsync();
        var candidate = Chuyen(slot, new(slot.Id, slot.Revision, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, slot.RoomId, laGiamThi2 ? null : newTeacherId), ctx);
        if (laGiamThi2)
        {
            candidate.SecondProctorId = newTeacherId;
            candidate.SecondProctor = null;
        }
        var report = rules.KiemTraMotBuoiHoc(candidate, allSlots.Where(x => x.Id != slot.Id), ctx, slot.IsMakeup);
        if (report.CoXungDotCung)
            return KetQuaXuLy.Loi(report.DanhSachXungDotCung[0].MoTaChiTiet);

        var oldName = laGiamThi2
            ? (slot.SecondProctor?.FullName ?? (slot.SecondProctorId.HasValue ? $"GV#{slot.SecondProctorId}" : "Chưa phân công"))
            : (slot.Teacher?.FullName ?? $"GV#{slot.TeacherId}");
        if (laGiamThi2)
            slot.SecondProctorId = newTeacherId;
        else
            slot.TeacherId = newTeacherId;
        slot.Revision++;
        plan.DigitalSignaturePath = null;
        plan.SignatureHash = null;
        plan.SignedAt = null;
        plan.SignedByName = null;
        plan.SignedByTitle = null;

        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = plan.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = slot.Id,
            ActionType = laGiamThi2 ? "ChangeSecondProctor" : "ChangeSlotTeacher",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { GiaoVienCu = oldName, VaiTro = laGiamThi2 ? "CBCT 2" : (slot.IsExam ? "CBCT 1" : "GV"), slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod }),
            NewValueJson = System.Text.Json.JsonSerializer.Serialize(new { GiaoVienMoi = newTeacher.FullName, VaiTro = laGiamThi2 ? "CBCT 2" : (slot.IsExam ? "CBCT 1" : "GV"), slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod }),
            Reason = string.IsNullOrWhiteSpace(reason) ? (laGiamThi2 ? "Đổi Giám thị 2 (CBCT 2)" : "Đổi giảng viên cùng Khoa cho buổi học") : reason.Trim(),
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã đổi {(laGiamThi2 ? "CBCT 2" : "giảng viên/CBCT 1")} buổi {slot.ClassGroup?.Code} · {slot.Subject?.ShortCode} (Tuần {slot.WeekNumber}) từ {oldName} sang {newTeacher.FullName}.");
    }

    public async Task<KetQuaXuLy> XoaBuoi(int version, int slotId, string reason, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        var plan = await db.TimetableVersions.FindAsync(version);
        var user = await db.Users.FindAsync(userId);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        if (user?.Role != UserRole.Admin || plan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ Admin được xóa buổi trong bản dự thảo hoặc bản đã công bố.");

        var slot = await db.ScheduleSlots
            .Include(x => x.ClassGroup).Include(x => x.Subject).Include(x => x.Teacher).Include(x => x.Room)
            .FirstOrDefaultAsync(x => x.Id == slotId && x.TimetableVersionId == version);
        if (slot is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học/thi cần xóa.");
        if (slot.IsLocked) return KetQuaXuLy.Loi("Buổi học/thi này đang bị khóa (🔒). Hãy mở khóa trước khi xóa.");

        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(plan.AcademicTermId, plan.PlanId);
        var truoc = ViTri(slot, ctx);
        var lyDo = string.IsNullOrWhiteSpace(reason) ? "Xóa buổi học/thi" : reason.Trim();

        await db.MakeupProposals.Where(p => p.AffectedSlotId == slotId).ExecuteDeleteAsync();
        db.ScheduleChanges.Add(new ScheduleChange
        {
            VersionId = version,
            SlotId = slotId,
            Title = "Xóa buổi học/thi",
            Details = lyDo,
            ClassName = slot.ClassGroup?.Code ?? "",
            SubjectName = slot.Subject?.Name ?? "",
            TeacherName = slot.Teacher?.FullName ?? "",
            EventDate = Ngay(ctx.NamHoc, slot.WeekNumber, slot.DayOfWeek),
            Before = truoc,
            After = "(Đã xóa)",
            Operator = user.FullName,
            CreatedAt = DateTime.UtcNow
        });
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = plan.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = slotId,
            ActionType = "DeleteSlot",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, slot.RoomId, ViTri = truoc }),
            NewValueJson = "{}",
            Reason = lyDo,
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        db.ScheduleSlots.Remove(slot);
        plan.DigitalSignaturePath = null;
        plan.SignatureHash = null;
        plan.SignedAt = null;
        plan.SignedByName = null;
        plan.SignedByTitle = null;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã xóa buổi {slot.ClassGroup?.Code} · {slot.Subject?.Name} ({truoc}).");
    }

    public async Task<(KetQuaXuLy KetQua, TimetableVersion? PhienBan)> TaoPhienBanThuCong(
        int termId, string name, string? notes, int userId, int? cloneFromVersionId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin)
            return (KetQuaXuLy.Loi("Tài khoản thiếu quyền tạo phiên bản lịch."), null);
        if (string.IsNullOrWhiteSpace(name))
            return (KetQuaXuLy.Loi("Tên phiên bản lịch không được để trống."), null);
        var termExists = await db.AcademicTerms.AnyAsync(t => t.Id == termId);
        if (!termExists)
            return (KetQuaXuLy.Loi("Không tìm thấy năm học đã chọn."), null);

        var ten = name.Trim();
        if (ten.Length > 150) ten = ten[..150];
        var ghiChu = (notes ?? string.Empty).Trim();
        if (ghiChu.Length > 300) ghiChu = ghiChu[..300];

        await using var tx = await db.Database.BeginTransactionAsync();
        List<ScheduleSlot>? sourceSlots = null;
        if (cloneFromVersionId.HasValue)
        {
            var srcVersion = await db.TimetableVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == cloneFromVersionId.Value && v.AcademicTermId == termId);
            if (srcVersion is null)
                return (KetQuaXuLy.Loi("Không tìm thấy phiên bản nguồn trong năm học này để nhân bản."), null);
            sourceSlots = await db.ScheduleSlots
                .AsNoTracking()
                .Where(s => s.TimetableVersionId == cloneFromVersionId.Value)
                .ToListAsync();
        }

        var created = new TimetableVersion
        {
            AcademicTermId = termId,
            ParentVersionId = cloneFromVersionId,
            Name = ten,
            Notes = ghiChu,
            Status = TimetableStatus.Draft,
            CreatedByUserId = user.Id,
            CreatedAt = DateTime.UtcNow
        };
        db.TimetableVersions.Add(created);
        await db.SaveChangesAsync();

        if (sourceSlots is { Count: > 0 })
        {
            var mapCuSangMoi = new Dictionary<int, ScheduleSlot>();
            var cloned = new List<ScheduleSlot>(sourceSlots.Count);
            foreach (var s in sourceSlots)
            {
                var clone = new ScheduleSlot
                {
                    TimetableVersionId = created.Id,
                    TeachingAssignmentId = s.TeachingAssignmentId,
                    ClassGroupId = s.ClassGroupId,
                    SubjectId = s.SubjectId,
                    TeacherId = s.TeacherId,
                    SecondProctorId = s.SecondProctorId,
                    RoomId = s.RoomId,
                    WeekNumber = s.WeekNumber,
                    DayOfWeek = s.DayOfWeek,
                    SessionBlock = s.SessionBlock,
                    StartPeriod = s.StartPeriod,
                    PeriodCount = s.PeriodCount,
                    IsExam = s.IsExam,
                    IsMakeup = s.IsMakeup,
                    IsLocked = s.IsLocked,
                    LessonId = s.LessonId,
                    SpecificDate = s.SpecificDate,
                    Notes = s.Notes,
                    ReplacedSlotId = s.ReplacedSlotId,
                    Status = s.Status,
                    EmergencyEventId = s.EmergencyEventId,
                    OriginalWeek = s.OriginalWeek,
                    OriginalDay = s.OriginalDay,
                    OriginalPeriod = s.OriginalPeriod,
                    OriginalRoom = s.OriginalRoom,
                    Revision = 0
                };
                mapCuSangMoi[s.Id] = clone;
                cloned.Add(clone);
            }
            db.ScheduleSlots.AddRange(cloned);
            await db.SaveChangesAsync();
            foreach (var clone in cloned)
                if (clone.ReplacedSlotId is int oldId && mapCuSangMoi.TryGetValue(oldId, out var rep))
                    clone.ReplacedSlotId = rep.Id;
            await db.SaveChangesAsync();
        }

        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = termId,
            EntityType = nameof(TimetableVersion),
            EntityId = created.Id,
            ActionType = "CreateVersion",
            OldValueJson = "{}",
            NewValueJson = System.Text.Json.JsonSerializer.Serialize(new { created.Name, created.Notes, SoBuoi = sourceSlots?.Count ?? 0 }),
            Reason = cloneFromVersionId.HasValue ? $"Nhân bản từ phiên bản #{cloneFromVersionId}" : "Tạo phiên bản lịch thủ công",
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (KetQuaXuLy.Ok($"Đã tạo phiên bản '{created.Name}' ({sourceSlots?.Count ?? 0} buổi)."), created);
    }

    public async Task<KetQuaXuLy> CapNhatPhienBan(int versionId, string name, string? notes, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Tài khoản thiếu quyền cập nhật phiên bản lịch.");
        if (string.IsNullOrWhiteSpace(name))
            return KetQuaXuLy.Loi("Tên phiên bản lịch không được để trống.");

        var version = await db.TimetableVersions.FindAsync(versionId);
        if (version is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");

        var cu = new { version.Name, version.Notes };
        if (version.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ được đổi thông tin bản dự thảo hoặc bản trả lại.");
        var ten = name.Trim();
        if (ten.Length > 150) ten = ten[..150];
        var ghiChu = (notes ?? string.Empty).Trim();
        if (ghiChu.Length > 300) ghiChu = ghiChu[..300];

        version.Name = ten;
        version.Notes = ghiChu;
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = version.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = version.Id,
            ActionType = "UpdateVersion",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(cu),
            NewValueJson = System.Text.Json.JsonSerializer.Serialize(new { version.Name, version.Notes }),
            Reason = "Cập nhật thông tin phiên bản lịch",
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã cập nhật phiên bản '{version.Name}'.");
    }

    public async Task<KetQuaXuLy> XoaPhienBan(int versionId, int userId, bool choPhepXoaCongBo = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, versionId);
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền xóa phiên bản.");

        var version = await db.TimetableVersions.FindAsync(versionId);
        if (version is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        if (version.Status == TimetableStatus.Published)
            return KetQuaXuLy.Loi("Không được xóa lịch chính thức đang áp dụng. Hãy công bố phiên bản thay thế (bản cũ tự chuyển sang Lưu trữ) rồi mới xóa.");
        if (version.Status == TimetableStatus.PendingApproval)
            return KetQuaXuLy.Loi("Phiên bản đang chờ duyệt: cần Lãnh đạo từ chối trước khi xóa.");
        if (version.Status == TimetableStatus.Archived && !choPhepXoaCongBo)
            return KetQuaXuLy.Loi("Phiên bản lưu trữ (từng công bố) chỉ được xóa khi xác nhận xóa vĩnh viễn.");

        await db.TimetableVersions
            .Where(v => v.ParentVersionId == versionId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.ParentVersionId, (int?)null));

        var slotIds = await db.ScheduleSlots.Where(s => s.TimetableVersionId == versionId).Select(s => s.Id).ToListAsync();
        if (slotIds.Count > 0)
            await db.MakeupProposals.Where(p => slotIds.Contains(p.AffectedSlotId)).ExecuteDeleteAsync();
        await db.ScheduleChanges.Where(c => c.VersionId == versionId).ExecuteDeleteAsync();
        await db.ScheduleSlots.Where(s => s.TimetableVersionId == versionId).ExecuteDeleteAsync();
        db.TimetableVersions.Remove(version);
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = version.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = versionId,
            ActionType = "DeleteVersion",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { version.Name, TrangThai = version.Status.ToLabel() }),
            NewValueJson = "{}",
            Reason = version.Status == TimetableStatus.Archived ? "Xóa vĩnh viễn phiên bản lưu trữ (từng công bố)" : "Xóa phiên bản lịch",
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã xóa phiên bản '{version.Name}'.");
    }

    public async Task<KetQuaXuLy> XoaSuKienDotXuat(int eventId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền xóa sự kiện.");

        var ev = await db.EmergencyEvents.FindAsync(eventId);
        if (ev is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện đột xuất.");
        if (ev.Status == EventStatus.Approved || await db.ScheduleSlots.AnyAsync(s => s.EmergencyEventId == eventId &&
                s.TimetableVersion != null && (s.TimetableVersion.Status == TimetableStatus.Published || s.TimetableVersion.Status == TimetableStatus.Archived)))
            return KetQuaXuLy.Loi("Sự kiện đã áp dụng vào lịch chính thức phải được giữ để truy vết.");

        await db.ScheduleSlots.Where(s => s.EmergencyEventId == eventId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EmergencyEventId, (int?)null));
        await db.ScheduleChanges.Where(c => c.EventId == eventId).ExecuteDeleteAsync();
        await db.MakeupProposals.Where(p => p.EmergencyEventId == eventId).ExecuteDeleteAsync();
        await db.EmergencyEventClasses.Where(c => c.EmergencyEventId == eventId).ExecuteDeleteAsync();
        db.EmergencyEvents.Remove(ev);
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = ev.AcademicTermId,
            EntityType = nameof(EmergencyEvent),
            EntityId = eventId,
            ActionType = "DeleteEmergencyEvent",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { ev.Title, ev.EventDate }),
            NewValueJson = "{}",
            Reason = $"Xóa sự kiện đột xuất '{ev.Title}'",
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã xóa sự kiện '{ev.Title}'.");
    }

    public async Task<KetQuaXuLy> XoaLichSuThayDoi(int changeId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền xóa.");
        if (await db.ScheduleChanges.AnyAsync(c => c.Id == changeId &&
            db.TimetableVersions.Any(v => v.Id == c.VersionId && (v.Status == TimetableStatus.Published || v.Status == TimetableStatus.Archived))))
            return KetQuaXuLy.Loi("Lịch sử điều chỉnh đã công bố phải được giữ để truy vết.");
        var deleted = await db.ScheduleChanges.Where(c => c.Id == changeId).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã xóa bản ghi thay đổi.") : KetQuaXuLy.Loi("Không tìm thấy bản ghi cần xóa.");
    }

    public async Task<KetQuaXuLy> XoaNhatKyLuuVet(int logId, int userId)
        => await Task.FromResult(KetQuaXuLy.Loi("Nhật ký lưu vết ở chế độ chỉ ghi thêm (append-only), không cho phép xóa để bảo đảm an toàn truy vết."));

    public async Task<KetQuaXuLy> LuuTruPhienBan(int versionId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, versionId);
        var user = await db.Users.FindAsync(userId);
        if (user is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(user.Role))
            return KetQuaXuLy.Loi("Tài khoản thiếu quyền lưu trữ phiên bản.");

        var version = await db.TimetableVersions.FindAsync(versionId);
        if (version is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        if (version.Status == TimetableStatus.Archived)
            return KetQuaXuLy.Ok($"Phiên bản '{version.Name}' đã ở trạng thái Lưu trữ.");
        if (version.Status == TimetableStatus.Published)
            return KetQuaXuLy.Loi("Lịch chính thức chỉ được lưu trữ khi công bố phiên bản thay thế.");

        var trangThaiCu = version.Status.ToLabel();
        version.Status = TimetableStatus.Archived;
        var linkedPlans = await db.TimetablePlans.Where(p => p.TimetableVersionId == version.Id).ToListAsync();
        foreach (var p in linkedPlans)
        {
            p.TimetableVersionId = null;
            p.UpdatedAt = DateTime.UtcNow;
        }
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = version.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = version.Id,
            ActionType = "ArchiveVersion",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { TrangThai = trangThaiCu }),
            NewValueJson = System.Text.Json.JsonSerializer.Serialize(new { TrangThai = TimetableStatus.Archived.ToLabel() }),
            Reason = "Chuyển phiên bản lịch sang Lưu trữ",
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã lưu trữ phiên bản '{version.Name}'.");
    }

    public async Task<KetQuaXuLy> DatKhoaBuoi(int versionId, int slotId, bool khoa, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Chỉ Admin mới được khóa/mở khóa buổi học.");

        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == slotId && s.TimetableVersionId == versionId);
        if (slot is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học/thi.");
        if (!await db.TimetableVersions.AnyAsync(v => v.Id == versionId && (v.Status == TimetableStatus.Draft || v.Status == TimetableStatus.Rejected)))
            return KetQuaXuLy.Loi("Hãy mở bản điều chỉnh để khóa/mở khóa buổi.");

        slot.IsLocked = khoa;
        slot.Revision++;
        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = (await db.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId))?.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = slot.Id,
            ActionType = khoa ? "LockSlot" : "UnlockSlot",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { DaKhoa = !khoa }),
            NewValueJson = System.Text.Json.JsonSerializer.Serialize(new { DaKhoa = khoa }),
            Reason = khoa ? "Khóa cố định buổi học/thi" : "Mở khóa buổi học/thi",
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return KetQuaXuLy.Ok(khoa ? "Đã khóa cố định buổi học/thi." : "Đã mở khóa buổi học/thi.");
    }

    public async Task<(KetQuaXuLy KetQua, int DraftVersionId)> TaoDieuChinhTuLichBanAsync(
        int unavailabilityId,
        int userId,
        bool uuTienThayGiaoVien = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin)
            return (KetQuaXuLy.Loi("Chỉ Admin mới được tạo bản điều chỉnh từ lịch bận GV."), 0);

        var lb = await db.TeacherUnavailabilities.Include(x => x.Teacher).FirstOrDefaultAsync(x => x.Id == unavailabilityId);
        if (lb is null) return (KetQuaXuLy.Loi("Không tìm thấy lịch bận."), 0);

        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == lb.AcademicTermId);
        var pub = await db.TimetableVersions.AsNoTracking()
            .FirstOrDefaultAsync(v => v.AcademicTermId == lb.AcademicTermId && v.Status == TimetableStatus.Published);
        if (term is null || pub is null)
            return (KetQuaXuLy.Loi("Chưa có phiên bản TKB công bố cho năm học này."), 0);

        int draftId = await MoBanSua(pub.Id, userId);
        var draftSlots = await db.ScheduleSlots
            .Include(s => s.ClassGroup).Include(s => s.Subject).Include(s => s.Room)
            .Where(s => s.TimetableVersionId == draftId && s.Status != SlotStatus.CancelledByEvent)
            .ToListAsync();

        var affected = draftSlots
            .Where(s => BoKiemTraXungDotLich.BuoiThuocGiaoVien(s, lb.TeacherId) &&
                        BoKiemTraXungDotLich.KhopLichBan(lb, term, s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount))
            .ToList();
        if (affected.Count == 0)
            return (KetQuaXuLy.Ok("Không có buổi nào trong bản điều chỉnh bị trùng với lịch bận này."), draftId);

        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(lb.AcademicTermId);
        var teacherSubjects = await db.TeacherSubjects.AsNoTracking().ToListAsync();
        int changedCount = 0;
        var unresolved = new List<string>();

        foreach (var slot in affected)
        {
            if (slot.IsLocked)
            {
                unresolved.Add($"{slot.ClassGroup?.Code} {slot.Subject?.ShortCode} (đang khóa)");
                continue;
            }

            bool isSecondProctor = slot.IsExam && slot.SecondProctorId == lb.TeacherId && slot.TeacherId != lb.TeacherId;
            if (uuTienThayGiaoVien)
            {
                var qualifiedIds = teacherSubjects.Where(ts => ts.SubjectId == slot.SubjectId).Select(ts => ts.TeacherId).ToHashSet();
                var subTeacher = ctx.DanhMucGiaoVien.Values
                    .Where(t => t.Id != slot.TeacherId && t.Id != slot.SecondProctorId && (slot.IsExam || qualifiedIds.Count == 0 ? (slot.IsExam || t.DepartmentId == slot.Subject?.DepartmentId) : qualifiedIds.Contains(t.Id)))
                    .FirstOrDefault(t =>
                        !ctx.DanhSachLichBan.Any(b => b.TeacherId == t.Id && b.IsApproved &&
                            BoKiemTraXungDotLich.KhopLichBan(b, term, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, slot.PeriodCount)) &&
                        !draftSlots.Any(o => o.Id != slot.Id && BoKiemTraXungDotLich.BuoiThuocGiaoVien(o, t.Id) && o.WeekNumber == slot.WeekNumber && o.DayOfWeek == slot.DayOfWeek &&
                            BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(o.StartPeriod, o.PeriodCount, slot.StartPeriod, slot.PeriodCount)));

                if (subTeacher is not null)
                {
                    var res = await DoiGiaoVienBuoi(draftId, slot.Id, slot.Revision, subTeacher.Id, $"Thay {(isSecondProctor ? "CBCT 2" : "GV/CBCT 1")} do {lb.Teacher?.FullName} bận ({lb.Reason})", userId, laGiamThi2: isSecondProctor);
                    if (res.ThanhCong)
                    {
                        if (isSecondProctor) slot.SecondProctorId = subTeacher.Id;
                        else slot.TeacherId = subTeacher.Id;
                        slot.Revision++;
                        changedCount++;
                        continue;
                    }
                }
            }

            // Nếu không thay được GV, tìm lịch bù tuần tới / các ngày sau (kiểm tra nhanh trong bộ nhớ trước khi ghi DB)
            var regularDays = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(ctx.CauHinhLich.AllowedRegularDays);
            if (ctx.CauHinhLich.AllowSaturdayMakeup && !regularDays.Contains(7)) regularDays.Add(7);
            if (ctx.CauHinhLich.AllowSunday && !regularDays.Contains(8)) regularDays.Add(8);

            bool moved = false;
            for (int w = slot.WeekNumber; w <= Math.Min(Math.Max(1, term.TotalWeeks), slot.WeekNumber + 2) && !moved; w++)
            {
                foreach (var d in regularDays)
                {
                    if (moved || (w == slot.WeekNumber && d <= slot.DayOfWeek)) continue;
                    for (int p = 1; p + slot.PeriodCount - 1 <= ctx.CauHinhLich.MorningPeriods + ctx.CauHinhLich.AfternoonPeriods && !moved; p++)
                    {
                        if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(p, slot.PeriodCount, ctx.CauHinhLich.MorningPeriods, ctx.CauHinhLich.AfternoonPeriods)) continue;
                        var candidateRooms = ctx.DanhMucPhongHoc.Values
                            .Where(r => r.IsAvailable && r.Capacity >= (slot.ClassGroup?.StudentCount ?? 45) &&
                                DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(slot.Subject?.DefaultRoomType ?? RoomType.LyThuyet, r.RoomType))
                            .OrderBy(r => r.Id == slot.RoomId ? 0 : 1).ThenBy(r => r.Capacity);

                        foreach (var r in candidateRooms)
                        {
                            var dest = new DichDen(slot.Id, slot.Revision, w, d, p, r.Id);
                            var candidateSlot = Chuyen(slot, dest, ctx);
                            if (rules.KiemTraMotBuoiHoc(candidateSlot, draftSlots, ctx, laLichHocBu: d >= 7).CoXungDotCung)
                                continue;

                            var res = await Luu(draftId, [dest], $"Điều chỉnh do GV {lb.Teacher?.FullName} bận", lb.Reason, userId, false);
                            if (res.ThanhCong)
                            {
                                slot.WeekNumber = w;
                                slot.DayOfWeek = d;
                                slot.StartPeriod = p;
                                slot.RoomId = r.Id;
                                slot.Revision++;
                                changedCount++;
                                moved = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (!moved)
                unresolved.Add($"{slot.ClassGroup?.Code} {slot.Subject?.ShortCode} (T{slot.WeekNumber})");
        }

        var msg = unresolved.Count == 0
            ? $"Đã xử lý tự động {changedCount} ca ảnh hưởng trong bản điều chỉnh #{draftId}."
            : $"Đã xử lý {changedCount} ca trong bản điều chỉnh #{draftId}; còn {unresolved.Count} ca cần xếp tay: {string.Join(", ", unresolved)}.";
        return (KetQuaXuLy.Ok(msg), draftId);
    }

    public async Task<KetQuaXuLy> XoaDeXuatHocBu(int proposalId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền xóa.");
        var p = await db.MakeupProposals.FindAsync(proposalId);
        if (p is null) return KetQuaXuLy.Loi("Không tìm thấy đề xuất học bù.");
        if (p.Status == ProposalStatus.Approved)
            return KetQuaXuLy.Loi("Không thể xóa đề xuất học bù đã được phê duyệt để bảo toàn truy vết.");
        db.MakeupProposals.Remove(p);
        await db.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa đề xuất học bù.");
    }

    public async Task<KetQuaXuLy> ThemKhoaPhong(int termId, int roomId, DateTime from, DateTime to, int fromPeriod, int toPeriod, string reason, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền khóa phòng.");
        var term = await db.AcademicTerms.FindAsync(termId);
        var room = await db.Rooms.FindAsync(roomId);
        var soTiet = await db.ScheduleConfigs.Where(c => c.AcademicTermId == termId)
            .Select(c => (int?)(c.MorningPeriods + c.AfternoonPeriods)).FirstOrDefaultAsync() ?? 8;
        if (term is null || room is null || from.Date > to.Date || from.Date < term.StartDate.Date || to.Date > term.EndDate.Date ||
            fromPeriod < 1 || toPeriod < fromPeriod || toPeriod > soTiet || string.IsNullOrWhiteSpace(reason))
            return KetQuaXuLy.Loi($"Kiểm tra phòng, khoảng ngày trong năm học, tiết (1..{soTiet}) và lý do.");

        var item = new RoomClosure
        {
            AcademicTermId = termId,
            RoomId = roomId,
            FromDate = from.Date,
            ToDate = to.Date,
            FromPeriod = fromPeriod,
            ToPeriod = toPeriod,
            Reason = reason.Trim()
        };
        db.RoomClosures.Add(item);
        await db.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã khóa phòng {room.Code} từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy} (tiết {fromPeriod}–{toPeriod}).");
    }

    public async Task<KetQuaXuLy> XoaKhoaPhong(int closureId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền mở khóa phòng.");
        if (await db.RoomBookingRequests.AnyAsync(b => b.RoomClosureId == closureId && b.TrainingStatus == ApprovalStepStatus.Approved))
            return KetQuaXuLy.Loi("Phòng đang được giữ theo phiếu mượn đã duyệt. Không thể gỡ khóa trực tiếp.");
        var deleted = await db.RoomClosures.Where(c => c.Id == closureId).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã mở khóa phòng.") : KetQuaXuLy.Loi("Không tìm thấy lịch khóa phòng.");
    }
}
