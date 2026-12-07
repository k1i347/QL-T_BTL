using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Kết quả trả về dùng chung cho các thao tác nghiệp vụ (Thêm/Sửa/Xóa/Phê duyệt).
/// </summary>
public record KetQuaXuLy(bool ThanhCong, string ThongBao)
{
    public static KetQuaXuLy Ok(string thongBao = "Thao tác thành công.") => new(true, thongBao);
    public static KetQuaXuLy Loi(string thongBao) => new(false, thongBao);
}

/// <summary>
/// Dịch vụ xác thực đăng nhập, quản lý tài khoản, phân quyền 4 vai trò và cập nhật hồ sơ cá nhân.
/// </summary>
public class DichVuXacThucTaiKhoan
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;

    public DichVuXacThucTaiKhoan(IDbContextFactory<UngDungDbContext> nhaMayDb)
    {
        _nhaMayDb = nhaMayDb;
    }

    public async Task<(bool ThanhCong, string ThongBaoLoi, AppUser? TaiKhoan)> KiemTraDangNhapAsync(
        string tenDangNhap,
        string matKhau)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users
            .Include(nguoiDung => nguoiDung.Teacher)
            .Include(nguoiDung => nguoiDung.ClassGroup)
            .FirstOrDefaultAsync(nguoiDung => nguoiDung.Username == tenDangNhap.Trim());

        if (taiKhoan is null || !BamMatKhauHelper.KiemTraMatKhau(matKhau, taiKhoan.PasswordHash))
            return (false, "Tên đăng nhập hoặc mật khẩu không đúng.", null);

        if (!taiKhoan.IsActive)
            return (false, "Tài khoản đang bị khóa. Vui lòng liên hệ Quản trị viên.", null);

        taiKhoan.LastLoginAt = DateTime.UtcNow;
        await csdl.SaveChangesAsync();
        return (true, string.Empty, taiKhoan);
    }

    public async Task<List<AppUser>> LayTatCaTaiKhoanAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Users
            .Include(nguoiDung => nguoiDung.Teacher)
            .Include(nguoiDung => nguoiDung.ClassGroup)
            .OrderBy(nguoiDung => nguoiDung.Role)
            .ThenBy(nguoiDung => nguoiDung.Username)
            .ToListAsync();
    }

    public async Task<AppUser?> LayTaiKhoanTheoMaAsync(int maNguoiDung)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Users
            .Include(nguoiDung => nguoiDung.Teacher)
            .Include(nguoiDung => nguoiDung.ClassGroup)
            .FirstOrDefaultAsync(nguoiDung => nguoiDung.Id == maNguoiDung);
    }

    public async Task<KetQuaXuLy> TaoTaiKhoanMoiAsync(AppUser taiKhoanMoi, string matKhauThuong)
    {
        if (string.IsNullOrWhiteSpace(taiKhoanMoi.Username) || string.IsNullOrWhiteSpace(matKhauThuong))
            return KetQuaXuLy.Loi("Tên đăng nhập và mật khẩu không được để trống.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var tenDangNhapChuan = taiKhoanMoi.Username.Trim().ToLowerInvariant();
        if (await csdl.Users.AnyAsync(nguoiDung => nguoiDung.Username.ToLower() == tenDangNhapChuan))
            return KetQuaXuLy.Loi($"Tên đăng nhập '{taiKhoanMoi.Username}' đã tồn tại.");

        taiKhoanMoi.Username = taiKhoanMoi.Username.Trim();
        taiKhoanMoi.PasswordHash = BamMatKhauHelper.BamMatKhau(matKhauThuong);
        taiKhoanMoi.CreatedAt = DateTime.UtcNow;
        csdl.Users.Add(taiKhoanMoi);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã tạo tài khoản mới.");
    }

    public async Task<KetQuaXuLy> CapNhatTaiKhoanAsync(AppUser thongTinCapNhat, string? matKhauMoi = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoanHienTai = await csdl.Users.FindAsync(thongTinCapNhat.Id);
        if (taiKhoanHienTai is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");

        taiKhoanHienTai.FullName = thongTinCapNhat.FullName.Trim();
        taiKhoanHienTai.Email = thongTinCapNhat.Email.Trim();
        taiKhoanHienTai.Phone = thongTinCapNhat.Phone.Trim();
        taiKhoanHienTai.Role = thongTinCapNhat.Role;
        taiKhoanHienTai.IsActive = thongTinCapNhat.IsActive;
        taiKhoanHienTai.TeacherId = thongTinCapNhat.Role == UserRole.GiaoVien ? thongTinCapNhat.TeacherId : null;
        taiKhoanHienTai.ClassGroupId = thongTinCapNhat.Role == UserRole.SinhVien ? thongTinCapNhat.ClassGroupId : null;

        if (!string.IsNullOrWhiteSpace(matKhauMoi))
            taiKhoanHienTai.PasswordHash = BamMatKhauHelper.BamMatKhau(matKhauMoi);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật tài khoản.");
    }

    public async Task<KetQuaXuLy> DoiTrangThaiKhoaTaiKhoanAsync(int maNguoiDung)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");
        if (taiKhoan.Username.Equals("admin", StringComparison.OrdinalIgnoreCase) && taiKhoan.IsActive)
            return KetQuaXuLy.Loi("Không thể khóa tài khoản quản trị mặc định.");

        taiKhoan.IsActive = !taiKhoan.IsActive;
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(taiKhoan.IsActive ? "Đã mở khóa tài khoản." : "Đã khóa tài khoản.");
    }

    public async Task<KetQuaXuLy> CapNhatHoSoCaNhanAsync(int maNguoiDung, string hoTen, string email, string soDienThoai)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");

        taiKhoan.FullName = hoTen.Trim();
        taiKhoan.Email = email.Trim();
        taiKhoan.Phone = soDienThoai.Trim();
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật thông tin cá nhân.");
    }

    public async Task<KetQuaXuLy> DoiMatKhauAsync(int maNguoiDung, string matKhauHienTai, string matKhauMoi)
    {
        if (string.IsNullOrWhiteSpace(matKhauMoi) || matKhauMoi.Length < 4)
            return KetQuaXuLy.Loi("Mật khẩu mới phải có ít nhất 4 ký tự.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");
        if (!BamMatKhauHelper.KiemTraMatKhau(matKhauHienTai, taiKhoan.PasswordHash))
            return KetQuaXuLy.Loi("Mật khẩu hiện tại không chính xác.");

        taiKhoan.PasswordHash = BamMatKhauHelper.BamMatKhau(matKhauMoi);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã đổi mật khẩu thành công.");
    }
}
