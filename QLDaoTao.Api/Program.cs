using System.Reflection;
using System.Security.Claims;
using System.Text.Json.Serialization;
using BaiTapLon.Data;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;

var trinhXayDung = WebApplication.CreateBuilder(args);
bool chayKiemThu = args.Contains("--run-acceptance-tests");
bool moiTruongMau = trinhXayDung.Environment.IsDevelopment() || chayKiemThu;
if (!moiTruongMau)
{
    var jwtKey = trinhXayDung.Configuration["Jwt:Key"];
    if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32 || jwtKey == JwtTokenHelper.DefaultKey)
        throw new InvalidOperationException("Production yêu cầu cấu hình Jwt__Key riêng có ít nhất 32 ký tự.");
}

// 1. Kết nối SQL Server (tự fallback LocalDB nếu MSSQLSERVER chưa chạy)
var chuoiCauHinh = trinhXayDung.Configuration.GetConnectionString("DefaultConnection");
if (!moiTruongMau && string.IsNullOrWhiteSpace(chuoiCauHinh))
    throw new InvalidOperationException("Production yêu cầu cấu hình chuỗi kết nối SQL Server.");
var chuoiKetNoi = moiTruongMau
    ? KhoiTaoDuLieuMau.ChonChuoiKetNoiKhaDung(chuoiCauHinh
        ?? "Server=(localdb)\\MSSQLLocalDB;Database=QuanLyThoiKhoaBieu;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True")
    : chuoiCauHinh!;

trinhXayDung.Services.AddDbContextFactory<UngDungDbContext>(tuyChon => tuyChon.UseSqlServer(chuoiKetNoi));

// 2. Đăng ký các dịch vụ nghiệp vụ (Dependency Injection)
trinhXayDung.Services.AddScoped<DichVuXacThucTaiKhoan>();
trinhXayDung.Services.AddScoped<DichVuQuanLyDanhMuc>();
trinhXayDung.Services.AddScoped<DichVuDaoTaoVaRangBuoc>();
trinhXayDung.Services.AddScoped<BoKiemTraXungDotLich>();
trinhXayDung.Services.AddScoped<ToiUuLichLocalSearch>();
trinhXayDung.Services.AddScoped<BoXepLichThi>();
trinhXayDung.Services.AddScoped<DichVuXepLichTuDong>();
trinhXayDung.Services.AddScoped<DichVuNhapDuLieuHangLoat>();
trinhXayDung.Services.AddSingleton<DichVuTacVuXepLichNen>();
trinhXayDung.Services.AddScoped<DichVuQuyTrinhThoiKhoaBieu>();
trinhXayDung.Services.AddScoped<DichVuSuKienDotXuatVaHocBu>();
trinhXayDung.Services.AddScoped<DichVuTraCuuVaBaoCao>();
trinhXayDung.Services.AddScoped<DichVuXuatPdfThoiKhoaBieu>();
trinhXayDung.Services.AddScoped<DieuChinhLich>();
trinhXayDung.Services.AddScoped<DichVuBaiHocVaLopMoRong>();
trinhXayDung.Services.AddScoped<DichVuTienTrinhVaKhaThi>();
trinhXayDung.Services.AddScoped<DichVuDoiLichVaMuonPhong>();
trinhXayDung.Services.AddSingleton<CauHinhAiAgent>();
trinhXayDung.Services.AddSingleton<DichVuLichSuChatAi>();
trinhXayDung.Services.AddSingleton<BoGioiHanDangNhap>();
trinhXayDung.Services.AddScoped<DichVuMcpServer>();
trinhXayDung.Services.AddScoped<DichVuMcpClient>();
trinhXayDung.Services.AddScoped<DichVuHuongDanAi>();
trinhXayDung.Services.AddScoped<DichVuTroLyAgent>();
trinhXayDung.Services.AddHttpClient("mcp", c => c.Timeout = TimeSpan.FromSeconds(45));
trinhXayDung.Services.AddHttpClient("tts", c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
});
trinhXayDung.Services.AddHttpClient("ollama", (sp, client) =>
{
    var cfg = sp.GetRequiredService<CauHinhAiAgent>();
    client.Timeout = TimeSpan.FromSeconds(cfg.TimeoutSeconds);
    client.DefaultRequestHeaders.TryAddWithoutValidation("ngrok-skip-browser-warning", "true");
});

// 3. Cấu hình xác thực kép JWT Bearer + Cookie — luôn trả 401/403 JSON cho REST API & MCP
const string DualAuthScheme = "DualAuth";
trinhXayDung.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = DualAuthScheme;
        options.DefaultAuthenticateScheme = DualAuthScheme;
        options.DefaultChallengeScheme = DualAuthScheme;
    })
    .AddPolicyScheme(DualAuthScheme, "JWT Bearer or Cookie", options =>
    {
        options.ForwardDefaultSelector = ctx =>
        {
            var authHeader = ctx.Request.Headers.Authorization.ToString();
            return authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? JwtBearerDefaults.AuthenticationScheme
                : CookieAuthenticationDefaults.AuthenticationScheme;
        };
    })
    .AddCookie(tuyChon =>
    {
        tuyChon.ExpireTimeSpan = TimeSpan.FromHours(8);
        tuyChon.SlidingExpiration = true;
        tuyChon.Cookie.HttpOnly = true;
        tuyChon.Cookie.SameSite = SameSiteMode.Lax;
        tuyChon.Cookie.SecurePolicy = moiTruongMau ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        tuyChon.Events = new CookieAuthenticationEvents
        {
            OnRedirectToLogin = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return ctx.Response.WriteAsJsonAsync(new { error = "Chưa đăng nhập. Hãy gọi POST /api/auth/login trước." });
            },
            OnRedirectToAccessDenied = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return ctx.Response.WriteAsJsonAsync(new { error = "Tài khoản không đủ quyền thực hiện API này." });
            },
            OnValidatePrincipal = async ctx =>
            {
                var uidStr = ctx.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var stamp = ctx.Principal?.FindFirst("SecurityStamp")?.Value;
                if (!int.TryParse(uidStr, out var uid))
                {
                    ctx.RejectPrincipal();
                    return;
                }
                var authSvc = ctx.HttpContext.RequestServices.GetRequiredService<DichVuXacThucTaiKhoan>();
                if (!await authSvc.KiemTraPhienHopLeAsync(uid, stamp))
                {
                    ctx.RejectPrincipal();
                    await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(
                        ctx.HttpContext, CookieAuthenticationDefaults.AuthenticationScheme);
                }
            }
        };
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = JwtTokenHelper.GetValidationParameters(trinhXayDung.Configuration);
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                var uidStr = ctx.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var stamp = ctx.Principal?.FindFirst("SecurityStamp")?.Value;
                if (!int.TryParse(uidStr, out var uid))
                {
                    ctx.Fail("Token thiếu thông tin người dùng.");
                    return;
                }
                var authSvc = ctx.HttpContext.RequestServices.GetRequiredService<DichVuXacThucTaiKhoan>();
                if (!await authSvc.KiemTraPhienHopLeAsync(uid, stamp))
                    ctx.Fail("Phiên đăng nhập đã bị thu hồi hoặc tài khoản đã bị khóa.");
            },
            OnChallenge = ctx =>
            {
                ctx.HandleResponse();
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return ctx.Response.WriteAsJsonAsync(new { error = "Token JWT không hợp lệ hoặc đã hết hạn. Hãy gọi POST /api/auth/login để lấy accessToken." });
            },
            OnForbidden = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return ctx.Response.WriteAsJsonAsync(new { error = "Tài khoản không đủ quyền thực hiện API này." });
            }
        };
    });
trinhXayDung.Services.AddAuthorization();

// 4. REST API Controllers + Swagger / OpenAPI + CORS
trinhXayDung.Services.AddControllers(options =>
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
    .AddJsonOptions(opt =>
    {
        opt.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        opt.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
trinhXayDung.Services.AddEndpointsApiExplorer();
trinhXayDung.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "QL Đào tạo 52 tuần — REST API",
        Version = "v1",
        Description = "REST API & Swagger UI cho hệ thống Quản lý Đào tạo 52 tuần (Học viện ANND). " +
                      "Đăng nhập bằng POST /api/auth/login (mẫu: admin / 123456) để lấy accessToken (dán vào nút Authorize 🔒) hoặc dùng Cookie tự động."
    });

    c.CustomSchemaIds(t => t.FullName?.Replace("+", "."));

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập JWT accessToken lấy từ POST /api/auth/login (không cần gõ chữ 'Bearer ')."
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
        c.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
});
var allowedOrigins = trinhXayDung.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ??
    (moiTruongMau ? new[] { "http://localhost:5105", "http://localhost:5204" } : Array.Empty<string>());
trinhXayDung.Services.AddCors(opt =>
    opt.AddPolicy("SwaggerCors", p => p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var ungDung = trinhXayDung.Build();

// Chế độ chạy bộ kiểm thử nghiệm thu tự động AT01–AT17 qua dòng lệnh
if (chayKiemThu)
{
    var maThoat = await BoKiemThuTuDongAT.ChayTatCaKiemThuAsync();
    Environment.ExitCode = maThoat;
    return;
}

// Tự động khởi tạo CSDL SQL Server, View/Stored Procedure/Trigger và dữ liệu mẫu 52 tuần
await KhoiTaoDuLieuMau.KhoiTaoNeuChuaCoAsync(ungDung.Services, moiTruongMau);

if (!ungDung.Environment.IsDevelopment())
{
    ungDung.UseExceptionHandler(appErr => appErr.Run(async ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await ctx.Response.WriteAsJsonAsync(new { error = "Lỗi máy chủ nội bộ." });
    }));
    ungDung.UseHsts();
}

ungDung.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/uploads/signatures", StringComparison.OrdinalIgnoreCase),
    branch => branch.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = ctx =>
        {
            if (ctx.Context.Request.Path.StartsWithSegments("/uploads", StringComparison.OrdinalIgnoreCase))
                ctx.Context.Response.Headers["Cache-Control"] = "private, no-store";
        }
    }));
ungDung.UseCors("SwaggerCors");
ungDung.UseAuthentication();
ungDung.UseAuthorization();

// Phục vụ ảnh chữ ký số chỉ cho người đã đăng nhập (chống path traversal)
ungDung.MapGet("/uploads/signatures/{fileName}", (string fileName, IWebHostEnvironment env) =>
{
    var safeName = Path.GetFileName(fileName);
    if (string.IsNullOrWhiteSpace(safeName) || !safeName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest();
    var fullPath = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", "signatures", safeName);
    if (!File.Exists(fullPath)) return Results.NotFound();
    return Results.File(fullPath, "image/png");
}).RequireAuthorization().ExcludeFromDescription();

// Swagger UI tại /swagger
ungDung.UseSwagger();
ungDung.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "QL Đào tạo 52 tuần - REST API v1");
    c.RoutePrefix = "swagger";
    c.DocumentTitle = "Swagger UI - Quản lý Đào tạo 52 tuần";
});

// Trang gốc chuyển thẳng vào Swagger UI
ungDung.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

ungDung.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    service = "QLDaoTao.Api",
    utcTime = DateTime.UtcNow
})).WithTags("Health");

// 5. API Xuất Thời khóa biểu & Báo cáo (PDF / Excel / CSV / ICS / HTML)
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
    string? versionId,
    int? fromWeek,
    int? toWeek,
    DateTime? date,
    string? building,
    int? departmentId,
    int? studentUserId,
    DichVuTraCuuVaBaoCao dichVuTraCuu,
    DichVuXuatPdfThoiKhoaBieu dichVuXuatPdf,
    DichVuQuanLyDanhMuc dichVuDanhMuc) =>
{
    var term = (await dichVuDanhMuc.LayDanhSachNamHocAsync()).FirstOrDefault(t => t.Id == termId);
    if (term is null)
        return Results.NotFound(new { error = "Không tìm thấy năm học." });
    if (!BoLocXuatLich.KhoangTuanHopLe(fromWeek, toWeek, term.TotalWeeks))
        return Results.BadRequest(new { error = $"Khoảng tuần phải tăng dần và nằm trong tuần 1–{term.TotalWeeks}." });
    int? parsedVersionId = null;
    if (!string.IsNullOrWhiteSpace(versionId))
    {
        if (!int.TryParse(versionId, out var vid))
            return Results.BadRequest(new { error = "Mã phiên bản (versionId) không hợp lệ." });
        parsedVersionId = vid;
    }
    var fmt = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
    if (fmt is not ("pdf" or "html" or "ics" or "xls" or "csv"))
        return Results.BadRequest(new { error = $"Định dạng xuất '{format}' không hợp lệ (hỗ trợ: pdf, html, ics, xls, csv)." });
    var vaiTro = ThongTinNguoiDungHelper.LayVaiTro(nguCanhHttp.User);
    int? maKhoaApDung = vaiTro == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(nguCanhHttp.User) : null;
    if (vaiTro == UserRole.Khoa && !maKhoaApDung.HasValue) return Results.Forbid();
    if (vaiTro == UserRole.Khoa && departmentId.HasValue && departmentId.Value != maKhoaApDung!.Value)
        return Results.Forbid();
    if (vaiTro is UserRole.Admin or UserRole.LanhDao) maKhoaApDung = departmentId;
    bool caNhan = vaiTro is UserRole.GiaoVien or UserRole.SinhVien;
    var boLoc = new BoLocXuatLich(fromWeek, toWeek, date, caNhan ? null : building, caNhan ? null : studentUserId);
    int? maLopApDung = classId;
    int? maGiaoVienApDung = teacherId;
    int? maPhongApDung = roomId;
    int? maMonApDung = subjectId;
    bool kemLichThi = includeExams ?? true;

    if (vaiTro == UserRole.GiaoVien)
    {
        var maGiaoVienCaNhan = ThongTinNguoiDungHelper.LayMaGiaoVien(nguCanhHttp.User);
        if (!maGiaoVienCaNhan.HasValue) return Results.Forbid();
        maGiaoVienApDung = maGiaoVienCaNhan.Value;
        maLopApDung = null; maPhongApDung = null;
    }
    else if (vaiTro == UserRole.SinhVien)
    {
        var maLopCaNhan = ThongTinNguoiDungHelper.LayMaLopHoc(nguCanhHttp.User);
        if (!maLopCaNhan.HasValue) return Results.Forbid();
        maLopApDung = maLopCaNhan.Value;
        maGiaoVienApDung = null; maPhongApDung = null;
    }

    var (okVer, resolvedVersionId, errVer) = await dichVuTraCuu.KiemTraVaGiaiQuyetPhienBanAsync(termId, parsedVersionId, vaiTro);
    if (!okVer)
    {
        return vaiTro is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa
            ? Results.Json(new { error = errVer }, statusCode: StatusCodes.Status403Forbidden)
            : Results.BadRequest(new { error = errVer });
    }

    if (fmt == "pdf")
    {
        var (noiDungPdf, tenTep) = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(
            termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi, resolvedVersionId, maKhoaApDung, boLoc);
        return Results.File(noiDungPdf, "application/pdf", tenTep);
    }

    if (fmt == "html")
    {
        var noiDungHtml = await dichVuTraCuu.XuatThoiKhoaBieuHtmlAsync(
            termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi, resolvedVersionId, maKhoaApDung, boLoc);
        return Results.Content(noiDungHtml, "text/html; charset=utf-8");
    }

    if (fmt == "ics")
    {
        try
        {
            var duLieuIcs = await dichVuTraCuu.XuatThoiKhoaBieuIcsAsync(
                termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonHoc: maMonApDung, chiLayLichBu: makeupOnly ?? false, baoGomLichThi: kemLichThi, maPhienBanCuThe: resolvedVersionId, maKhoa: maKhoaApDung, boLoc: boLoc);
            return Results.File(duLieuIcs, "text/calendar; charset=utf-8", $"thoikhoabieu_hk{termId}.ics");
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    if (fmt == "xls")
    {
        var duLieuXls = await dichVuTraCuu.XuatThoiKhoaBieuExcelXmlAsync(
            termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi, resolvedVersionId, maKhoaApDung, boLoc);
        return Results.File(duLieuXls, "application/vnd.ms-excel", $"thoikhoabieu_hk{termId}.xls");
    }

    var duLieuCsv = await dichVuTraCuu.XuatThoiKhoaBieuCsvAsync(
        termId, maLopApDung, maGiaoVienApDung, maPhongApDung, maMonApDung, makeupOnly ?? false, kemLichThi, resolvedVersionId, maKhoaApDung, boLoc);
    return Results.File(duLieuCsv, "text/csv; charset=utf-8", $"thoikhoabieu_namhoc_hk{termId}.csv");
}).RequireAuthorization().WithTags("Export");

ungDung.MapGet("/api/export/rooms", async (int termId, int week, string? versionId, HttpContext http,
    DichVuTraCuuVaBaoCao reports, DichVuQuanLyDanhMuc catalog) =>
{
    int? parsedVersionId = null;
    if (!string.IsNullOrWhiteSpace(versionId))
    {
        if (!int.TryParse(versionId, out var vid))
            return Results.BadRequest(new { error = "Mã phiên bản (versionId) không hợp lệ." });
        parsedVersionId = vid;
    }
    var role = ThongTinNguoiDungHelper.LayVaiTro(http.User);
    int? teacher = role == UserRole.GiaoVien ? ThongTinNguoiDungHelper.LayMaGiaoVien(http.User) : null;
    int? group = role == UserRole.SinhVien ? ThongTinNguoiDungHelper.LayMaLopHoc(http.User) : null;
    int? department = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(http.User) : null;
    if (role == UserRole.Khoa && department == null) return Results.Forbid();
    if ((role == UserRole.GiaoVien && teacher == null) || (role == UserRole.SinhVien && group == null)) return Results.Forbid();
    var (okVer, resolvedVersionId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, parsedVersionId, role);
    if (!okVer)
    {
        return role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa
            ? Results.Json(new { error = errVer }, statusCode: StatusCodes.Status403Forbidden)
            : Results.BadRequest(new { error = errVer });
    }
    var data = await reports.LayDuLieuThoiKhoaBieuNamAsync(termId, group, teacher, maPhienBanCuThe: resolvedVersionId, maKhoa: department);
    if (data.NamHoc == null || data.PhienBanLich == null || week < 1 || week > data.NamHoc.TotalWeeks)
        return Results.BadRequest(new { error = "Chưa có phiên bản thời khóa biểu hợp lệ hoặc tuần không nằm trong năm học." });
    var rooms = role is UserRole.Admin or UserRole.LanhDao ? await catalog.LayDanhSachPhongHocAsync() : data.DanhSachBuoiHoc
        .Where(s => s.Room != null && s.Status != SlotStatus.CancelledByEvent).Select(s => s.Room!).DistinctBy(r => r.Id).ToList();
    return Results.File(BaoCaoPdf.LichPhong(data, rooms, week), "application/pdf", $"LichHoiTruong_Tuan{week}.pdf");
}).RequireAuthorization().WithTags("Export");

ungDung.MapGet("/api/export/summary", async (int termId, int? versionId, HttpContext http, DichVuTraCuuVaBaoCao reports, DichVuQuanLyDanhMuc catalog) =>
{
    if (!(await catalog.LayDanhSachNamHocAsync()).Any(t => t.Id == termId))
        return Results.NotFound(new { error = "Không tìm thấy năm học." });
    var role = ThongTinNguoiDungHelper.LayVaiTro(http.User);
    var (okVer, resolvedVersionId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
    if (!okVer) return Results.BadRequest(new { error = errVer });
    return Results.File(await BaoCaoPdf.TongKet(termId, reports, resolvedVersionId), "application/pdf", $"TongKet_{termId}.pdf");
}).RequireAuthorization(p => p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.LanhDao))).WithTags("Export");

ungDung.MapGet("/api/export/report", async (
    int termId,
    string? type,
    int? versionId,
    HttpContext http,
    DichVuTraCuuVaBaoCao dichVuTraCuu,
    DichVuQuanLyDanhMuc catalog) =>
{
    if (!(await catalog.LayDanhSachNamHocAsync()).Any(t => t.Id == termId))
        return Results.NotFound(new { error = "Không tìm thấy năm học." });
    var loaiBaoCao = string.IsNullOrWhiteSpace(type) ? "classes" : type.Trim().ToLowerInvariant();
    if (loaiBaoCao is not ("classes" or "teachers" or "rooms" or "students" or "makeup" or "adjustments"))
        return Results.BadRequest(new { error = $"Loại báo cáo '{type}' không hợp lệ (hỗ trợ: classes, teachers, rooms, students, makeup, adjustments)." });
    var role = ThongTinNguoiDungHelper.LayVaiTro(http.User);
    var (okVer, resolvedVersionId, errVer) = await dichVuTraCuu.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
    if (!okVer) return Results.BadRequest(new { error = errVer });
    var duLieuCsv = await dichVuTraCuu.XuatBaoCaoThongKeCsvAsync(termId, loaiBaoCao, resolvedVersionId);
    return Results.File(duLieuCsv, "text/csv; charset=utf-8", $"baocao_{loaiBaoCao}_hk{termId}.csv");
}).RequireAuthorization(chinhSach => chinhSach.RequireRole(nameof(UserRole.Admin), nameof(UserRole.LanhDao))).WithTags("Export");

ungDung.MapGet("/mcp/info", (DichVuMcpServer mcpServer) => Results.Ok(new
{
    name = "ql-daotao-mcp",
    protocolVersion = "2024-11-05",
    tools = mcpServer.DanhSachCongCu().Select(t => new { t.Name, t.IsWrite, t.Description }),
    resources = mcpServer.DanhSachTaiNguyen()
})).RequireAuthorization(p => p.RequireRole(nameof(UserRole.Admin))).WithTags("MCP");

ungDung.MapPost("/mcp", async (HttpContext http, int? termId, int? versionId, DichVuMcpServer mcpServer, DichVuQuanLyDanhMuc catalog, DichVuTraCuuVaBaoCao reports) =>
{
    System.Text.Json.JsonDocument doc;
    try
    {
        doc = await System.Text.Json.JsonDocument.ParseAsync(http.Request.Body);
    }
    catch (System.Text.Json.JsonException)
    {
        return Results.BadRequest(new { jsonrpc = "2.0", error = new { code = -32700, message = "JSON không hợp lệ." } });
    }
    using var _ = doc;
    int resolvedTerm = termId ?? ((await catalog.LayNamHocHienHanhAsync())?.Id ?? 0);
    int resolvedVersion = versionId ?? (resolvedTerm > 0 ? await reports.LayMaPhienBanHienThiAsync(resolvedTerm) ?? 0 : 0);
    int userId = int.TryParse(http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : 1;
    var response = await mcpServer.XuLyJsonRpcAsync(doc.RootElement, new McpContext(resolvedTerm, resolvedVersion, userId));
    return Results.Ok(response);
}).RequireAuthorization(p => p.RequireRole(nameof(UserRole.Admin))).WithTags("MCP");

ungDung.MapGet("/api/tts", async (string? text, IHttpClientFactory httpFactory) =>
{
    if (string.IsNullOrWhiteSpace(text)) return Results.BadRequest();
    var clean = System.Text.RegularExpressions.Regex.Replace(text, @"[`*_#>]+", " ");
    clean = System.Text.RegularExpressions.Regex.Replace(clean, @"\s+", " ").Trim();
    if (string.IsNullOrEmpty(clean)) return Results.BadRequest();
    if (clean.Length > 200) clean = clean[..200];

    try
    {
        using var client = httpFactory.CreateClient("tts");
        var url = $"https://translate.google.com/translate_tts?ie=UTF-8&tl=vi&client=tw-ob&q={Uri.EscapeDataString(clean)}";
        var bytes = await client.GetByteArrayAsync(url);
        return Results.File(bytes, "audio/mpeg");
    }
    catch
    {
        return Results.StatusCode(502);
    }
}).RequireAuthorization(p => p.RequireRole(nameof(UserRole.Admin))).WithTags("AI Assistant");

// 6. Map REST Controllers
ungDung.MapControllers();

ungDung.Run();
