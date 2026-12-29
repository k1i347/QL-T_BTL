using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/workflow")]
[Authorize]
[Tags("Workflow & Feasibility (Tiến trình 7 bước & Độ khả thi)")]
public class WorkflowPlanController(
    DichVuTienTrinhVaKhaThi workflowSvc,
    DichVuDaoTaoVaRangBuoc trainingSvc) : ControllerBase
{
    public record StepAdvanceDto(int? VersionId = null, string? Reason = null);
    public record LockTeachersDto(bool Locked, string? Reason = null);

    [HttpGet("plans")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetPlans([FromQuery] int termId)
        => Ok(await workflowSvc.LayDanhSachDotAsync(termId));

    [HttpPost("plans")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SavePlan([FromBody] TimetablePlan plan)
    {
        var res = await workflowSvc.LuuDotAsync(plan);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("plans/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeletePlan(int id)
    {
        var res = await workflowSvc.XoaDotAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("plans/{id:int}/input-check")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> CheckInputs(int id)
        => Ok(await workflowSvc.KiemTraDauVaoDotAsync(id));

    [HttpPost("plans/{id:int}/step/{step:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetStep(int id, int step, [FromBody] StepAdvanceDto? dto = null)
    {
        if (!Enum.IsDefined(typeof(WorkflowStep), step))
            return BadRequest(KetQuaXuLy.Loi("Bước tiến trình không hợp lệ (1..7)."));
        var res = await workflowSvc.ChuyenBuocAsync(id, (WorkflowStep)step, dto?.VersionId, ThongTinNguoiDungHelper.LayMaNguoiDung(User), dto?.Reason);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("plans/{id:int}/toggle-teacher-lock")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ToggleTeacherLock(int id, [FromBody] LockTeachersDto dto)
    {
        var res = await workflowSvc.KhoaMoPhanGiaoVienAsync(id, dto.Locked, ThongTinNguoiDungHelper.LayMaNguoiDung(User), dto.Reason);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    // ==================== PHÂN NĂM & GHÉP / TÁCH LỚP ====================

    [HttpGet("year-plan/preview")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PreviewClassPlan(int termId, int? planId = null)
        => Ok(await workflowSvc.XemTruocKeHoachLopAsync(termId, planId));

    [HttpPost("year-plan/pull-from-ctk")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PullFromCtk([FromBody] KeoPhanNamDto dto)
    {
        var res = await workflowSvc.KeoPhanNamTuCtkAsync(dto.AcademicTermId, dto.ClassGroupId, dto.PlanId, dto.ChiLayDaChot);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("plans/{id:int}/classes")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PlanClasses(int id, int termId)
        => Ok(await workflowSvc.LayPhamViLopCuaDotAsync(termId, id));

    [HttpPost("year-plan/check-class-changes")]
    [Authorize(Roles = "Admin")]
    public async Task<AnhHuongGhepTach> PreviewChanges(KiemTraGhepTach dto)
        => await workflowSvc.XemTruocGhepTachAsync(dto);

    [HttpPost("year-plan/merge-classes")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> MergeClasses([FromBody] GhepLopHocChungDto dto)
    {
        var res = await workflowSvc.GhepLopHocChungAsync(dto, ThongTinNguoiDungHelper.LayMaNguoiDung(User), User.Identity?.Name);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("year-plan/split-class")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SplitClass([FromBody] TachLopThucHanhDto dto)
    {
        var res = await workflowSvc.TachLopThucHanhAsync(dto, ThongTinNguoiDungHelper.LayMaNguoiDung(User), User.Identity?.Name);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPut("year-plan/config")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateYearPlanConfig([FromBody] List<CapNhatCauHinhMonItem> items)
    {
        var res = await workflowSvc.CapNhatCauHinhPhanNamAsync(items);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    // ==================== KHOA PHÂN CÔNG GIÁO VIÊN ====================

    [HttpGet("department-progress")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetDepartmentProgress([FromQuery] int termId, [FromQuery] int? planId = null)
    {
        var list = await workflowSvc.LayTienDoPhanCongKhoaAsync(termId, planId);
        if (ThongTinNguoiDungHelper.LayVaiTro(User) == UserRole.Khoa)
        {
            var myDept = ThongTinNguoiDungHelper.LayMaKhoa(User);
            if (!myDept.HasValue) return Forbid();
            list = list.Where(x => x.DepartmentId == myDept.Value).ToList();
        }
        return Ok(list);
    }

    [HttpGet("department-assignment-locks")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetDepartmentAssignmentLocks([FromQuery] int termId)
        => Ok(await workflowSvc.LayTrangThaiKhoaPhanCongAsync(termId));

    [HttpGet("department-assignments")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetDepartmentAssignments([FromQuery] int termId, [FromQuery] int? departmentId = null, [FromQuery] int? planId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : departmentId;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        var all = await trainingSvc.LayDanhSachPhanCongAsync(termId);
        if (scopeDept.HasValue)
            all = all.Where(a => a.Subject?.DepartmentId == scopeDept.Value).ToList();
        if (planId.HasValue)
        {
            var scope = await workflowSvc.LayPhamViLopCuaDotAsync(termId, planId.Value);
            if (scope is null) return BadRequest(KetQuaXuLy.Loi("Đợt không thuộc năm học."));
            all = all.Where(a => scope.Contains(a.ClassGroupId)).ToList();
        }
        return Ok(all);
    }

    [HttpPost("department-assignments")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> AssignTeacherByDepartment([FromBody] PhanCongGiaoVienKhoaDto dto)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue)
            return Forbid();

        var res = await workflowSvc.LuuPhanCongGiaoVienKhoaAsync(dto.AssignmentId, dto.TeacherId, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    // ==================== ĐÁNH GIÁ ĐỘ KHẢ THI (DoKhaThi) ====================

    [HttpGet("feasibility")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> EvaluateFeasibility([FromQuery] int termId, [FromQuery] int? planId = null)
        => Ok(await workflowSvc.DanhGiaDoKhaThiAsync(termId, planId));
}
