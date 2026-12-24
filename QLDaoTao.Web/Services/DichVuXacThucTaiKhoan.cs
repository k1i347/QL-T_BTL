using System.Text;
using System.Text.Json;
using BaiTapLon.Models;

namespace BaiTapLon.Services;

public record KetQuaXuLy(bool ThanhCong, string ThongBao)
{
    public static KetQuaXuLy Ok(string thongBao = "Thao tác thành công.") => new(true, thongBao);
    public static KetQuaXuLy Loi(string thongBao) => new(false, thongBao);
}

public class DichVuXacThucTaiKhoan(ApiClient api, IHttpClientFactory httpFactory)
{
    private sealed class LoginResponseDto
    {
        public bool Ok { get; set; }
        public string? Message { get; set; }
        public string? AccessToken { get; set; }
        public UserDto? User { get; set; }
    }

    private sealed class UserDto
    {
        public int Id { get; set; }
        public string Username { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public UserRole Role { get; set; }
        public bool IsActive { get; set; }
        public int? TeacherId { get; set; }
        public string? TeacherName { get; set; }
        public int? ClassGroupId { get; set; }
        public string? ClassGroupCode { get; set; }
        public int? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public bool MustChangePassword { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastLoginAt { get; set; }

        public AppUser ToAppUser() => new()
        {
            Id = Id,
            Username = Username,
            FullName = FullName,
            Email = Email,
            Phone = Phone,
            Role = Role,
            IsActive = IsActive,
            TeacherId = TeacherId,
            Teacher = TeacherId.HasValue && !string.IsNullOrWhiteSpace(TeacherName) ? new Teacher { Id = TeacherId.Value, FullName = TeacherName } : null,
            ClassGroupId = ClassGroupId,
            ClassGroup = ClassGroupId.HasValue && !string.IsNullOrWhiteSpace(ClassGroupCode) ? new ClassGroup { Id = ClassGroupId.Value, Code = ClassGroupCode } : null,
            DepartmentId = DepartmentId,
            Department = DepartmentId.HasValue && !string.IsNullOrWhiteSpace(DepartmentName) ? new Department { Id = DepartmentId.Value, Name = DepartmentName } : null,
            MustChangePassword = MustChangePassword,
            CreatedAt = CreatedAt,
            LastLoginAt = LastLoginAt
        };
    }

    public async Task<(bool ThanhCong, string ThongBaoLoi, AppUser? TaiKhoan, string? AccessToken)> DangNhapQuaApiAsync(string tenDangNhap, string matKhau, string? clientIp = null)
    {
        using var client = httpFactory.CreateClient("QLDaoTaoApi");
        if (!string.IsNullOrWhiteSpace(clientIp))
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Forwarded-For", clientIp);
        var payload = new StringContent(JsonSerializer.Serialize(new { Username = tenDangNhap, Password = matKhau }, ApiClient.JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync("api/auth/login", payload);
        var text = await resp.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text))
            return (false, "Không kết nối được tới máy chủ API.", null, null);

        var dto = JsonSerializer.Deserialize<LoginResponseDto>(text, ApiClient.JsonOptions);
        if (!resp.IsSuccessStatusCode || dto is null || !dto.Ok || dto.User is null || string.IsNullOrWhiteSpace(dto.AccessToken))
            return (false, dto?.Message ?? "Tên đăng nhập hoặc mật khẩu không đúng.", null, null);

        return (true, string.Empty, dto.User.ToAppUser(), dto.AccessToken);
    }

    public async Task<ApiReadResult<List<AppUser>>> TryLayTatCaTaiKhoanAsync()
    {
        var res = await api.TryGetAsync<List<UserDto>>("api/auth/users");
        if (!res.ThanhCong) return ApiReadResult<List<AppUser>>.Loi(res.ThongBaoLoi, res.StatusCode);
        return ApiReadResult<List<AppUser>>.Ok(res.DuLieu?.Select(u => u.ToAppUser()).ToList() ?? new(), res.StatusCode ?? 200);
    }

    public async Task<List<AppUser>> LayTatCaTaiKhoanAsync()
        => (await api.GetAsync<List<UserDto>>("api/auth/users"))?.Select(u => u.ToAppUser()).ToList() ?? new();

    public async Task<AppUser?> LayTaiKhoanTheoMaAsync(int maNguoiDung)
        => (await api.GetAsync<UserDto>($"api/auth/users/{maNguoiDung}"))?.ToAppUser();

    public Task<KetQuaXuLy> TaoTaiKhoanMoiAsync(AppUser taiKhoanMoi, string matKhauThuong)
        => api.PostKetQuaAsync("api/auth/users", new
        {
            taiKhoanMoi.Username,
            Password = matKhauThuong,
            taiKhoanMoi.FullName,
            taiKhoanMoi.Email,
            taiKhoanMoi.Phone,
            taiKhoanMoi.Role,
            taiKhoanMoi.TeacherId,
            taiKhoanMoi.ClassGroupId,
            taiKhoanMoi.DepartmentId,
            taiKhoanMoi.IsActive
        });

    public Task<KetQuaXuLy> CapNhatTaiKhoanAsync(AppUser thongTinCapNhat, string? matKhauMoi = null)
        => api.PutKetQuaAsync($"api/auth/users/{thongTinCapNhat.Id}", new
        {
            thongTinCapNhat.Username,
            thongTinCapNhat.FullName,
            thongTinCapNhat.Email,
            thongTinCapNhat.Phone,
            thongTinCapNhat.Role,
            thongTinCapNhat.TeacherId,
            thongTinCapNhat.ClassGroupId,
            thongTinCapNhat.DepartmentId,
            thongTinCapNhat.IsActive,
            NewPassword = matKhauMoi
        });

    public Task<KetQuaXuLy> DoiTrangThaiKhoaTaiKhoanAsync(int maNguoiDung)
        => api.PutKetQuaAsync($"api/auth/users/{maNguoiDung}/toggle-lock", new { });

    public Task<KetQuaXuLy> CapNhatHoSoCaNhanAsync(int maNguoiDung, string hoTen, string email, string soDienThoai)
        => api.PutKetQuaAsync("api/auth/profile", new { FullName = hoTen, Email = email, Phone = soDienThoai });

    public async Task<(KetQuaXuLy KetQua, string? NewAccessToken)> DoiMatKhauVaNhanTokenAsync(string matKhauHienTai, string matKhauMoi)
    {
        var (ok, root, err) = await api.PostRawAsync("api/auth/change-password", new { CurrentPassword = matKhauHienTai, NewPassword = matKhauMoi });
        if (!ok || root is null) return (KetQuaXuLy.Loi(err), null);
        bool tc = root.Value.TryGetProperty("thanhCong", out var p) && p.GetBoolean();
        string msg = root.Value.TryGetProperty("thongBao", out var m) ? (m.GetString() ?? "") : "";
        string? tok = root.Value.TryGetProperty("accessToken", out var t) ? t.GetString() : null;
        return (new KetQuaXuLy(tc, msg), tok);
    }

    public Task<KetQuaXuLy> DoiMatKhauAsync(int maNguoiDung, string matKhauHienTai, string matKhauMoi)
        => api.PostKetQuaAsync("api/auth/change-password", new { CurrentPassword = matKhauHienTai, NewPassword = matKhauMoi });
}
