using System.Security.Claims;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/auth")]
[Tags("Auth & Users")]
public class AuthController(
    DichVuXacThucTaiKhoan auth,
    DichVuQuyTrinhThoiKhoaBieu workflow,
    BoGioiHanDangNhap rateLimiter,
    IConfiguration config) : ControllerBase
{
    public record LoginDto(string Username, string Password);
    public record CreateUserDto(string Username, string Password, string FullName, string? Email, string? Phone, UserRole Role, int? TeacherId, int? ClassGroupId, int? DepartmentId = null, bool IsActive = true);
    public record UpdateUserDto(string Username, string FullName, string? Email, string? Phone, UserRole Role, int? TeacherId, int? ClassGroupId, bool IsActive, string? NewPassword, int? DepartmentId = null);
    public record UpdateProfileDto(string FullName, string Email, string Phone);
    public record ChangePasswordDto(string CurrentPassword, string NewPassword);

    private static object SafeUser(AppUser u) => new
    {
        u.Id,
        u.Username,
        u.FullName,
        u.Email,
        u.Phone,
        Role = u.Role.ToString(),
        RoleLabel = u.Role.ToLabel(),
        u.IsActive,
        u.TeacherId,
        TeacherName = u.Teacher?.FullName,
        u.ClassGroupId,
        ClassGroupCode = u.ClassGroup?.Code,
        u.DepartmentId,
        DepartmentName = u.Department?.Name,
        u.MustChangePassword,
        u.CreatedAt,
        u.LastLoginAt
    };

    /// <summary>Đăng nhập JSON (cấp JWT Bearer accessToken và Cookie xác thực).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginDto req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return Unauthorized(new { ok = false, message = "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu." });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "local";
        var (biChan, soGiay) = rateLimiter.KiemTraBiChan(ip, req.Username);
        if (biChan)
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                ok = false,
                message = $"Tài khoản/IP tạm khóa đăng nhập do nhập sai quá 5 lần. Vui lòng thử lại sau {soGiay} giây."
            });

        var (ok, err, user) = await auth.KiemTraDangNhapAsync(req.Username, req.Password);
        if (!ok || user is null)
        {
            rateLimiter.GhiNhanThatBai(ip, req.Username);
            return Unauthorized(new { ok = false, message = err });
        }

        rateLimiter.XoaTheoDoi(ip, req.Username);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("FullName", user.FullName),
            new("SecurityStamp", user.SecurityStamp ?? "")
        };
        if (user.TeacherId.HasValue) claims.Add(new("TeacherId", user.TeacherId.Value.ToString()));
        if (user.ClassGroupId.HasValue) claims.Add(new("ClassGroupId", user.ClassGroupId.Value.ToString()));
        if (user.DepartmentId.HasValue) claims.Add(new("DepartmentId", user.DepartmentId.Value.ToString()));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });

        var (accessToken, expiresAtUtc) = JwtTokenHelper.CreateToken(user, config);
        return Ok(new { ok = true, accessToken, expiresAtUtc, user = SafeUser(user) });
    }

    /// <summary>Đăng xuất phiên hiện tại và thu hồi JWT cũ.</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        if (uid > 0) await auth.ThuHoiPhienAsync(uid);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Ok(new { ok = true, message = "Đã đăng xuất." });
    }

    /// <summary>Xem thông tin tài khoản đang đăng nhập.</summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var user = await auth.LayTaiKhoanTheoMaAsync(uid);
        return user is null ? NotFound() : Ok(SafeUser(user));
    }

    /// <summary>Danh sách toàn bộ tài khoản (Admin).</summary>
    [HttpGet("users")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetUsers()
    {
        var list = await auth.LayTatCaTaiKhoanAsync();
        return Ok(list.Select(SafeUser));
    }

    /// <summary>Chi tiết một tài khoản (Admin hoặc chính chủ).</summary>
    [HttpGet("users/{id:int}")]
    [Authorize]
    public async Task<IActionResult> GetUserById(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        if (ThongTinNguoiDungHelper.LayVaiTro(User) != UserRole.Admin && uid != id)
            return Forbid();
        var user = await auth.LayTaiKhoanTheoMaAsync(id);
        return user is null ? NotFound() : Ok(SafeUser(user));
    }

    /// <summary>Tạo tài khoản mới (Admin).</summary>
    [HttpPost("users")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserDto req)
    {
        var res = await auth.TaoTaiKhoanMoiAsync(new AppUser
        {
            Username = req.Username,
            FullName = req.FullName,
            Email = req.Email ?? "",
            Phone = req.Phone ?? "",
            Role = req.Role,
            TeacherId = req.TeacherId,
            ClassGroupId = req.ClassGroupId,
            DepartmentId = req.DepartmentId,
            IsActive = req.IsActive
        }, req.Password);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Cập nhật thông tin tài khoản (Admin).</summary>
    [HttpPut("users/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateUser(int id, [FromBody] UpdateUserDto req)
    {
        var opId = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await auth.CapNhatTaiKhoanAsync(new AppUser
        {
            Id = id,
            Username = req.Username,
            FullName = req.FullName,
            Email = req.Email ?? "",
            Phone = req.Phone ?? "",
            Role = req.Role,
            TeacherId = req.TeacherId,
            ClassGroupId = req.ClassGroupId,
            DepartmentId = req.DepartmentId,
            IsActive = req.IsActive
        }, req.NewPassword, opId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Khóa hoặc mở khóa tài khoản (Admin).</summary>
    [HttpPut("users/{id:int}/toggle-lock")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ToggleLock(int id)
    {
        var opId = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await auth.DoiTrangThaiKhoaTaiKhoanAsync(id, opId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Cập nhật hồ sơ cá nhân.</summary>
    [HttpPut("profile")]
    [Authorize]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await auth.CapNhatHoSoCaNhanAsync(uid, req.FullName, req.Email, req.Phone);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Đổi mật khẩu cá nhân (cấp lại JWT mới khớp SecurityStamp để không làm đứt phiên).</summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var (res, user) = await auth.DoiMatKhauVaTraUserAsync(uid, req.CurrentPassword, req.NewPassword);
        if (!res.ThanhCong || user is null) return BadRequest(res);
        var (accessToken, expiresAtUtc) = JwtTokenHelper.CreateToken(user, config);
        return Ok(new { res.ThanhCong, res.ThongBao, accessToken, expiresAtUtc });
    }

    /// <summary>Danh sách thông báo của người dùng đang đăng nhập.</summary>
    [HttpGet("notifications")]
    [Authorize]
    public async Task<IActionResult> GetNotifications([FromQuery] bool unreadOnly = false, [FromQuery] int page = 0, [FromQuery] int pageSize = 30)
    {
        var current = new AppUser
        {
            Id = ThongTinNguoiDungHelper.LayMaNguoiDung(User),
            Role = ThongTinNguoiDungHelper.LayVaiTro(User),
            ClassGroupId = ThongTinNguoiDungHelper.LayMaLopHoc(User),
            DepartmentId = ThongTinNguoiDungHelper.LayMaKhoa(User)
        };
        if (page > 0)
            return Ok(await workflow.LayThongBaoPhanTrangAsync(current, unreadOnly, page, pageSize));
        return Ok(await workflow.LayThongBaoChoNguoiDungAsync(current, unreadOnly));
    }

    /// <summary>Số lượng thông báo chưa đọc của người dùng hiện tại.</summary>
    [HttpGet("notifications/unread-count")]
    [Authorize]
    public async Task<IActionResult> GetUnreadNotificationCount()
    {
        var current = new AppUser
        {
            Id = ThongTinNguoiDungHelper.LayMaNguoiDung(User),
            Role = ThongTinNguoiDungHelper.LayVaiTro(User),
            ClassGroupId = ThongTinNguoiDungHelper.LayMaLopHoc(User),
            DepartmentId = ThongTinNguoiDungHelper.LayMaKhoa(User)
        };
        var paged = await workflow.LayThongBaoPhanTrangAsync(current, chiChuaDoc: false, page: 1, pageSize: 1);
        return Ok(new { unreadCount = paged.UnreadCount, totalCount = paged.TotalCount });
    }

    /// <summary>Đánh dấu tất cả thông báo thuộc phạm vi người dùng là đã đọc.</summary>
    [HttpPost("notifications/read-all")]
    [Authorize]
    public async Task<IActionResult> MarkAllNotificationsRead()
    {
        var current = new AppUser
        {
            Id = ThongTinNguoiDungHelper.LayMaNguoiDung(User),
            Role = ThongTinNguoiDungHelper.LayVaiTro(User),
            ClassGroupId = ThongTinNguoiDungHelper.LayMaLopHoc(User),
            DepartmentId = ThongTinNguoiDungHelper.LayMaKhoa(User)
        };
        int count = await workflow.DanhDauTatCaDaDocAsync(current);
        return Ok(KetQuaXuLy.Ok($"Đã đánh dấu đã đọc {count} thông báo."));
    }

    /// <summary>Đánh dấu đã đọc một thông báo cho riêng người dùng hiện tại.</summary>
    [HttpPost("notifications/{id:int}/read")]
    [Authorize]
    public async Task<IActionResult> MarkNotificationRead(int id)
    {
        var current = new AppUser
        {
            Id = ThongTinNguoiDungHelper.LayMaNguoiDung(User),
            Role = ThongTinNguoiDungHelper.LayVaiTro(User),
            ClassGroupId = ThongTinNguoiDungHelper.LayMaLopHoc(User),
            DepartmentId = ThongTinNguoiDungHelper.LayMaKhoa(User)
        };
        var ok = await workflow.DanhDauDaDocThongBaoAsync(id, current.Id, xacNhan: false, nguoiDung: current);
        return ok ? Ok(KetQuaXuLy.Ok("Đã đánh dấu đã đọc.")) : Forbid();
    }

    /// <summary>Xác nhận đã nhận thông báo điều chỉnh lịch quan trọng.</summary>
    [HttpPost("notifications/{id:int}/confirm")]
    [Authorize]
    public async Task<IActionResult> ConfirmNotification(int id)
    {
        var current = new AppUser
        {
            Id = ThongTinNguoiDungHelper.LayMaNguoiDung(User),
            Role = ThongTinNguoiDungHelper.LayVaiTro(User),
            ClassGroupId = ThongTinNguoiDungHelper.LayMaLopHoc(User),
            DepartmentId = ThongTinNguoiDungHelper.LayMaKhoa(User)
        };
        var ok = await workflow.DanhDauDaDocThongBaoAsync(id, current.Id, xacNhan: true, nguoiDung: current);
        return ok ? Ok(KetQuaXuLy.Ok("Đã xác nhận đã nhận thông báo.")) : Forbid();
    }
}
