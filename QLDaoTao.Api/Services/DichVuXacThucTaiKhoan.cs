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
            .Include(nguoiDung => nguoiDung.Teacher).ThenInclude(gv => gv!.Department)
            .Include(nguoiDung => nguoiDung.ClassGroup)
            .Include(nguoiDung => nguoiDung.Department)
            .FirstOrDefaultAsync(nguoiDung => nguoiDung.Username == tenDangNhap.Trim());

        if (taiKhoan is null || !BamMatKhauHelper.KiemTraMatKhau(matKhau, taiKhoan.PasswordHash))
            return (false, "Tên đăng nhập hoặc mật khẩu không đúng.", null);

        if (!taiKhoan.IsActive)
            return (false, "Tài khoản đang bị khóa. Vui lòng liên hệ Quản trị viên.", null);

        taiKhoan.LastLoginAt = DateTime.UtcNow;
        await csdl.SaveChangesAsync();
        if (!taiKhoan.DepartmentId.HasValue && taiKhoan.Teacher is not null)
        {
            taiKhoan.DepartmentId = taiKhoan.Teacher.DepartmentId;
            taiKhoan.Department ??= taiKhoan.Teacher.Department;
        }
        return (true, string.Empty, taiKhoan);
    }

    public async Task<List<AppUser>> LayTatCaTaiKhoanAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Users
            .Include(nguoiDung => nguoiDung.Teacher)
            .Include(nguoiDung => nguoiDung.ClassGroup)
            .Include(nguoiDung => nguoiDung.Department)
            .OrderBy(nguoiDung => nguoiDung.Role)
            .ThenBy(nguoiDung => nguoiDung.Username)
            .ToListAsync();
    }

    public async Task<AppUser?> LayTaiKhoanTheoMaAsync(int maNguoiDung)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var user = await csdl.Users
            .Include(nguoiDung => nguoiDung.Teacher).ThenInclude(gv => gv!.Department)
            .Include(nguoiDung => nguoiDung.ClassGroup)
            .Include(nguoiDung => nguoiDung.Department)
            .FirstOrDefaultAsync(nguoiDung => nguoiDung.Id == maNguoiDung);
        if (user is not null && !user.DepartmentId.HasValue && user.Teacher is not null)
        {
            user.DepartmentId = user.Teacher.DepartmentId;
            user.Department ??= user.Teacher.Department;
        }
        return user;
    }

    public async Task<KetQuaXuLy> TaoTaiKhoanMoiAsync(AppUser taiKhoanMoi, string matKhauThuong)
    {
        if (string.IsNullOrWhiteSpace(taiKhoanMoi.Username) || string.IsNullOrWhiteSpace(matKhauThuong))
            return KetQuaXuLy.Loi("Tên đăng nhập và mật khẩu không được để trống.");
        if (matKhauThuong.Length < 6)
            return KetQuaXuLy.Loi("Mật khẩu phải có ít nhất 6 ký tự.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var tenDangNhapChuan = taiKhoanMoi.Username.Trim().ToLowerInvariant();
        if (await csdl.Users.AnyAsync(nguoiDung => nguoiDung.Username.ToLower() == tenDangNhapChuan))
            return KetQuaXuLy.Loi($"Tên đăng nhập '{taiKhoanMoi.Username}' đã tồn tại.");

        // QT03: Xóa liên kết cũ không phù hợp vai trò và kiểm tra liên kết bắt buộc khi kích hoạt.
        taiKhoanMoi.TeacherId = taiKhoanMoi.Role == UserRole.GiaoVien ? taiKhoanMoi.TeacherId : null;
        taiKhoanMoi.ClassGroupId = taiKhoanMoi.Role == UserRole.SinhVien ? taiKhoanMoi.ClassGroupId : null;
        taiKhoanMoi.DepartmentId = taiKhoanMoi.Role == UserRole.Khoa ? taiKhoanMoi.DepartmentId : null;
        var loiLienKet = KiemTraLienKetHoSo(taiKhoanMoi);
        if (loiLienKet is not null) return KetQuaXuLy.Loi(loiLienKet);

        taiKhoanMoi.Username = taiKhoanMoi.Username.Trim();
        taiKhoanMoi.PasswordHash = BamMatKhauHelper.BamMatKhau(matKhauThuong);
        taiKhoanMoi.SecurityStamp = Guid.NewGuid().ToString("N");
        taiKhoanMoi.CreatedAt = DateTime.UtcNow;
        csdl.Users.Add(taiKhoanMoi);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã tạo tài khoản mới.");
    }

    private static string? KiemTraLienKetHoSo(AppUser u)
    {
        if (!u.IsActive) return null; // Cho phép lưu nháp chưa kích hoạt
        return u.Role switch
        {
            UserRole.Khoa when !u.DepartmentId.HasValue || u.DepartmentId.Value <= 0 =>
                "Tài khoản vai trò Khoa phải được liên kết Khoa / Đơn vị trước khi kích hoạt.",
            UserRole.GiaoVien when !u.TeacherId.HasValue || u.TeacherId.Value <= 0 =>
                "Tài khoản vai trò Giảng viên phải được liên kết hồ sơ Giáo viên trước khi kích hoạt.",
            UserRole.SinhVien when !u.ClassGroupId.HasValue || u.ClassGroupId.Value <= 0 =>
                "Tài khoản vai trò Sinh viên phải được liên kết Lớp học trước khi kích hoạt.",
            _ => null
        };
    }

    public async Task<bool> KiemTraPhienHopLeAsync(int maNguoiDung, string? securityStamp)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var user = await csdl.Users.AsNoTracking()
            .Where(u => u.Id == maNguoiDung)
            .Select(u => new { u.IsActive, u.SecurityStamp })
            .FirstOrDefaultAsync();
        if (user is null || !user.IsActive) return false;
        if (string.IsNullOrEmpty(user.SecurityStamp)) return true;
        return string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal);
    }

    public async Task<KetQuaXuLy> CapNhatTaiKhoanAsync(AppUser thongTinCapNhat, string? matKhauMoi = null, int? operatorUserId = null)
    {
        if (!string.IsNullOrWhiteSpace(matKhauMoi) && matKhauMoi.Length < 6)
            return KetQuaXuLy.Loi("Mật khẩu mới phải có ít nhất 6 ký tự.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoanHienTai = await csdl.Users.FindAsync(thongTinCapNhat.Id);
        if (taiKhoanHienTai is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");
        if (taiKhoanHienTai.Username.Equals("admin", StringComparison.OrdinalIgnoreCase) &&
            (thongTinCapNhat.Role != UserRole.Admin || !thongTinCapNhat.IsActive))
            return KetQuaXuLy.Loi("Không thể hạ quyền hoặc vô hiệu hóa tài khoản quản trị mặc định.");
        if (operatorUserId.HasValue && operatorUserId.Value == taiKhoanHienTai.Id &&
            (thongTinCapNhat.Role != taiKhoanHienTai.Role || !thongTinCapNhat.IsActive))
            return KetQuaXuLy.Loi("Không thể tự hạ quyền hoặc tự khóa chính tài khoản đang đăng nhập.");
        if (taiKhoanHienTai.Role == UserRole.Admin && taiKhoanHienTai.IsActive &&
            (thongTinCapNhat.Role != UserRole.Admin || !thongTinCapNhat.IsActive))
        {
            int activeAdmins = await csdl.Users.CountAsync(u => u.Role == UserRole.Admin && u.IsActive);
            if (activeAdmins <= 1)
                return KetQuaXuLy.Loi("Không thể hạ quyền hoặc vô hiệu hóa tài khoản quản trị viên cuối cùng.");
        }

        bool phaiThuHoiPhien = taiKhoanHienTai.Role != thongTinCapNhat.Role ||
                               (taiKhoanHienTai.IsActive && !thongTinCapNhat.IsActive) ||
                               !string.IsNullOrWhiteSpace(matKhauMoi);

        taiKhoanHienTai.FullName = thongTinCapNhat.FullName.Trim();
        taiKhoanHienTai.Email = thongTinCapNhat.Email.Trim();
        taiKhoanHienTai.Phone = thongTinCapNhat.Phone.Trim();
        taiKhoanHienTai.Role = thongTinCapNhat.Role;
        taiKhoanHienTai.IsActive = thongTinCapNhat.IsActive;
        taiKhoanHienTai.TeacherId = thongTinCapNhat.Role == UserRole.GiaoVien ? thongTinCapNhat.TeacherId : null;
        taiKhoanHienTai.ClassGroupId = thongTinCapNhat.Role == UserRole.SinhVien ? thongTinCapNhat.ClassGroupId : null;
        taiKhoanHienTai.DepartmentId = thongTinCapNhat.Role == UserRole.Khoa ? thongTinCapNhat.DepartmentId : null;
        var loiLienKet = KiemTraLienKetHoSo(taiKhoanHienTai);
        if (loiLienKet is not null) return KetQuaXuLy.Loi(loiLienKet);

        if (!string.IsNullOrWhiteSpace(matKhauMoi))
            taiKhoanHienTai.PasswordHash = BamMatKhauHelper.BamMatKhau(matKhauMoi);
        if (phaiThuHoiPhien || string.IsNullOrEmpty(taiKhoanHienTai.SecurityStamp))
            taiKhoanHienTai.SecurityStamp = Guid.NewGuid().ToString("N");

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật tài khoản.");
    }

    public async Task<KetQuaXuLy> DoiTrangThaiKhoaTaiKhoanAsync(int maNguoiDung, int? operatorUserId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");
        if (taiKhoan.Username.Equals("admin", StringComparison.OrdinalIgnoreCase) && taiKhoan.IsActive)
            return KetQuaXuLy.Loi("Không thể khóa tài khoản quản trị mặc định.");
        if (operatorUserId.HasValue && operatorUserId.Value == maNguoiDung && taiKhoan.IsActive)
            return KetQuaXuLy.Loi("Không thể tự khóa chính tài khoản đang đăng nhập.");
        if (taiKhoan.Role == UserRole.Admin && taiKhoan.IsActive)
        {
            int activeAdmins = await csdl.Users.CountAsync(u => u.Role == UserRole.Admin && u.IsActive);
            if (activeAdmins <= 1)
                return KetQuaXuLy.Loi("Không thể khóa tài khoản quản trị viên cuối cùng.");
        }

        taiKhoan.IsActive = !taiKhoan.IsActive;
        taiKhoan.SecurityStamp = Guid.NewGuid().ToString("N");
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(taiKhoan.IsActive ? "Đã mở khóa tài khoản." : "Đã khóa tài khoản và thu hồi toàn bộ phiên đăng nhập cũ.");
    }

    public async Task<KetQuaXuLy> CapNhatHoSoCaNhanAsync(int maNguoiDung, string? hoTen, string? email, string? soDienThoai)
    {
        if (string.IsNullOrWhiteSpace(hoTen))
            return KetQuaXuLy.Loi("Họ tên không được để trống.");
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return KetQuaXuLy.Loi("Không tìm thấy tài khoản.");

        taiKhoan.FullName = hoTen.Trim();
        taiKhoan.Email = email?.Trim() ?? "";
        taiKhoan.Phone = soDienThoai?.Trim() ?? "";
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật thông tin cá nhân.");
    }

    public async Task<(KetQuaXuLy KetQua, AppUser? User)> DoiMatKhauVaTraUserAsync(int maNguoiDung, string? matKhauHienTai, string? matKhauMoi)
    {
        if (string.IsNullOrWhiteSpace(matKhauHienTai))
            return (KetQuaXuLy.Loi("Vui lòng nhập mật khẩu hiện tại."), null);
        if (string.IsNullOrWhiteSpace(matKhauMoi) || matKhauMoi.Length < 6)
            return (KetQuaXuLy.Loi("Mật khẩu mới phải có ít nhất 6 ký tự."), null);
        if (string.Equals(matKhauHienTai, matKhauMoi, StringComparison.Ordinal))
            return (KetQuaXuLy.Loi("Mật khẩu mới phải khác mật khẩu hiện tại."), null);

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return (KetQuaXuLy.Loi("Không tìm thấy tài khoản."), null);
        if (!BamMatKhauHelper.KiemTraMatKhau(matKhauHienTai, taiKhoan.PasswordHash))
            return (KetQuaXuLy.Loi("Mật khẩu hiện tại không chính xác."), null);

        taiKhoan.PasswordHash = BamMatKhauHelper.BamMatKhau(matKhauMoi);
        taiKhoan.MustChangePassword = false;
        taiKhoan.SecurityStamp = Guid.NewGuid().ToString("N");
        await csdl.SaveChangesAsync();
        return (KetQuaXuLy.Ok("Đã đổi mật khẩu thành công."), taiKhoan);
    }

    public async Task<KetQuaXuLy> DoiMatKhauAsync(int maNguoiDung, string matKhauHienTai, string matKhauMoi)
    {
        var (kq, _) = await DoiMatKhauVaTraUserAsync(maNguoiDung, matKhauHienTai, matKhauMoi);
        return kq;
    }

    public async Task ThuHoiPhienAsync(int maNguoiDung)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var taiKhoan = await csdl.Users.FindAsync(maNguoiDung);
        if (taiKhoan is null) return;
        taiKhoan.SecurityStamp = Guid.NewGuid().ToString("N");
        await csdl.SaveChangesAsync();
    }
}
