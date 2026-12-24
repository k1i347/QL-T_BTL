using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ quản lý vòng đời thời khóa biểu: kiểm tra xung đột, sửa thủ công, trình duyệt, phê duyệt/công bố,
/// nhật ký lưu vết (BR12), thông báo và sao lưu/phục hồi SQL Server (.bak).
/// </summary>
public class DichVuQuyTrinhThoiKhoaBieu
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;
    private readonly DichVuXepLichTuDong _dichVuXepLich;
    private readonly BoKiemTraXungDotLich _boKiemTraXungDot;
    private readonly IConfiguration _cauHinhHeThong;

    public DichVuQuyTrinhThoiKhoaBieu(
        IDbContextFactory<UngDungDbContext> nhaMayDb,
        DichVuXepLichTuDong dichVuXepLich,
        BoKiemTraXungDotLich boKiemTraXungDot,
        IConfiguration cauHinhHeThong)
    {
        _nhaMayDb = nhaMayDb;
        _dichVuXepLich = dichVuXepLich;
        _boKiemTraXungDot = boKiemTraXungDot;
        _cauHinhHeThong = cauHinhHeThong;
    }

    public async Task<List<TimetableVersion>> LayDanhSachPhienBanAsync(int maNamHoc, bool chiLayDaCongBo = false)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var q = csdl.TimetableVersions
            .AsNoTracking()
            .Include(pb => pb.Slots)
            .Where(pb => pb.AcademicTermId == maNamHoc);
        if (chiLayDaCongBo)
            q = q.Where(pb => pb.Status == TimetableStatus.Published);

        return await q
            .OrderByDescending(pb => pb.Status == TimetableStatus.Published)
            .ThenByDescending(pb => pb.Id)
            .ToListAsync();
    }

    public async Task<TimetableVersion?> LayPhienBanDaCongBoAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.TimetableVersions
            .Include(pb => pb.Slots).ThenInclude(b => b.ClassGroup)
            .Include(pb => pb.Slots).ThenInclude(b => b.Subject)
            .Include(pb => pb.Slots).ThenInclude(b => b.Teacher)
            .Include(pb => pb.Slots).ThenInclude(b => b.Room)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);
    }

    public Task<BaoCaoXungDot> KiemTraPhienBanAsync(int maPhienBan)
        => KiemTraPhienBanNoiBoAsync(maPhienBan, null);

    private async Task<BaoCaoXungDot> KiemTraPhienBanNoiBoAsync(int maPhienBan, UngDungDbContext? existingDb)
    {
        UngDungDbContext csdl;
        bool dispose = false;
        if (existingDb is not null)
        {
            csdl = existingDb;
        }
        else
        {
            csdl = await _nhaMayDb.CreateDbContextAsync();
            dispose = true;
        }

        try
        {
            var phienBan = await csdl.TimetableVersions
                .Include(pb => pb.Slots)
                .FirstOrDefaultAsync(pb => pb.Id == maPhienBan);

            if (phienBan is null)
            {
                return new BaoCaoXungDot
                {
                    DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không tìm thấy phiên bản thời khóa biểu.") }
                };
            }

            var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(phienBan.AcademicTermId, phienBan.PlanId);
            var report = _boKiemTraXungDot.DanhGiaToanBoThoiKhoaBieu(phienBan.Slots, boiCanh, kiemTraDuTongSoTiet: true);
            var scheduledExams = phienBan.Slots.Where(x => x.IsExam && x.Status != SlotStatus.CancelledByEvent)
                .Select(x => x.TeachingAssignmentId).ToHashSet();
            foreach (var assignment in boiCanh.DanhSachPhanCong)
            {
                var subject = boiCanh.DanhMucMonHoc[assignment.SubjectId];
                if (subject.HasFinalExam && !scheduledExams.Contains(assignment.Id))
                    report.DanhSachXungDotCung.Add(new("BR-THI", $"{boiCanh.DanhMucLop[assignment.ClassGroupId].Code} · {subject.Name}: thiếu buổi thi."));
            }
            return report;
        }
        finally
        {
            if (dispose) await csdl.DisposeAsync();
        }
    }

    public async Task<BaoCaoXungDot> XemTruocSuaThuCongAsync(
        int maBuoiHoc,
        int tuanMoi,
        int thuMoi,
        int tietBatDauMoi,
        int maPhongMoi,
        int? expectedVersionId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var buoiHienTai = await csdl.ScheduleSlots.FirstOrDefaultAsync(b => b.Id == maBuoiHoc);
        if (buoiHienTai is null)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không tìm thấy tiết học.") } };
        if (buoiHienTai.Status == SlotStatus.CancelledByEvent)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không thể chỉnh sửa buổi học/thi đã bị hoãn.") } };
        if (expectedVersionId.HasValue && buoiHienTai.TimetableVersionId != expectedVersionId.Value)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Buổi học không thuộc phiên bản lịch đã chọn.") } };

        var phienBan = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstAsync(pb => pb.Id == buoiHienTai.TimetableVersionId);

        var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(phienBan.AcademicTermId, phienBan.PlanId);
        var buoiUngVien = new ScheduleSlot
        {
            Id = buoiHienTai.Id,
            TimetableVersionId = buoiHienTai.TimetableVersionId,
            TeachingAssignmentId = buoiHienTai.TeachingAssignmentId,
            ClassGroupId = buoiHienTai.ClassGroupId,
            SubjectId = buoiHienTai.SubjectId,
            TeacherId = buoiHienTai.TeacherId,
            RoomId = maPhongMoi,
            WeekNumber = tuanMoi,
            DayOfWeek = thuMoi,
            SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDauMoi, boiCanh.CauHinhLich.MorningPeriods),
            StartPeriod = tietBatDauMoi,
            PeriodCount = buoiHienTai.PeriodCount,
            IsExam = buoiHienTai.IsExam,
            IsMakeup = buoiHienTai.IsMakeup,
            Status = buoiHienTai.Status
        };

        return _boKiemTraXungDot.KiemTraMotBuoiHoc(buoiUngVien, phienBan.Slots, boiCanh, laLichHocBu: buoiHienTai.IsMakeup);
    }

    public async Task<KetQuaXuLy> LuuSuaThuCongAsync(
        int maBuoiHoc,
        int tuanMoi,
        int thuMoi,
        int tietBatDauMoi,
        int maPhongMoi,
        string lyDoDieuChinh,
        int maNguoiThucHien,
        int? expectedVersionId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);
        if (nguoiThucHien is null || nguoiThucHien.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Bạn không có quyền chỉnh sửa thời khóa biểu.");

        var verId = await csdl.ScheduleSlots.AsNoTracking()
            .Where(b => b.Id == maBuoiHoc)
            .Select(b => (int?)b.TimetableVersionId)
            .FirstOrDefaultAsync();
        if (!verId.HasValue) return KetQuaXuLy.Loi("Không tìm thấy tiết học cần chỉnh sửa.");
        if (expectedVersionId.HasValue && verId.Value != expectedVersionId.Value)
            return KetQuaXuLy.Loi("Buổi học không thuộc phiên bản lịch đã chọn.");

        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await DieuChinhLich.KhoaPhienBan(csdl, verId.Value);

        var buoiHoc = await csdl.ScheduleSlots
            .Include(b => b.Room)
            .Include(b => b.ClassGroup)
            .Include(b => b.Subject)
            .FirstOrDefaultAsync(b => b.Id == maBuoiHoc);

        if (buoiHoc is null) return KetQuaXuLy.Loi("Không tìm thấy tiết học cần chỉnh sửa.");

        var phienBan = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstAsync(pb => pb.Id == buoiHoc.TimetableVersionId);

        if (buoiHoc.IsLocked)
            return KetQuaXuLy.Loi("Buổi học/thi này đang bị khóa (🔒). Hãy mở khóa trước khi chỉnh sửa.");
        if (buoiHoc.Status == SlotStatus.CancelledByEvent)
            return KetQuaXuLy.Loi("Không thể chỉnh sửa buổi học/thi đã bị hoãn.");
        if (phienBan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ được sửa bản dự thảo hoặc bản trả lại; hãy mở bản điều chỉnh từ lịch đã công bố.");

        var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(phienBan.AcademicTermId, phienBan.PlanId);
        var buoiUngVien = buoiHoc.Copy();
        buoiUngVien.WeekNumber = tuanMoi;
        buoiUngVien.DayOfWeek = thuMoi;
        buoiUngVien.StartPeriod = tietBatDauMoi;
        buoiUngVien.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDauMoi, boiCanh.CauHinhLich.MorningPeriods);
        buoiUngVien.RoomId = maPhongMoi;
        var baoCaoThu = _boKiemTraXungDot.KiemTraMotBuoiHoc(buoiUngVien, phienBan.Slots, boiCanh, laLichHocBu: buoiHoc.IsMakeup);
        if (baoCaoThu.CoXungDotCung)
        {
            var chiTietLoi = string.Join(" | ", baoCaoThu.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
            return KetQuaXuLy.Loi("Không thể lưu do vi phạm ràng buộc cứng: " + chiTietLoi);
        }

        int soTietBuoiSang = boiCanh.CauHinhLich.MorningPeriods;

        var giaTriCuJson = JsonSerializer.Serialize(new
        {
            buoiHoc.WeekNumber,
            buoiHoc.DayOfWeek,
            buoiHoc.StartPeriod,
            buoiHoc.PeriodCount,
            buoiHoc.RoomId,
            MaPhong = buoiHoc.Room?.Code
        });

        var phongMoi = await csdl.Rooms.FindAsync(maPhongMoi);
        buoiHoc.WeekNumber = tuanMoi;
        buoiHoc.DayOfWeek = thuMoi;
        buoiHoc.StartPeriod = tietBatDauMoi;
        buoiHoc.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDauMoi, soTietBuoiSang);
        buoiHoc.RoomId = maPhongMoi;
        buoiHoc.SpecificDate = DieuChinhLich.Ngay(boiCanh.NamHoc, tuanMoi, thuMoi);
        buoiHoc.Revision++;
        if (phienBan.Status is TimetableStatus.Draft or TimetableStatus.Rejected)
        {
            phienBan.DigitalSignaturePath = null;
            phienBan.SignatureHash = null;
            phienBan.SignedAt = null;
            phienBan.SignedByName = null;
            phienBan.SignedByTitle = null;
        }

        var giaTriMoiJson = JsonSerializer.Serialize(new
        {
            buoiHoc.WeekNumber,
            buoiHoc.DayOfWeek,
            buoiHoc.StartPeriod,
            buoiHoc.PeriodCount,
            buoiHoc.RoomId,
            MaPhong = phongMoi?.Code
        });

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = buoiHoc.Id,
            ActionType = phienBan.Status == TimetableStatus.Published ? "ManualEditPublished" : "ManualEditDraft",
            OldValueJson = giaTriCuJson,
            NewValueJson = giaTriMoiJson,
            Reason = string.IsNullOrWhiteSpace(lyDoDieuChinh) ? "Điều chỉnh thủ công" : lyDoDieuChinh.Trim(),
            PerformedByUserId = nguoiThucHien.Id,
            PerformedByName = nguoiThucHien.FullName,
            ApprovedByUserId = phienBan.Status == TimetableStatus.Published ? nguoiThucHien.Id : null,
            ApprovedByName = phienBan.Status == TimetableStatus.Published ? nguoiThucHien.FullName : null,
            Timestamp = DateTime.UtcNow
        });

        if (phienBan.Status == TimetableStatus.Published)
        {
            var khungCu = CauHinhKhungGio.LayNhanKhoangTiet(buoiHoc.StartPeriod, buoiHoc.PeriodCount);
            var lichCu = $"Tuần {JsonDocument.Parse(giaTriCuJson).RootElement.GetProperty("WeekNumber").GetInt32()}, {HienThiNhanTiengViet.LayTenThu(JsonDocument.Parse(giaTriCuJson).RootElement.GetProperty("DayOfWeek").GetInt32())}, phòng {JsonDocument.Parse(giaTriCuJson).RootElement.GetProperty("MaPhong").GetString()}";
            var noiDungChiTiet = $"Môn {buoiHoc.Subject?.Name} (lớp {buoiHoc.ClassGroup?.Code}) đổi từ [{lichCu}] sang [Tuần {tuanMoi}, {HienThiNhanTiengViet.LayTenThu(thuMoi)}, {CauHinhKhungGio.LayNhanKhoangTiet(tietBatDauMoi, buoiHoc.PeriodCount)}, phòng {phongMoi?.Code}]. Lý do: {lyDoDieuChinh}.";

            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = $"Điều chỉnh lịch học lớp {buoiHoc.ClassGroup?.Code}",
                Message = noiDungChiTiet,
                TargetClassGroupId = buoiHoc.ClassGroupId,
                RequiresConfirmation = true,
                CreatedAt = DateTime.UtcNow
            });

            var targetTeacherIds = new HashSet<int> { buoiHoc.TeacherId };
            if (buoiHoc.IsExam && buoiHoc.SecondProctorId.HasValue)
                targetTeacherIds.Add(buoiHoc.SecondProctorId.Value);
            var tkGvs = await csdl.Users.AsNoTracking()
                .Where(u => u.IsActive && u.TeacherId.HasValue && targetTeacherIds.Contains(u.TeacherId.Value))
                .ToListAsync();
            foreach (var tkGv in tkGvs)
            {
                csdl.SystemNotifications.Add(new SystemNotification
                {
                    Title = $"Điều chỉnh lịch {(buoiHoc.IsExam ? "coi thi" : "giảng dạy")}: {buoiHoc.Subject?.ShortCode} ({buoiHoc.ClassGroup?.Code})",
                    Message = noiDungChiTiet,
                    TargetUserId = tkGv.Id,
                    RequiresConfirmation = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã cập nhật tiết học và ghi nhận lịch sử điều chỉnh.");
    }

    public async Task<KetQuaXuLy> XacNhanThucHienBuoiAsync(
        int slotId,
        SlotExecutionStatus status,
        string? note,
        int userId,
        UserRole role,
        int? teacherId,
        int? deptId,
        DateTime? thoiDiemHienTai = null)
    {
        if (!Enum.IsDefined(status))
            return KetQuaXuLy.Loi("Trạng thái thực hiện không hợp lệ.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var slot = await csdl.ScheduleSlots
            .Include(s => s.TimetableVersion).ThenInclude(v => v!.AcademicTerm)
            .Include(s => s.Subject)
            .Include(s => s.Teacher)
            .FirstOrDefaultAsync(s => s.Id == slotId);
        if (slot is null) return KetQuaXuLy.Loi("Không tìm thấy buổi học.");
        if (slot.TimetableVersion?.Status != TimetableStatus.Published)
            return KetQuaXuLy.Loi("Chỉ được xác nhận thực hiện giảng dạy trên thời khóa biểu đã công bố.");

        if (role == UserRole.GiaoVien && (!teacherId.HasValue || !BoKiemTraXungDotLich.BuoiThuocGiaoVien(slot, teacherId.Value)))
            return KetQuaXuLy.Loi("Giảng viên chỉ được xác nhận buổi học/thi mình phụ trách.");
        if (role == UserRole.Khoa && (!deptId.HasValue ||
            (slot.Subject?.DepartmentId != deptId.Value && slot.Teacher?.DepartmentId != deptId.Value)))
            return KetQuaXuLy.Loi("Khoa chỉ được xác nhận buổi học thuộc đơn vị mình.");

        // gv3 / K03: Chặn xác nhận hoàn thành trên ca hoãn, ca tương lai hoặc "Dạy bù" trên ca thường.
        if (status is SlotExecutionStatus.DaDay or SlotExecutionStatus.DayBu)
        {
            if (slot.Status == SlotStatus.CancelledByEvent)
                return KetQuaXuLy.Loi("Buổi học/thi đã bị hoãn, không thể xác nhận hoàn thành.");
            if (status == SlotExecutionStatus.DayBu && !slot.IsMakeup)
                return KetQuaXuLy.Loi("Chỉ được chọn trạng thái 'Dạy bù' cho buổi học bù.");

            var term = slot.TimetableVersion.AcademicTerm;
            if (term is not null)
            {
                var cfg = await csdl.ScheduleConfigs.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.AcademicTermId == term.Id);
                int morningPeriods = cfg?.MorningPeriods ?? 4;
                var ngayBuoi = (slot.SpecificDate ?? HienThiNhanTiengViet.TinhNgayTuTuanVaThu(term.StartDate, slot.WeekNumber, slot.DayOfWeek)).Date;
                var (_, endTime, _) = CauHinhKhungGio.LayKhoangGioBuoi(slot.StartPeriod, slot.PeriodCount, morningPeriods);
                var thoiDiemKetThuc = ngayBuoi + endTime;
                var now = thoiDiemHienTai ?? DateTime.Now;
                if (now < thoiDiemKetThuc)
                    return KetQuaXuLy.Loi($"Chỉ được xác nhận '{status.ToLabel()}' sau khi ca kết thúc lúc {thoiDiemKetThuc:HH:mm dd/MM/yyyy}.");
            }
        }

        var oldStatus = slot.ExecutionStatus;
        var performedByName = await csdl.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? "";

        slot.ExecutionStatus = status;
        slot.ExecutedAt = status == SlotExecutionStatus.ChuaDay ? null : (thoiDiemHienTai ?? DateTime.Now);
        slot.ExecutionNote = note?.Trim() ?? "";

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = slot.TimetableVersion.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = slot.Id,
            ActionType = "SlotExecutionUpdate",
            OldValueJson = JsonSerializer.Serialize(new { ExecutionStatus = oldStatus.ToString() }),
            NewValueJson = JsonSerializer.Serialize(new { ExecutionStatus = status.ToString(), slot.ExecutionNote }),
            Reason = string.IsNullOrWhiteSpace(slot.ExecutionNote) ? $"Cập nhật thực hiện: {status.ToLabel()}" : slot.ExecutionNote,
            PerformedByUserId = userId,
            PerformedByName = performedByName,
            Timestamp = DateTime.UtcNow
        });
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã cập nhật trạng thái thực hiện: {status.ToLabel()}.");
    }

    private static async Task<(bool HopLe, TimetablePlan? Plan, string ThongBaoLoi)> KiemTraDotLienKetChoTrinhHoacDuyetAsync(
        UngDungDbContext csdl, TimetableVersion phienBan)
    {
        if (!phienBan.PlanId.HasValue)
            return (true, null, "");

        await DichVuTienTrinhVaKhaThi.KhoaDotAsync(csdl, phienBan.PlanId.Value);
        var plan = await csdl.TimetablePlans.FirstOrDefaultAsync(p => p.Id == phienBan.PlanId.Value);
        if (plan is null || plan.AcademicTermId != phienBan.AcademicTermId)
            return (false, null, "Đợt xếp lịch liên kết không tồn tại hoặc không cùng năm học.");
        if (!plan.IsTeacherAssignmentLocked)
            return (false, null, "Phân công giảng viên của đợt đang mở khóa. Hãy khóa phân công trước khi trình/công bố.");

        if (!phienBan.ParentVersionId.HasValue)
        {
            if (plan.TimetableVersionId != phienBan.Id)
                return (false, null, "Phiên bản không còn là phương án hiện hành được gắn với đợt.");
            if (plan.CurrentStep is not (WorkflowStep.XepThuCong or WorkflowStep.HieuChinhCongBo))
                return (false, null, "Chỉ được trình/công bố phương án của đợt khi đợt đang ở Bước 6 hoặc Bước 7.");
            return (true, plan, "");
        }

        if (plan.CurrentStep != WorkflowStep.HieuChinhCongBo)
            return (false, null, "Bản điều chỉnh từ lịch đã công bố chỉ hợp lệ khi đợt đang ở Bước 7.");
        if (plan.TimetableVersionId != phienBan.Id && plan.TimetableVersionId != phienBan.ParentVersionId)
            return (false, null, "Đợt xếp lịch đã chuyển sang phiên bản khác. Hãy mở bản điều chỉnh mới từ lịch hiện hành.");
        return (true, plan, "");
    }

    public async Task<KetQuaXuLy> TrinhPheDuyetAsync(int maPhienBan, int maNguoiThucHien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await DieuChinhLich.KhoaPhienBan(csdl, maPhienBan);
        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);
        if (nguoiThucHien is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiThucHien.Role))
            return KetQuaXuLy.Loi("Chỉ Quản trị viên hoặc Lãnh đạo Phòng QLĐT mới có thể trình duyệt.");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phương án thời khóa biểu.");
        if (phienBan.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return KetQuaXuLy.Loi("Chỉ được trình phiên bản dự thảo hoặc được trả lại.");
        if (phienBan.PlanId.HasValue)
        {
            var planCheck = await KiemTraDotLienKetChoTrinhHoacDuyetAsync(csdl, phienBan);
            if (!planCheck.HopLe)
                return KetQuaXuLy.Loi(planCheck.ThongBaoLoi);
        }

        var baoCao = await KiemTraPhienBanNoiBoAsync(maPhienBan, csdl);
        if (baoCao.CoXungDotCung)
        {
            var chiTietLoi = string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
            return KetQuaXuLy.Loi("Phương án còn xung đột ràng buộc cứng, không thể trình duyệt: " + chiTietLoi);
        }

        var trangThaiCu = phienBan.Status.ToLabel();
        phienBan.Status = TimetableStatus.PendingApproval;

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "SubmitForApproval",
            OldValueJson = JsonSerializer.Serialize(new { TrangThai = trangThaiCu }),
            NewValueJson = JsonSerializer.Serialize(new { TrangThai = phienBan.Status.ToLabel() }),
            Reason = "Trình phê duyệt thời khóa biểu",
            PerformedByUserId = nguoiThucHien.Id,
            PerformedByName = nguoiThucHien.FullName,
            Timestamp = DateTime.UtcNow
        });

        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = "Có thời khóa biểu mới chờ ký duyệt",
            Message = $"Phương án '{phienBan.Name}' đã được {nguoiThucHien.FullName} trình Lãnh đạo Phòng QLĐT xem xét ký duyệt và công bố.",
            TargetRole = UserRole.LanhDao,
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã trình phương án thời khóa biểu chờ phê duyệt.");
    }

    public async Task<KetQuaXuLy> PheDuyetVaCongBoAsync(
        int maPhienBan,
        int maNguoiPheDuyet,
        byte[]? duLieuAnhChuKyPng = null,
        string? hoTenNguoiKy = null,
        string? chucDanhNguoiKy = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var termId = await csdl.TimetableVersions.AsNoTracking().Where(v => v.Id == maPhienBan).Select(v => (int?)v.AcademicTermId).FirstOrDefaultAsync();
        if (!termId.HasValue) return KetQuaXuLy.Loi("Không tìm thấy phương án thời khóa biểu.");
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await DieuChinhLich.KhoaNamCongBoAsync(csdl, termId.Value);
        await DieuChinhLich.KhoaPhienBan(csdl,maPhienBan);
        var nguoiPheDuyet = await csdl.Users.FindAsync(maNguoiPheDuyet);
        if (nguoiPheDuyet is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiPheDuyet.Role))
            return KetQuaXuLy.Loi("Từ chối thao tác: Chỉ Lãnh đạo Phòng QLĐT hoặc Quản trị viên mới có thẩm quyền phê duyệt & công bố lịch (BR11).");

        if (duLieuAnhChuKyPng is not null && !KiemTraDinhDangPngHopLe(duLieuAnhChuKyPng))
            return KetQuaXuLy.Loi("Tệp chữ ký phải là hình ảnh định dạng PNG hợp lệ (tối đa 2 MB).");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phương án thời khóa biểu.");

        if (phienBan.Status != TimetableStatus.PendingApproval)
            return KetQuaXuLy.Loi("Chỉ được phê duyệt phiên bản đang Chờ duyệt.");
        if (phienBan.ParentVersionId.HasValue &&
            !await csdl.TimetableVersions.AnyAsync(x => x.Id == phienBan.ParentVersionId && x.Status == TimetableStatus.Published))
            return KetQuaXuLy.Loi("Bản chính thức đã thay đổi. Hãy mở bản điều chỉnh mới.");
        await csdl.Entry(phienBan).Collection(v => v.Slots).LoadAsync();
        var baoCao = await KiemTraPhienBanNoiBoAsync(maPhienBan, csdl);
        if (baoCao.CoXungDotCung)
        {
            var chiTietLoi = string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
            return KetQuaXuLy.Loi("Từ chối công bố do phát hiện xung đột ràng buộc cứng: " + chiTietLoi);
        }
        TimetablePlan? linkedPlanByVersion = null;
        if (phienBan.PlanId.HasValue)
        {
            var planCheck = await KiemTraDotLienKetChoTrinhHoacDuyetAsync(csdl, phienBan);
            if (!planCheck.HopLe)
                return KetQuaXuLy.Loi(planCheck.ThongBaoLoi);
            linkedPlanByVersion = planCheck.Plan;
        }

        var cacBanCongBoCu = await csdl.TimetableVersions
            .Where(pb => pb.AcademicTermId == phienBan.AcademicTermId && pb.Status == TimetableStatus.Published && pb.Id != phienBan.Id)
            .ToListAsync();

        foreach (var banCu in cacBanCongBoCu)
            banCu.Status = TimetableStatus.Archived;
        var archivedIds = cacBanCongBoCu.Select(v => v.Id).ToList();
        var linkedPlans = await csdl.TimetablePlans.Where(p => p.TimetableVersionId.HasValue && archivedIds.Contains(p.TimetableVersionId.Value)).ToListAsync();
        foreach (var linkedPlan in linkedPlans)
        {
            linkedPlan.TimetableVersionId = phienBan.Id;
            linkedPlan.UpdatedAt = DateTime.UtcNow;
        }
        if (linkedPlanByVersion is not null)
        {
            linkedPlanByVersion.TimetableVersionId = phienBan.Id;
            linkedPlanByVersion.UpdatedAt = DateTime.UtcNow;
            if (linkedPlanByVersion.CurrentStep == WorkflowStep.XepThuCong)
            {
                var buocCu = linkedPlanByVersion.CurrentStep;
                linkedPlanByVersion.CurrentStep = WorkflowStep.HieuChinhCongBo;
                csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
                {
                    AcademicTermId = phienBan.AcademicTermId,
                    EntityType = nameof(TimetablePlan),
                    EntityId = linkedPlanByVersion.Id,
                    ActionType = "WorkflowStep",
                    OldValueJson = JsonSerializer.Serialize(buocCu),
                    NewValueJson = JsonSerializer.Serialize(WorkflowStep.HieuChinhCongBo),
                    Reason = "Tự động chuyển Bước 7 khi phê duyệt & công bố lịch",
                    PerformedByUserId = nguoiPheDuyet.Id,
                    PerformedByName = nguoiPheDuyet.FullName,
                    ApprovedByUserId = nguoiPheDuyet.Id,
                    ApprovedByName = nguoiPheDuyet.FullName,
                    Timestamp = DateTime.UtcNow
                });
            }
        }

        var trangThaiTruoc = phienBan.Status.ToLabel();
        phienBan.Status = TimetableStatus.Published;
        phienBan.ApprovedByUserId = nguoiPheDuyet.Id;
        phienBan.ApprovedAt = DateTime.UtcNow;

        string? pendingFilePath = null;
        if (duLieuAnhChuKyPng is not null)
            pendingFilePath = GanThongTinKySoChoPhienBan(phienBan, duLieuAnhChuKyPng, hoTenNguoiKy ?? nguoiPheDuyet.FullName, chucDanhNguoiKy);
        else if (!string.IsNullOrWhiteSpace(phienBan.DigitalSignaturePath) && phienBan.SignedAt.HasValue)
        {
            var sigFile = Path.Combine(TimThuMucWwwroot(), "uploads", "signatures", Path.GetFileName(phienBan.DigitalSignaturePath));
            if (File.Exists(sigFile))
            {
                var sigBytes = await File.ReadAllBytesAsync(sigFile);
                var sigImgHash = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(sigBytes));
                phienBan.SignatureHash = TinhMaBamChuKy(phienBan, phienBan.SignedByName ?? "", phienBan.SignedAt.Value, sigImgHash);
            }
            else
            {
                phienBan.DigitalSignaturePath = null;
                phienBan.SignatureHash = null;
                phienBan.SignedAt = null;
                phienBan.SignedByName = null;
                phienBan.SignedByTitle = null;
            }
        }

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "ApproveAndPublish",
            OldValueJson = JsonSerializer.Serialize(new { TrangThai = trangThaiTruoc }),
            NewValueJson = JsonSerializer.Serialize(new
            {
                TrangThai = TimetableStatus.Published.ToLabel(),
                phienBan.Name,
                phienBan.SignedByName,
                phienBan.SignedByTitle,
                phienBan.DigitalSignaturePath,
                phienBan.SignatureHash
            }),
            Reason = duLieuAnhChuKyPng is not null
                ? $"Ký số điện tử ({phienBan.SignedByName}) và công bố thời khóa biểu chính thức"
                : "Phê duyệt và công bố thời khóa biểu chính thức",
            PerformedByUserId = nguoiPheDuyet.Id,
            PerformedByName = nguoiPheDuyet.FullName,
            ApprovedByUserId = nguoiPheDuyet.Id,
            ApprovedByName = nguoiPheDuyet.FullName,
            Timestamp = DateTime.UtcNow
        });

        var namHoc = await csdl.AcademicTerms.FindAsync(phienBan.AcademicTermId);
        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = "Công bố Lịch giảng dạy Năm học chính thức",
            Message = $"Phiên bản '{phienBan.Name}' ({namHoc?.AcademicYear} - {namHoc?.Name}) đã được ký duyệt và công bố bởi {phienBan.SignedByName ?? nguoiPheDuyet.FullName}.",
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        if (pendingFilePath is not null && duLieuAnhChuKyPng is not null)
            await File.WriteAllBytesAsync(pendingFilePath, duLieuAnhChuKyPng);
        return KetQuaXuLy.Ok(duLieuAnhChuKyPng is not null
            ? $"Đã ký số và công bố '{phienBan.Name}' thành công (Mã xác thực: {phienBan.SignatureHash?[..12]}...)."
            : $"Đã phê duyệt và công bố '{phienBan.Name}' thành công.");
    }

    public async Task<KetQuaXuLy> CapNhatChuKySoAsync(
        int maPhienBan,
        int maNguoiKy,
        byte[] duLieuAnhChuKyPng,
        string? hoTenNguoiKy,
        string? chucDanhNguoiKy)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await DieuChinhLich.KhoaPhienBan(csdl, maPhienBan);

        var nguoiKy = await csdl.Users.FindAsync(maNguoiKy);
        if (nguoiKy is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiKy.Role))
            return KetQuaXuLy.Loi("Chỉ Lãnh đạo Phòng QLĐT hoặc Quản trị viên mới có quyền ký số thời khóa biểu.");

        if (!KiemTraDinhDangPngHopLe(duLieuAnhChuKyPng))
            return KetQuaXuLy.Loi("Tệp chữ ký bắt buộc phải là hình ảnh định dạng PNG hợp lệ (IHDR/IEND, tối đa 4096×4096, <= 2 MB).");

        var phienBan = await csdl.TimetableVersions.Include(v => v.Slots).FirstOrDefaultAsync(v => v.Id == maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản thời khóa biểu.");
        if (phienBan.Status is not (TimetableStatus.PendingApproval or TimetableStatus.Published))
            return KetQuaXuLy.Loi("Chỉ được ký số phiên bản đang Chờ duyệt hoặc Đã công bố.");

        var duongDanCu = phienBan.DigitalSignaturePath;
        var maBamCu = phienBan.SignatureHash;

        var filePath = GanThongTinKySoChoPhienBan(phienBan, duLieuAnhChuKyPng, hoTenNguoiKy ?? nguoiKy.FullName, chucDanhNguoiKy);

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "DigitalSignPublished",
            OldValueJson = JsonSerializer.Serialize(new { DuongDanCu = duongDanCu, MaBamCu = maBamCu }),
            NewValueJson = JsonSerializer.Serialize(new
            {
                phienBan.DigitalSignaturePath,
                phienBan.SignedByName,
                phienBan.SignedByTitle,
                phienBan.SignatureHash
            }),
            Reason = $"Ký số điện tử bằng mẫu chữ ký PNG ({phienBan.SignedByName})",
            PerformedByUserId = nguoiKy.Id,
            PerformedByName = nguoiKy.FullName,
            ApprovedByUserId = nguoiKy.Id,
            ApprovedByName = nguoiKy.FullName,
            Timestamp = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        await File.WriteAllBytesAsync(filePath, duLieuAnhChuKyPng);
        return KetQuaXuLy.Ok($"Đã gắn chữ ký số PNG cho '{phienBan.Name}' (Mã: {phienBan.SignatureHash?[..12]}...).");
    }

    public static bool KiemTraDinhDangPngHopLe(byte[]? duLieu)
    {
        if (duLieu is null || duLieu.Length < 45 || duLieu.Length > 2 * 1024 * 1024)
            return false;
        if (duLieu[0] != 0x89 || duLieu[1] != 0x50 || duLieu[2] != 0x4E || duLieu[3] != 0x47 ||
            duLieu[4] != 0x0D || duLieu[5] != 0x0A || duLieu[6] != 0x1A || duLieu[7] != 0x0A)
            return false;

        bool coIhdr = false, coIend = false;
        int offset = 8;
        while (offset + 12 <= duLieu.Length)
        {
            uint chunkLen = ((uint)duLieu[offset] << 24) | ((uint)duLieu[offset + 1] << 16) |
                            ((uint)duLieu[offset + 2] << 8) | duLieu[offset + 3];
            string chunkType = Encoding.ASCII.GetString(duLieu, offset + 4, 4);
            long nextOffset = (long)offset + 12 + chunkLen;
            if (nextOffset > duLieu.Length) return false;

            if (offset == 8)
            {
                if (chunkType != "IHDR" || chunkLen != 13) return false;
                uint w = ((uint)duLieu[offset + 8] << 24) | ((uint)duLieu[offset + 9] << 16) |
                         ((uint)duLieu[offset + 10] << 8) | duLieu[offset + 11];
                uint h = ((uint)duLieu[offset + 12] << 24) | ((uint)duLieu[offset + 13] << 16) |
                         ((uint)duLieu[offset + 14] << 8) | duLieu[offset + 15];
                if (w == 0 || h == 0 || w > 4096 || h > 4096) return false;
                coIhdr = true;
            }
            if (chunkType == "IEND")
            {
                coIend = (chunkLen == 0);
                break;
            }
            offset = (int)nextOffset;
        }
        return coIhdr && coIend;
    }

    internal static string TinhBamNoiDungBuoiHoc(IEnumerable<ScheduleSlot> slots)
    {
        var canonical = string.Join("\n", slots
            .OrderBy(s => s.WeekNumber)
            .ThenBy(s => s.DayOfWeek)
            .ThenBy(s => s.StartPeriod)
            .ThenBy(s => s.ClassGroupId)
            .ThenBy(s => s.SubjectId)
            .ThenBy(s => s.RoomId)
            .ThenBy(s => s.TeacherId)
            .ThenBy(s => s.SecondProctorId ?? 0)
            .ThenBy(s => s.IsExam ? 1 : 0)
            .ThenBy(s => (int)s.Status)
            .Select(s => $"{s.WeekNumber}|{s.DayOfWeek}|{s.StartPeriod}|{s.PeriodCount}|{s.ClassGroupId}|{s.SubjectId}|{s.TeacherId}|{s.SecondProctorId ?? 0}|{s.RoomId}|{(s.IsExam ? 1 : 0)}|{(s.IsMakeup ? 1 : 0)}|{(int)s.Status}"));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    internal static string TinhMaBamChuKy(TimetableVersion phienBan, string tenChuan, DateTime thoiGianKy, string bamAnhBase64)
    {
        var bamNoiDung = TinhBamNoiDungBuoiHoc(phienBan.Slots);
        var thoiGianChuan = DateTime.SpecifyKind(thoiGianKy, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        var chuoiXacThuc = $"{phienBan.Id}|{phienBan.Name}|{tenChuan}|{thoiGianChuan}|{bamAnhBase64}|{bamNoiDung}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chuoiXacThuc))).ToLowerInvariant();
    }

    public async Task<(bool HopLe, string ChiTiet)> KiemTraToanVenChuKyAsync(int maPhienBan)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var pb = await csdl.TimetableVersions.AsNoTracking().Include(v => v.Slots).FirstOrDefaultAsync(v => v.Id == maPhienBan);
        if (pb is null) return (false, "Không tìm thấy phiên bản.");
        if (string.IsNullOrWhiteSpace(pb.DigitalSignaturePath) || string.IsNullOrWhiteSpace(pb.SignatureHash) || !pb.SignedAt.HasValue)
            return (false, "Phiên bản chưa được ký số.");

        var fileName = Path.GetFileName(pb.DigitalSignaturePath);
        var fullPath = Path.Combine(TimThuMucWwwroot(), "uploads", "signatures", fileName);
        if (!File.Exists(fullPath)) return (false, "Không tìm thấy tệp ảnh chữ ký gốc.");
        var bytes = await File.ReadAllBytesAsync(fullPath);
        var bamAnh = Convert.ToBase64String(SHA256.HashData(bytes));
        var expected = TinhMaBamChuKy(pb, pb.SignedByName ?? "", pb.SignedAt.Value, bamAnh);
        bool ok = string.Equals(expected, pb.SignatureHash, StringComparison.OrdinalIgnoreCase);
        return (ok, ok ? "Chữ ký số và nội dung buổi học khớp toàn vẹn." : "Cảnh báo: nội dung buổi học hoặc ảnh chữ ký đã bị thay đổi sau khi ký!");
    }

    internal static string TimThuMucWwwroot()
    {
        var thuMucWeb = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        if (Directory.Exists(thuMucWeb)) return thuMucWeb;
        var thuMucGocDuAn = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot"));
        return Directory.Exists(thuMucGocDuAn) ? thuMucGocDuAn : Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }

    private static string GanThongTinKySoChoPhienBan(
        TimetableVersion phienBan,
        byte[] duLieuAnhChuKyPng,
        string hoTenNguoiKy,
        string? chucDanhNguoiKy)
    {
        var thuMucChuKy = Path.Combine(TimThuMucWwwroot(), "uploads", "signatures");
        Directory.CreateDirectory(thuMucChuKy);

        var tenTep = $"chuky_v{phienBan.Id}_{DateTime.UtcNow:yyyyMMddHHmmssfff}.png";
        var duongDanVatLy = Path.Combine(thuMucChuKy, tenTep);

        var thoiGianKy = DateTime.UtcNow;
        var tenChuan = string.IsNullOrWhiteSpace(hoTenNguoiKy) ? "Trưởng Phòng QLĐT" : hoTenNguoiKy.Trim();
        var chucDanhChuan = string.IsNullOrWhiteSpace(chucDanhNguoiKy) ? "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT" : chucDanhNguoiKy.Trim();

        var bamAnhBase64 = Convert.ToBase64String(SHA256.HashData(duLieuAnhChuKyPng));
        var maBamHex = TinhMaBamChuKy(phienBan, tenChuan, thoiGianKy, bamAnhBase64);

        phienBan.DigitalSignaturePath = $"/uploads/signatures/{tenTep}";
        phienBan.SignedByName = tenChuan;
        phienBan.SignedByTitle = chucDanhChuan;
        phienBan.SignedAt = thoiGianKy;
        phienBan.SignatureHash = maBamHex;
        return duongDanVatLy;
    }

    public async Task<KetQuaXuLy> TuChoiPhienBanAsync(int maPhienBan, int maNguoiPheDuyet, string lyDoTuChoi)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await DieuChinhLich.KhoaPhienBan(csdl, maPhienBan);

        var nguoiPheDuyet = await csdl.Users.FindAsync(maNguoiPheDuyet);
        if (nguoiPheDuyet is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiPheDuyet.Role))
            return KetQuaXuLy.Loi("Bạn không có quyền từ chối phương án.");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phương án.");
        if (phienBan.Status != TimetableStatus.PendingApproval)
            return KetQuaXuLy.Loi("Chỉ được trả lại phương án đang chờ duyệt.");

        var trangThaiTruoc = phienBan.Status.ToLabel();
        phienBan.Status = TimetableStatus.Rejected;
        phienBan.DigitalSignaturePath = null;
        phienBan.SignatureHash = null;
        phienBan.SignedAt = null;
        phienBan.SignedByName = null;
        phienBan.SignedByTitle = null;
        var lyDo = string.IsNullOrWhiteSpace(lyDoTuChoi) ? "Yêu cầu chỉnh sửa lại" : lyDoTuChoi.Trim();

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "RejectVersion",
            OldValueJson = JsonSerializer.Serialize(new { TrangThai = trangThaiTruoc }),
            NewValueJson = JsonSerializer.Serialize(new { TrangThai = TimetableStatus.Rejected.ToLabel() }),
            Reason = lyDo,
            PerformedByUserId = nguoiPheDuyet.Id,
            PerformedByName = nguoiPheDuyet.FullName,
            ApprovedByUserId = nguoiPheDuyet.Id,
            ApprovedByName = nguoiPheDuyet.FullName,
            Timestamp = DateTime.UtcNow
        });

        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = "Phương án TKB bị trả lại để chỉnh sửa",
            Message = $"Phương án '{phienBan.Name}' đã bị {nguoiPheDuyet.FullName} trả lại. Lý do: {lyDo}.",
            TargetRole = UserRole.Admin,
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã trả lại phương án và ghi nhận lý do.");
    }

    public async Task<List<ScheduleAuditLog>> LayNhatKyLuuVetAsync(int? maNamHoc = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var truyVan = csdl.ScheduleAuditLogs.AsQueryable();
        if (maNamHoc.HasValue)
            truyVan = truyVan.Where(log => log.AcademicTermId == maNamHoc.Value || log.AcademicTermId == null);

        return await truyVan.OrderByDescending(log => log.Timestamp).ThenByDescending(log=>log.Id).ToListAsync();
    }

    private static async Task<IQueryable<SystemNotification>> XayDungTruyVanThongBaoAsync(UngDungDbContext csdl, AppUser? nguoiDung)
    {
        var truyVan = csdl.SystemNotifications.AsNoTracking().AsQueryable();
        if (nguoiDung is not null && nguoiDung.Role != UserRole.Admin)
        {
            int uid = nguoiDung.Id;
            var role = nguoiDung.Role;
            HashSet<int>? classIds = nguoiDung.ClassGroupId.HasValue
                ? await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, nguoiDung.ClassGroupId.Value)
                : null;
            truyVan = truyVan.Where(tb =>
                (tb.TargetUserId == null && tb.TargetRole == null && tb.TargetClassGroupId == null) ||
                tb.TargetUserId == uid ||
                tb.TargetRole == role ||
                (classIds != null && tb.TargetClassGroupId.HasValue && classIds.Contains(tb.TargetClassGroupId.Value)));
        }
        return truyVan;
    }

    public async Task<List<SystemNotification>> LayThongBaoChoNguoiDungAsync(AppUser? nguoiDung, bool chiChuaDoc = false)
    {
        var paged = await LayThongBaoPhanTrangAsync(nguoiDung, chiChuaDoc, page: 1, pageSize: 50);
        return paged.Items;
    }

    public async Task<ThongBaoPhanTrangDto> LayThongBaoPhanTrangAsync(AppUser? nguoiDung, bool chiChuaDoc = false, int page = 1, int pageSize = 30)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        int safePage = Math.Max(1, page);
        int safeSize = Math.Clamp(pageSize, 1, 200);
        var truyVan = await XayDungTruyVanThongBaoAsync(csdl, nguoiDung);

        if (nguoiDung is null)
        {
            int total = await truyVan.CountAsync();
            var items = await truyVan.OrderByDescending(tb => tb.CreatedAt).ThenByDescending(tb => tb.Id)
                .Skip((safePage - 1) * safeSize).Take(safeSize).ToListAsync();
            return new ThongBaoPhanTrangDto { Items = items, TotalCount = total, UnreadCount = total, Page = safePage, PageSize = safeSize };
        }

        int currentUserId = nguoiDung.Id;
        var baseQuery =
            from tb in truyVan
            join st in csdl.NotificationReadStates.AsNoTracking().Where(r => r.UserId == currentUserId)
                on tb.Id equals st.NotificationId into stGroup
            from state in stGroup.DefaultIfEmpty()
            select new
            {
                Notification = tb,
                DaDoc = state != null,
                DaXacNhan = state != null && state.IsConfirmed
            };

        int unreadCount = await baseQuery.CountAsync(x => !x.DaDoc);
        var filtered = chiChuaDoc ? baseQuery.Where(x => !x.DaDoc) : baseQuery;
        int totalCount = await filtered.CountAsync();

        var danhSach = await filtered
            .OrderByDescending(x => x.Notification.CreatedAt)
            .ThenByDescending(x => x.Notification.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync();

        foreach (var item in danhSach)
        {
            item.Notification.IsRead = item.DaDoc;
            item.Notification.IsConfirmedByCurrentUser = item.DaXacNhan;
        }
        return new ThongBaoPhanTrangDto
        {
            Items = danhSach.Select(x => x.Notification).ToList(),
            TotalCount = totalCount,
            UnreadCount = unreadCount,
            Page = safePage,
            PageSize = safeSize
        };
    }

    public async Task<int> DanhDauTatCaDaDocAsync(AppUser nguoiDung)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var truyVan = await XayDungTruyVanThongBaoAsync(csdl, nguoiDung);
        var ids = await truyVan.Select(t => t.Id).ToListAsync();
        var alreadyRead = await csdl.NotificationReadStates
            .Where(r => r.UserId == nguoiDung.Id)
            .Select(r => r.NotificationId)
            .ToListAsync();
        var toAdd = ids.Except(alreadyRead).ToList();
        var now = DateTime.UtcNow;
        foreach (var id in toAdd)
        {
            csdl.NotificationReadStates.Add(new NotificationReadState
            {
                NotificationId = id,
                UserId = nguoiDung.Id,
                ReadAt = now
            });
        }
        if (toAdd.Count > 0) await csdl.SaveChangesAsync();
        return toAdd.Count;
    }

    public async Task<bool> DanhDauDaDocThongBaoAsync(int maThongBao, int maNguoiDung = 0, bool xacNhan = false, AppUser? nguoiDung = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        if (maNguoiDung <= 0) return false;
        if (nguoiDung is not null && nguoiDung.Role != UserRole.Admin)
        {
            var allowed = await XayDungTruyVanThongBaoAsync(csdl, nguoiDung);
            if (!await allowed.AnyAsync(t => t.Id == maThongBao)) return false;
        }
        else if (!await csdl.SystemNotifications.AsNoTracking().AnyAsync(tb => tb.Id == maThongBao))
        {
            return false;
        }

        var trangThai = await csdl.NotificationReadStates
            .FirstOrDefaultAsync(r => r.NotificationId == maThongBao && r.UserId == maNguoiDung);
        if (trangThai is null)
        {
            trangThai = new NotificationReadState
            {
                NotificationId = maThongBao,
                UserId = maNguoiDung,
                ReadAt = DateTime.UtcNow,
                IsConfirmed = xacNhan,
                ConfirmedAt = xacNhan ? DateTime.UtcNow : null
            };
            csdl.NotificationReadStates.Add(trangThai);
        }
        else if (xacNhan && !trangThai.IsConfirmed)
        {
            trangThai.IsConfirmed = true;
            trangThai.ConfirmedAt = DateTime.UtcNow;
        }

        await csdl.SaveChangesAsync();
        return true;
    }

    // ==================== SAO LƯU & PHỤC HỒI SQL SERVER (.BAK) ====================

    public async Task<KetQuaXuLy> TaoBanSaoLuuSqlServerAsync()
    {
        try
        {
            var chuoiKetNoi = KhoiTaoDuLieuMau.ChonChuoiKetNoiKhaDung(
                _cauHinhHeThong.GetConnectionString("DefaultConnection")
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=QuanLyThoiKhoaBieu;Trusted_Connection=True;TrustServerCertificate=True");
            var boPhanTichKetNoi = new SqlConnectionStringBuilder(chuoiKetNoi);
            var tenCoSoDuLieu = string.IsNullOrWhiteSpace(boPhanTichKetNoi.InitialCatalog) ? "QuanLyThoiKhoaBieu" : boPhanTichKetNoi.InitialCatalog;

            var thuMucSaoLuu = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "Backups"));
            Directory.CreateDirectory(thuMucSaoLuu);
            var tenTepBackup = $"{tenCoSoDuLieu}_backup_{DateTime.Now:yyyyMMdd_HHmmss}.bak";
            var duongDanDich = Path.Combine(thuMucSaoLuu, tenTepBackup);

            await using var ketNoiSql = new SqlConnection(chuoiKetNoi);
            await ketNoiSql.OpenAsync();
            await using var lenhSql = ketNoiSql.CreateCommand();
            lenhSql.CommandText = $"BACKUP DATABASE [{tenCoSoDuLieu}] TO DISK = @duongDan WITH INIT, FORMAT";
            lenhSql.Parameters.AddWithValue("@duongDan", duongDanDich);
            await lenhSql.ExecuteNonQueryAsync();

            return KetQuaXuLy.Ok($"Đã sao lưu cơ sở dữ liệu SQL Server thành công: {tenTepBackup}");
        }
        catch (Exception loi)
        {
            return KetQuaXuLy.Loi($"Lỗi sao lưu dữ liệu SQL Server: {loi.Message}");
        }
    }

    public List<(string TenTep, long KichThuocByte, DateTime ThoiGianTao)> LayDanhSachBanSaoLuu()
    {
        var thuMucSaoLuu = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "Backups"));
        if (!Directory.Exists(thuMucSaoLuu)) return new();

        return Directory.GetFiles(thuMucSaoLuu, "*.bak")
            .Select(duongDan => new FileInfo(duongDan))
            .OrderByDescending(tep => tep.CreationTime)
            .Select(tep => (tep.Name, tep.Length, tep.CreationTime))
            .ToList();
    }

    public async Task<KetQuaXuLy> PhucHoiTuBanSaoLuuAsync(string tenTepBackup)
    {
        if (string.IsNullOrWhiteSpace(tenTepBackup))
            return KetQuaXuLy.Loi("Tên tệp sao lưu không hợp lệ.");

        var tenTepAnToan = Path.GetFileName(tenTepBackup.Trim());
        if (!tenTepAnToan.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(tenTepAnToan, tenTepBackup.Trim(), StringComparison.Ordinal))
            return KetQuaXuLy.Loi("Tên tệp sao lưu phải là tệp .bak hợp lệ.");

        var thuMucSaoLuu = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "Backups"));
        var duongDanNguon = Path.GetFullPath(Path.Combine(thuMucSaoLuu, tenTepAnToan));
        if (!duongDanNguon.StartsWith(thuMucSaoLuu, StringComparison.OrdinalIgnoreCase) || !File.Exists(duongDanNguon))
            return KetQuaXuLy.Loi("Không tìm thấy tệp sao lưu (.bak).");

        var chuoiKetNoi = KhoiTaoDuLieuMau.ChonChuoiKetNoiKhaDung(
            _cauHinhHeThong.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=QuanLyThoiKhoaBieu;Trusted_Connection=True;TrustServerCertificate=True");
        var boPhanTichKetNoi = new SqlConnectionStringBuilder(chuoiKetNoi);
        var tenCoSoDuLieu = string.IsNullOrWhiteSpace(boPhanTichKetNoi.InitialCatalog) ? "QuanLyThoiKhoaBieu" : boPhanTichKetNoi.InitialCatalog;
        boPhanTichKetNoi.InitialCatalog = "master";

        await using var ketNoiMaster = new SqlConnection(boPhanTichKetNoi.ConnectionString);
        bool daChuyenSingleUser = false;
        try
        {
            await ketNoiMaster.OpenAsync();

            // 1. Kiểm tra tính toàn vẹn tệp .bak trước khi đụng vào CSDL đang chạy
            await using (var cmdVerify = ketNoiMaster.CreateCommand())
            {
                cmdVerify.CommandText = "RESTORE VERIFYONLY FROM DISK = @duongDan";
                cmdVerify.Parameters.AddWithValue("@duongDan", duongDanNguon);
                await cmdVerify.ExecuteNonQueryAsync();
            }

            // 2. Tự động sao lưu dự phòng trước khi ghi đè
            Directory.CreateDirectory(thuMucSaoLuu);
            var tepDuPhong = Path.Combine(thuMucSaoLuu, $"{tenCoSoDuLieu}_pre_restore_{DateTime.Now:yyyyMMdd_HHmmss}.bak");
            await using (var cmdPreBackup = ketNoiMaster.CreateCommand())
            {
                cmdPreBackup.CommandText = $"BACKUP DATABASE [{tenCoSoDuLieu}] TO DISK = @duongDanPre WITH INIT, FORMAT";
                cmdPreBackup.Parameters.AddWithValue("@duongDanPre", tepDuPhong);
                await cmdPreBackup.ExecuteNonQueryAsync();
            }

            // 3. Đưa về SINGLE_USER và thực thi RESTORE; finally luôn khôi phục MULTI_USER
            await using (var cmdSingle = ketNoiMaster.CreateCommand())
            {
                cmdSingle.CommandText = $"ALTER DATABASE [{tenCoSoDuLieu}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;";
                await cmdSingle.ExecuteNonQueryAsync();
                daChuyenSingleUser = true;
            }

            await using (var cmdRestore = ketNoiMaster.CreateCommand())
            {
                cmdRestore.CommandText = $"RESTORE DATABASE [{tenCoSoDuLieu}] FROM DISK = @duongDan WITH REPLACE;";
                cmdRestore.Parameters.AddWithValue("@duongDan", duongDanNguon);
                await cmdRestore.ExecuteNonQueryAsync();
            }

            return KetQuaXuLy.Ok($"Đã phục hồi SQL Server từ bản sao lưu '{tenTepAnToan}' (đã tạo bản dự phòng trước phục hồi).");
        }
        catch (Exception loi)
        {
            return KetQuaXuLy.Loi($"Lỗi phục hồi dữ liệu: {loi.Message}");
        }
        finally
        {
            if (daChuyenSingleUser || ketNoiMaster.State == System.Data.ConnectionState.Open)
            {
                try
                {
                    if (ketNoiMaster.State != System.Data.ConnectionState.Open)
                        await ketNoiMaster.OpenAsync();
                    await using var cmdMulti = ketNoiMaster.CreateCommand();
                    cmdMulti.CommandText = $"ALTER DATABASE [{tenCoSoDuLieu}] SET MULTI_USER;";
                    await cmdMulti.ExecuteNonQueryAsync();
                }
                catch { }
            }
        }
    }
}
