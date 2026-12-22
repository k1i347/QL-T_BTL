using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/curriculum-ext")]
[Authorize]
[Tags("Curriculum Extended (CTK Mức 2, Chốt CTK, Quan hệ lớp, Nghỉ riêng)")]
public class CurriculumExtendedController(DichVuBaiHocVaLopMoRong extSvc) : ControllerBase
{
    // ==================== CHỐT / MỞ CHỐT CHƯƠNG TRÌNH KHUNG ====================

    [HttpPost("programs/{id:int}/lock")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> LockProgram(int id)
    {
        var op = ThongTinNguoiDungHelper.LayHoTen(User);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await extSvc.ChotHoacMoChotCtkAsync(id, true, op, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("programs/{id:int}/unlock")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UnlockProgram(int id)
    {
        var op = ThongTinNguoiDungHelper.LayHoTen(User);
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await extSvc.ChotHoacMoChotCtkAsync(id, false, op, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("locked-subjects")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetLockedSubjects([FromQuery] int? termId = null)
        => Ok(await extSvc.LayDanhSachMonBiKhoaCtkAsync(termId));

    // ==================== BÀI HỌC (CTK MỨC 2) & GV DẠY BÀI ====================

    [HttpGet("lessons")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetLessons([FromQuery] int? subjectId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        return Ok(await extSvc.LayDanhSachBaiHocAsync(subjectId, scopeDept));
    }

    [HttpPost("lessons")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> SaveLesson([FromBody] Lesson lesson)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        var res = await extSvc.LuuBaiHocAsync(lesson, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("lessons/{id:int}")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> DeleteLesson(int id)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        var res = await extSvc.XoaBaiHocAsync(id, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("lesson-teachers")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetLessonTeachers([FromQuery] int? lessonId = null, [FromQuery] int? subjectId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        return Ok(await extSvc.LayDanhSachGvBaiHocAsync(lessonId, subjectId, scopeDept));
    }

    [HttpPost("lesson-teachers")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> SaveLessonTeacher([FromBody] GanGvBaiHocDto dto)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        var res = await extSvc.LuuGvBaiHocAsync(dto, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("lesson-teachers/{id:int}")]
    [Authorize(Roles = "Admin,Khoa")]
    public async Task<IActionResult> DeleteLessonTeacher(int id)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? scopeDept = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !scopeDept.HasValue) return Forbid();
        var res = await extSvc.XoaGvBaiHocAsync(id, scopeDept);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    // ==================== QUAN HỆ LỚP (GHÉP / TÁCH) ====================

    [HttpGet("class-relations")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetClassRelations()
        => Ok(await extSvc.LayDanhSachQuanHeLopAsync());

    [HttpPost("class-relations")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveClassRelation([FromBody] ClassRelation relation)
    {
        var res = await extSvc.LuuQuanHeLopAsync(relation);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("class-relations/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteClassRelation(int id)
    {
        var res = await extSvc.XoaQuanHeLopAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    // ==================== SỰ KIỆN NGHỈ RIÊNG THEO LỚP ====================

    [HttpGet("class-leaves")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetClassLeaves([FromQuery] int termId)
        => Ok(await extSvc.LayDanhSachNghiRiengLopAsync(termId));

    [HttpPost("class-leaves")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveClassLeave([FromBody] ClassLeaveEvent item)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await extSvc.LuuNghiRiengLopAsync(item, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("class-leaves/{id:int}/approve")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> ApproveClassLeave(int id, [FromQuery] bool approved = true)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var op = ThongTinNguoiDungHelper.LayHoTen(User);
        var res = await extSvc.DuyetNghiRiengLopAsync(id, approved, uid, op);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("class-leaves/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteClassLeave(int id)
    {
        var res = await extSvc.XoaNghiRiengLopAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }
}
