using System.Security.Claims;
using BaiTapLon.Models;
using Microsoft.AspNetCore.Components.Authorization;

namespace BaiTapLon.Services;

/// <summary>
/// Tiện ích đọc thông tin người dùng hiện đang đăng nhập từ Claims Cookie Authentication.
/// </summary>
public static class ThongTinNguoiDungHelper
{
    public static int LayMaNguoiDung(ClaimsPrincipal nguoiDungHienTai)
    {
        var giaTriTho = nguoiDungHienTai.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(giaTriTho, out var maNguoiDung) ? maNguoiDung : 0;
    }

    public static UserRole LayVaiTro(ClaimsPrincipal nguoiDungHienTai)
    {
        var giaTriTho = nguoiDungHienTai.FindFirstValue(ClaimTypes.Role);
        return Enum.TryParse<UserRole>(giaTriTho, out var vaiTro) ? vaiTro : UserRole.SinhVien;
    }

    public static bool CoQuyenPheDuyet(UserRole vaiTro)
        => vaiTro is UserRole.Admin or UserRole.LanhDao;

    public static bool LaQuanLyKhoa(UserRole vaiTro)
        => vaiTro is UserRole.Admin or UserRole.Khoa;

    public static string LayHoTen(ClaimsPrincipal nguoiDungHienTai)
    {
        return nguoiDungHienTai.FindFirstValue("FullName")
            ?? nguoiDungHienTai.Identity?.Name
            ?? "Người dùng";
    }

    public static int? LayMaGiaoVien(ClaimsPrincipal nguoiDungHienTai)
    {
        var giaTriTho = nguoiDungHienTai.FindFirstValue("TeacherId");
        return int.TryParse(giaTriTho, out var maGiaoVien) ? maGiaoVien : null;
    }

    public static int? LayMaLopHoc(ClaimsPrincipal nguoiDungHienTai)
    {
        var giaTriTho = nguoiDungHienTai.FindFirstValue("ClassGroupId");
        return int.TryParse(giaTriTho, out var maLopHoc) ? maLopHoc : null;
    }

    public static int? LayMaKhoa(ClaimsPrincipal nguoiDungHienTai)
    {
        var giaTriTho = nguoiDungHienTai.FindFirstValue("DepartmentId");
        return int.TryParse(giaTriTho, out var maKhoa) ? maKhoa : null;
    }

    public static async Task<(int MaNguoiDung, UserRole VaiTro, string HoTen, int? MaGiaoVien, int? MaLopHoc)> DocThongTinTuTrangThaiAsync(
        Task<AuthenticationState>? trangThaiXacThucTask)
    {
        if (trangThaiXacThucTask is null)
            return (0, UserRole.SinhVien, "Khách", null, null);

        var trangThai = await trangThaiXacThucTask;
        var nguoiDung = trangThai.User;
        return (
            LayMaNguoiDung(nguoiDung),
            LayVaiTro(nguoiDung),
            LayHoTen(nguoiDung),
            LayMaGiaoVien(nguoiDung),
            LayMaLopHoc(nguoiDung)
        );
    }
}
