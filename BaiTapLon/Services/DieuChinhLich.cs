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
        var source = await db.TimetableVersions.SingleAsync(x => x.Id == version);
        if (source.Status is TimetableStatus.Draft or TimetableStatus.Rejected) return version;
        if (source.Status != TimetableStatus.Published) throw new InvalidOperationException("Phiên bản này chỉ xem được.");
        var active = await db.TimetableVersions.FirstOrDefaultAsync(x => x.ParentVersionId == version &&
            (x.Status == TimetableStatus.Draft || x.Status == TimetableStatus.Rejected || x.Status == TimetableStatus.PendingApproval));
        if (active != null) return active.Id;
        var draft = new TimetableVersion
        {
            ParentVersionId = version,
            AcademicTermId = source.AcademicTermId,
            CreatedByUserId = userId,
            Name = $"Bản điều chỉnh #{source.Id}",
            Status = TimetableStatus.Draft,
            CreatedAt = DateTime.UtcNow
        };
        db.TimetableVersions.Add(draft);
        var slots = await db.ScheduleSlots.AsNoTracking().Where(x => x.TimetableVersionId == version).ToListAsync();
        var originals = slots.ToDictionary(x => x.Id);
        foreach (var slot in slots) { slot.Id = 0; draft.Slots.Add(slot); }
        await db.SaveChangesAsync();
        foreach (var slot in slots)
            if (slot.ReplacedSlotId is int old && originals.TryGetValue(old, out var replacement)) slot.ReplacedSlotId = replacement.Id;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return draft.Id;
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
            candidate.Teacher = ctx.DanhMucGiaoVien.GetValueOrDefault(to.TeacherId.Value);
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
        var draft = await db.TimetableVersions.SingleAsync(v => v.Id == version);
        if (draft.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Hãy mở bản điều chỉnh để sửa.");
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền sửa lịch.");
        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(draft.AcademicTermId);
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
            bool sameTime = slot.WeekNumber == move.Week && slot.DayOfWeek == move.Day && slot.StartPeriod == move.Period;
            if (rooms && !sameTime) return KetQuaXuLy.Loi("Đổi phòng phải giữ nguyên thời gian.");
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
                TeacherName = ctx.DanhMucGiaoVien[slot.TeacherId].FullName,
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
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã lưu {moves.Count} buổi vào bản điều chỉnh.");
    }

    public async Task<KetQuaXuLy> BoSung(int version, int assignment, bool exam, int length, DichDen dest, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        var plan = await db.TimetableVersions.SingleAsync(v => v.Id == version);
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin || plan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ cán bộ được bổ sung buổi vào bản dự thảo.");
        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(plan.AcademicTermId);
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
        }, dest, ctx);
        var check = rules.KiemTraMotBuoiHoc(slot, slots, ctx);
        if (check.CoXungDotCung) return KetQuaXuLy.Loi(check.DanhSachXungDotCung[0].MoTaChiTiet);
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

    public async Task<KetQuaXuLy> DoiGiaoVienBuoi(int version, int slotId, int revision, int newTeacherId, string reason, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhienBan(db, version);
        var plan = await db.TimetableVersions.SingleOrDefaultAsync(v => v.Id == version);
        var user = await db.Users.FindAsync(userId);
        if (plan is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản lịch.");
        if (user?.Role != UserRole.Admin || plan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ Admin được đổi giảng viên trên bản dự thảo.");

        var slot = await db.ScheduleSlots
            .Include(x => x.ClassGroup).Include(x => x.Subject).Include(x => x.Teacher).Include(x => x.Room)
            .FirstOrDefaultAsync(x => x.Id == slotId && x.TimetableVersionId == version);
        if (slot is null || slot.Status == SlotStatus.CancelledByEvent || slot.Revision != revision)
            return KetQuaXuLy.Loi("Buổi đã thay đổi. Hãy tải lại lịch và chọn lại.");
        if (slot.TeacherId == newTeacherId)
            return KetQuaXuLy.Loi("Giảng viên được chọn trùng với giảng viên hiện tại.");

        var newTeacher = await db.Teachers.FindAsync(newTeacherId);
        if (newTeacher is null) return KetQuaXuLy.Loi("Không tìm thấy giảng viên thay thế.");

        int khoaId = slot.Subject?.DepartmentId ?? slot.Teacher?.DepartmentId ?? 0;
        if (khoaId > 0 && newTeacher.DepartmentId != khoaId)
            return KetQuaXuLy.Loi($"Giảng viên thay thế ({newTeacher.FullName}) phải thuộc cùng Khoa phụ trách.");

        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(plan.AcademicTermId);
        var allBusy = await db.TeacherUnavailabilities.Where(x => x.AcademicTermId == plan.AcademicTermId).ToListAsync();
        if (allBusy.Any(lb => lb.TeacherId == newTeacherId &&
                BoKiemTraXungDotLich.KhopLichBan(lb, ctx.NamHoc, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, slot.PeriodCount)))
            return KetQuaXuLy.Loi($"Giảng viên {newTeacher.FullName} đã báo bận vào thời gian này.");

        var allSlots = await db.ScheduleSlots.Where(x => x.TimetableVersionId == version).ToListAsync();
        var candidate = Chuyen(slot, new(slot.Id, slot.Revision, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, slot.RoomId, newTeacherId), ctx);
        var report = rules.KiemTraMotBuoiHoc(candidate, allSlots.Where(x => x.Id != slot.Id), ctx, slot.IsMakeup);
        if (report.CoXungDotCung)
            return KetQuaXuLy.Loi(report.DanhSachXungDotCung[0].MoTaChiTiet);

        var oldName = slot.Teacher?.FullName ?? $"GV#{slot.TeacherId}";
        slot.TeacherId = newTeacherId;
        slot.Revision++;

        db.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = plan.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = slot.Id,
            ActionType = "ChangeSlotTeacher",
            OldValueJson = System.Text.Json.JsonSerializer.Serialize(new { GiaoVienCu = oldName, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod }),
            NewValueJson = System.Text.Json.JsonSerializer.Serialize(new { GiaoVienMoi = newTeacher.FullName, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod }),
            Reason = string.IsNullOrWhiteSpace(reason) ? "Đổi giảng viên cùng Khoa cho buổi học" : reason.Trim(),
            PerformedByUserId = user.Id,
            PerformedByName = user.FullName,
            Timestamp = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã đổi giảng viên buổi {slot.ClassGroup?.Code} · {slot.Subject?.ShortCode} (Tuần {slot.WeekNumber}) từ {oldName} sang {newTeacher.FullName}.");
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
            return KetQuaXuLy.Loi("Chỉ Admin được xóa buổi trong bản dự thảo.");

        var slot = await db.ScheduleSlots
            .Include(x => x.ClassGroup).Include(x => x.Subject).Include(x => x.Teacher).Include(x => x.Room)
            .FirstOrDefaultAsync(x => x.Id == slotId && x.TimetableVersionId == version);
        if (slot is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học/thi cần xóa.");

        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(plan.AcademicTermId);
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
            var cloned = sourceSlots.Select(s => new ScheduleSlot
            {
                TimetableVersionId = created.Id,
                TeachingAssignmentId = s.TeachingAssignmentId,
                ClassGroupId = s.ClassGroupId,
                SubjectId = s.SubjectId,
                TeacherId = s.TeacherId,
                RoomId = s.RoomId,
                WeekNumber = s.WeekNumber,
                DayOfWeek = s.DayOfWeek,
                SessionBlock = s.SessionBlock,
                StartPeriod = s.StartPeriod,
                PeriodCount = s.PeriodCount,
                IsExam = s.IsExam,
                IsMakeup = s.IsMakeup,
                Status = s.Status,
                EmergencyEventId = s.EmergencyEventId,
                OriginalWeek = s.OriginalWeek,
                OriginalDay = s.OriginalDay,
                OriginalPeriod = s.OriginalPeriod,
                OriginalRoom = s.OriginalRoom,
                Revision = 0
            }).ToList();
            db.ScheduleSlots.AddRange(cloned);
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
        if (!choPhepXoaCongBo && version.Status == TimetableStatus.Published)
            return KetQuaXuLy.Loi("Không thể xóa phiên bản đang công bố chính thức.");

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
            Reason = version.Status == TimetableStatus.Published ? "Xóa phiên bản đã công bố" : "Xóa phiên bản lịch",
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
        var deleted = await db.ScheduleChanges.Where(c => c.Id == changeId).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã xóa bản ghi thay đổi.") : KetQuaXuLy.Loi("Không tìm thấy bản ghi cần xóa.");
    }

    public async Task<KetQuaXuLy> XoaNhatKyLuuVet(int logId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền xóa.");
        var deleted = await db.ScheduleAuditLogs.Where(l => l.Id == logId).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã xóa dòng nhật ký lưu vết.") : KetQuaXuLy.Loi("Không tìm thấy dòng nhật ký.");
    }

    public async Task<KetQuaXuLy> XoaDeXuatHocBu(int proposalId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền xóa.");
        var deleted = await db.MakeupProposals.Where(p => p.Id == proposalId).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã xóa đề xuất học bù.") : KetQuaXuLy.Loi("Không tìm thấy đề xuất học bù.");
    }

    public async Task<KetQuaXuLy> ThemKhoaPhong(int termId, int roomId, DateTime from, DateTime to, int fromPeriod, int toPeriod, string reason, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.Role != UserRole.Admin) return KetQuaXuLy.Loi("Tài khoản thiếu quyền khóa phòng.");
        var term = await db.AcademicTerms.FindAsync(termId);
        var room = await db.Rooms.FindAsync(roomId);
        if (term is null || room is null || from > to || from < term.StartDate || to > term.EndDate || fromPeriod < 1 || toPeriod < fromPeriod || toPeriod > 8 || string.IsNullOrWhiteSpace(reason))
            return KetQuaXuLy.Loi("Kiểm tra phòng, khoảng ngày trong năm học, tiết (1..8) và lý do.");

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
        var deleted = await db.RoomClosures.Where(c => c.Id == closureId).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã mở khóa phòng.") : KetQuaXuLy.Loi("Không tìm thấy lịch khóa phòng.");
    }
}