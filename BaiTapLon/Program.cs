using System.Security.Claims;
using BaiTapLon.Components;
using BaiTapLon.Data;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;

var trinhXayDung = WebApplication.CreateBuilder(args);

// 1. Kết nối SQL Server (hỗ trợ mở và quản lý trực tiếp trong SSMS)
var chuoiKetNoi = trinhXayDung.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=(localdb)\\MSSQLLocalDB;Database=QuanLyThoiKhoaBieu;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

trinhXayDung.Services.AddDbContextFactory<UngDungDbContext>(tuyChon => tuyChon.UseSqlServer(chuoiKetNoi));

// 2. Đăng ký các dịch vụ nghiệp vụ (Dependency Injection)
trinhXayDung.Services.AddScoped<DichVuXacThucTaiKhoan>();
trinhXayDung.Services.AddScoped<DichVuQuanLyDanhMuc>();
trinhXayDung.Services.AddScoped<DichVuDaoTaoVaRangBuoc>();
trinhXayDung.Services.AddScoped<BoKiemTraXungDotLich>();
trinhXayDung.Services.AddScoped<DichVuXepLichTuDong>();
trinhXayDung.Services.AddScoped<DichVuQuyTrinhThoiKhoaBieu>();
trinhXayDung.Services.AddScoped<DichVuSuKienDotXuatVaHocBu>();
trinhXayDung.Services.AddScoped<DichVuTraCuuVaBaoCao>();
trinhXayDung.Services.AddScoped<DichVuXuatPdfThoiKhoaBieu>();

// 3. Cấu hình xác thực bằng Cookie và Phân quyền theo 4 vai trò
trinhXayDung.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(tuyChon =>
    {
        tuyChon.LoginPath = "/login";
        tuyChon.AccessDeniedPath = "/login";
        tuyChon.ExpireTimeSpan = TimeSpan.FromHours(8);
        tuyChon.SlidingExpiration = true;
    });
trinhXayDung.Services.AddAuthorization();
trinhXayDung.Services.AddCascadingAuthenticationState();

trinhXayDung.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var ungDung = trinhXayDung.Build();

// Chế độ chạy bộ kiểm thử nghiệm thu tự động AT01–AT13 qua dòng lệnh
if (args.Contains("--run-acceptance-tests"))
{
    var maThoat = await BoKiemThuTuDongAT.ChayTatCaKiemThuAsync();
    Environment.ExitCode = maThoat;
    return;
}

// Tự động khởi tạo CSDL SQL Server, View/Stored Procedure/Trigger và dữ liệu mẫu 52 tuần
await KhoiTaoDuLieuMau.KhoiTaoNeuChuaCoAsync(ungDung.Services);

if (!ungDung.Environment.IsDevelopment())
{
    ungDung.UseExceptionHandler("/Error", createScopeForErrors: true);
    ungDung.UseHsts();
}

ungDung.UseStaticFiles();
ungDung.UseAuthentication();
ungDung.UseAuthorization();
ungDung.UseAntiforgery();

// 4. Endpoint Đăng nhập / Đăng xuất
ungDung.MapPost("/auth/login", async (HttpContext nguCanhHttp, DichVuXacThucTaiKhoan dichVuXacThuc) =>
{
    var duLieuForm = await nguCanhHttp.Request.ReadFormAsync();
    var tenDangNhap = duLieuForm["username"].ToString();
    var matKhau = duLieuForm["password"].ToString();

    var (thanhCong, thongBaoLoi, taiKhoan) = await dichVuXacThuc.KiemTraDangNhapAsync(tenDangNhap, matKhau);
    if (!thanhCong || taiKhoan is null)
    {
        return Results.Redirect($"/login?error={Uri.EscapeDataString(thongBaoLoi)}");
    }

    var danhSachQuyen = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, taiKhoan.Id.ToString()),
        new(ClaimTypes.Name, taiKhoan.Username),
        new(ClaimTypes.Role, taiKhoan.Role.ToString()),
        new("FullName", taiKhoan.FullName)
    };
    if (taiKhoan.TeacherId.HasValue)
        danhSachQuyen.Add(new("TeacherId", taiKhoan.TeacherId.Value.ToString()));
    if (taiKhoan.ClassGroupId.HasValue)
        danhSachQuyen.Add(new("ClassGroupId", taiKhoan.ClassGroupId.Value.ToString()));

    var danhTinh = new ClaimsIdentity(danhSachQuyen, CookieAuthenticationDefaults.AuthenticationScheme);
    await nguCanhHttp.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(danhTinh),
        new AuthenticationProperties { IsPersistent = true });

    return Results.Redirect("/");
}).DisableAntiforgery();

ungDung.MapPost("/auth/logout", async (HttpContext nguCanhHttp) =>
{
    await nguCanhHttp.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

// 5. API Xuất Thời khóa biểu (PDF / CSV / HTML in ấn) — khóa cứng quyền dữ liệu cá nhân ở phía máy chủ
ungDung.MapGet("/api/export/timetable", async (
    HttpContext nguCanhHttp,
    int termId,
    int? classId,
    int? teacherId,
    int? roomId,
    int? subjectId,
    bool? makeupOnly,
    bool? includeExams,
    string? format,
    DichVuTraCuuVaBaoCao dichVuTraCuu,
    DichVuXuatPdfThoiKhoaBieu dichVuXuatPdf) =>
{
    var vaiTro = ThongTinNguoiDungHelper.LayVaiTro(nguCanhHttp.User);
    int? maLopApDung = classId;
    int? maGiaoVienApDung = teacherId;
    int? maPhongApDung = roomId;
    int? maMonApDung = subjectId;
    bool kemLichThi = includeExams ?? true;

    // Giáo viên chỉ được xuất lịch cá nhân của chính mình (bỏ qua mọi tham số truy vấn khác)
    if (vaiTro == UserRole.GiaoVien)
    {
        var maGiaoVienCaNhan = ThongTinNguoiDungHelper.LayMaGiaoVien(nguCanhHttp.User);
        if (!maGiaoVienCaNhan.HasValue) return Results.Forbid();
        maGiaoVienApDung = maGiaoVienCaNhan.Value;
        maLopApDung = null;
        maPhongApDung = null;
        maMonApDung = null;
    }
    // Sinh viên chỉ được xuất lịch của lớp mình (gồm cả lịch học bình thường + lịch thi, không xem dữ liệu lớp/GV khác)
    else if (vaiTro == UserRole.SinhVien)
    {
        var maLopCaNhan = ThongTinNguoiDungHelper.LayMaLopHoc(nguCanhHttp.User);
        if (!maLopCaNhan.HasValue) return Results.Forbid();
        maLopApDung = maLopCaNhan.Value;
        maGiaoVienApDung = null;
        maPhongApDung = null;
        maMonApDung = null;
        kemLichThi = true;
    }

    if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
    {
        var (noiDungPdf, tenTep) = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(
            termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi);
        return Results.File(noiDungPdf, "application/pdf", tenTep);
    }

    if (string.Equals(format, "html", StringComparison.OrdinalIgnoreCase))
    {
        var noiDungHtml = await dichVuTraCuu.XuatThoiKhoaBieuHtmlAsync(
            termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi);
        return Results.Content(noiDungHtml, "text/html; charset=utf-8");
    }

    var duLieuCsv = await dichVuTraCuu.XuatThoiKhoaBieuCsvAsync(
        termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi);
    return Results.File(duLieuCsv, "text/csv; charset=utf-8", $"thoikhoabieu_namhoc_hk{termId}.csv");
}).RequireAuthorization();

// 6. API Xuất Báo cáo thống kê CSV (chỉ dành cho Admin & Phòng đào tạo)
ungDung.MapGet("/api/export/report", async (
    int termId,
    string? type,
    DichVuTraCuuVaBaoCao dichVuTraCuu) =>
{
    var loaiBaoCao = string.IsNullOrWhiteSpace(type) ? "classes" : type;
    var duLieuCsv = await dichVuTraCuu.XuatBaoCaoThongKeCsvAsync(termId, loaiBaoCao);
    return Results.File(duLieuCsv, "text/csv; charset=utf-8", $"baocao_{loaiBaoCao}_hk{termId}.csv");
}).RequireAuthorization(chinhSach => chinhSach.RequireRole(nameof(UserRole.Admin)));

ungDung.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

ungDung.Run();
