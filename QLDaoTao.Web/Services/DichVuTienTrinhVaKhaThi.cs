using BaiTapLon.Models;

namespace BaiTapLon.Services;

public class DichVuTienTrinhVaKhaThi(ApiClient api)
{
    // ==================== ĐỢT XẾP TKB 7 BƯỚC ====================
    public async Task<ApiReadResult<List<TimetablePlan>>> TryLayDanhSachDotAsync(int termId)
        => await api.TryGetAsync<List<TimetablePlan>>($"api/workflow/plans?termId={termId}");

    public async Task<List<TimetablePlan>> LayDanhSachDotAsync(int termId)
        => await api.GetAsync<List<TimetablePlan>>($"api/workflow/plans?termId={termId}") ?? new();

    public Task<KetQuaXuLy> LuuDotAsync(TimetablePlan plan)
        => api.PostKetQuaAsync("api/workflow/plans", plan);

    public Task<KetQuaXuLy> XoaDotAsync(int id)
        => api.DeleteKetQuaAsync($"api/workflow/plans/{id}");

    public Task<ApiReadResult<KetQuaKiemTraDauVaoDot>> TryKiemTraDauVaoDotAsync(int planId)
        => api.TryGetAsync<KetQuaKiemTraDauVaoDot>($"api/workflow/plans/{planId}/input-check");

    public async Task<KetQuaKiemTraDauVaoDot> KiemTraDauVaoDotAsync(int planId)
        => await api.GetAsync<KetQuaKiemTraDauVaoDot>($"api/workflow/plans/{planId}/input-check") ?? new();

    public Task<KetQuaXuLy> ChuyenBuocAsync(int planId, WorkflowStep step, int? versionId = null, string? reason = null)
        => api.PostKetQuaAsync($"api/workflow/plans/{planId}/step/{(int)step}", new { VersionId = versionId, Reason = reason });

    public Task<KetQuaXuLy> KhoaMoPhanGiaoVienAsync(int planId, bool locked, string? reason = null)
        => api.PostKetQuaAsync($"api/workflow/plans/{planId}/toggle-teacher-lock", new { Locked = locked, Reason = reason });

    // ==================== PHÂN NĂM & GHÉP/TÁCH LỚP ====================
    public Task<ApiReadResult<XemTruocKeHoachLop>> XemTruocKeHoachLopAsync(int termId, int? planId)
        => api.TryGetAsync<XemTruocKeHoachLop>($"api/workflow/year-plan/preview?termId={termId}" +
            (planId.HasValue ? $"&planId={planId.Value}" : ""));

    public Task<KetQuaXuLy> KeoPhanNamTuCtkAsync(int termId, int? planId)
        => api.PostKetQuaAsync("api/workflow/year-plan/pull-from-ctk", new KeoPhanNamDto(termId, PlanId: planId, ChiLayDaChot: true));

    public Task<KetQuaXuLy> GhepLopHocChungAsync(GhepLopHocChungDto dto)
        => api.PostKetQuaAsync("api/workflow/year-plan/merge-classes", dto);

    public Task<KetQuaXuLy> TachLopThucHanhAsync(TachLopThucHanhDto dto)
        => api.PostKetQuaAsync("api/workflow/year-plan/split-class", dto);

    public Task<KetQuaXuLy> CapNhatCauHinhPhanNamAsync(List<CapNhatCauHinhMonItem> items)
        => api.PutKetQuaAsync("api/workflow/year-plan/config", items);

    // ==================== KHOA PHÂN CÔNG GIÁO VIÊN ====================
    public Task<ApiReadResult<List<TienDoPhanCongKhoaDto>>> TryLayTienDoPhanCongKhoaAsync(int termId, int? planId = null)
        => api.TryGetAsync<List<TienDoPhanCongKhoaDto>>(
            planId.HasValue
                ? $"api/workflow/department-progress?termId={termId}&planId={planId.Value}"
                : $"api/workflow/department-progress?termId={termId}");

    public async Task<List<TienDoPhanCongKhoaDto>> LayTienDoPhanCongKhoaAsync(int termId, int? planId = null)
        => await api.GetAsync<List<TienDoPhanCongKhoaDto>>(
            planId.HasValue
                ? $"api/workflow/department-progress?termId={termId}&planId={planId.Value}"
                : $"api/workflow/department-progress?termId={termId}") ?? new();

    public async Task<List<TrangThaiKhoaPhanCongDto>> LayTrangThaiKhoaPhanCongAsync(int termId)
        => await api.GetAsync<List<TrangThaiKhoaPhanCongDto>>($"api/workflow/department-assignment-locks?termId={termId}") ?? new();

    public Task<ApiReadResult<List<TeachingAssignment>>> TryLayPhanCongTheoKhoaAsync(int termId, int? departmentId = null, int? planId = null)
        => api.TryGetAsync<List<TeachingAssignment>>($"api/workflow/department-assignments?termId={termId}" +
            (departmentId.HasValue ? $"&departmentId={departmentId.Value}" : "") +
            (planId.HasValue ? $"&planId={planId.Value}" : ""));

    public async Task<List<TeachingAssignment>> LayPhanCongTheoKhoaAsync(int termId, int? departmentId = null)
        => await api.GetAsync<List<TeachingAssignment>>(
               departmentId.HasValue
                   ? $"api/workflow/department-assignments?termId={termId}&departmentId={departmentId.Value}"
                   : $"api/workflow/department-assignments?termId={termId}") ?? new();

    public Task<KetQuaXuLy> LuuPhanCongGiaoVienKhoaAsync(int assignmentId, int teacherId)
        => api.PostKetQuaAsync("api/workflow/department-assignments", new PhanCongGiaoVienKhoaDto(assignmentId, teacherId));

    // ==================== ĐÁNH GIÁ ĐỘ KHẢ THI ====================
    public Task<ApiReadResult<BaoCaoDoKhaThi>> TryDanhGiaDoKhaThiAsync(int termId, int? planId = null)
        => api.TryGetAsync<BaoCaoDoKhaThi>(
            planId.HasValue
                ? $"api/workflow/feasibility?termId={termId}&planId={planId.Value}"
                : $"api/workflow/feasibility?termId={termId}");

    public async Task<BaoCaoDoKhaThi> DanhGiaDoKhaThiAsync(int termId, int? planId = null)
        => await api.GetAsync<BaoCaoDoKhaThi>(
               planId.HasValue
                   ? $"api/workflow/feasibility?termId={termId}&planId={planId.Value}"
                   : $"api/workflow/feasibility?termId={termId}") ?? new();

    // ==================== CTK MỨC 2, CHỐT CTK, QUAN HỆ LỚP, NGHỈ RIÊNG ====================
    public Task<KetQuaXuLy> ChotHoacMoChotCtkAsync(int programId, bool lockState)
        => api.PostEmptyKetQuaAsync($"api/curriculum-ext/programs/{programId}/{(lockState ? "lock" : "unlock")}");

    public async Task<List<int>> LayDanhSachMonBiKhoaCtkAsync(int? termId = null)
        => await api.GetAsync<List<int>>(
               termId.HasValue
                   ? $"api/curriculum-ext/locked-subjects?termId={termId.Value}"
                   : "api/curriculum-ext/locked-subjects") ?? new();

    public async Task<List<Lesson>> LayDanhSachBaiHocAsync(int? subjectId = null)
        => await api.GetAsync<List<Lesson>>(
               subjectId.HasValue ? $"api/curriculum-ext/lessons?subjectId={subjectId.Value}" : "api/curriculum-ext/lessons") ?? new();

    public Task<KetQuaXuLy> LuuBaiHocAsync(Lesson lesson)
        => api.PostKetQuaAsync("api/curriculum-ext/lessons", lesson);

    public Task<KetQuaXuLy> XoaBaiHocAsync(int id)
        => api.DeleteKetQuaAsync($"api/curriculum-ext/lessons/{id}");

    public async Task<List<TeacherLesson>> LayDanhSachGvBaiHocAsync(int? lessonId = null, int? subjectId = null)
    {
        var qs = new List<string>();
        if (lessonId.HasValue) qs.Add($"lessonId={lessonId.Value}");
        if (subjectId.HasValue) qs.Add($"subjectId={subjectId.Value}");
        var url = qs.Count > 0 ? $"api/curriculum-ext/lesson-teachers?{string.Join("&", qs)}" : "api/curriculum-ext/lesson-teachers";
        return await api.GetAsync<List<TeacherLesson>>(url) ?? new();
    }

    public Task<KetQuaXuLy> LuuGvBaiHocAsync(GanGvBaiHocDto dto)
        => api.PostKetQuaAsync("api/curriculum-ext/lesson-teachers", dto);

    public Task<KetQuaXuLy> XoaGvBaiHocAsync(int id)
        => api.DeleteKetQuaAsync($"api/curriculum-ext/lesson-teachers/{id}");

    public async Task<List<ClassRelation>> LayDanhSachQuanHeLopAsync()
        => await api.GetAsync<List<ClassRelation>>("api/curriculum-ext/class-relations") ?? new();

    public Task<KetQuaXuLy> LuuQuanHeLopAsync(ClassRelation relation)
        => api.PostKetQuaAsync("api/curriculum-ext/class-relations", relation);

    public Task<KetQuaXuLy> XoaQuanHeLopAsync(int id)
        => api.DeleteKetQuaAsync($"api/curriculum-ext/class-relations/{id}");

    public Task<ApiReadResult<List<ClassLeaveEvent>>> TryLayDanhSachNghiRiengLopAsync(int termId)
        => api.TryGetAsync<List<ClassLeaveEvent>>($"api/curriculum-ext/class-leaves?termId={termId}");

    public async Task<List<ClassLeaveEvent>> LayDanhSachNghiRiengLopAsync(int termId)
        => await api.GetAsync<List<ClassLeaveEvent>>($"api/curriculum-ext/class-leaves?termId={termId}") ?? new();

    public Task<KetQuaXuLy> LuuNghiRiengLopAsync(ClassLeaveEvent item)
        => api.PostKetQuaAsync("api/curriculum-ext/class-leaves", item);

    public Task<KetQuaXuLy> DuyetNghiRiengLopAsync(int id, bool approved)
        => api.PostEmptyKetQuaAsync($"api/curriculum-ext/class-leaves/{id}/approve?approved={approved.ToString().ToLowerInvariant()}");

    public Task<KetQuaXuLy> XoaNghiRiengLopAsync(int id)
        => api.DeleteKetQuaAsync($"api/curriculum-ext/class-leaves/{id}");
}
