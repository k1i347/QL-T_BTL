namespace BaiTapLon.Services;

/// <summary>
/// Kênh thông báo nội bộ trong Blazor circuit để đồng bộ ngay badge số thông báo chưa đọc trên thanh tiêu đề.
/// </summary>
public class TrangThaiThongBaoService
{
    public event Func<Task>? OnThayDoi;

    public async Task BaoThayDoiAsync()
    {
        if (OnThayDoi is not null)
            await OnThayDoi.Invoke();
    }
}
