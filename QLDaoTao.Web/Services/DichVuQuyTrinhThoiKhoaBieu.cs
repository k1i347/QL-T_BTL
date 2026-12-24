using System.Net.Http.Headers;
using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class DichVuQuyTrinhThoiKhoaBieu(ApiClient api)
{
    private sealed class BackupFileDto
    {
        public string FileName { get; set; } = "";
        public long SizeBytes { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public Task<ApiReadResult<List<TimetableVersion>>> TryLayDanhSachPhienBanAsync(int maNamHoc)
        => api.TryGetAsync<List<TimetableVersion>>($"api/timetable/versions?termId={maNamHoc}");

    public async Task<List<TimetableVersion>> LayDanhSachPhienBanAsync(int maNamHoc)
        => await api.GetAsync<List<TimetableVersion>>($"api/timetable/versions?termId={maNamHoc}") ?? new();

    public Task<TimetableVersion?> LayPhienBanDaCongBoAsync(int maNamHoc)
        => api.GetAsync<TimetableVersion>($"api/timetable/versions/published?termId={maNamHoc}");

    public Task<ApiReadResult<BaoCaoXungDot>> TryKiemTraPhienBanAsync(int maPhienBan)
        => api.TryGetAsync<BaoCaoXungDot>($"api/timetable/versions/{maPhienBan}/conflicts");

    public async Task<BaoCaoXungDot> KiemTraPhienBanAsync(int maPhienBan)
        => await api.GetAsync<BaoCaoXungDot>($"api/timetable/versions/{maPhienBan}/conflicts") ?? new BaoCaoXungDot();

    public async Task<BaoCaoXungDot> XemTruocSuaThuCongAsync(
        int maBuoiHoc, int tuanMoi, int thuMoi, int tietBatDauMoi, int maPhongMoi)
        => await api.PostAsync<object, BaoCaoXungDot>("api/timetable/versions/0/preview-manual-edit", new
        {
            SlotId = maBuoiHoc,
            WeekNumber = tuanMoi,
            DayOfWeek = thuMoi,
            StartPeriod = tietBatDauMoi,
            RoomId = maPhongMoi,
            Reason = ""
        }) ?? new BaoCaoXungDot();

    public Task<KetQuaXuLy> LuuSuaThuCongAsync(
        int maBuoiHoc, int tuanMoi, int thuMoi, int tietBatDauMoi, int maPhongMoi, string lyDoSua, int maNguoiSua)
        => api.PostKetQuaAsync("api/timetable/versions/0/manual-edit", new
        {
            SlotId = maBuoiHoc,
            WeekNumber = tuanMoi,
            DayOfWeek = thuMoi,
            StartPeriod = tietBatDauMoi,
            RoomId = maPhongMoi,
            Reason = lyDoSua
        });

    public Task<KetQuaXuLy> TrinhPheDuyetAsync(int maPhienBan, int maNguoiThucHien)
        => api.PostEmptyKetQuaAsync($"api/timetable/versions/{maPhienBan}/submit");

    public Task<KetQuaXuLy> PheDuyetVaCongBoAsync(
        int maPhienBan,
        int maNguoiPheDuyet,
        byte[]? duLieuAnhChuKyPng = null,
        string? hoTenNguoiKy = null,
        string? chucDanhNguoiKy = null)
    {
        if (duLieuAnhChuKyPng is null)
            return api.PostEmptyKetQuaAsync($"api/timetable/versions/{maPhienBan}/approve-publish");

        if (!KiemTraDinhDangPngHopLe(duLieuAnhChuKyPng))
            return Task.FromResult(KetQuaXuLy.Loi("Tệp chữ ký phải là hình ảnh định dạng PNG hợp lệ (tối đa 2 MB)."));

        var form = BuildSignForm(duLieuAnhChuKyPng, hoTenNguoiKy, chucDanhNguoiKy);
        return api.PostMultipartKetQuaAsync($"api/timetable/versions/{maPhienBan}/sign-and-publish", form);
    }

    public Task<KetQuaXuLy> CapNhatChuKySoAsync(
        int maPhienBan,
        int maNguoiKy,
        byte[] duLieuAnhChuKyPng,
        string? hoTenNguoiKy,
        string? chucDanhNguoiKy)
    {
        if (!KiemTraDinhDangPngHopLe(duLieuAnhChuKyPng))
            return Task.FromResult(KetQuaXuLy.Loi("Tệp chữ ký bắt buộc phải là hình ảnh định dạng PNG hợp lệ (tối đa 2 MB)."));

        var form = BuildSignForm(duLieuAnhChuKyPng, hoTenNguoiKy, chucDanhNguoiKy);
        return api.PostMultipartKetQuaAsync($"api/timetable/versions/{maPhienBan}/sign", form);
    }

    private static MultipartFormDataContent BuildSignForm(byte[] pngBytes, string? signedByName, string? signedByTitle)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "File", "signature.png");
        if (!string.IsNullOrWhiteSpace(signedByName))
            form.Add(new StringContent(signedByName), "SignedByName");
        if (!string.IsNullOrWhiteSpace(signedByTitle))
            form.Add(new StringContent(signedByTitle), "SignedByTitle");
        return form;
    }

    public static bool KiemTraDinhDangPngHopLe(byte[]? duLieu)
    {
        if (duLieu is null || duLieu.Length < 8 || duLieu.Length > 2 * 1024 * 1024)
            return false;
        return duLieu[0] == 0x89 && duLieu[1] == 0x50 && duLieu[2] == 0x4E && duLieu[3] == 0x47
            && duLieu[4] == 0x0D && duLieu[5] == 0x0A && duLieu[6] == 0x1A && duLieu[7] == 0x0A;
    }

    public Task<KetQuaXuLy> TuChoiPhienBanAsync(int maPhienBan, int maNguoiPheDuyet, string lyDoTuChoi)
        => api.PostKetQuaAsync($"api/timetable/versions/{maPhienBan}/reject", new { Reason = lyDoTuChoi });

    public async Task<List<ScheduleAuditLog>> LayNhatKyLuuVetAsync(int? maNamHoc = null)
        => await api.GetAsync<List<ScheduleAuditLog>>(maNamHoc.HasValue ? $"api/timetable/audit-logs?termId={maNamHoc.Value}" : "api/timetable/audit-logs") ?? new();

    public async Task<List<SystemNotification>> LayThongBaoChoNguoiDungAsync(AppUser? nguoiDung, bool chiChuaDoc = false)
        => nguoiDung is null ? new() : await api.GetAsync<List<SystemNotification>>($"api/auth/notifications?unreadOnly={chiChuaDoc.ToString().ToLowerInvariant()}") ?? new();

    public async Task<ThongBaoPhanTrangDto> LayThongBaoPhanTrangAsync(int page = 1, int pageSize = 30, bool chiChuaDoc = false)
        => await api.GetAsync<ThongBaoPhanTrangDto>($"api/auth/notifications?page={page}&pageSize={pageSize}&unreadOnly={chiChuaDoc.ToString().ToLowerInvariant()}") ?? new();

    public async Task<int> LaySoThongBaoChuaDocAsync()
    {
        var dto = await api.GetAsync<ThongBaoPhanTrangDto>("api/auth/notifications/unread-count");
        return dto?.UnreadCount ?? 0;
    }

    public Task<KetQuaXuLy> DanhDauTatCaDaDocAsync()
        => api.PostEmptyKetQuaAsync("api/auth/notifications/read-all");

    public Task<KetQuaXuLy> XacNhanThucHienBuoiAsync(int slotId, SlotExecutionStatus status, string? note = null)
        => api.PostKetQuaAsync($"api/timetable/slots/{slotId}/execution", new XacNhanThucHienBuoiDto(status, note));

    public Task DanhDauDaDocThongBaoAsync(int maThongBao)
        => api.PostEmptyKetQuaAsync($"api/auth/notifications/{maThongBao}/read");

    public Task XacNhanThongBaoAsync(int maThongBao)
        => api.PostEmptyKetQuaAsync($"api/auth/notifications/{maThongBao}/confirm");

    public Task<KetQuaXuLy> TaoBanSaoLuuSqlServerAsync()
        => api.PostEmptyKetQuaAsync("api/timetable/backups");

    public async Task<List<(string TenTep, long KichThuocByte, DateTime ThoiGianTao)>> LayDanhSachBanSaoLuuAsync()
    {
        var list = await api.GetAsync<List<BackupFileDto>>("api/timetable/backups") ?? new();
        return list.Select(b => (b.FileName, b.SizeBytes, b.CreatedAt)).ToList();
    }

    public Task<KetQuaXuLy> PhucHoiTuBanSaoLuuAsync(string tenTepBackup)
        => api.PostKetQuaAsync("api/timetable/backups/restore", new { FileName = tenTepBackup });
}
