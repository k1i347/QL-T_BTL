using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class KetQuaGhiNhanSuKien
{
    public bool ThanhCong { get; set; }
    public string ThongBao { get; set; } = string.Empty;
    public EmergencyEvent? SuKien { get; set; }
    public List<ScheduleSlot> CacBuoiBiAnhHuong { get; set; } = new();
}

public class KetQuaDeXuatHocBu
{
    public bool ThanhCong { get; set; }
    public List<MakeupProposal> DanhSachDeXuat { get; set; } = new();
    public List<string> LyDoKhongKhaThi { get; set; } = new();
}

public class DichVuSuKienDotXuatVaHocBu(ApiClient api)
{
    public Task<ApiReadResult<List<EmergencyEvent>>> TryLayDanhSachSuKienAsync(int maNamHoc)
        => api.TryGetAsync<List<EmergencyEvent>>($"api/events?termId={maNamHoc}");

    public async Task<List<EmergencyEvent>> LayDanhSachSuKienAsync(int maNamHoc)
        => await api.GetAsync<List<EmergencyEvent>>($"api/events?termId={maNamHoc}") ?? new();

    public async Task<KetQuaGhiNhanSuKien> GhiNhanSuKienDotXuatAsync(
        int maNamHoc,
        string tieuDe,
        string lyDo,
        DateTime ngayDienRa,
        int soTuan,
        int thu,
        int tietBatDau,
        int tietKetThuc,
        List<int> danhSachMaLop,
        int maNguoiTao)
    {
        return await api.PostAsync<object, KetQuaGhiNhanSuKien>("api/events", new
        {
            TermId = maNamHoc,
            Title = tieuDe,
            Reason = lyDo,
            EventDate = ngayDienRa,
            WeekNumber = soTuan,
            DayOfWeek = thu,
            StartPeriod = tietBatDau,
            EndPeriod = tietKetThuc,
            ClassGroupIds = danhSachMaLop
        }) ?? new KetQuaGhiNhanSuKien { ThanhCong = false, ThongBao = "Không nhận được phản hồi từ API." };
    }

    public async Task<List<ScheduleSlot>> LayCacBuoiBiAnhHuongCuaSuKienAsync(int maSuKien)
        => await api.GetAsync<List<ScheduleSlot>>($"api/events/{maSuKien}/affected-slots") ?? new();

    public async Task<KetQuaDeXuatHocBu> TimPhuongAnHocBuAsync(int maSuKien, int soPhuongAnToiDaMoiBuoi = 5, bool choPhepHocTruoc = false)
        => await api.PostAsync<object, KetQuaDeXuatHocBu>($"api/events/{maSuKien}/proposals?maxPerSlot={soPhuongAnToiDaMoiBuoi}&allowEarlier={choPhepHocTruoc.ToString().ToLowerInvariant()}", new { })
           ?? new KetQuaDeXuatHocBu { ThanhCong = false, LyDoKhongKhaThi = { "Không kết nối được tới API." } };

    public record YeuCauDieuChinhDto(string Loai, int Id, string TieuDe, string MoTa, string Ngay, string KhoangTiet, string TrangThai, bool DaDuyet);
    public async Task<List<YeuCauDieuChinhDto>> LayTongHopYeuCauAsync(int maNamHoc)
        => await api.GetAsync<List<YeuCauDieuChinhDto>>($"api/events/requests?termId={maNamHoc}") ?? new();

    public Task<KetQuaXuLy> ChonPhuongAnHocBuAsync(int maDeXuat)
        => api.PostEmptyKetQuaAsync($"api/events/proposals/{maDeXuat}/select");

    public Task<KetQuaXuLy> TrinhDuyetHocBuAsync(int maSuKien)
        => api.PostEmptyKetQuaAsync($"api/events/{maSuKien}/submit-makeup");

    public Task<KetQuaXuLy> PheDuyetVaApDungHocBuAsync(int maSuKien, int maNguoiPheDuyet)
        => api.PostEmptyKetQuaAsync($"api/events/{maSuKien}/approve-makeup");
}
