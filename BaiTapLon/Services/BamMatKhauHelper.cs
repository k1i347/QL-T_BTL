using System.Security.Cryptography;

namespace BaiTapLon.Services;

/// <summary>
/// Tiện ích băm và xác thực mật khẩu an toàn bằng thuật toán PBKDF2-SHA256 kèm muối ngẫu nhiên (Salt).
/// </summary>
public static class BamMatKhauHelper
{
    private const int DoDaiMuoiByte = 16;
    private const int DoDaiBamByte = 32;
    private const int SoVongLap = 100_000;

    public static string BamMatKhau(string matKhauGoc)
    {
        var mangMuoi = RandomNumberGenerator.GetBytes(DoDaiMuoiByte);
        var mangBam = Rfc2898DeriveBytes.Pbkdf2(matKhauGoc, mangMuoi, SoVongLap, HashAlgorithmName.SHA256, DoDaiBamByte);
        return $"{Convert.ToBase64String(mangMuoi)}:{Convert.ToBase64String(mangBam)}";
    }

    public static bool KiemTraMatKhau(string matKhauNhapVao, string chuoiBamDaLuu)
    {
        if (string.IsNullOrWhiteSpace(chuoiBamDaLuu)) return false;

        var cacPhan = chuoiBamDaLuu.Split(':');
        if (cacPhan.Length != 2) return false;

        try
        {
            var mangMuoi = Convert.FromBase64String(cacPhan[0]);
            var bamKyVong = Convert.FromBase64String(cacPhan[1]);
            var bamThucTe = Rfc2898DeriveBytes.Pbkdf2(matKhauNhapVao, mangMuoi, SoVongLap, HashAlgorithmName.SHA256, bamKyVong.Length);
            return CryptographicOperations.FixedTimeEquals(bamThucTe, bamKyVong);
        }
        catch
        {
            return false;
        }
    }
}
