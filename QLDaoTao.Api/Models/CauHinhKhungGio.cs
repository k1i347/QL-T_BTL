namespace BaiTapLon.Models;

/// <summary>
/// Nguồn cấu hình khung giờ học thống nhất (Sáng 7h30–11h15, Chiều 13h00–17h00)
/// dùng chung cho Thuật toán, Giao diện, Kiểm tra xung đột và Xuất PDF/ICS/HTML.
/// </summary>
public static class CauHinhKhungGio
{
    public record KhungGioTiet(int Tiet, int CaHoc, TimeSpan BatDau, TimeSpan KetThuc)
    {
        public string NhanGio => $"{BatDau.Hours}h{BatDau.Minutes:D2}–{KetThuc.Hours}h{KetThuc.Minutes:D2}";
        public string NhanTiet => $"Tiết {Tiet}";
    }

    public static readonly IReadOnlyList<KhungGioTiet> DanhSachTiet =
    [
        new(1, 1, new TimeSpan(7, 30, 0), new TimeSpan(8, 20, 0)),
        new(2, 1, new TimeSpan(8, 25, 0), new TimeSpan(9, 15, 0)),
        new(3, 2, new TimeSpan(9, 25, 0), new TimeSpan(10, 15, 0)),
        new(4, 2, new TimeSpan(10, 25, 0), new TimeSpan(11, 15, 0)),
        new(5, 3, new TimeSpan(13, 0, 0), new TimeSpan(13, 50, 0)),
        new(6, 3, new TimeSpan(14, 0, 0), new TimeSpan(14, 50, 0)),
        new(7, 4, new TimeSpan(15, 5, 0), new TimeSpan(15, 55, 0)),
        new(8, 4, new TimeSpan(16, 10, 0), new TimeSpan(17, 0, 0))
    ];

    public static IReadOnlyList<KhungGioTiet> DanhSachTietSang => DanhSachTiet.Where(x => x.Tiet <= 4).ToList();
    public static IReadOnlyList<KhungGioTiet> DanhSachTietChieu => DanhSachTiet.Where(x => x.Tiet >= 5).ToList();

    public static (TimeSpan Start, TimeSpan End, string Label) LayKhungGioTiet(int period, int morningPeriods = 4)
    {
        int sang = Math.Max(1, morningPeriods);
        if (sang == 4)
        {
            var hit = DanhSachTiet.FirstOrDefault(x => x.Tiet == period);
            if (hit is not null)
                return (hit.BatDau, hit.KetThuc, hit.NhanGio);
        }

        TimeSpan start;
        TimeSpan end;
        if (period >= 1 && period <= sang)
        {
            if (period <= 4)
            {
                var hit = DanhSachTiet[period - 1];
                return (hit.BatDau, hit.KetThuc, hit.NhanGio);
            }
            // Tiết sáng > 4: nối tiếp sau tiết 4 (11h15), mỗi tiết 50' + 5' giải lao
            start = DanhSachTiet[3].KetThuc.Add(TimeSpan.FromMinutes((period - 4) * 5 + (period - 5) * 50));
            end = start.Add(TimeSpan.FromMinutes(50));
            return (start, end, $"{start.Hours}h{start.Minutes:D2}–{end.Hours}h{end.Minutes:D2}");
        }

        int afIdx = period - sang;
        var lastMorningEnd = sang <= 4
            ? DanhSachTiet[sang - 1].KetThuc
            : DanhSachTiet[3].KetThuc.Add(TimeSpan.FromMinutes((sang - 4) * 5 + (sang - 4) * 50));
        var afBase = lastMorningEnd.Add(TimeSpan.FromMinutes(15)) > DanhSachTiet[4].BatDau
            ? lastMorningEnd.Add(TimeSpan.FromMinutes(15))
            : DanhSachTiet[4].BatDau;
        if (afBase == DanhSachTiet[4].BatDau && afIdx >= 1 && afIdx <= 4)
        {
            var hit = DanhSachTiet[3 + afIdx];
            return (hit.BatDau, hit.KetThuc, hit.NhanGio);
        }

        if (afIdx >= 1)
        {
            var offsetFromDefault = afBase - DanhSachTiet[4].BatDau;
            if (afIdx <= 4)
            {
                var hit = DanhSachTiet[3 + afIdx];
                start = hit.BatDau.Add(offsetFromDefault);
                end = hit.KetThuc.Add(offsetFromDefault);
            }
            else
            {
                start = DanhSachTiet[7].KetThuc.Add(offsetFromDefault).Add(TimeSpan.FromMinutes((afIdx - 4) * 5 + (afIdx - 5) * 50));
                end = start.Add(TimeSpan.FromMinutes(50));
            }
            return (start, end, $"{start.Hours}h{start.Minutes:D2}–{end.Hours}h{end.Minutes:D2}");
        }

        start = new TimeSpan(7, 30, 0).Add(TimeSpan.FromMinutes(Math.Max(0, period - 1) * 55));
        end = start.Add(TimeSpan.FromMinutes(50));
        return (start, end, $"{start.Hours}h{start.Minutes:D2}–{end.Hours}h{end.Minutes:D2}");
    }

    public static (TimeSpan Start, TimeSpan End, string Label) LayKhoangGioBuoi(int startPeriod, int periodCount, int morningPeriods = 4)
    {
        int endPeriod = Math.Max(startPeriod, startPeriod + Math.Max(1, periodCount) - 1);
        var (start, _, _) = LayKhungGioTiet(startPeriod, morningPeriods);
        var (_, end, _) = LayKhungGioTiet(endPeriod, morningPeriods);
        return (start, end, $"{start.Hours}h{start.Minutes:D2}–{end.Hours}h{end.Minutes:D2}");
    }

    public static string LayNhanKhoangTiet(int startPeriod, int periodCount, int morningPeriods = 4)
    {
        int endPeriod = Math.Max(startPeriod, startPeriod + Math.Max(1, periodCount) - 1);
        var (_, _, label) = LayKhoangGioBuoi(startPeriod, periodCount, morningPeriods);
        return $"Tiết {startPeriod}–{endPeriod} ({label})";
    }
}
