using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/operations")]
[Authorize]
[Tags("Operations (Đổi lịch & Mượn phòng 2 cấp)")]
public class OperationsController(DichVuDoiLichVaMuonPhong ops) : ControllerBase
{
    [HttpGet("pending-counts")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetPendingCounts([FromServices] DichVuQuanLyDanhMuc catalog, [FromQuery] int termId)
    {
        if (!(await catalog.LayDanhSachNamHocAsync()).Any(t => t.Id == termId))
            return NotFound(new { error = "Không tìm thấy năm học." });
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        return Ok(await ops.LaySoLuongChoDuyetAsync(termId, role, deptId));
    }

    // ==================== 1. ĐỔI LỊCH HỌC / LỊCH THI 2 CẤP ====================

    [HttpGet("schedule-changes")]
    [Authorize(Roles = "Admin,LanhDao,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> GetScheduleChanges([FromQuery] int termId, [FromQuery] string scope = "all")
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        var teacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var studentClassId = ThongTinNguoiDungHelper.LayMaLopHoc(User);

        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        if (role == UserRole.SinhVien && !studentClassId.HasValue) return Forbid();
        if (role == UserRole.GiaoVien && !teacherId.HasValue) return Forbid();

        if (role is UserRole.GiaoVien or UserRole.SinhVien) scope = "personal";
        else if (role == UserRole.Khoa) scope = scope.Equals("personal", StringComparison.OrdinalIgnoreCase) ? "personal" : "department";

        return Ok(await ops.LayDanhSachYeuCauDoiLichAsync(termId, scope, uid, deptId, teacherId, studentClassId));
    }

    [HttpGet("swap-candidates")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> GetSwapCandidates([FromQuery] int termId, [FromQuery] int? versionId = null, [FromQuery] int? sourceSlotId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        var teacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var studentClassId = ThongTinNguoiDungHelper.LayMaLopHoc(User);
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        if (role == UserRole.SinhVien && !studentClassId.HasValue) return Forbid();
        if (role == UserRole.GiaoVien && !teacherId.HasValue) return Forbid();
        return Ok(await ops.LayUngVienDoiCheoAsync(termId, versionId, sourceSlotId, role, deptId, teacherId, studentClassId));
    }

    [HttpPost("schedule-changes/preview")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> PreviewScheduleChange([FromBody] TaoYeuCauDoiLichDto dto)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var teacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var studentClassId = ThongTinNguoiDungHelper.LayMaLopHoc(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        return Ok(await ops.KiemTraTruocDoiLichAsync(dto, role, teacherId, studentClassId, deptId));
    }

    [HttpPost("schedule-changes")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> CreateScheduleChange([FromBody] TaoYeuCauDoiLichDto dto)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        var teacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var studentClassId = ThongTinNguoiDungHelper.LayMaLopHoc(User);
        if (role == UserRole.GiaoVien && !teacherId.HasValue) return Forbid();
        if (role == UserRole.SinhVien && !studentClassId.HasValue) return Forbid();
        var res = await ops.TaoYeuCauDoiLichAsync(dto, uid, role, deptId, teacherId, studentClassId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("schedule-changes/{id:int}/department-review")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> DepartmentReviewScheduleChange(int id, [FromBody] DuyetHaiCapDto dto)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();

        var opName = ThongTinNguoiDungHelper.LayHoTen(User);
        var res = await ops.KhoaDuyetDoiLichAsync(id, dto.Approved, dto.RejectReason, opName, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("schedule-changes/{id:int}/training-review")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> TrainingReviewScheduleChange(int id, [FromBody] DuyetHaiCapDto dto)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var opName = ThongTinNguoiDungHelper.LayHoTen(User);
        var res = await ops.DaoTaoDuyetDoiLichAsync(id, dto.Approved, dto.RejectReason, uid, opName);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("schedule-changes/{id:int}")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> DeleteScheduleChange(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var res = await ops.XoaYeuCauDoiLichAsync(id, uid, role);
        if (res.ThanhCong) return Ok(res);
        return res.ThongBao.Contains("chỉ có thể hủy phiếu do mình", StringComparison.OrdinalIgnoreCase)
            ? StatusCode(StatusCodes.Status403Forbidden, res)
            : BadRequest(res);
    }

    // ==================== 2. ĐĂNG KÝ MƯỢN PHÒNG HỌC 2 CẤP ====================

    [HttpGet("room-bookings/availability")]
    [Authorize(Roles = "Admin,LanhDao,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> CheckRoomAvailability(
        [FromQuery] int termId,
        [FromQuery] DateTime fromDate,
        [FromQuery] DateTime toDate,
        [FromQuery] int fromPeriod = 1,
        [FromQuery] int toPeriod = 4,
        [FromQuery] int minCapacity = 0)
    {
        var check = await ops.KiemTraThamSoPhongTrongAsync(termId, fromDate, toDate, fromPeriod, toPeriod);
        if (!check.ThanhCong) return BadRequest(check);
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        bool publishedOnly = role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa;
        bool maskDetails = role is UserRole.GiaoVien or UserRole.SinhVien;
        return Ok(await ops.TimPhongTrongTheoToaNhaAsync(termId, fromDate, toDate, fromPeriod, toPeriod, minCapacity, publishedOnly, maskDetails));
    }

    [HttpGet("room-bookings")]
    [Authorize(Roles = "Admin,LanhDao,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> GetRoomBookings([FromQuery] int termId, [FromQuery] string scope = "all")
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);

        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        if (role is UserRole.GiaoVien or UserRole.SinhVien) scope = "personal";
        else if (role == UserRole.Khoa) scope = scope.Equals("personal", StringComparison.OrdinalIgnoreCase) ? "personal" : "department";

        return Ok(await ops.LayDanhSachMuonPhongAsync(termId, scope, uid, deptId));
    }

    [HttpPost("room-bookings")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> CreateRoomBooking([FromBody] TaoYeuCauMuonPhongDto dto)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var tid = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        var studentClassId = ThongTinNguoiDungHelper.LayMaLopHoc(User);
        var res = await ops.TaoYeuCauMuonPhongAsync(dto, uid, role, tid, deptId, studentClassId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("room-bookings/{id:int}/department-review")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> DepartmentReviewRoomBooking(int id, [FromBody] DuyetHaiCapDto dto)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();

        var opName = ThongTinNguoiDungHelper.LayHoTen(User);
        var res = await ops.KhoaDuyetMuonPhongAsync(id, dto.Approved, dto.RejectReason, opName, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("room-bookings/{id:int}/training-review")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> TrainingReviewRoomBooking(int id, [FromBody] DuyetHaiCapDto dto)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var opName = ThongTinNguoiDungHelper.LayHoTen(User);
        var res = await ops.DaoTaoDuyetMuonPhongAsync(id, dto.Approved, dto.RejectReason, uid, opName);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("room-bookings/{id:int}")]
    [Authorize(Roles = "Admin,Khoa,GiaoVien,SinhVien")]
    public async Task<IActionResult> DeleteRoomBooking(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var res = await ops.XoaYeuCauMuonPhongAsync(id, uid, role);
        if (res.ThanhCong) return Ok(res);
        return res.ThongBao.Contains("chỉ có thể xóa phiếu do mình", StringComparison.OrdinalIgnoreCase)
            ? StatusCode(StatusCodes.Status403Forbidden, res)
            : BadRequest(res);
    }
}
