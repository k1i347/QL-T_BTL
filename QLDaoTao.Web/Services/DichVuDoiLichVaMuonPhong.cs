using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class DichVuDoiLichVaMuonPhong(ApiClient api)
{
    public Task<ApiReadResult<SoLuongChoDuyetDto>> TryLaySoLuongChoDuyetAsync(int termId)
        => api.TryGetAsync<SoLuongChoDuyetDto>($"api/operations/pending-counts?termId={termId}");

    public async Task<SoLuongChoDuyetDto> LaySoLuongChoDuyetAsync(int termId)
        => await api.GetAsync<SoLuongChoDuyetDto>($"api/operations/pending-counts?termId={termId}") ?? new(0, 0, 0);

    public async Task<List<YeuCauDoiLichViewDto>> LayDanhSachYeuCauDoiLichAsync(int termId, string scope = "all")
        => await api.GetAsync<List<YeuCauDoiLichViewDto>>($"api/operations/schedule-changes?termId={termId}&scope={Uri.EscapeDataString(scope)}") ?? new();

    public async Task<List<SwapCandidateDto>> LayUngVienDoiCheoAsync(int termId, int? versionId = null, int? sourceSlotId = null)
    {
        var qs = new List<string> { $"termId={termId}" };
        if (versionId.HasValue && versionId.Value > 0) qs.Add($"versionId={versionId.Value}");
        if (sourceSlotId.HasValue && sourceSlotId.Value > 0) qs.Add($"sourceSlotId={sourceSlotId.Value}");
        return await api.GetAsync<List<SwapCandidateDto>>($"api/operations/swap-candidates?{string.Join("&", qs)}") ?? new();
    }

    public async Task<BaoCaoXungDot?> KiemTraTruocDoiLichAsync(TaoYeuCauDoiLichDto dto)
        => await api.PostAsync<TaoYeuCauDoiLichDto, BaoCaoXungDot>("api/operations/schedule-changes/preview", dto);

    public Task<KetQuaXuLy> TaoYeuCauDoiLichAsync(TaoYeuCauDoiLichDto dto)
        => api.PostKetQuaAsync("api/operations/schedule-changes", dto);

    public Task<KetQuaXuLy> KhoaDuyetDoiLichAsync(int id, bool approved, string? reason = null)
        => api.PostKetQuaAsync($"api/operations/schedule-changes/{id}/department-review", new DuyetHaiCapDto(approved, reason));

    public Task<KetQuaXuLy> DaoTaoDuyetDoiLichAsync(int id, bool approved, string? reason = null)
        => api.PostKetQuaAsync($"api/operations/schedule-changes/{id}/training-review", new DuyetHaiCapDto(approved, reason));

    public Task<KetQuaXuLy> XoaYeuCauDoiLichAsync(int id)
        => api.DeleteKetQuaAsync($"api/operations/schedule-changes/{id}");

    public async Task<List<PhongTrongToaNhaDto>> TimPhongTrongTheoToaNhaAsync(
        int termId, DateTime fromDate, DateTime toDate, int fromPeriod, int toPeriod, int minCapacity = 0)
        => await api.GetAsync<List<PhongTrongToaNhaDto>>(
               $"api/operations/room-bookings/availability?termId={termId}&fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}&fromPeriod={fromPeriod}&toPeriod={toPeriod}&minCapacity={minCapacity}") ?? new();

    public async Task<List<YeuCauMuonPhongViewDto>> LayDanhSachMuonPhongAsync(int termId, string scope = "all")
        => await api.GetAsync<List<YeuCauMuonPhongViewDto>>($"api/operations/room-bookings?termId={termId}&scope={Uri.EscapeDataString(scope)}") ?? new();

    public Task<KetQuaXuLy> TaoYeuCauMuonPhongAsync(TaoYeuCauMuonPhongDto dto)
        => api.PostKetQuaAsync("api/operations/room-bookings", dto);

    public Task<KetQuaXuLy> KhoaDuyetMuonPhongAsync(int id, bool approved, string? reason = null)
        => api.PostKetQuaAsync($"api/operations/room-bookings/{id}/department-review", new DuyetHaiCapDto(approved, reason));

    public Task<KetQuaXuLy> DaoTaoDuyetMuonPhongAsync(int id, bool approved, string? reason = null)
        => api.PostKetQuaAsync($"api/operations/room-bookings/{id}/training-review", new DuyetHaiCapDto(approved, reason));

    public Task<KetQuaXuLy> XoaYeuCauMuonPhongAsync(int id)
        => api.DeleteKetQuaAsync($"api/operations/room-bookings/{id}");
}
