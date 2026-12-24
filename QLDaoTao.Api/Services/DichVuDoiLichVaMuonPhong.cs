using System.Data;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ Đổi lịch giảng dạy 2 cấp (GV -> Khoa -> Phòng QLĐT) và Đăng ký mượn phòng 2 cấp (GV -> Khoa -> Phòng QLĐT).
/// </summary>
public class DichVuDoiLichVaMuonPhong(
    IDbContextFactory<UngDungDbContext> nhaMayDb,
    DichVuXepLichTuDong scheduler,
    BoKiemTraXungDotLich rules)
{
    // ==================== 1. ĐỔI LỊCH GIẢNG DẠY 2 CẤP ====================

    public async Task<List<YeuCauDoiLichViewDto>> LayDanhSachYeuCauDoiLichAsync(
        int academicTermId,
        string scope,
        int currentUserId,
        int? departmentScopeId,
        int? teacherId,
        int? studentClassId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var list = await csdl.ScheduleChangeRequests
            .AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .OrderByDescending(x => x.Id)
            .ToListAsync();

        var slotIds = list.Select(x => x.SourceSlotId)
            .Concat(list.Where(x => x.TargetSlotId.HasValue).Select(x => x.TargetSlotId!.Value))
            .Distinct().ToList();
        var slots = await csdl.ScheduleSlots
            .AsNoTracking()
            .Include(s => s.ClassGroup)
            .Include(s => s.Subject)
            .Include(s => s.Teacher)
            .Include(s => s.SecondProctor)
            .Include(s => s.Room)
            .Where(s => slotIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id);

        var rooms = await csdl.Rooms.AsNoTracking().ToDictionaryAsync(r => r.Id);
        var depts = await csdl.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id);
        var users = await csdl.Users.AsNoTracking().ToDictionaryAsync(u => u.Id);

        IEnumerable<ScheduleChangeRequest> filtered = list;
        if (scope.Equals("personal", StringComparison.OrdinalIgnoreCase))
        {
            HashSet<int>? studentClasses = studentClassId.HasValue
                ? await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, studentClassId.Value)
                : null;
            filtered = list.Where(x =>
                x.RequestedByUserId == currentUserId ||
                (teacherId.HasValue && slots.TryGetValue(x.SourceSlotId, out var s1) &&
                 (s1.TeacherId == teacherId.Value || s1.SecondProctorId == teacherId.Value)) ||
                (teacherId.HasValue && x.TargetSlotId.HasValue && slots.TryGetValue(x.TargetSlotId.Value, out var s2) &&
                 (s2.TeacherId == teacherId.Value || s2.SecondProctorId == teacherId.Value)) ||
                (studentClasses is not null && slots.TryGetValue(x.SourceSlotId, out var sc) && studentClasses.Contains(sc.ClassGroupId)) ||
                (studentClasses is not null && x.TargetSlotId.HasValue && slots.TryGetValue(x.TargetSlotId.Value, out var sc2) && studentClasses.Contains(sc2.ClassGroupId)));
        }
        else if (scope.Equals("department", StringComparison.OrdinalIgnoreCase) && departmentScopeId.HasValue)
        {
            filtered = list.Where(x => x.SourceDepartmentId == departmentScopeId.Value || x.TargetDepartmentId == departmentScopeId.Value);
        }

        var result = new List<YeuCauDoiLichViewDto>();
        foreach (var req in filtered)
        {
            slots.TryGetValue(req.SourceSlotId, out var s1);
            ScheduleSlot? s2 = req.TargetSlotId.HasValue && slots.TryGetValue(req.TargetSlotId.Value, out var tmp) ? tmp : null;

            string oldLabel = s1 is null
                ? $"Buổi #{req.SourceSlotId}"
                : $"T{s1.WeekNumber} · {HienThiNhanTiengViet.LayTenThu(s1.DayOfWeek)} · Tiết {s1.StartPeriod}–{s1.StartPeriod + s1.PeriodCount - 1} · {s1.Room?.Code}";

            string newLabel = req.RequestType == ScheduleChangeType.DoiCheoGiaoVien && s2 is not null
                ? $"Đổi chéo: T{s2.WeekNumber} · {HienThiNhanTiengViet.LayTenThu(s2.DayOfWeek)} · Tiết {s2.StartPeriod}–{s2.StartPeriod + s2.PeriodCount - 1} · {s2.Room?.Code}"
                : $"T{req.NewWeekNumber} · {HienThiNhanTiengViet.LayTenThu(req.NewDayOfWeek)} · Tiết {req.NewStartPeriod} · {(rooms.TryGetValue(req.NewRoomId, out var rm) ? rm.Code : $"Phòng#{req.NewRoomId}")}";

            users.TryGetValue(req.RequestedByUserId, out var u);
            result.Add(new YeuCauDoiLichViewDto
            {
                Request = req,
                ClassCode = s1?.ClassGroup?.Code ?? "",
                SubjectName = s1?.Subject?.Name ?? "",
                SourceTeacherName = s1?.Teacher?.FullName ?? "",
                TargetTeacherName = s2?.Teacher?.FullName ?? "",
                SourceDeptName = req.SourceDepartmentId.HasValue && depts.TryGetValue(req.SourceDepartmentId.Value, out var d1) ? d1.Code : "",
                TargetDeptName = req.TargetDepartmentId.HasValue && depts.TryGetValue(req.TargetDepartmentId.Value, out var d2) ? d2.Code : "",
                OldSlotLabel = oldLabel,
                NewSlotLabel = newLabel,
                RequestedByName = u?.FullName ?? "",
                IsExam = s1?.IsExam ?? false,
                SecondProctorName = s1?.SecondProctor?.FullName ?? "",
                RequestedByRoleLabel = u is not null ? u.Role.ToLabel() : ""
            });
        }
        return result;
    }

    internal static void KiemTraGianCachCaThi(
        ScheduleSlot examSlot,
        IEnumerable<ScheduleSlot> otherSlots,
        BoiCanhXepLich ctx,
        BaoCaoXungDot baoCao)
    {
        if (!examSlot.IsExam) return;
        int minDays = Math.Max(0, ctx.CauHinhLich.MinDaysBetweenExams);
        int maxPerDay = Math.Max(1, ctx.CauHinhLich.MaxExamsPerDay);
        var examDate = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(ctx.NamHoc.StartDate, examSlot.WeekNumber, examSlot.DayOfWeek);

        var relatedExams = otherSlots
            .Where(o => o.IsExam && o.Status != SlotStatus.CancelledByEvent && o.Id != examSlot.Id &&
                        ctx.HaiLopXungDot(o.ClassGroupId, examSlot.ClassGroupId))
            .Select(o => HienThiNhanTiengViet.TinhNgayTuTuanVaThu(ctx.NamHoc.StartDate, o.WeekNumber, o.DayOfWeek))
            .ToList();

        if (relatedExams.Count(d => d == examDate) >= maxPerDay)
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR-THI", $"Lớp đã đạt tối đa {maxPerDay} môn thi trong ngày {examDate:dd/MM/yyyy}.", examSlot.Id));

        if (minDays > 0 && relatedExams.Any(d => d != examDate && Math.Abs((examDate - d).TotalDays) < minDays))
            baoCao.DanhSachXungDotCung.Add(new VanDeXungDot("BR-THI", $"Vi phạm khoảng cách tối thiểu {minDays} ngày giữa hai môn thi.", examSlot.Id));
    }

    internal static DateTime TinhThoiDiemBatDau(BoiCanhXepLich ctx, int week, int day, int startPeriod)
    {
        var date = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(ctx.NamHoc.StartDate, week, day).Date;
        var (start, _, _) = CauHinhKhungGio.LayKhungGioTiet(startPeriod, ctx.CauHinhLich.MorningPeriods);
        return date + start;
    }

    internal static string? KiemTraThoiDiemDoiLich(
        ScheduleSlot source,
        ScheduleSlot? target,
        int newWeek,
        int newDay,
        int newStartPeriod,
        ScheduleChangeType requestType,
        BoiCanhXepLich ctx,
        DateTime nowLocal)
    {
        if (source.ExecutionStatus is SlotExecutionStatus.DaDay or SlotExecutionStatus.DayBu)
            return $"Buổi gốc đã được ghi nhận '{source.ExecutionStatus.ToLabel()}', không thể đổi qua luồng thông thường. Hãy gửi yêu cầu đính chính có lý do.";

        var sourceStart = TinhThoiDiemBatDau(ctx, source.WeekNumber, source.DayOfWeek, source.StartPeriod);
        if (sourceStart <= nowLocal)
            return $"Buổi gốc ({sourceStart:HH:mm dd/MM/yyyy}) đã diễn ra hoặc đã qua, không thể tạo/duyệt phiếu đổi lịch hồi tố.";

        if (requestType == ScheduleChangeType.DoiCheoGiaoVien)
        {
            if (target is null) return "Không tìm thấy buổi đích để đổi chéo.";
            if (target.ExecutionStatus is SlotExecutionStatus.DaDay or SlotExecutionStatus.DayBu)
                return $"Buổi đích đã được ghi nhận '{target.ExecutionStatus.ToLabel()}', không thể đổi chéo.";
            var targetStart = TinhThoiDiemBatDau(ctx, target.WeekNumber, target.DayOfWeek, target.StartPeriod);
            if (targetStart <= nowLocal)
                return $"Buổi đích ({targetStart:HH:mm dd/MM/yyyy}) đã diễn ra hoặc đã qua, không thể đổi chéo hồi tố.";
        }
        else
        {
            var destStart = TinhThoiDiemBatDau(ctx, newWeek, newDay, newStartPeriod);
            if (destStart <= nowLocal)
                return $"Thời điểm đích ({destStart:HH:mm dd/MM/yyyy}) đã ở quá khứ, không thể chuyển lịch về thời điểm đã qua.";
        }
        return null;
    }

    public async Task<BaoCaoXungDot> KiemTraTruocDoiLichAsync(
        TaoYeuCauDoiLichDto dto,
        UserRole? role = null,
        int? teacherId = null,
        int? studentClassId = null,
        int? departmentId = null,
        DateTime? thoiDiemHienTai = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var version = await csdl.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == dto.TimetableVersionId && v.AcademicTermId == dto.AcademicTermId);
        if (version is null || version.Status is TimetableStatus.Archived or TimetableStatus.Rejected)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Phiên bản lịch không hợp lệ hoặc không thuộc năm học.") } };
        if (role is UserRole.SinhVien or UserRole.GiaoVien or UserRole.Khoa && version.Status != TimetableStatus.Published)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Chỉ được đề xuất đổi lịch trên phiên bản đã công bố.") } };
        if (!Enum.IsDefined(dto.RequestType) || (dto.RequestType == ScheduleChangeType.DoiCaTrong && dto.TargetSlotId.HasValue))
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Loại yêu cầu hoặc buổi đích không hợp lệ.") } };

        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(dto.AcademicTermId);
        var slots = await csdl.ScheduleSlots
            .AsNoTracking()
            .Where(s => s.TimetableVersionId == dto.TimetableVersionId && s.Status != SlotStatus.CancelledByEvent)
            .ToListAsync();

        var source = slots.FirstOrDefault(s => s.Id == dto.SourceSlotId);
        if (source is null)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không tìm thấy buổi học/thi gốc.") } };
        if (source.IsLocked)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Buổi học/thi gốc đang bị khóa.") } };
        if (role == UserRole.Khoa && (!departmentId.HasValue ||
            (ctx.DanhMucGiaoVien.GetValueOrDefault(source.TeacherId)?.DepartmentId ?? ctx.DanhMucMonHoc.GetValueOrDefault(source.SubjectId)?.DepartmentId ?? ctx.DanhMucLop.GetValueOrDefault(source.ClassGroupId)?.DepartmentId) != departmentId.Value))
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Khoa chỉ được đề xuất buổi do đơn vị mình phụ trách.") } };

        if (role == UserRole.SinhVien)
        {
            if (!studentClassId.HasValue)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Tài khoản học viên chưa được gắn lớp.") } };
            var relClasses = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, studentClassId.Value);
            if (!relClasses.Contains(source.ClassGroupId))
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Học viên chỉ được kiểm tra đổi lịch cho lớp của mình.") } };
            if (ctx.DanhMucLop.GetValueOrDefault(source.ClassGroupId)?.ClassType == ClassType.LopGhep)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Học viên không được tự đề xuất đổi lịch cho buổi học ghép chung nhiều lớp; vui lòng liên hệ Khoa hoặc Phòng QLĐT.") } };
        }
        if (role == UserRole.GiaoVien && (!teacherId.HasValue || (source.TeacherId != teacherId.Value && source.SecondProctorId != teacherId.Value)))
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Giảng viên chỉ được kiểm tra đổi buổi học/thi mình phụ trách.") } };

        var nowLocal = thoiDiemHienTai ?? DateTime.Now;
        if (dto.RequestType == ScheduleChangeType.DoiCheoGiaoVien)
        {
            if (!dto.TargetSlotId.HasValue)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Chưa chọn buổi đích để đổi chéo.") } };
            var target = slots.FirstOrDefault(s => s.Id == dto.TargetSlotId.Value);
            if (target is null)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không tìm thấy buổi đích.") } };
            if (target.Id == source.Id || target.IsLocked)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Buổi đích phải khác buổi gốc và không bị khóa.") } };
            if (source.IsExam != target.IsExam)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không thể đổi chéo giữa buổi học thường và ca thi.") } };
            var errTimeSwap = KiemTraThoiDiemDoiLich(source, target, target.WeekNumber, target.DayOfWeek, target.StartPeriod, dto.RequestType, ctx, nowLocal);
            if (errTimeSwap is not null)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("RETRO", errTimeSwap) } };
            if (role == UserRole.SinhVien && studentClassId.HasValue)
            {
                var relClasses = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, studentClassId.Value);
                if (!relClasses.Contains(target.ClassGroupId))
                    return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Học viên chỉ được đổi chéo trong phạm vi lớp của mình.") } };
                if (ctx.DanhMucLop.GetValueOrDefault(target.ClassGroupId)?.ClassType == ClassType.LopGhep)
                    return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Học viên không được tự đổi chéo với buổi học ghép chung nhiều lớp; vui lòng liên hệ Khoa hoặc Phòng QLĐT.") } };
            }

            var occupied = slots.Where(s => s.Id != source.Id && s.Id != target.Id).ToList();
            var s1New = DieuChinhLich.Chuyen(source, new DichDen(source.Id, source.Revision, target.WeekNumber, target.DayOfWeek, target.StartPeriod, target.RoomId), ctx);
            var s2New = DieuChinhLich.Chuyen(target, new DichDen(target.Id, target.Revision, source.WeekNumber, source.DayOfWeek, source.StartPeriod, source.RoomId), ctx);

            var r1 = rules.KiemTraMotBuoiHoc(s1New, occupied.Append(s2New), ctx, s1New.IsMakeup);
            var r2 = rules.KiemTraMotBuoiHoc(s2New, occupied.Append(s1New), ctx, s2New.IsMakeup);
            KiemTraGianCachCaThi(s1New, occupied.Append(s2New), ctx, r1);
            KiemTraGianCachCaThi(s2New, occupied.Append(s1New), ctx, r2);
            r1.DanhSachXungDotCung.AddRange(r2.DanhSachXungDotCung);
            return r1;
        }
        else
        {
            if ((source.WeekNumber, source.DayOfWeek, source.StartPeriod, source.RoomId) ==
                (dto.NewWeekNumber, dto.NewDayOfWeek, dto.NewStartPeriod, dto.NewRoomId))
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Vị trí mới phải khác vị trí hiện tại của buổi học/thi.") } };
            var errTimeMove = KiemTraThoiDiemDoiLich(source, null, dto.NewWeekNumber, dto.NewDayOfWeek, dto.NewStartPeriod, dto.RequestType, ctx, nowLocal);
            if (errTimeMove is not null)
                return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("RETRO", errTimeMove) } };
            var occupied = slots.Where(s => s.Id != source.Id).ToList();
            var candidate = DieuChinhLich.Chuyen(source, new DichDen(source.Id, source.Revision, dto.NewWeekNumber, dto.NewDayOfWeek, dto.NewStartPeriod, dto.NewRoomId), ctx);
            var res = rules.KiemTraMotBuoiHoc(candidate, occupied, ctx, candidate.IsMakeup);
            KiemTraGianCachCaThi(candidate, occupied, ctx, res);
            return res;
        }
    }

    public async Task<KetQuaXuLy> TaoYeuCauDoiLichAsync(
        TaoYeuCauDoiLichDto dto,
        int userId,
        UserRole role,
        int? userDepartmentId,
        int? teacherId = null,
        int? studentClassId = null,
        DateTime? thoiDiemHienTai = null)
    {
        if (string.IsNullOrWhiteSpace(dto.Reason))
            return KetQuaXuLy.Loi("Vui lòng nhập lý do đề xuất đổi lịch.");
        if (dto.Reason.Trim().Length > 400)
            return KetQuaXuLy.Loi("Lý do đề xuất đổi lịch tối đa 400 ký tự.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var lockRes = $"BaiTapLon:DoiLichCa:{dto.SourceSlotId}";
        await csdl.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={lockRes}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51007, N'Ca này đang được xử lý đề xuất đổi lịch.', 1;");

        var source = await csdl.ScheduleSlots
            .Include(s => s.ClassGroup)
            .Include(s => s.Teacher)
            .Include(s => s.Subject)
            .FirstOrDefaultAsync(s => s.Id == dto.SourceSlotId);
        if (source is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học/thi gốc.");

        if (role == UserRole.SinhVien)
        {
            if (!studentClassId.HasValue)
                return KetQuaXuLy.Loi("Tài khoản học viên chưa được gắn lớp.");
            var relClasses = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, studentClassId.Value);
            if (!relClasses.Contains(source.ClassGroupId))
                return KetQuaXuLy.Loi("Học viên chỉ được đề xuất đổi lịch cho các buổi học/thi của lớp mình.");
            if (source.ClassGroup?.ClassType == ClassType.LopGhep)
                return KetQuaXuLy.Loi("Học viên không được tự đề xuất đổi lịch cho buổi học ghép chung nhiều lớp; vui lòng liên hệ Khoa hoặc Phòng QLĐT.");
        }
        if (role == UserRole.GiaoVien && (!teacherId.HasValue || (source.TeacherId != teacherId.Value && source.SecondProctorId != teacherId.Value)))
            return KetQuaXuLy.Loi("Giảng viên chỉ được đề xuất đổi buổi học/thi mà mình phụ trách.");

        var preview = await KiemTraTruocDoiLichAsync(dto, role, teacherId, studentClassId, userDepartmentId, thoiDiemHienTai);
        if (preview.CoXungDotCung)
            return KetQuaXuLy.Loi(string.Join(" ", preview.DanhSachXungDotCung.Select(x => x.MoTaChiTiet)));

        ScheduleSlot? target = dto.TargetSlotId.HasValue
            ? await csdl.ScheduleSlots
                .Include(s => s.Teacher)
                .Include(s => s.SecondProctor)
                .Include(s => s.Subject)
                .Include(s => s.ClassGroup)
                .FirstOrDefaultAsync(s => s.Id == dto.TargetSlotId.Value)
            : null;

        int effWeek = target?.WeekNumber ?? dto.NewWeekNumber;
        int effDay = target?.DayOfWeek ?? dto.NewDayOfWeek;
        int effPeriod = target?.StartPeriod ?? dto.NewStartPeriod;
        int effRoom = target?.RoomId ?? dto.NewRoomId;

        // gv5: Chống tạo trùng phiếu chờ duyệt trên cùng ca gốc.
        var existingPending = await csdl.ScheduleChangeRequests
            .Where(r => r.AcademicTermId == dto.AcademicTermId &&
                        r.SourceSlotId == dto.SourceSlotId &&
                        r.TrainingDeptStatus == ApprovalStepStatus.Pending)
            .OrderByDescending(r => r.Id)
            .ToListAsync();

        var samePending = existingPending.FirstOrDefault(r =>
            r.RequestType == dto.RequestType &&
            r.TargetSlotId == dto.TargetSlotId &&
            r.NewWeekNumber == effWeek &&
            r.NewDayOfWeek == effDay &&
            r.NewStartPeriod == effPeriod &&
            r.NewRoomId == effRoom);
        if (samePending is not null)
        {
            await tx.CommitAsync();
            return KetQuaXuLy.Ok($"Phiếu #{samePending.Id} với cùng đề nghị đã tồn tại và đang chờ duyệt.");
        }

        if (existingPending.Count > 0)
        {
            if (!dto.ReplaceExisting)
                return KetQuaXuLy.Loi($"Ca này đang có phiếu chờ duyệt #{existingPending[0].Id}. Vui lòng rút phiếu cũ hoặc chọn thay thế phiếu hiện có.");

            foreach (var oldReq in existingPending)
            {
                if (role != UserRole.Admin && oldReq.RequestedByUserId != userId)
                    return KetQuaXuLy.Loi($"Ca này đang có phiếu chờ duyệt #{oldReq.Id} của người khác, không thể tự thay thế.");
                oldReq.TrainingDeptStatus = ApprovalStepStatus.Rejected;
                oldReq.RejectReason = "Đã thay thế bằng đề xuất mới.";
                oldReq.UpdatedAt = DateTime.UtcNow;
            }
        }

        int? srcDeptId = source.Teacher?.DepartmentId ?? source.Subject?.DepartmentId ?? source.ClassGroup?.DepartmentId ?? userDepartmentId;
        int? tgtDeptId = target is not null
            ? (target.Teacher?.DepartmentId ?? target.Subject?.DepartmentId ?? target.ClassGroup?.DepartmentId ?? target.SecondProctor?.DepartmentId)
            : null;
        bool autoPassCap1 = role == UserRole.Admin ||
                            (role == UserRole.Khoa && userDepartmentId.HasValue && srcDeptId == userDepartmentId);

        var req = new ScheduleChangeRequest
        {
            AcademicTermId = dto.AcademicTermId,
            TimetableVersionId = dto.TimetableVersionId,
            RequestType = dto.RequestType,
            SourceSlotId = dto.SourceSlotId,
            TargetSlotId = dto.TargetSlotId,
            SourceRevision = source.Revision,
            TargetRevision = target?.Revision,
            RequestedByUserId = userId,
            SourceDepartmentId = srcDeptId,
            TargetDepartmentId = tgtDeptId,
            NewWeekNumber = effWeek,
            NewDayOfWeek = effDay,
            NewStartPeriod = effPeriod,
            NewRoomId = effRoom,
            Reason = dto.Reason.Trim(),
            SourceDeptStatus = autoPassCap1 ? ApprovalStepStatus.Approved : ApprovalStepStatus.Pending,
            ApprovedByDeptName = autoPassCap1 && role == UserRole.Khoa ? "Khoa tự đề xuất" : null,
            TargetDeptStatus = dto.RequestType == ScheduleChangeType.DoiCheoGiaoVien && tgtDeptId.HasValue && tgtDeptId != srcDeptId
                ? (role == UserRole.Admin ? ApprovalStepStatus.Approved : ApprovalStepStatus.Pending)
                : ApprovalStepStatus.NotRequired,
            TrainingDeptStatus = ApprovalStepStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        csdl.ScheduleChangeRequests.Add(req);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        var loaiNhan = source.IsExam ? "đổi lịch thi" : "đổi lịch học";
        return KetQuaXuLy.Ok($"Đã gửi phiếu đề xuất {loaiNhan} #{req.Id} tới {(autoPassCap1 ? "Phòng QLĐT" : "Khoa và Phòng QLĐT")}.");
    }

    public async Task<KetQuaXuLy> KhoaDuyetDoiLichAsync(int id, bool approved, string? rejectReason, string operatorName, int? departmentScopeId, DateTime? thoiDiemHienTai = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhieuDoiLichAsync(csdl, id);
        var req = await csdl.ScheduleChangeRequests.FindAsync(id);
        if (req is null) return KetQuaXuLy.Loi("Không tìm thấy phiếu đổi lịch.");
        if (req.TrainingDeptStatus != ApprovalStepStatus.Pending)
            return KetQuaXuLy.Loi("Phiếu đã kết thúc xử lý.");

        if (approved)
        {
            var srcChk = await csdl.ScheduleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.SourceSlotId);
            var tgtChk = req.TargetSlotId.HasValue ? await csdl.ScheduleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.TargetSlotId.Value) : null;
            if (srcChk is not null)
            {
                var ctxChk = await scheduler.XayDungBoiCanhXepLichAsync(req.AcademicTermId);
                var errExpired = KiemTraThoiDiemDoiLich(srcChk, tgtChk, req.NewWeekNumber, req.NewDayOfWeek, req.NewStartPeriod, req.RequestType, ctxChk, thoiDiemHienTai ?? DateTime.Now);
                if (errExpired is not null)
                {
                    req.TrainingDeptStatus = ApprovalStepStatus.Rejected;
                    req.RejectReason = $"Hết hiệu lực: {errExpired}";
                    req.UpdatedAt = DateTime.UtcNow;
                    await csdl.SaveChangesAsync();
                    await tx.CommitAsync();
                    return KetQuaXuLy.Loi(req.RejectReason);
                }
            }
        }

        var status = approved ? ApprovalStepStatus.Approved : ApprovalStepStatus.Rejected;
        bool touchedSource = false;
        bool touchedTarget = false;
        if (req.SourceDeptStatus == ApprovalStepStatus.Pending && (!departmentScopeId.HasValue || req.SourceDepartmentId == departmentScopeId.Value))
        {
            req.SourceDeptStatus = status;
            req.ApprovedByDeptName = operatorName;
            touchedSource = true;
        }
        if (req.TargetDeptStatus == ApprovalStepStatus.Pending &&
            (!departmentScopeId.HasValue || req.TargetDepartmentId == departmentScopeId.Value))
        {
            req.TargetDeptStatus = status;
            req.ApprovedByTargetDeptName = operatorName;
            touchedTarget = true;
        }
        if (!touchedSource && !touchedTarget)
            return KetQuaXuLy.Loi("Khoa của bạn không liên quan đến phiếu đổi lịch này.");

        if (!approved)
        {
            req.TrainingDeptStatus = ApprovalStepStatus.Rejected;
            req.RejectReason = rejectReason?.Trim() ?? "Khoa không đồng ý đổi lịch";
        }
        req.UpdatedAt = DateTime.UtcNow;

        if (!departmentScopeId.HasValue)
        {
            csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = req.AcademicTermId,
                EntityType = "YeuCauDoiLich",
                EntityId = req.Id,
                ActionType = "AdminOverrideDeptReview",
                Reason = $"Admin duyệt thay cấp Khoa ({(touchedSource ? "nguồn" : "")}{(touchedSource && touchedTarget ? " & " : "")}{(touchedTarget ? "đích" : "")}).",
                PerformedByName = operatorName,
                Timestamp = DateTime.UtcNow
            });
        }

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok(approved ? "Khoa đã xác nhận đồng ý đổi lịch." : "Khoa đã từ chối đề xuất đổi lịch.");
    }

    public async Task<KetQuaXuLy> DaoTaoDuyetDoiLichAsync(int id, bool approved, string? rejectReason, int operatorUserId, string operatorName, DateTime? thoiDiemHienTai = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhieuDoiLichAsync(csdl, id);

        var req = await csdl.ScheduleChangeRequests.FindAsync(id);
        if (req is null) return KetQuaXuLy.Loi("Không tìm thấy phiếu đổi lịch.");
        if (req.TrainingDeptStatus != ApprovalStepStatus.Pending)
            return KetQuaXuLy.Loi("Phiếu đổi lịch này đã kết thúc xử lý.");

        if (!approved)
        {
            req.TrainingDeptStatus = ApprovalStepStatus.Rejected;
            req.RejectReason = rejectReason?.Trim() ?? "Phòng QLĐT từ chối";
            req.ApprovedByTrainingName = operatorName;
            req.UpdatedAt = DateTime.UtcNow;
            await csdl.SaveChangesAsync();
            await tx.CommitAsync();
            return KetQuaXuLy.Ok("Phòng QLĐT đã từ chối phiếu đổi lịch.");
        }

        if (req.SourceDeptStatus == ApprovalStepStatus.Rejected || req.TargetDeptStatus == ApprovalStepStatus.Rejected)
            return KetQuaXuLy.Loi("Phiếu đã bị Khoa từ chối, không thể phê duyệt.");

        if (req.SourceDeptStatus != ApprovalStepStatus.Approved ||
            (req.TargetDeptStatus != ApprovalStepStatus.NotRequired && req.TargetDeptStatus != ApprovalStepStatus.Approved))
            return KetQuaXuLy.Loi("Cần Khoa xác nhận đồng ý trước khi Phòng QLĐT phê duyệt cuối.");

        var srcCheckC2 = await csdl.ScheduleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.SourceSlotId);
        var tgtCheckC2 = req.TargetSlotId.HasValue ? await csdl.ScheduleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.TargetSlotId.Value) : null;
        var ctxCheckC2 = await scheduler.XayDungBoiCanhXepLichAsync(req.AcademicTermId);
        if (srcCheckC2 is not null)
        {
            var errExpiredC2 = KiemTraThoiDiemDoiLich(srcCheckC2, tgtCheckC2, req.NewWeekNumber, req.NewDayOfWeek, req.NewStartPeriod, req.RequestType, ctxCheckC2, thoiDiemHienTai ?? DateTime.Now);
            if (errExpiredC2 is not null)
            {
                req.TrainingDeptStatus = ApprovalStepStatus.Rejected;
                req.RejectReason = $"Hết hiệu lực: {errExpiredC2}";
                req.ApprovedByTrainingName = operatorName;
                req.UpdatedAt = DateTime.UtcNow;
                await csdl.SaveChangesAsync();
                await tx.CommitAsync();
                return KetQuaXuLy.Loi(req.RejectReason);
            }
        }

        await DieuChinhLich.KhoaNamCongBoAsync(csdl, req.AcademicTermId);
        await DieuChinhLich.KhoaPhienBan(csdl, req.TimetableVersionId);
        var version = await csdl.TimetableVersions.FindAsync(req.TimetableVersionId);
        if (version is null || version.AcademicTermId != req.AcademicTermId || version.Status != TimetableStatus.Published)
            return KetQuaXuLy.Loi("Lịch chính thức đã thay đổi. Vui lòng gửi lại phiếu trên lịch đang công bố.");
        var ctx = await scheduler.XayDungBoiCanhXepLichAsync(req.AcademicTermId);
        var (revision, copiedSlots) = await DieuChinhLich.TaoBanDieuChinhAsync(csdl, version, operatorUserId, $"Điều chỉnh lịch theo phiếu #{req.Id}");
        var allSlots = copiedSlots.Values.ToList();
        var s1 = copiedSlots.GetValueOrDefault(req.SourceSlotId);
        if (s1 is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học gốc trong phiên bản lịch.");
        if (s1.IsLocked || s1.Status == SlotStatus.CancelledByEvent || req.SourceRevision != s1.Revision)
            return KetQuaXuLy.Loi("Buổi học gốc đã thay đổi, bị khóa hoặc phiếu cũ không có revision. Vui lòng gửi lại phiếu.");

        var old1Json = JsonSerializer.Serialize(new { s1.WeekNumber, s1.DayOfWeek, s1.StartPeriod, s1.RoomId });
        var old1Label = DieuChinhLich.ViTri(s1, ctx);

        if (req.RequestType == ScheduleChangeType.DoiCheoGiaoVien)
        {
            var s2 = req.TargetSlotId.HasValue ? copiedSlots.GetValueOrDefault(req.TargetSlotId.Value) : null;
            if (s2 is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học đích để đổi chéo.");
            if (s2.Id == s1.Id || s2.IsExam != s1.IsExam || s2.IsLocked || s2.Status == SlotStatus.CancelledByEvent || req.TargetRevision != s2.Revision)
                return KetQuaXuLy.Loi("Buổi đích không còn hợp lệ. Vui lòng gửi lại phiếu.");

            var occupied = allSlots.Where(s => s.Id != s1.Id && s.Id != s2.Id && s.Status != SlotStatus.CancelledByEvent).ToList();
            var cand1 = DieuChinhLich.Chuyen(s1, new DichDen(s1.Id, s1.Revision, s2.WeekNumber, s2.DayOfWeek, s2.StartPeriod, s2.RoomId), ctx);
            var cand2 = DieuChinhLich.Chuyen(s2, new DichDen(s2.Id, s2.Revision, s1.WeekNumber, s1.DayOfWeek, s1.StartPeriod, s1.RoomId), ctx);

            var r1 = rules.KiemTraMotBuoiHoc(cand1, occupied.Append(cand2), ctx, cand1.IsMakeup);
            var r2 = rules.KiemTraMotBuoiHoc(cand2, occupied.Append(cand1), ctx, cand2.IsMakeup);
            KiemTraGianCachCaThi(cand1, occupied.Append(cand2), ctx, r1);
            KiemTraGianCachCaThi(cand2, occupied.Append(cand1), ctx, r2);
            if (r1.CoXungDotCung || r2.CoXungDotCung)
                return KetQuaXuLy.Loi("Phát sinh xung đột mới: " + string.Join("; ", r1.DanhSachXungDotCung.Concat(r2.DanhSachXungDotCung).Select(x => x.MoTaChiTiet)));

            var old2Label = DieuChinhLich.ViTri(s2, ctx);
            var (w1, d1, p1, rId1) = (s1.WeekNumber, s1.DayOfWeek, s1.StartPeriod, s1.RoomId);
            s1.OriginalWeek ??= s1.WeekNumber; s1.OriginalDay ??= s1.DayOfWeek; s1.OriginalPeriod ??= s1.StartPeriod; s1.OriginalRoom ??= s1.RoomId;
            s2.OriginalWeek ??= s2.WeekNumber; s2.OriginalDay ??= s2.DayOfWeek; s2.OriginalPeriod ??= s2.StartPeriod; s2.OriginalRoom ??= s2.RoomId;

            s1.WeekNumber = s2.WeekNumber; s1.DayOfWeek = s2.DayOfWeek; s1.StartPeriod = s2.StartPeriod; s1.RoomId = s2.RoomId;
            s1.SessionBlock = cand1.SessionBlock; s1.SpecificDate = cand1.SpecificDate; s1.Revision++;

            s2.WeekNumber = w1; s2.DayOfWeek = d1; s2.StartPeriod = p1; s2.RoomId = rId1;
            s2.SessionBlock = cand2.SessionBlock; s2.SpecificDate = cand2.SpecificDate; s2.Revision++;

            csdl.ScheduleChanges.Add(new ScheduleChange
            {
                VersionId = revision.Id, SlotId = s1.Id,
                ClassName = ctx.DanhMucLop.GetValueOrDefault(s1.ClassGroupId)?.Code ?? "",
                SubjectName = ctx.DanhMucMonHoc.GetValueOrDefault(s1.SubjectId)?.Name ?? "",
                TeacherName = ctx.DanhMucGiaoVien.GetValueOrDefault(s1.TeacherId)?.FullName ?? "",
                EventDate = cand1.SpecificDate ?? DateTime.Today,
                Title = "Đổi chéo lịch giảng dạy (2 cấp)",
                Details = req.Reason,
                Before = old1Label,
                After = DieuChinhLich.ViTri(s1, ctx),
                Operator = operatorName,
                CreatedAt = DateTime.UtcNow
            });
            csdl.ScheduleChanges.Add(new ScheduleChange
            {
                VersionId = revision.Id, SlotId = s2.Id,
                ClassName = ctx.DanhMucLop.GetValueOrDefault(s2.ClassGroupId)?.Code ?? "",
                SubjectName = ctx.DanhMucMonHoc.GetValueOrDefault(s2.SubjectId)?.Name ?? "",
                TeacherName = ctx.DanhMucGiaoVien.GetValueOrDefault(s2.TeacherId)?.FullName ?? "",
                EventDate = cand2.SpecificDate ?? DateTime.Today,
                Title = "Đổi chéo lịch giảng dạy (2 cấp - buổi đích)",
                Details = req.Reason,
                Before = old2Label,
                After = DieuChinhLich.ViTri(s2, ctx),
                Operator = operatorName,
                CreatedAt = DateTime.UtcNow
            });
            if (s2.ClassGroupId != s1.ClassGroupId)
            {
                csdl.SystemNotifications.Add(new SystemNotification
                {
                    Title = s2.IsExam ? "Thông báo đổi chéo lịch thi đã được phê duyệt" : "Thông báo đổi chéo lịch giảng dạy đã được phê duyệt",
                    Message = $"Phiếu #{req.Id}: buổi học của lớp {ctx.DanhMucLop.GetValueOrDefault(s2.ClassGroupId)?.Code} ({ctx.DanhMucMonHoc.GetValueOrDefault(s2.SubjectId)?.ShortCode}) đã được đổi chéo từ [{old2Label}] → [{DieuChinhLich.ViTri(s2, ctx)}] (Tuần {s2.WeekNumber}).",
                    TargetClassGroupId = s2.ClassGroupId,
                    RequiresConfirmation = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }
        else
        {
            if ((s1.WeekNumber, s1.DayOfWeek, s1.StartPeriod, s1.RoomId) ==
                (req.NewWeekNumber, req.NewDayOfWeek, req.NewStartPeriod, req.NewRoomId))
                return KetQuaXuLy.Loi("Vị trí mới phải khác vị trí hiện tại của buổi học/thi.");
            var occupied = allSlots.Where(s => s.Id != s1.Id && s.Status != SlotStatus.CancelledByEvent).ToList();
            var cand = DieuChinhLich.Chuyen(s1, new DichDen(s1.Id, s1.Revision, req.NewWeekNumber, req.NewDayOfWeek, req.NewStartPeriod, req.NewRoomId), ctx);
            var chk = rules.KiemTraMotBuoiHoc(cand, occupied, ctx, cand.IsMakeup);
            KiemTraGianCachCaThi(cand, occupied, ctx, chk);
            if (chk.CoXungDotCung)
                return KetQuaXuLy.Loi("Phát sinh xung đột mới: " + string.Join("; ", chk.DanhSachXungDotCung.Select(x => x.MoTaChiTiet)));

            s1.OriginalWeek ??= s1.WeekNumber; s1.OriginalDay ??= s1.DayOfWeek; s1.OriginalPeriod ??= s1.StartPeriod; s1.OriginalRoom ??= s1.RoomId;
            s1.WeekNumber = cand.WeekNumber; s1.DayOfWeek = cand.DayOfWeek; s1.StartPeriod = cand.StartPeriod; s1.RoomId = cand.RoomId;
            s1.SessionBlock = cand.SessionBlock; s1.SpecificDate = cand.SpecificDate; s1.Revision++;

            csdl.ScheduleChanges.Add(new ScheduleChange
            {
                VersionId = revision.Id, SlotId = s1.Id,
                ClassName = ctx.DanhMucLop.GetValueOrDefault(s1.ClassGroupId)?.Code ?? "",
                SubjectName = ctx.DanhMucMonHoc.GetValueOrDefault(s1.SubjectId)?.Name ?? "",
                TeacherName = ctx.DanhMucGiaoVien.GetValueOrDefault(s1.TeacherId)?.FullName ?? "",
                EventDate = cand.SpecificDate ?? DateTime.Today,
                Title = s1.IsExam ? "Đổi lịch thi (2 cấp)" : "Đổi lịch giảng dạy (2 cấp)",
                Details = req.Reason,
                Before = old1Label,
                After = DieuChinhLich.ViTri(s1, ctx),
                Operator = operatorName,
                CreatedAt = DateTime.UtcNow
            });
        }

        req.TrainingDeptStatus = ApprovalStepStatus.Approved;
        req.AppliedVersionId = revision.Id;
        req.ApprovedByTrainingName = operatorName;
        req.UpdatedAt = DateTime.UtcNow;

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = req.AcademicTermId,
            EntityType = "YeuCauDoiLich",
            EntityId = req.Id,
            ActionType = s1.IsExam ? "DuyetDoiLichThi2Cap" : "DuyetDoiLich2Cap",
            OldValueJson = old1Json,
            NewValueJson = JsonSerializer.Serialize(new { req.NewWeekNumber, req.NewDayOfWeek, req.NewStartPeriod, req.NewRoomId, req.AppliedVersionId }),
            Reason = req.Reason,
            PerformedByUserId = req.RequestedByUserId,
            PerformedByName = operatorName,
            ApprovedByUserId = operatorUserId,
            ApprovedByName = operatorName,
            Timestamp = DateTime.UtcNow
        });

        // gv6: Gửi thông báo đầy đủ cho lớp liên quan, GV chính, CBCT 2, và người lập phiếu (không trùng lặp), ghi rõ cũ -> mới.
        var notifiedUserIds = new HashSet<int>();
        string after1Label = DieuChinhLich.ViTri(s1, ctx);
        string msg1 = $"Phiếu {(s1.IsExam ? "đổi lịch thi" : "đổi lịch học")} #{req.Id} ({ctx.DanhMucLop.GetValueOrDefault(s1.ClassGroupId)?.Code} - {ctx.DanhMucMonHoc.GetValueOrDefault(s1.SubjectId)?.ShortCode}): [{old1Label}] → [{after1Label}] (Tuần {s1.WeekNumber}).";

        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = s1.IsExam ? "Thông báo đổi lịch thi đã được phê duyệt" : "Thông báo đổi lịch giảng dạy đã được phê duyệt",
            Message = msg1,
            TargetClassGroupId = s1.ClassGroupId,
            RequiresConfirmation = true,
            CreatedAt = DateTime.UtcNow
        });

        var teacherIdsNotify = new HashSet<int> { s1.TeacherId };
        if (s1.IsExam && s1.SecondProctorId.HasValue) teacherIdsNotify.Add(s1.SecondProctorId.Value);
        ScheduleSlot? s2ForNotify = req.RequestType == ScheduleChangeType.DoiCheoGiaoVien && req.TargetSlotId.HasValue
            ? copiedSlots.GetValueOrDefault(req.TargetSlotId.Value)
            : null;
        if (s2ForNotify is not null)
        {
            teacherIdsNotify.Add(s2ForNotify.TeacherId);
            if (s2ForNotify.IsExam && s2ForNotify.SecondProctorId.HasValue) teacherIdsNotify.Add(s2ForNotify.SecondProctorId.Value);
        }

        var teacherUsers = await csdl.Users.AsNoTracking()
            .Where(u => u.IsActive && u.TeacherId.HasValue && teacherIdsNotify.Contains(u.TeacherId.Value))
            .Select(u => u.Id).ToListAsync();
        foreach (var uid in teacherUsers.Append(req.RequestedByUserId))
        {
            if (uid <= 0 || !notifiedUserIds.Add(uid)) continue;
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = s1.IsExam ? "Thông báo đổi lịch thi đã được phê duyệt" : "Thông báo đổi lịch giảng dạy đã được phê duyệt",
                Message = msg1,
                TargetUserId = uid,
                RequiresConfirmation = true,
                CreatedAt = DateTime.UtcNow
            });
        }

        await DieuChinhLich.CongBoBanDieuChinhDaDuyetAsync(csdl, version, revision, operatorUserId);
        // Ánh xạ các phiếu đổi lịch khác đang chờ từ phiên bản cũ sang phiên bản điều chỉnh mới (nếu slot chưa bị sửa revision)
        await AnhXaPhieuChoSangBanMoiAsync(csdl, version.Id, revision.Id, copiedSlots, req.Id);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã phê duyệt đổi lịch #{req.Id}, công bố bản điều chỉnh #{revision.Id} và lưu lịch gốc.");
    }

    internal static async Task AnhXaPhieuChoSangBanMoiAsync(
        UngDungDbContext csdl,
        int oldVersionId,
        int newVersionId,
        Dictionary<int, ScheduleSlot> oldToNewSlots,
        int? excludeRequestId = null)
    {
        var pending = await csdl.ScheduleChangeRequests
            .Where(r => r.TimetableVersionId == oldVersionId &&
                        r.TrainingDeptStatus == ApprovalStepStatus.Pending &&
                        (!excludeRequestId.HasValue || r.Id != excludeRequestId.Value))
            .ToListAsync();
        foreach (var pr in pending)
        {
            if (!oldToNewSlots.TryGetValue(pr.SourceSlotId, out var newSrc)) continue;
            if (pr.SourceRevision.HasValue && newSrc.Revision != pr.SourceRevision.Value) continue;
            if (pr.TargetSlotId.HasValue)
            {
                if (!oldToNewSlots.TryGetValue(pr.TargetSlotId.Value, out var newTgt)) continue;
                if (pr.TargetRevision.HasValue && newTgt.Revision != pr.TargetRevision.Value) continue;
                pr.TargetSlotId = newTgt.Id;
                pr.TargetRevision = newTgt.Revision;
            }
            pr.TimetableVersionId = newVersionId;
            pr.SourceSlotId = newSrc.Id;
            pr.SourceRevision = newSrc.Revision;
            pr.UpdatedAt = DateTime.UtcNow;
        }
    }

    public async Task<List<SwapCandidateDto>> LayUngVienDoiCheoAsync(
        int termId,
        int? versionId,
        int? sourceSlotId,
        UserRole role,
        int? deptId,
        int? teacherId,
        int? studentClassId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var ver = versionId.HasValue && versionId.Value > 0
            ? await csdl.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId.Value && v.AcademicTermId == termId)
            : await csdl.TimetableVersions.AsNoTracking()
                .Where(v => v.AcademicTermId == termId && v.Status == TimetableStatus.Published)
                .OrderByDescending(v => v.ApprovedAt ?? v.SignedAt ?? v.CreatedAt)
                .ThenByDescending(v => v.Id)
                .FirstOrDefaultAsync();
        if (ver is null) return new();
        if (role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa && ver.Status != TimetableStatus.Published)
            return new();

        var q = csdl.ScheduleSlots.AsNoTracking()
            .Include(s => s.ClassGroup)
            .Include(s => s.Subject)
            .Include(s => s.Teacher)
            .Include(s => s.Room)
            .Where(s => s.TimetableVersionId == ver.Id && s.Status != SlotStatus.CancelledByEvent && !s.IsLocked);

        if (sourceSlotId.HasValue)
        {
            var src = await csdl.ScheduleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sourceSlotId.Value && s.TimetableVersionId == ver.Id);
            if (src is not null)
            {
                bool canInspectSrc = role is UserRole.Admin or UserRole.LanhDao
                    || (role == UserRole.GiaoVien && teacherId.HasValue && (src.TeacherId == teacherId.Value || src.SecondProctorId == teacherId.Value))
                    || (role == UserRole.SinhVien && studentClassId.HasValue && (await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, studentClassId.Value)).Contains(src.ClassGroupId))
                    || (role == UserRole.Khoa && deptId.HasValue);
                if (canInspectSrc)
                    q = q.Where(s => s.Id != src.Id && s.IsExam == src.IsExam);
            }
        }

        if (role == UserRole.SinhVien && studentClassId.HasValue)
        {
            var rel = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, studentClassId.Value);
            q = q.Where(s => rel.Contains(s.ClassGroupId));
        }

        var list = await q
            .OrderBy(s => s.WeekNumber)
            .ThenBy(s => s.DayOfWeek)
            .ThenBy(s => s.StartPeriod)
            .Take(500)
            .ToListAsync();

        return list.Select(s => new SwapCandidateDto
        {
            SlotId = s.Id,
            WeekNumber = s.WeekNumber,
            DayOfWeek = s.DayOfWeek,
            StartPeriod = s.StartPeriod,
            PeriodCount = s.PeriodCount,
            RoomId = s.RoomId,
            RoomCode = s.Room?.Code ?? "",
            ClassGroupId = s.ClassGroupId,
            ClassCode = s.ClassGroup?.Code ?? "",
            SubjectId = s.SubjectId,
            SubjectShortCode = s.Subject?.ShortCode ?? "",
            TeacherId = s.TeacherId,
            TeacherName = s.Teacher?.FullName ?? "",
            DepartmentId = s.Teacher?.DepartmentId ?? s.Subject?.DepartmentId,
            IsExam = s.IsExam,
            Label = $"T{s.WeekNumber} · {HienThiNhanTiengViet.LayTenThu(s.DayOfWeek)} · Tiết {s.StartPeriod} ({s.PeriodCount}t) · {s.ClassGroup?.Code} · {s.Subject?.ShortCode} · {s.Teacher?.FullName} · {s.Room?.Code}"
        }).ToList();
    }

    public async Task<KetQuaXuLy> XoaYeuCauDoiLichAsync(int id, int userId, UserRole role)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhieuDoiLichAsync(csdl, id);
        var req = await csdl.ScheduleChangeRequests.FindAsync(id);
        if (req is null) return KetQuaXuLy.Loi("Không tìm thấy phiếu đổi lịch.");
        if (req.TrainingDeptStatus != ApprovalStepStatus.Pending)
            return KetQuaXuLy.Loi("Chỉ có thể hủy phiếu đang chờ xử lý (không xóa lịch sử phiếu đã duyệt hoặc đã từ chối).");
        if (role != UserRole.Admin && req.RequestedByUserId != userId)
            return KetQuaXuLy.Loi("Bạn chỉ có thể hủy phiếu do mình đề xuất.");

        csdl.ScheduleChangeRequests.Remove(req);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã xóa phiếu đề xuất đổi lịch.");
    }

    // ==================== 2. ĐĂNG KÝ MƯỢN PHÒNG HỌC 2 CẤP ====================

    public async Task<KetQuaXuLy> KiemTraThamSoPhongTrongAsync(
        int academicTermId,
        DateTime fromDate,
        DateTime toDate,
        int fromPeriod,
        int toPeriod)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        return await KiemTraThamSoPhongTrongAsync(csdl, academicTermId, fromDate, toDate, fromPeriod, toPeriod);
    }

    private static async Task<KetQuaXuLy> KiemTraThamSoPhongTrongAsync(
        UngDungDbContext csdl, int academicTermId, DateTime fromDate, DateTime toDate, int fromPeriod, int toPeriod)
    {
        if (academicTermId <= 0)
            return KetQuaXuLy.Loi("Thiếu mã năm học hợp lệ (termId).");
        if (fromDate == default || toDate == default)
            return KetQuaXuLy.Loi("Vui lòng chọn đầy đủ ngày bắt đầu và ngày kết thúc.");
        if (toDate.Date < fromDate.Date)
            return KetQuaXuLy.Loi("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");
        if (fromDate.Date < DateTime.Today)
            return KetQuaXuLy.Loi("Không thể tìm phòng trống để đăng ký cho ngày trong quá khứ.");

        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == academicTermId);
        if (term is null)
            return KetQuaXuLy.Loi("Không tìm thấy năm học.");
        if (fromDate.Date < term.StartDate.Date || toDate.Date > term.EndDate.Date)
            return KetQuaXuLy.Loi($"Khoảng ngày phải nằm trong năm học ({term.StartDate:dd/MM/yyyy} – {term.EndDate:dd/MM/yyyy}).");

        var cfg = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == academicTermId);
        int maxPeriods = Math.Max(1, (cfg?.MorningPeriods ?? 4) + (cfg?.AfternoonPeriods ?? 4));
        if (fromPeriod < 1 || toPeriod < fromPeriod || toPeriod > maxPeriods)
            return KetQuaXuLy.Loi($"Khoảng tiết không hợp lệ (chỉ hỗ trợ từ tiết 1 đến tiết {maxPeriods}).");

        return KetQuaXuLy.Ok("Hợp lệ");
    }

    public async Task<List<PhongTrongToaNhaDto>> TimPhongTrongTheoToaNhaAsync(
        int academicTermId,
        DateTime fromDate,
        DateTime toDate,
        int fromPeriod,
        int toPeriod,
        int minCapacity = 0,
        bool publishedOnly = false,
        bool maskDetails = false,
        int? excludeBookingId = null)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        return await TimPhongTrongTheoToaNhaAsync(csdl, academicTermId, fromDate, toDate, fromPeriod, toPeriod, minCapacity, publishedOnly, maskDetails, excludeBookingId);
    }

    private static async Task<List<PhongTrongToaNhaDto>> TimPhongTrongTheoToaNhaAsync(
        UngDungDbContext csdl, int academicTermId, DateTime fromDate, DateTime toDate,
        int fromPeriod, int toPeriod, int minCapacity, bool publishedOnly, bool maskDetails = false, int? excludeBookingId = null)
    {
        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == academicTermId)
                   ?? new AcademicTerm { Id = academicTermId, StartDate = new DateTime(2026, 8, 3) };
        var rooms = await csdl.Rooms.AsNoTracking().OrderBy(r => r.Building).ThenBy(r => r.Code).ToListAsync();
        var closures = await csdl.RoomClosures.AsNoTracking()
            .Where(c => c.AcademicTermId == academicTermId &&
                        c.FromDate <= toDate.Date && c.ToDate >= fromDate.Date &&
                        c.FromPeriod <= toPeriod && c.ToPeriod >= fromPeriod)
            .ToListAsync();
        var overlappingBookings = await csdl.RoomBookingRequests.AsNoTracking()
            .Where(b => b.AcademicTermId == academicTermId &&
                        b.DeptStatus != ApprovalStepStatus.Rejected &&
                        b.TrainingStatus != ApprovalStepStatus.Rejected &&
                        (!excludeBookingId.HasValue || b.Id != excludeBookingId.Value) &&
                        b.FromDate <= toDate.Date && b.ToDate >= fromDate.Date &&
                        b.FromPeriod <= toPeriod && b.ToPeriod >= fromPeriod)
            .ToListAsync();

        var verQuery = csdl.TimetableVersions.AsNoTracking().Where(v => v.AcademicTermId == academicTermId);
        if (publishedOnly)
            verQuery = verQuery.Where(v => v.Status == TimetableStatus.Published);

        var ver = await verQuery
            .OrderByDescending(v => v.Status == TimetableStatus.Published)
            .ThenByDescending(v => v.Id)
            .FirstOrDefaultAsync();

        var slots = ver is null ? new List<ScheduleSlot>() : await csdl.ScheduleSlots
            .AsNoTracking()
            .Include(s => s.ClassGroup)
            .Include(s => s.Subject)
            .Where(s => s.TimetableVersionId == ver.Id && s.Status != SlotStatus.CancelledByEvent)
            .ToListAsync();

        var lichTheoPhong = slots
            .Where(s => BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(s.StartPeriod, s.PeriodCount, fromPeriod, toPeriod - fromPeriod + 1))
            .Select(s => (Buoi: s, Ngay: (s.SpecificDate ?? HienThiNhanTiengViet.TinhNgayTuTuanVaThu(term.StartDate, s.WeekNumber, s.DayOfWeek)).Date))
            .Where(x => x.Ngay >= fromDate.Date && x.Ngay <= toDate.Date)
            .OrderBy(x => x.Ngay).ThenBy(x => x.Buoi.StartPeriod)
            .ToLookup(x => x.Buoi.RoomId);

        var cfg = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == academicTermId);
        string? globalBlockReason = null;
        int daysUntilSunday = (7 - (int)fromDate.DayOfWeek) % 7;
        if (cfg?.AllowSunday != true && (toDate.Date - fromDate.Date).Days >= daysUntilSunday)
        {
            globalBlockReason = "Chủ nhật không cho phép xếp/mượn phòng theo cấu hình năm học.";
        }

        var result = new List<PhongTrongToaNhaDto>();
        foreach (var rm in rooms)
        {
            string lyDoBan = "";
            if (!rm.IsAvailable)
                lyDoBan = "Phòng đang bảo trì";
            else if (!string.IsNullOrEmpty(globalBlockReason))
                lyDoBan = globalBlockReason;
            else
            {
                var closure = closures.FirstOrDefault(c => c.RoomId == rm.Id);
                if (closure is not null)
                    lyDoBan = maskDetails ? "Phòng đang bận / đã được sử dụng" : $"Đã khóa/mượn: {closure.Reason}";
                else
                {
                    var booking = overlappingBookings.FirstOrDefault(b => b.RoomId == rm.Id);
                    if (booking is not null)
                        lyDoBan = maskDetails ? "Phòng đang có đăng ký sử dụng" : $"Đã có phiếu đăng ký mượn phòng trùng giờ (#{booking.Id})";
                }
                if (string.IsNullOrEmpty(lyDoBan) && lichTheoPhong.Contains(rm.Id))
                {
                    lyDoBan = maskDetails ? "Phòng đang có lịch học/thi" :
                        "Trùng lịch " + string.Join("; ", lichTheoPhong[rm.Id].Select(x =>
                            $"{x.Ngay:dd/MM} tiết {x.Buoi.StartPeriod}–{x.Buoi.StartPeriod + x.Buoi.PeriodCount - 1} " +
                            $"{x.Buoi.ClassGroup?.Code} ({x.Buoi.Subject?.ShortCode})"));
                }
            }

            result.Add(new PhongTrongToaNhaDto
            {
                RoomId = rm.Id,
                Code = rm.Code,
                Name = rm.Name,
                Building = string.IsNullOrWhiteSpace(rm.Building) ? "Khu giảng đường chung" : rm.Building,
                Capacity = rm.Capacity,
                RoomType = rm.RoomType,
                ConTrong = string.IsNullOrEmpty(lyDoBan),
                DuSucChua = rm.Capacity >= minCapacity,
                LyDoBan = lyDoBan
            });
        }
        return result;
    }

    public async Task<List<YeuCauMuonPhongViewDto>> LayDanhSachMuonPhongAsync(
        int academicTermId,
        string scope,
        int currentUserId,
        int? departmentScopeId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var list = await csdl.RoomBookingRequests
            .AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .OrderByDescending(x => x.Id)
            .ToListAsync();

        if (scope.Equals("personal", StringComparison.OrdinalIgnoreCase))
            list = list.Where(x => x.RequestedByUserId == currentUserId).ToList();
        else if (scope.Equals("department", StringComparison.OrdinalIgnoreCase) && departmentScopeId.HasValue)
            list = list.Where(x => x.DepartmentId == departmentScopeId.Value).ToList();

        var rooms = await csdl.Rooms.AsNoTracking().ToDictionaryAsync(r => r.Id);
        var depts = await csdl.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id);
        var users = await csdl.Users.AsNoTracking().ToDictionaryAsync(u => u.Id);
        var classes = await csdl.ClassGroups.AsNoTracking().ToDictionaryAsync(c => c.Id);
        var subjects = await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id);

        var viewList = new List<YeuCauMuonPhongViewDto>(list.Count);
        foreach (var r in list)
        {
            rooms.TryGetValue(r.RoomId, out var rm);
            users.TryGetValue(r.RequestedByUserId, out var u);
            string? lyDoChan = null;
            if (r.TrainingStatus == ApprovalStepStatus.Pending)
            {
                var (chk, _) = await KiemTraPhieuMuonPhongAsync(csdl, r);
                if (!chk.ThanhCong) lyDoChan = chk.ThongBao;
            }
            viewList.Add(new YeuCauMuonPhongViewDto
            {
                Request = r,
                RoomCode = rm?.Code ?? $"Phòng#{r.RoomId}",
                RoomName = rm?.Name ?? "",
                Building = rm?.Building ?? "",
                DepartmentName = r.DepartmentId.HasValue && depts.TryGetValue(r.DepartmentId.Value, out var d) ? d.Name : "",
                RequesterName = u?.FullName ?? "",
                RequesterRoleLabel = u is not null ? u.Role.ToLabel() : "",
                ClassCode = r.ClassGroupId.HasValue && classes.TryGetValue(r.ClassGroupId.Value, out var c) ? c.Code : "",
                SubjectName = r.SubjectId.HasValue && subjects.TryGetValue(r.SubjectId.Value, out var s) ? s.Name : "",
                LyDoKhongTheDuyet = lyDoChan
            });
        }
        return viewList;
    }

    public async Task<KetQuaXuLy> TaoYeuCauMuonPhongAsync(
        TaoYeuCauMuonPhongDto dto,
        int userId,
        UserRole role,
        int? teacherId,
        int? departmentId,
        int? studentClassId = null)
    {
        if (dto.AttendeeCount <= 0)
            return KetQuaXuLy.Loi("Số người tham dự phải lớn hơn 0.");
        if (string.IsNullOrWhiteSpace(dto.Reason))
            return KetQuaXuLy.Loi("Vui lòng nhập lý do mượn phòng.");
        if (dto.Reason.Trim().Length > 400)
            return KetQuaXuLy.Loi("Lý do mượn phòng tối đa 400 ký tự.");

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhongAsync(csdl, dto.RoomId);
        var check = await KiemTraThamSoPhongTrongAsync(csdl, dto.AcademicTermId, dto.FromDate, dto.ToDate, dto.FromPeriod, dto.ToPeriod);
        if (!check.ThanhCong) return check;

        if (role == UserRole.SinhVien && !studentClassId.HasValue)
            return KetQuaXuLy.Loi("Tài khoản học viên chưa được gán lớp học.");
        if (role == UserRole.GiaoVien && !teacherId.HasValue)
            return KetQuaXuLy.Loi("Tài khoản chưa được gán giảng viên.");
        if (role == UserRole.Khoa && !departmentId.HasValue)
            return KetQuaXuLy.Loi("Tài khoản chưa được gán Khoa.");

        var availability = await TimPhongTrongTheoToaNhaAsync(
            csdl, dto.AcademicTermId, dto.FromDate, dto.ToDate, dto.FromPeriod, dto.ToPeriod, dto.AttendeeCount,
            publishedOnly: role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa,
            maskDetails: role is UserRole.GiaoVien or UserRole.SinhVien);
        var roomStatus = availability.FirstOrDefault(x => x.RoomId == dto.RoomId);
        if (roomStatus is null) return KetQuaXuLy.Loi("Không tìm thấy phòng học.");
        if (!roomStatus.ConTrong) return KetQuaXuLy.Loi($"Phòng {roomStatus.Code} không trống: {roomStatus.LyDoBan}.");
        if (!roomStatus.DuSucChua) return KetQuaXuLy.Loi($"Phòng {roomStatus.Code} (sức chứa {roomStatus.Capacity}) không đủ cho {dto.AttendeeCount} người.");

        if (role == UserRole.Khoa && departmentId.HasValue)
        {
            if (dto.ClassGroupId.HasValue)
            {
                var clsDept = await csdl.ClassGroups.Where(c => c.Id == dto.ClassGroupId.Value).Select(c => (int?)c.DepartmentId).FirstOrDefaultAsync();
                if (clsDept.HasValue && clsDept != departmentId.Value)
                    return KetQuaXuLy.Loi("Khoa không được tự phê duyệt cấp 1 cho lớp thuộc Khoa khác.");
            }
            if (dto.SubjectId.HasValue)
            {
                var subDept = await csdl.Subjects.Where(s => s.Id == dto.SubjectId.Value).Select(s => (int?)s.DepartmentId).FirstOrDefaultAsync();
                if (subDept.HasValue && subDept != departmentId.Value)
                    return KetQuaXuLy.Loi("Khoa không được tự phê duyệt cấp 1 cho môn học thuộc Khoa khác.");
            }
        }

        int? classGroupId = role == UserRole.SinhVien ? studentClassId : dto.ClassGroupId;
        int? resolvedDeptId = departmentId;
        if (!resolvedDeptId.HasValue && teacherId.HasValue)
            resolvedDeptId = await csdl.Teachers.Where(t => t.Id == teacherId.Value).Select(t => (int?)t.DepartmentId).FirstOrDefaultAsync();
        if (!resolvedDeptId.HasValue && classGroupId.HasValue)
            resolvedDeptId = await csdl.ClassGroups.Where(c => c.Id == classGroupId.Value).Select(c => (int?)c.DepartmentId).FirstOrDefaultAsync();
        if (!resolvedDeptId.HasValue && dto.SubjectId.HasValue)
            resolvedDeptId = await csdl.Subjects.Where(s => s.Id == dto.SubjectId.Value).Select(s => (int?)s.DepartmentId).FirstOrDefaultAsync();

        bool autoPassCap1 = role is UserRole.Admin or UserRole.Khoa;
        var req = new RoomBookingRequest
        {
            AcademicTermId = dto.AcademicTermId,
            RoomId = dto.RoomId,
            RequestedByUserId = userId,
            TeacherId = teacherId,
            DepartmentId = resolvedDeptId,
            ClassGroupId = classGroupId,
            SubjectId = dto.SubjectId,
            FromDate = dto.FromDate.Date,
            ToDate = dto.ToDate.Date,
            FromPeriod = dto.FromPeriod,
            ToPeriod = dto.ToPeriod,
            AttendeeCount = dto.AttendeeCount,
            Reason = dto.Reason.Trim(),
            DeptStatus = autoPassCap1 ? ApprovalStepStatus.Approved : ApprovalStepStatus.Pending,
            ApprovedByDeptName = role == UserRole.Khoa ? "Khoa tự đề xuất" : null,
            TrainingStatus = ApprovalStepStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        csdl.RoomBookingRequests.Add(req);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã gửi phiếu đăng ký mượn phòng {roomStatus.Code} (#{req.Id}).");
    }

    public async Task<SoLuongChoDuyetDto> LaySoLuongChoDuyetAsync(int academicTermId, UserRole role, int? departmentScopeId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var changes = await csdl.ScheduleChangeRequests.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .ToListAsync();
        var slotIds = changes.Select(x => x.SourceSlotId).Distinct().ToList();
        var examSlotIds = (await csdl.ScheduleSlots.AsNoTracking()
            .Where(s => slotIds.Contains(s.Id) && s.IsExam)
            .Select(s => s.Id)
            .ToListAsync()).ToHashSet();
        var bookings = await csdl.RoomBookingRequests.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .ToListAsync();

        if (role is UserRole.Admin or UserRole.LanhDao)
        {
            static bool ReadyForTraining(ScheduleChangeRequest r) =>
                r.TrainingDeptStatus == ApprovalStepStatus.Pending &&
                r.SourceDeptStatus == ApprovalStepStatus.Approved &&
                r.TargetDeptStatus is ApprovalStepStatus.NotRequired or ApprovalStepStatus.Approved;

            int doiHoc = changes.Count(r => !examSlotIds.Contains(r.SourceSlotId) && ReadyForTraining(r));
            int doiThi = changes.Count(r => examSlotIds.Contains(r.SourceSlotId) && ReadyForTraining(r));
            int muonPhong = bookings.Count(b => b.TrainingStatus == ApprovalStepStatus.Pending && b.DeptStatus == ApprovalStepStatus.Approved);
            return new SoLuongChoDuyetDto(doiHoc, doiThi, muonPhong);
        }

        if (role == UserRole.Khoa && departmentScopeId.HasValue)
        {
            int deptId = departmentScopeId.Value;
            static bool PendingForDept(ScheduleChangeRequest r, int d) =>
                r.TrainingDeptStatus == ApprovalStepStatus.Pending &&
                ((r.SourceDepartmentId == d && r.SourceDeptStatus == ApprovalStepStatus.Pending) ||
                 (r.TargetDepartmentId == d && r.TargetDeptStatus == ApprovalStepStatus.Pending));

            int doiHoc = changes.Count(r => !examSlotIds.Contains(r.SourceSlotId) && PendingForDept(r, deptId));
            int doiThi = changes.Count(r => examSlotIds.Contains(r.SourceSlotId) && PendingForDept(r, deptId));
            int muonPhong = bookings.Count(b => b.DeptStatus == ApprovalStepStatus.Pending && b.TrainingStatus == ApprovalStepStatus.Pending && b.DepartmentId == deptId);
            return new SoLuongChoDuyetDto(doiHoc, doiThi, muonPhong);
        }

        return new SoLuongChoDuyetDto(0, 0, 0);
    }

    public async Task<KetQuaXuLy> KhoaDuyetMuonPhongAsync(int id, bool approved, string? rejectReason, string operatorName, int? departmentScopeId)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var roomId = await csdl.RoomBookingRequests.AsNoTracking().Where(r => r.Id == id).Select(r => (int?)r.RoomId).FirstOrDefaultAsync();
        if (!roomId.HasValue) return KetQuaXuLy.Loi("Không tìm thấy phiếu mượn phòng.");
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhongAsync(csdl, roomId.Value);
        var req = await csdl.RoomBookingRequests.FindAsync(id);
        if (req is null) return KetQuaXuLy.Loi("Không tìm thấy phiếu mượn phòng.");
        if (req.TrainingStatus != ApprovalStepStatus.Pending || req.DeptStatus != ApprovalStepStatus.Pending)
            return KetQuaXuLy.Loi("Phiếu mượn phòng đã kết thúc xử lý tại cấp này.");
        if (departmentScopeId.HasValue && req.DepartmentId != departmentScopeId.Value)
            return KetQuaXuLy.Loi("Khoa chỉ được duyệt phiếu mượn phòng của đơn vị mình.");

        if (approved)
        {
            var (check, _) = await KiemTraPhieuMuonPhongAsync(csdl, req);
            if (!check.ThanhCong) return check;
        }

        req.DeptStatus = approved ? ApprovalStepStatus.Approved : ApprovalStepStatus.Rejected;
        if (!approved)
        {
            req.TrainingStatus = ApprovalStepStatus.Rejected;
            req.RejectReason = rejectReason?.Trim() ?? "Khoa không đồng ý mượn phòng";
        }
        req.ApprovedByDeptName = operatorName;
        req.UpdatedAt = DateTime.UtcNow;
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok(approved ? "Khoa đã duyệt phiếu mượn phòng." : "Khoa đã từ chối phiếu mượn phòng.");
    }

    private static async Task<(KetQuaXuLy KetQua, string MaPhong)> KiemTraPhieuMuonPhongAsync(
        UngDungDbContext csdl, RoomBookingRequest req)
    {
        if (req.FromDate.Date < DateTime.Today)
            return (KetQuaXuLy.Loi("Phiếu mượn phòng đã quá ngày bắt đầu. Vui lòng từ chối phiếu và yêu cầu đăng ký lại."), "");

        var check = await KiemTraThamSoPhongTrongAsync(csdl, req.AcademicTermId, req.FromDate, req.ToDate, req.FromPeriod, req.ToPeriod);
        if (!check.ThanhCong) return (check, "");

        var rooms = await TimPhongTrongTheoToaNhaAsync(csdl, req.AcademicTermId, req.FromDate, req.ToDate,
            req.FromPeriod, req.ToPeriod, req.AttendeeCount, publishedOnly: true, excludeBookingId: req.Id);
        var room = rooms.FirstOrDefault(x => x.RoomId == req.RoomId);
        if (room is null) return (KetQuaXuLy.Loi("Không tìm thấy phòng học."), "");
        if (!room.ConTrong) return (KetQuaXuLy.Loi($"Phòng {room.Code} hiện không còn trống: {room.LyDoBan}."), "");
        if (!room.DuSucChua) return (KetQuaXuLy.Loi("Sức chứa phòng hiện không đủ số người đăng ký."), "");
        return (KetQuaXuLy.Ok(), room.Code);
    }

    public async Task<KetQuaXuLy> DaoTaoDuyetMuonPhongAsync(int id, bool approved, string? rejectReason, int operatorUserId, string operatorName)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var roomId = await csdl.RoomBookingRequests.AsNoTracking().Where(r => r.Id == id).Select(r => (int?)r.RoomId).FirstOrDefaultAsync();
        if (!roomId.HasValue) return KetQuaXuLy.Loi("Không tìm thấy phiếu mượn phòng.");
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhongAsync(csdl, roomId.Value);
        var req = await csdl.RoomBookingRequests.FindAsync(id);
        if (req is null) return KetQuaXuLy.Loi("Không tìm thấy phiếu mượn phòng.");
        if (req.TrainingStatus != ApprovalStepStatus.Pending)
            return KetQuaXuLy.Loi("Phiếu mượn phòng đã kết thúc xử lý.");

        if (!approved)
        {
            req.TrainingStatus = ApprovalStepStatus.Rejected;
            req.RejectReason = rejectReason?.Trim() ?? "Phòng QLĐT từ chối";
            req.ApprovedByTrainingName = operatorName;
            req.UpdatedAt = DateTime.UtcNow;
            await csdl.SaveChangesAsync();
            await tx.CommitAsync();
            return KetQuaXuLy.Ok("Phòng QLĐT đã từ chối phiếu mượn phòng.");
        }

        if (req.DeptStatus != ApprovalStepStatus.Approved)
            return KetQuaXuLy.Loi("Cần Khoa xác nhận đồng ý trước khi Phòng QLĐT phê duyệt mượn phòng.");

        await DieuChinhLich.KhoaNamCongBoAsync(csdl, req.AcademicTermId);
        var (check, roomCode) = await KiemTraPhieuMuonPhongAsync(csdl, req);
        if (!check.ThanhCong) return check;

        var closure = new RoomClosure
        {
            AcademicTermId = req.AcademicTermId,
            RoomId = req.RoomId,
            FromDate = req.FromDate.Date,
            ToDate = req.ToDate.Date,
            FromPeriod = req.FromPeriod,
            ToPeriod = req.ToPeriod,
            Reason = $"Mượn phòng (#{req.Id}): {req.Reason}"
        };
        csdl.RoomClosures.Add(closure);
        await csdl.SaveChangesAsync();

        req.RoomClosureId = closure.Id;
        req.TrainingStatus = ApprovalStepStatus.Approved;
        req.ApprovedByTrainingName = operatorName;
        req.UpdatedAt = DateTime.UtcNow;

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = req.AcademicTermId,
            EntityType = "YeuCauMuonPhong",
            EntityId = req.Id,
            ActionType = "DuyetMuonPhong2Cap",
            OldValueJson = "{}",
            NewValueJson = JsonSerializer.Serialize(new { req.RoomId, req.FromDate, req.ToDate, req.FromPeriod, req.ToPeriod, closure.Id }),
            Reason = req.Reason,
            PerformedByUserId = req.RequestedByUserId,
            PerformedByName = operatorName,
            ApprovedByUserId = operatorUserId,
            ApprovedByName = operatorName,
            Timestamp = DateTime.UtcNow
        });

        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = "Phiếu mượn phòng đã được phê duyệt",
            Message = $"Phòng {roomCode} đã được phê duyệt cho mượn từ {req.FromDate:dd/MM/yyyy} đến {req.ToDate:dd/MM/yyyy} (tiết {req.FromPeriod}–{req.ToPeriod}).",
            TargetUserId = req.RequestedByUserId,
            TargetClassGroupId = req.ClassGroupId,
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok($"Đã duyệt mượn phòng #{req.Id} và tự động khóa phòng trên hệ thống.");
    }

    private static Task KhoaPhongAsync(UngDungDbContext csdl, int roomId)
    {
        var resource = $"BaiTapLon:PhongHoc:{roomId}";
        return csdl.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51002, N'Phòng học đang được cập nhật.', 1;");
    }

    private static Task KhoaPhieuDoiLichAsync(UngDungDbContext csdl, int requestId)
    {
        var resource = $"BaiTapLon:YeuCauDoiLich:{requestId}";
        return csdl.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51005, N'Phiếu đổi lịch đang được xử lý.', 1;");
    }

    public async Task<KetQuaXuLy> XoaYeuCauMuonPhongAsync(int id, int userId, UserRole role)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var roomId = await csdl.RoomBookingRequests.AsNoTracking().Where(r => r.Id == id).Select(r => (int?)r.RoomId).FirstOrDefaultAsync();
        if (!roomId.HasValue) return KetQuaXuLy.Loi("Không tìm thấy phiếu mượn phòng.");
        await using var tx = await csdl.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await KhoaPhongAsync(csdl, roomId.Value);
        var req = await csdl.RoomBookingRequests.FindAsync(id);
        if (req is null) return KetQuaXuLy.Loi("Không tìm thấy phiếu mượn phòng.");
        if (req.TrainingStatus != ApprovalStepStatus.Pending)
            return KetQuaXuLy.Loi("Chỉ có thể hủy phiếu mượn phòng đang chờ xử lý (không xóa lịch sử phiếu đã duyệt hoặc đã từ chối).");
        if (role != UserRole.Admin && req.RequestedByUserId != userId)
            return KetQuaXuLy.Loi("Bạn chỉ có thể xóa phiếu do mình đăng ký.");

        csdl.RoomBookingRequests.Remove(req);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã xóa phiếu mượn phòng.");
    }
}
