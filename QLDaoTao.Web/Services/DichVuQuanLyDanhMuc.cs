using System.Text.Json;
using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class DichVuQuanLyDanhMuc(ApiClient api)
{
    public async Task<List<Department>> LayDanhSachKhoaAsync()
        => await api.GetAsync<List<Department>>("api/catalog/departments") ?? new();

    public Task<KetQuaXuLy> LuuKhoaAsync(Department thongTinKhoa)
        => api.PostKetQuaAsync("api/catalog/departments", thongTinKhoa);

    public Task<KetQuaXuLy> XoaKhoaAsync(int maKhoa)
        => api.DeleteKetQuaAsync($"api/catalog/departments/{maKhoa}");

    public async Task<List<AcademicTerm>> LayDanhSachNamHocAsync()
        => await api.GetAsync<List<AcademicTerm>>("api/catalog/terms") ?? new();

    public static AcademicTerm? ChonNamHoc(IReadOnlyList<AcademicTerm> terms, int? termId)
        => terms.FirstOrDefault(t => t.Id == termId)
            ?? terms.FirstOrDefault(t => t.IsCurrent)
            ?? terms.FirstOrDefault();

    public Task<AcademicTerm?> LayNamHocHienHanhAsync()
        => api.GetAsync<AcademicTerm>("api/catalog/terms/current");

    public async Task<KetQuaXuLy> LuuNamHocAsync(AcademicTerm thongTinNamHoc)
    {
        var (ok, root, err) = await api.PostRawAsync("api/catalog/terms", thongTinNamHoc);
        if (!ok || root is null) return KetQuaXuLy.Loi(err);
        var rootEl = root.Value;
        if (rootEl.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var savedId) && savedId > 0)
            thongTinNamHoc.Id = savedId;
        var thanhCong = rootEl.TryGetProperty("thanhCong", out var okEl) && okEl.GetBoolean();
        var thongBao = rootEl.TryGetProperty("thongBao", out var msgEl) ? (msgEl.GetString() ?? "Đã lưu năm học.") : "Đã lưu năm học.";
        return new KetQuaXuLy(thanhCong, thongBao);
    }

    public Task<KetQuaXuLy> DatNamHocHienHanhAsync(int maNamHoc)
        => api.PostEmptyKetQuaAsync($"api/catalog/terms/{maNamHoc}/set-current");

    public Task<KetQuaXuLy> XoaNamHocAsync(int maNamHoc)
        => api.DeleteKetQuaAsync($"api/catalog/terms/{maNamHoc}");

    public async Task<List<ClassGroup>> LayDanhSachLopHocAsync()
        => await api.GetAsync<List<ClassGroup>>("api/catalog/classes") ?? new();

    public Task<KetQuaXuLy> LuuLopHocAsync(ClassGroup thongTinLop)
        => api.PostKetQuaAsync("api/catalog/classes", thongTinLop);

    public Task<KetQuaXuLy> XoaLopHocAsync(int maLop)
        => api.DeleteKetQuaAsync($"api/catalog/classes/{maLop}");

    public async Task<List<Teacher>> LayDanhSachGiaoVienAsync()
        => await api.GetAsync<List<Teacher>>("api/catalog/teachers") ?? new();

    public Task<KetQuaXuLy> LuuGiaoVienAsync(Teacher thongTinGiaoVien)
        => api.PostKetQuaAsync("api/catalog/teachers", thongTinGiaoVien);

    public Task<KetQuaXuLy> XoaGiaoVienAsync(int maGiaoVien)
        => api.DeleteKetQuaAsync($"api/catalog/teachers/{maGiaoVien}");

    public async Task<List<Subject>> LayDanhSachMonHocAsync()
        => await api.GetAsync<List<Subject>>("api/catalog/subjects") ?? new();

    public Task<KetQuaXuLy> LuuMonHocAsync(Subject thongTinMonHoc)
        => api.PostKetQuaAsync("api/catalog/subjects", thongTinMonHoc);

    public Task<KetQuaXuLy> XoaMonHocAsync(int maMonHoc)
        => api.DeleteKetQuaAsync($"api/catalog/subjects/{maMonHoc}");

    public async Task<List<Room>> LayDanhSachPhongHocAsync()
        => await api.GetAsync<List<Room>>("api/catalog/rooms") ?? new();

    public Task<KetQuaXuLy> LuuPhongHocAsync(Room thongTinPhong)
        => api.PostKetQuaAsync("api/catalog/rooms", thongTinPhong);

    public Task<KetQuaXuLy> XoaPhongHocAsync(int maPhong)
        => api.DeleteKetQuaAsync($"api/catalog/rooms/{maPhong}");

    public async Task<(KetQuaXuLy KetQua, AcademicTerm? NamHoc)> TaoNamHocTuNamCuAsync(
        int sourceTermId, string academicYear, string name, DateTime startDate, DateTime endDate, int totalWeeks,
        bool isCurrent, bool copyConfig, bool copyPhases, bool copyPrograms, bool copyAssignments, bool copyHolidays, bool copyPublished)
    {
        var (ok, root, error) = await api.PostRawAsync("api/catalog/terms/roll-forward", new
        {
            SourceTermId = sourceTermId,
            AcademicYear = academicYear,
            Name = name,
            StartDate = startDate,
            EndDate = endDate,
            TotalWeeks = totalWeeks,
            IsCurrent = isCurrent,
            CopyScheduleConfig = copyConfig,
            CopyStudyPhases = copyPhases,
            CopyTrainingPrograms = copyPrograms,
            CopyAssignments = copyAssignments,
            CopyHolidays = copyHolidays,
            CopyPublishedSchedule = copyPublished
        });
        if (!ok) return (KetQuaXuLy.Loi(error), null);
        if (root is not JsonElement data || !data.TryGetProperty("term", out var term) ||
            term.Deserialize<AcademicTerm>(ApiClient.JsonOptions) is not { Id: > 0 } created)
            return (KetQuaXuLy.Loi("Thiếu thông tin kỳ vừa tạo. Hãy tải lại danh sách năm học để kiểm tra."), null);

        return (KetQuaXuLy.Ok($"Đã khởi tạo {created.TenHienThi}."), created);
    }

    public record LoiDongNhap(int Dong, string Truong, string ThongBao);
    public class KetQuaXemTruocNhap
    {
        public bool HopLe { get; set; }
        public int TongDong { get; set; }
        public int DongHopLe { get; set; }
        public List<LoiDongNhap> DanhSachLoi { get; set; } = new();
        public List<Dictionary<string, string>> DuLieuXemTruoc { get; set; } = new();
    }

    public async Task<KetQuaXemTruocNhap?> XemTruocNhapAsync(string entity, int termId, Stream fileStream, string fileName)
    {
        using var form = new MultipartFormDataContent();
        using var ms = new MemoryStream();
        await fileStream.CopyToAsync(ms);
        var content = new ByteArrayContent(ms.ToArray());
        form.Add(content, "file", fileName);
        return await api.PostMultipartAsync<KetQuaXemTruocNhap>($"api/catalog/import/preview/{entity}?termId={termId}", form);
    }

    public async Task<KetQuaXuLy> ThucHienNhapAsync(string entity, int termId, Stream fileStream, string fileName)
    {
        using var form = new MultipartFormDataContent();
        using var ms = new MemoryStream();
        await fileStream.CopyToAsync(ms);
        var content = new ByteArrayContent(ms.ToArray());
        form.Add(content, "file", fileName);
        return await api.PostMultipartKetQuaAsync($"api/catalog/import/commit/{entity}?termId={termId}", form);
    }
}
