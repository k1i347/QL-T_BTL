using System.Collections.Concurrent;

namespace BaiTapLon.Services;

public class TrangThaiTacVuXepLich
{
    public string JobId { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public int TermId { get; init; }
    public int? PlanId { get; init; }
    public string? PlanName { get; init; }
    public int StartedByUserId { get; init; }
    public string StartedByName { get; init; } = "";
    public string TrangThai { get; set; } = "Running"; // Running, Completed, Failed, Cancelled
    public int PhanTram { get; set; }
    public string GiaiDoan { get; set; } = "Đang khởi tạo...";
    public string ChiTiet { get; set; } = "";
    public DateTime StartedAtUtc { get; init; } = DateTime.UtcNow;
    public DateTime? FinishedAtUtc { get; set; }
    public KetQuaXepLichTuDong? KetQua { get; set; }
    public CancellationTokenSource Cts { get; } = new();
}

/// <summary>
/// Quản lý tác vụ chạy nền cho thuật toán xếp lịch tự động: theo dõi tiến độ thực, hủy an toàn và chống chạy trùng năm học.
/// </summary>
public class DichVuTacVuXepLichNen(IServiceScopeFactory scopeFactory)
{
    private readonly ConcurrentDictionary<string, TrangThaiTacVuXepLich> _jobs = new();
    private readonly ConcurrentDictionary<int, string> _activeTermJobs = new();

    public (bool Started, string Message, TrangThaiTacVuXepLich? Job) BatDau(
        int termId,
        int userId,
        string? name,
        bool includeExams,
        int? preserveFromVersionId,
        int? fromWeek,
        bool allowOutOfPhase,
        int? planId = null,
        string? planName = null,
        string? startedByName = null)
    {
        if (_activeTermJobs.TryGetValue(termId, out var existingId) &&
            _jobs.TryGetValue(existingId, out var existing) &&
            existing.TrangThai == "Running")
        {
            var nhanDot = !string.IsNullOrWhiteSpace(existing.PlanName)
                ? $"đợt '{existing.PlanName}'"
                : (existing.PlanId.HasValue ? $"đợt #{existing.PlanId}" : "toàn năm học");
            return (false, $"Đang có tác vụ xếp lịch (#{existingId}) cho {nhanDot} (bắt đầu bởi {(string.IsNullOrWhiteSpace(existing.StartedByName) ? $"User#{existing.StartedByUserId}" : existing.StartedByName)} lúc {existing.StartedAtUtc.ToLocalTime():HH:mm:ss}). Vui lòng chờ hoàn tất hoặc hủy trước.", existing);
        }

        DonJobCu();
        var job = new TrangThaiTacVuXepLich
        {
            TermId = termId,
            PlanId = planId,
            PlanName = planName,
            StartedByUserId = userId,
            StartedByName = startedByName ?? ""
        };
        _jobs[job.JobId] = job;
        if (!_activeTermJobs.TryAdd(termId, job.JobId))
        {
            _jobs.TryRemove(job.JobId, out _);
            job.Cts.Dispose();
            return (false, "Đang có tác vụ xếp lịch cho năm học này.", _activeTermJobs.TryGetValue(termId, out var curId) && _jobs.TryGetValue(curId, out var cur) ? cur : null);
        }

        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var scheduler = scope.ServiceProvider.GetRequiredService<DichVuXepLichTuDong>();
                var progress = new Progress<TienDoXepLich>(p =>
                {
                    job.PhanTram = p.PhanTram;
                    job.GiaiDoan = p.GiaiDoan;
                    job.ChiTiet = p.ChiTiet;
                });

                var res = await scheduler.XepLichTuDongCaNamAsync(
                    termId, userId, name, includeExams, preserveFromVersionId, fromWeek, allowOutOfPhase, progress, job.Cts.Token, planId);

                job.KetQua = res;
                if (job.Cts.IsCancellationRequested)
                {
                    job.TrangThai = "Cancelled";
                    job.GiaiDoan = "Đã hủy";
                }
                else
                {
                    job.TrangThai = res.TrangThaiKetQua == Models.ScheduleRunStatus.Failed ? "Failed" : "Completed";
                    job.PhanTram = 100;
                    job.GiaiDoan = res.TrangThaiKetQua == Models.ScheduleRunStatus.FullSuccess
                        ? "Thành công hoàn toàn"
                        : (res.TrangThaiKetQua == Models.ScheduleRunStatus.PartialSuccess ? "Hoàn thành một phần" : "Thất bại");
                    job.ChiTiet = res.ThongTinTienDo;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException || job.Cts.IsCancellationRequested)
            {
                job.TrangThai = "Cancelled";
                job.GiaiDoan = "Đã hủy theo yêu cầu";
                job.ChiTiet = "Tác vụ đã dừng an toàn theo yêu cầu hủy.";
            }
            catch (Exception ex)
            {
                job.TrangThai = "Failed";
                job.GiaiDoan = "Lỗi xử lý";
                job.ChiTiet = ex.Message;
            }
            finally
            {
                job.FinishedAtUtc = DateTime.UtcNow;
                _activeTermJobs.TryRemove(new KeyValuePair<int, string>(termId, job.JobId));
                job.Cts.Dispose();
            }
        });

        return (true, "Đã khởi chạy tác vụ xếp lịch nền.", job);
    }

    private void DonJobCu()
    {
        var cutoff = DateTime.UtcNow.AddHours(-1);
        foreach (var kv in _jobs)
        {
            if (kv.Value.TrangThai != "Running" && kv.Value.FinishedAtUtc.HasValue && kv.Value.FinishedAtUtc.Value < cutoff)
                _jobs.TryRemove(kv.Key, out _);
        }
    }

    public TrangThaiTacVuXepLich? LayTrangThai(string jobId)
        => _jobs.TryGetValue(jobId, out var job) ? job : null;

    public bool HuyTacVu(string jobId)
    {
        if (!_jobs.TryGetValue(jobId, out var job) || job.TrangThai != "Running")
            return false;
        try { job.Cts.Cancel(); }
        catch (ObjectDisposedException) { return false; }
        return true;
    }
}
