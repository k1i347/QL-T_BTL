using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/catalog")]
[Authorize]
[Tags("Catalog (Danh mục)")]
public class CatalogController(
    DichVuQuanLyDanhMuc catalog,
    DichVuNhapDuLieuHangLoat importer) : ControllerBase
{
    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments() => Ok(await catalog.LayDanhSachKhoaAsync());

    [HttpPost("departments")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveDepartment([FromBody] Department item)
    {
        var res = await catalog.LuuKhoaAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("departments/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteDepartment(int id)
    {
        var res = await catalog.XoaKhoaAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("terms")]
    public async Task<IActionResult> GetTerms() => Ok(await catalog.LayDanhSachNamHocAsync());

    [HttpGet("terms/current")]
    public async Task<IActionResult> GetCurrentTerm()
    {
        var term = await catalog.LayNamHocHienHanhAsync();
        return term is null ? NotFound() : Ok(term);
    }

    [HttpPost("terms")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveTerm([FromBody] AcademicTerm item)
    {
        var res = await catalog.LuuNamHocAsync(item);
        return res.ThanhCong ? Ok(new { res.ThanhCong, res.ThongBao, id = item.Id }) : BadRequest(res);
    }

    [HttpPost("terms/{id:int}/set-current")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetCurrentTerm(int id)
    {
        var res = await catalog.DatNamHocHienHanhAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("terms/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteTerm(int id)
    {
        var res = await catalog.XoaNamHocAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("terms/roll-forward")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RollForwardTerm([FromBody] YeuCauChuyenTiepNamHoc req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var (res, created) = await catalog.TaoNamHocTuNamCuAsync(req, uid);
        return res.ThanhCong ? Ok(new { res.ThanhCong, res.ThongBao, id = created?.Id, term = created }) : BadRequest(res);
    }

    [HttpGet("import/template/{entity}")]
    [Authorize(Roles = "Admin")]
    public IActionResult DownloadImportTemplate(string entity)
    {
        var key = entity.Trim().ToLowerInvariant();
        if (key is not ("classes" or "teachers" or "rooms" or "curriculum" or "assignments"))
            return BadRequest(new { error = $"Loại mẫu nhập '{entity}' không hợp lệ (chỉ hỗ trợ: classes, teachers, rooms, curriculum, assignments)." });
        var (bytes, fileName) = DichVuNhapDuLieuHangLoat.TaoMauCsv(key);
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    [HttpPost("import/preview/{entity}")]
    [Authorize(Roles = "Admin")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> PreviewImport(string entity, [FromQuery] int termId, IFormFile file)
    {
        if (file is null || file.Length == 0) return BadRequest(new { error = "Chưa chọn tệp nhập." });
        using var stream = file.OpenReadStream();
        return Ok(await importer.XemTruocNhapAsync(entity, termId, stream, file.FileName));
    }

    [HttpPost("import/commit/{entity}")]
    [Authorize(Roles = "Admin")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CommitImport(string entity, [FromQuery] int termId, IFormFile file)
    {
        if (file is null || file.Length == 0) return BadRequest(KetQuaXuLy.Loi("Chưa chọn tệp nhập."));
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        using var stream = file.OpenReadStream();
        var res = await importer.ThucHienNhapAsync(entity, termId, stream, file.FileName, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("classes")]
    public async Task<IActionResult> GetClasses() => Ok(await catalog.LayDanhSachLopHocAsync());

    [HttpPost("classes")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveClass([FromBody] ClassGroup item)
    {
        var res = await catalog.LuuLopHocAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("classes/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteClass(int id)
    {
        var res = await catalog.XoaLopHocAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("teachers")]
    public async Task<IActionResult> GetTeachers()
    {
        var list = await catalog.LayDanhSachGiaoVienAsync();
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var myTeacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var myDeptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        foreach (var gv in list)
            ThongTinNguoiDungHelper.AnPiiGiaoVien(gv, role, myTeacherId, myDeptId);
        return Ok(list);
    }

    [HttpPost("teachers")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveTeacher([FromBody] Teacher item)
    {
        var res = await catalog.LuuGiaoVienAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("teachers/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteTeacher(int id)
    {
        var res = await catalog.XoaGiaoVienAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects() => Ok(await catalog.LayDanhSachMonHocAsync());

    [HttpPost("subjects")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveSubject([FromBody] Subject item)
    {
        var res = await catalog.LuuMonHocAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("subjects/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteSubject(int id)
    {
        var res = await catalog.XoaMonHocAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("rooms")]
    public async Task<IActionResult> GetRooms() => Ok(await catalog.LayDanhSachPhongHocAsync());

    [HttpPost("rooms")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveRoom([FromBody] Room item)
    {
        var res = await catalog.LuuPhongHocAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("rooms/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteRoom(int id)
    {
        var res = await catalog.XoaPhongHocAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }
}
