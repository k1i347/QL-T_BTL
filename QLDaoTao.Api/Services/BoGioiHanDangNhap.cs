using System.Collections.Concurrent;

namespace BaiTapLon.Services;

/// <summary>
/// Giới hạn tần suất đăng nhập sai theo (IP, Username) chống dò mật khẩu.
/// </summary>
public class BoGioiHanDangNhap
{
    private sealed class TrangThaiThu
    {
        public int SoLanSai;
        public DateTime DauCuaSoUtc;
        public DateTime? KhoaDenUtc;
    }

    private const int SoLanToiDa = 5;
    private static readonly TimeSpan ThoiGianCuaSo = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ThoiGianKhoa = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, TrangThaiThu> _bangTheoDoi = new(StringComparer.OrdinalIgnoreCase);

    private static string TaoKhoa(string? ip, string? username)
        => $"{ip ?? "unknown"}|{(username ?? "").Trim().ToLowerInvariant()}";

    public (bool BiChan, int SoGiayConLai) KiemTraBiChan(string? ip, string? username)
    {
        var key = TaoKhoa(ip, username);
        if (!_bangTheoDoi.TryGetValue(key, out var st))
            return (false, 0);

        lock (st)
        {
            var now = DateTime.UtcNow;
            if (st.KhoaDenUtc.HasValue)
            {
                if (now < st.KhoaDenUtc.Value)
                    return (true, Math.Max(1, (int)Math.Ceiling((st.KhoaDenUtc.Value - now).TotalSeconds)));
                st.KhoaDenUtc = null;
                st.SoLanSai = 0;
                st.DauCuaSoUtc = now;
            }
            return (false, 0);
        }
    }

    public void GhiNhanThatBai(string? ip, string? username)
    {
        DonBanGhiHetHan();
        var key = TaoKhoa(ip, username);
        var now = DateTime.UtcNow;
        var st = _bangTheoDoi.GetOrAdd(key, _ => new TrangThaiThu { DauCuaSoUtc = now });
        lock (st)
        {
            if (now - st.DauCuaSoUtc > ThoiGianCuaSo)
            {
                st.DauCuaSoUtc = now;
                st.SoLanSai = 0;
                st.KhoaDenUtc = null;
            }

            st.SoLanSai++;
            if (st.SoLanSai >= SoLanToiDa)
                st.KhoaDenUtc = now.Add(ThoiGianKhoa);
        }
    }

    private void DonBanGhiHetHan()
    {
        if (_bangTheoDoi.Count < 256) return;
        var now = DateTime.UtcNow;
        foreach (var kv in _bangTheoDoi)
        {
            var st = kv.Value;
            if ((!st.KhoaDenUtc.HasValue && now - st.DauCuaSoUtc > ThoiGianCuaSo) ||
                (st.KhoaDenUtc.HasValue && now > st.KhoaDenUtc.Value))
            {
                _bangTheoDoi.TryRemove(kv.Key, out _);
            }
        }
    }

    public void XoaTheoDoi(string? ip, string? username)
        => _bangTheoDoi.TryRemove(TaoKhoa(ip, username), out _);
}
