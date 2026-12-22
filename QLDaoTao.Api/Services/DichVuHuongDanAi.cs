namespace BaiTapLon.Services;

public record ThongBaoBuocAi(
    string BuocVuaXong,
    string ChiTiet,
    string BuocTiepTheo,
    string DuongDanTiep,
    string NhanNutTiep,
    int TermId,
    int VersionId);

public class DichVuHuongDanAi
{
    public event Func<ThongBaoBuocAi, Task>? KhiCoHuongDan;

    public async Task PhatThongBaoAsync(ThongBaoBuocAi thongBao)
    {
        var handler = KhiCoHuongDan;
        if (handler is null) return;
        foreach (Func<ThongBaoBuocAi, Task> fn in handler.GetInvocationList())
        {
            try { await fn(thongBao); }
            catch { }
        }
    }
}
