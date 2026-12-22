using BaiTapLon.Data;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/training")]
[Authorize]
[Tags("Training & Constraints (Đào tạo & Ràng buộc)")]
public class TrainingController(
    DichVuDaoTaoVaRangBuoc training,
    IDbContextFactory<UngDungDbContext> dbFactory,
    DieuChinhLich edits) : ControllerBase
{
    public record RoomClosureDto(int TermId, int RoomId, DateTime FromDate, DateTime ToDate, int FromPeriod, int ToPeriod, string Reason);
    public record TeacherSubjectDto(int TeacherId, int SubjectId, bool IsPrimary = true);

    [HttpGet("programs")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetPrograms([FromQuery] int? termId) => Ok(await training.LayDanhSachChuongTrinhAsync(termId));

    [HttpPost("programs")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveProgram([FromBody] TrainingProgram item)
    {
        var res = await training.LuuChuongTrinhMoiAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("programs/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteProgram(int id)
    {
        var res = await training.XoaChuongTrinhAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("curriculum-items")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetCurriculumItems([FromQuery] int termId) => Ok(await training.LayChuongTrinhDaoTaoAsync(termId));

    [HttpPost("curriculum-items")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveCurriculumItem([FromBody] CurriculumItem item)
    {
        var res = await training.LuuChuongTrinhDaoTaoAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("curriculum-items/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteCurriculumItem(int id)
    {
        var res = await training.XoaChuongTrinhDaoTaoAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("assignments")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetAssignments([FromQuery] int termId)
    {
        var list = await training.LayDanhSachPhanCongAsync(termId);
        if (ThongTinNguoiDungHelper.LayVaiTro(User) == UserRole.Khoa)
        {
            var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
            list = deptId.HasValue ? list.Where(a => a.Subject?.DepartmentId == deptId.Value).ToList() : new();
        }
        return Ok(list);
    }

    [HttpPost("assignments")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveAssignment([FromBody] TeachingAssignment item)
    {
        var res = await training.LuuPhanCongAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("assignments/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteAssignment(int id)
    {
        var res = await training.XoaPhanCongAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Danh sách lịch bận giảng viên (theo năm học).</summary>
    [HttpGet("teacher-unavailabilities")]
    [Authorize(Roles = "Admin,LanhDao,GiaoVien")]
    public async Task<IActionResult> GetTeacherUnavailabilities([FromQuery] int termId)
    {
        var list = await training.LayLichBanGiaoVienAsync(termId);
        if (ThongTinNguoiDungHelper.LayVaiTro(User) == UserRole.GiaoVien)
        {
            var myId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
            list = myId.HasValue ? list.Where(x => x.TeacherId == myId.Value).ToList() : new();
        }
        return Ok(list);
    }

    /// <summary>Đăng ký lịch bận theo ngày cụ thể.</summary>
    [HttpPost("teacher-unavailabilities")]
    [Authorize(Roles = "Admin,GiaoVien")]
    public async Task<IActionResult> SaveTeacherUnavailability([FromBody] TeacherUnavailability item)
    {
        if (ThongTinNguoiDungHelper.LayVaiTro(User) == UserRole.GiaoVien)
        {
            var myId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
            if (!myId.HasValue) return Forbid();
            if (item.Id > 0)
            {
                var ownerId = await training.LayMaGiaoVienCuaLichBanAsync(item.Id);
                if (!ownerId.HasValue) return BadRequest(KetQuaXuLy.Loi("Không tìm thấy lịch bận."));
                if (ownerId.Value != myId.Value) return Forbid();
            }
            item.TeacherId = myId.Value;
            item.IsApproved = false;
        }
        var res = await training.LuuLichBanGiaoVienAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("teacher-unavailabilities/{id:int}/approve")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> ApproveTeacherUnavailability(int id, [FromQuery] bool approved = true, [FromQuery] string? note = null)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await training.DuyetLichBanGiaoVienAsync(id, approved, uid, note);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("teacher-unavailabilities/{id:int}/affected-slots")]
    [Authorize(Roles = "Admin,LanhDao,GiaoVien")]
    public async Task<IActionResult> GetAffectedSlotsForUnavailability(int id)
    {
        var ownerId = await training.LayMaGiaoVienCuaLichBanAsync(id);
        if (!ownerId.HasValue) return NotFound(new { error = "Không tìm thấy lịch bận giảng viên." });
        if (ThongTinNguoiDungHelper.LayVaiTro(User) == UserRole.GiaoVien)
        {
            var myId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
            if (!myId.HasValue || ownerId.Value != myId.Value) return Forbid();
        }
        return Ok(await training.QuetBuoiAnhHuongLichBanAsync(id));
    }

    [HttpPost("teacher-unavailabilities/{id:int}/resolve")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ResolveTeacherUnavailability(int id, [FromQuery] bool preferSubstitute = true)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var (res, draftId) = await edits.TaoDieuChinhTuLichBanAsync(id, uid, preferSubstitute);
        return res.ThanhCong ? Ok(new { res.ThanhCong, res.ThongBao, draftVersionId = draftId }) : BadRequest(res);
    }

    [HttpGet("teacher-subjects")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> GetTeacherSubjects([FromQuery] int? teacherId)
        => Ok(await training.LayChuyenMonGiaoVienAsync(teacherId));

    [HttpPost("teacher-subjects")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveTeacherSubject([FromBody] TeacherSubjectDto req)
    {
        var res = await training.LuuChuyenMonGiaoVienAsync(req.TeacherId, req.SubjectId, req.IsPrimary);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("teacher-subjects/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteTeacherSubject(int id)
    {
        var res = await training.XoaChuyenMonGiaoVienAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("study-phases")]
    public async Task<IActionResult> GetStudyPhases([FromQuery] int termId)
        => Ok(await training.LayDanhSachDotHocAsync(termId));

    [HttpPost("study-phases")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveStudyPhase([FromBody] StudyPhase phase)
    {
        var res = await training.LuuDotHocAsync(phase);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("study-phases/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteStudyPhase(int id)
    {
        var res = await training.XoaDotHocAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("teacher-unavailabilities/{id:int}")]
    [Authorize(Roles = "Admin,GiaoVien")]
    public async Task<IActionResult> DeleteTeacherUnavailability(int id)
    {
        if (ThongTinNguoiDungHelper.LayVaiTro(User) == UserRole.GiaoVien)
        {
            var myId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
            if (!myId.HasValue) return Forbid();
            var ownerId = await training.LayMaGiaoVienCuaLichBanAsync(id);
            if (ownerId.HasValue && ownerId.Value != myId.Value) return Forbid();
        }
        var res = await training.XoaLichBanGiaoVienAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("holidays")]
    public async Task<IActionResult> GetHolidays([FromQuery] int termId) => Ok(await training.LaySuKienNamHocAsync(termId));

    [HttpPost("holidays")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveHoliday([FromBody] AnnualCalendarEvent item)
    {
        var res = await training.LuuSuKienNamHocAsync(item);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("holidays/{id:int}/approve")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> ApproveHoliday(int id, [FromQuery] bool approved = true, [FromQuery] string? note = null)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await training.DuyetSuKienNamHocAsync(id, approved, uid, note);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("holidays/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteHoliday(int id)
    {
        var res = await training.XoaSuKienNamHocAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Danh sách lịch khóa phòng theo năm học.</summary>
    [HttpGet("room-closures")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    public async Task<IActionResult> GetRoomClosures([FromQuery] int termId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var list = await db.RoomClosures.AsNoTracking()
            .Where(x => x.AcademicTermId == termId)
            .OrderBy(x => x.FromDate)
            .ToListAsync();
        return Ok(list);
    }

    /// <summary>Khóa phòng theo khoảng ngày và tiết học (Admin).</summary>
    [HttpPost("room-closures")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AddRoomClosure([FromBody] RoomClosureDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.ThemKhoaPhong(req.TermId, req.RoomId, req.FromDate, req.ToDate, req.FromPeriod, req.ToPeriod, req.Reason, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Mở khóa phòng học (Admin).</summary>
    [HttpDelete("room-closures/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteRoomClosure(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaKhoaPhong(id, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("schedule-config/{termId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetConfig(int termId) => Ok(await training.LayHoacTaoCauHinhLichAsync(termId));

    [HttpPut("schedule-config")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveConfig([FromBody] ScheduleConfig cfg)
    {
        var res = await training.LuuCauHinhLichAsync(cfg);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Kiểm tra hợp lệ dữ liệu đầu vào trước khi chạy xếp lịch tự động.</summary>
    [HttpGet("validate/{termId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Validate(int termId)
    {
        var errors = await training.KiemTraDuLieuDauVaoXepLichAsync(termId);
        return Ok(new { valid = errors.Count == 0, errors });
    }
}
