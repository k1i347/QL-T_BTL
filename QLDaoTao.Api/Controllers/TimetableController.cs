using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/timetable")]
[Authorize]
[Tags("Timetable & Workflow (Xếp lịch, Sửa lịch, Ký số & Công bố)")]
public class TimetableController(
    DichVuXepLichTuDong scheduler,
    DichVuQuyTrinhThoiKhoaBieu workflow,
    DichVuTraCuuVaBaoCao reports,
    DieuChinhLich edits,
    DichVuTacVuXepLichNen bgJobs,
    DichVuTienTrinhVaKhaThi workflowPlans) : ControllerBase
{
    public record AutoScheduleDto(int TermId, string? Name, bool IncludeExams = true, int? PreserveFromVersionId = null, int? FromWeek = null, bool AllowOutOfPhase = false, int? PlanId = null);
    public record CreateVersionDto(int TermId, string Name, string? Notes, int? CloneFromVersionId);
    public record UpdateVersionDto(string Name, string? Notes);
    public record SaveMovesDto(List<DichDen> Moves, string Title, string? Detail, bool RoomsOnly);
    public record ChangeTeacherDto(int Revision, int NewTeacherId, string? Reason);
    public record AddMissingDto(int AssignmentId, bool IsExam, int Length, DichDen Dest);
    public record ManualEditDto(int SlotId, int WeekNumber, int DayOfWeek, int StartPeriod, int RoomId, string Reason);
    public record RejectVersionDto(string Reason);
    public record AutoExamDto(int TermId, int? ClassGroupId);
    public record SaveExamDto(int TermId, ScheduleSlot Slot);
    public record RestoreBackupDto(string FileName);
    public record BackupFileDto(string FileName, long SizeBytes, DateTime CreatedAt);

    public class SignRequestDto
    {
        public IFormFile? File { get; set; }
        public string? SignedByName { get; set; }
        public string? SignedByTitle { get; set; }
    }

    /// <summary>Nạp đầy đủ bối cảnh ràng buộc/danh mục xếp lịch theo năm học.</summary>
    [HttpGet("context")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> GetSchedulingContext([FromQuery] int termId)
        => Ok(await scheduler.XayDungBoiCanhXepLichAsync(termId));

    /// <summary>Chạy thuật toán xếp lịch tự động (học + thi + phòng; hỗ trợ giữ nguyên các tuần trước FromWeek).</summary>
    [HttpPost("auto-schedule")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RunAutoSchedule([FromBody] AutoScheduleDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await scheduler.XepLichTuDongCaNamAsync(req.TermId, uid, req.Name, req.IncludeExams, req.PreserveFromVersionId, req.FromWeek, req.AllowOutOfPhase, planId: req.PlanId);
        return res.TrangThaiKetQua != ScheduleRunStatus.Failed ? Ok(res) : BadRequest(res);
    }

    /// <summary>Khởi chạy tác vụ xếp lịch tự động chạy nền (trả về jobId để theo dõi tiến độ).</summary>
    [HttpPost("auto-schedule/start")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> StartAutoScheduleJob([FromBody] AutoScheduleDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var fullName = ThongTinNguoiDungHelper.LayHoTen(User);
        string? planName = null;
        if (req.PlanId.HasValue)
        {
            var plans = await workflowPlans.LayDanhSachDotAsync(req.TermId);
            planName = plans.FirstOrDefault(p => p.Id == req.PlanId.Value)?.Name;
        }
        var (started, message, job) = bgJobs.BatDau(req.TermId, uid, req.Name, req.IncludeExams, req.PreserveFromVersionId, req.FromWeek, req.AllowOutOfPhase, req.PlanId, planName, fullName);
        if (!started)
            return Conflict(new
            {
                started = false,
                message,
                jobId = job?.JobId,
                activePlanId = job?.PlanId,
                activePlanName = job?.PlanName,
                startedByName = job?.StartedByName,
                startedAtUtc = job?.StartedAtUtc,
                samePlan = job?.PlanId == req.PlanId
            });
        return Ok(new { started = true, message, jobId = job!.JobId, activePlanId = job.PlanId, activePlanName = job.PlanName, startedByName = job.StartedByName, startedAtUtc = job.StartedAtUtc, samePlan = true });
    }

    /// <summary>Lấy trạng thái và tiến độ thực tế của tác vụ xếp lịch nền.</summary>
    [HttpGet("auto-schedule/jobs/{jobId}")]
    [Authorize(Roles = "Admin")]
    public IActionResult GetAutoScheduleJob(string jobId)
    {
        var job = bgJobs.LayTrangThai(jobId);
        if (job is null) return NotFound();
        return Ok(new
        {
            job.JobId,
            job.TermId,
            job.PlanId,
            job.PlanName,
            job.StartedByName,
            job.TrangThai,
            job.PhanTram,
            job.GiaiDoan,
            job.ChiTiet,
            job.StartedAtUtc,
            job.FinishedAtUtc,
            job.KetQua
        });
    }

    /// <summary>Hủy an toàn tác vụ xếp lịch nền đang chạy.</summary>
    [HttpPost("auto-schedule/jobs/{jobId}/cancel")]
    [Authorize(Roles = "Admin")]
    public IActionResult CancelAutoScheduleJob(string jobId)
        => bgJobs.HuyTacVu(jobId) ? Ok(KetQuaXuLy.Ok("Đã gửi yêu cầu hủy tác vụ.")) : NotFound(KetQuaXuLy.Loi("Không tìm thấy tác vụ đang chạy."));

    /// <summary>Phân tích danh sách môn học/thi còn thiếu của một phiên bản lịch.</summary>
    [HttpGet("versions/{id:int}/missing")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> GetVersionMissing(int id)
        => Ok(await scheduler.PhanTichThieuChoPhienBanAsync(id));

    /// <summary>Danh sách phiên bản lịch theo năm học.</summary>
    [HttpGet("versions")]
    public async Task<IActionResult> GetVersions([FromQuery] int termId)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        bool chiLayDaCongBo = role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa;
        var versions = await workflow.LayDanhSachPhienBanAsync(termId, chiLayDaCongBo);
        if (role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa)
            foreach (var version in versions)
                if (!await GioiHanBuoiTheoVaiTroAsync(version, role)) return Forbid();
        return Ok(versions);
    }

    /// <summary>Phiên bản đang công bố của năm học.</summary>
    [HttpGet("versions/published")]
    public async Task<IActionResult> GetPublishedVersion([FromQuery] int termId)
    {
        var pub = await workflow.LayPhienBanDaCongBoAsync(termId);
        if (pub is null) return NotFound();
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        if (!await GioiHanBuoiTheoVaiTroAsync(pub, role)) return Forbid();
        return Ok(pub);
    }

    private async Task<bool> GioiHanBuoiTheoVaiTroAsync(TimetableVersion version, UserRole role)
    {
        if (role is UserRole.Admin or UserRole.LanhDao) return true;
        int? teacher = role == UserRole.GiaoVien ? ThongTinNguoiDungHelper.LayMaGiaoVien(User) : null;
        int? group = role == UserRole.SinhVien ? ThongTinNguoiDungHelper.LayMaLopHoc(User) : null;
        int? dept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (!teacher.HasValue && !group.HasValue && !dept.HasValue) return false;
        var data = await reports.LayDuLieuThoiKhoaBieuNamAsync(version.AcademicTermId, group, teacher,
            maPhienBanCuThe: version.Id, maKhoa: dept);
        ThongTinNguoiDungHelper.AnPiiBuoiHoc(data.DanhSachBuoiHoc, role, teacher, dept);
        version.Slots = data.DanhSachBuoiHoc;
        return true;
    }

    /// <summary>Mã phiên bản ưu tiên hiển thị hiện hành.</summary>
    [HttpGet("versions/display")]
    public async Task<IActionResult> GetDisplayVersionId([FromQuery] int termId, [FromQuery] bool publishedOnly = false)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        bool chiLayDaCongBo = publishedOnly || role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa;
        return Ok(new { versionId = await reports.LayMaPhienBanHienThiAsync(termId, chiLayDaCongBo) });
    }

    /// <summary>Tạo mới phiên bản lịch (trống hoặc nhân bản từ phiên bản sẵn có).</summary>
    [HttpPost("versions")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateVersion([FromBody] CreateVersionDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var (res, created) = await edits.TaoPhienBanThuCong(req.TermId, req.Name, req.Notes, uid, req.CloneFromVersionId);
        return res.ThanhCong ? Ok(new { res.ThanhCong, res.ThongBao, PhienBan = created }) : BadRequest(res);
    }

    /// <summary>Cập nhật tên / ghi chú phiên bản lịch.</summary>
    [HttpPut("versions/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateVersion(int id, [FromBody] UpdateVersionDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.CapNhatPhienBan(id, req.Name, req.Notes, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Xóa phiên bản lịch.</summary>
    [HttpDelete("versions/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteVersion(int id, [FromQuery] bool allowPublished = false)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaPhienBan(id, uid, allowPublished);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Lưu trữ một phiên bản lịch (không xóa lịch chính thức để bảo toàn truy vết).</summary>
    [HttpPost("versions/{id:int}/archive")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> ArchiveVersion(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.LuuTruPhienBan(id, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Khóa hoặc mở khóa cố định một buổi học/thi.</summary>
    [HttpPut("versions/{id:int}/slots/{slotId:int}/lock")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ToggleSlotLock(int id, int slotId, [FromQuery] bool locked = true)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.DatKhoaBuoi(id, slotId, locked, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }
    /// <summary>Mở bản dự thảo chỉnh sửa từ phiên bản hiện có.</summary>
    [HttpPost("versions/{id:int}/open-edit")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> OpenEditVersion(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        try
        {
            return Ok(new { versionId = await edits.MoBanSua(id, uid) });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Kiểm tra xung đột ràng buộc cứng/mềm của phiên bản.</summary>
    [HttpGet("versions/{id:int}/conflicts")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> CheckConflicts(int id)
        => Ok(await workflow.KiemTraPhienBanAsync(id));

    /// <summary>Lịch sử các lần chỉnh sửa trực tiếp của phiên bản.</summary>
    [HttpGet("versions/{id:int}/changes")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> GetVersionChanges(int id)
        => Ok(await edits.LichSu(id));

    /// <summary>Xóa một bản ghi lịch sử chỉnh sửa.</summary>
    [HttpDelete("changes/{changeId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteChange(int changeId)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaLichSuThayDoi(changeId, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Dời lịch hoặc đổi phòng hàng loạt trên bản dự thảo.</summary>
    [HttpPost("versions/{id:int}/moves")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveMoves(int id, [FromBody] SaveMovesDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.Luu(id, req.Moves, req.Title, req.Detail ?? "", uid, req.RoomsOnly);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Đổi giảng viên cùng Khoa cho một buổi học/thi.</summary>
    [HttpPost("versions/{id:int}/slots/{slotId:int}/teacher")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ChangeSlotTeacher(int id, int slotId, [FromBody] ChangeTeacherDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.DoiGiaoVienBuoi(id, slotId, req.Revision, req.NewTeacherId, req.Reason ?? "Đổi GV cùng Khoa", uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Bổ sung một buổi học/thi còn thiếu vào bản dự thảo.</summary>
    [HttpPost("versions/{id:int}/slots/add-missing")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AddMissingSlot(int id, [FromBody] AddMissingDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.BoSung(id, req.AssignmentId, req.IsExam, req.Length, req.Dest, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Xóa một buổi học/thi khỏi bản dự thảo.</summary>
    [HttpDelete("versions/{id:int}/slots/{slotId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteSlot(int id, int slotId, [FromQuery] string reason = "Xóa qua REST API")
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaBuoi(id, slotId, reason, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Xem trước xung đột khi sửa thủ công một buổi.</summary>
    [HttpPost("versions/{id:int}/preview-manual-edit")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PreviewManualEdit(int id, [FromBody] ManualEditDto req)
        => Ok(await workflow.XemTruocSuaThuCongAsync(req.SlotId, req.WeekNumber, req.DayOfWeek, req.StartPeriod, req.RoomId, id > 0 ? id : null));

    /// <summary>Lưu sửa thủ công một buổi kèm lý do và nhật ký (BR12).</summary>
    [HttpPost("versions/{id:int}/manual-edit")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveManualEdit(int id, [FromBody] ManualEditDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await workflow.LuuSuaThuCongAsync(req.SlotId, req.WeekNumber, req.DayOfWeek, req.StartPeriod, req.RoomId, req.Reason, uid, id > 0 ? id : null);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Xác nhận thực hiện thực tế một buổi dạy trên lịch đã công bố (P1-11).</summary>
    [HttpPost("slots/{slotId:int}/execution")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien")]
    public async Task<IActionResult> UpdateSlotExecution(int slotId, [FromBody] XacNhanThucHienBuoiDto req)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var teacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        if (role == UserRole.GiaoVien && !teacherId.HasValue) return Forbid();
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        var res = await workflow.XacNhanThucHienBuoiAsync(slotId, req.ExecutionStatus, req.Note, uid, role, teacherId, deptId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Trình phê duyệt phiên bản thời khóa biểu.</summary>
    [HttpPost("versions/{id:int}/submit")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SubmitVersion(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await workflow.TrinhPheDuyetAsync(id, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Từ chối phiên bản thời khóa biểu kèm lý do.</summary>
    [HttpPost("versions/{id:int}/reject")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> RejectVersion(int id, [FromBody] RejectVersionDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await workflow.TuChoiPhienBanAsync(id, uid, req.Reason);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Ký số điện tử bằng tệp ảnh PNG.</summary>
    [HttpPost("versions/{id:int}/sign")]
    [Authorize(Roles = "Admin,LanhDao")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> SignVersion(int id, [FromForm] SignRequestDto req)
    {
        if (req.File is null || req.File.Length == 0)
            return BadRequest(new { ThanhCong = false, ThongBao = "Chưa chọn tệp chữ ký PNG." });

        using var ms = new MemoryStream();
        await req.File.CopyToAsync(ms);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await workflow.CapNhatChuKySoAsync(id, uid, ms.ToArray(), req.SignedByName, req.SignedByTitle);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Duyệt &amp; Công bố chính thức phiên bản lịch.</summary>
    [HttpPost("versions/{id:int}/approve-publish")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> ApproveAndPublish(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await workflow.PheDuyetVaCongBoAsync(id, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Ký số bằng ảnh PNG và Duyệt &amp; Công bố luôn phiên bản lịch.</summary>
    [HttpPost("versions/{id:int}/sign-and-publish")]
    [Authorize(Roles = "Admin,LanhDao")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> SignAndPublish(int id, [FromForm] SignRequestDto req)
    {
        if (req.File is null || req.File.Length == 0)
            return BadRequest(new { ThanhCong = false, ThongBao = "Chưa chọn tệp chữ ký PNG." });

        using var ms = new MemoryStream();
        await req.File.CopyToAsync(ms);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await workflow.PheDuyetVaCongBoAsync(id, uid, ms.ToArray(), req.SignedByName, req.SignedByTitle);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Tra cứu danh sách lịch thi theo năm học (tự khóa theo vai trò Khoa / GV / SV).</summary>
    [HttpGet("exams")]
    public async Task<IActionResult> GetExams([FromQuery] int termId, [FromQuery] int? classId, [FromQuery] int? teacherId, [FromQuery] int? versionId = null, [FromQuery] bool includeRelatedClasses = true)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? deptId = null;
        int? myTeacherId = role == UserRole.GiaoVien ? ThongTinNguoiDungHelper.LayMaGiaoVien(User) : null;
        if (versionId.HasValue && role is not (UserRole.Admin or UserRole.LanhDao)) return Forbid();
        if (role == UserRole.GiaoVien)
        {
            teacherId = myTeacherId;
            if (!teacherId.HasValue) return Ok(new List<ScheduleSlot>());
            classId = null;
        }
        else if (role == UserRole.SinhVien)
        {
            classId = ThongTinNguoiDungHelper.LayMaLopHoc(User);
            if (!classId.HasValue) return Ok(new List<ScheduleSlot>());
            teacherId = null;
            var svExams = await scheduler.LayLichThiAsync(termId, classId, null, versionId, null, expandRelatedClasses: true);
            ThongTinNguoiDungHelper.AnPiiBuoiHoc(svExams, role, null, null);
            return Ok(svExams);
        }
        else if (role == UserRole.Khoa)
        {
            deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
            if (!deptId.HasValue) return Forbid();
        }
        var exams = await scheduler.LayLichThiAsync(termId, classId, teacherId, versionId, deptId, expandRelatedClasses: includeRelatedClasses);
        ThongTinNguoiDungHelper.AnPiiBuoiHoc(exams, role, myTeacherId, deptId);
        return Ok(exams);
    }

    /// <summary>Xếp lịch thi tự động cho lớp hoặc toàn trường vào bản dự thảo an toàn.</summary>
    [HttpPost("exams/auto")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AutoScheduleExams([FromBody] AutoExamDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var (res, draftId) = await scheduler.XepLichThiAnToanVaoBanDuThaoAsync(req.TermId, req.ClassGroupId, uid, edits);
        return res.ThanhCong ? Ok(new { res.ThanhCong, res.ThongBao, draftVersionId = draftId }) : BadRequest(res);
    }

    /// <summary>Lưu lịch thi thủ công.</summary>
    [HttpPost("exams")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveManualExam([FromBody] SaveExamDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await scheduler.LuuLichThiThuCongAsync(req.TermId, req.Slot, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Xóa một buổi thi.</summary>
    [HttpDelete("exams/{slotId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteExam(int slotId)
    {
        var res = await scheduler.XoaLichThiAsync(slotId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Nhật ký lưu vết thay đổi theo năm học.</summary>
    [HttpGet("audit-logs")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> AuditLogs([FromQuery] int? termId)
        => Ok(await workflow.LayNhatKyLuuVetAsync(termId));

    /// <summary>Xóa một dòng nhật ký lưu vết.</summary>
    [HttpDelete("audit-logs/{logId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteAuditLog(int logId)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaNhatKyLuuVet(logId, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Danh sách tệp sao lưu CSDL SQL Server (.bak).</summary>
    [HttpGet("backups")]
    [Authorize(Roles = "Admin")]
    public IActionResult GetBackups()
        => Ok(workflow.LayDanhSachBanSaoLuu().Select(b => new BackupFileDto(b.TenTep, b.KichThuocByte, b.ThoiGianTao)));

    /// <summary>Tạo bản sao lưu SQL Server (.bak).</summary>
    [HttpPost("backups")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateBackup()
    {
        var res = await workflow.TaoBanSaoLuuSqlServerAsync();
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Phục hồi CSDL SQL Server từ bản sao lưu (.bak).</summary>
    [HttpPost("backups/restore")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RestoreBackup([FromBody] RestoreBackupDto req)
    {
        var res = await workflow.PhucHoiTuBanSaoLuuAsync(req.FileName);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }
}
