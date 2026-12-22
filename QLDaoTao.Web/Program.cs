using System.Net.Http.Headers;
using System.Security.Claims;
using BaiTapLon.Components;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Radzen;

var builder = WebApplication.CreateBuilder(args);

var apiBaseUrl = (builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5204").TrimEnd('/') + "/";

builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("QLDaoTaoApi", c =>
{
    c.BaseAddress = new Uri(apiBaseUrl);
    c.Timeout = TimeSpan.FromSeconds(220);
});

builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped<DichVuXacThucTaiKhoan>();
builder.Services.AddScoped<DichVuQuanLyDanhMuc>();
builder.Services.AddScoped<DichVuDaoTaoVaRangBuoc>();
builder.Services.AddScoped<BoKiemTraXungDotLich>();
builder.Services.AddScoped<DichVuXepLichTuDong>();
builder.Services.AddScoped<DichVuQuyTrinhThoiKhoaBieu>();
builder.Services.AddScoped<DichVuSuKienDotXuatVaHocBu>();
builder.Services.AddScoped<DichVuTraCuuVaBaoCao>();
builder.Services.AddScoped<DieuChinhLich>();
builder.Services.AddScoped<DichVuTienTrinhVaKhaThi>();
builder.Services.AddScoped<DichVuDoiLichVaMuonPhong>();
builder.Services.AddScoped<CauHinhAiAgent>();
builder.Services.AddScoped<DichVuLichSuChatAi>();
builder.Services.AddScoped<DichVuMcpClient>();
builder.Services.AddScoped<DichVuHuongDanAi>();
builder.Services.AddScoped<DichVuTroLyAgent>();
builder.Services.AddScoped<TrangThaiThongBaoService>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddRadzenComponents();
builder.Services.AddRadzenCookieThemeService(options =>
{
    options.Name = "QLDaoTaoTheme";
    options.Duration = TimeSpan.FromDays(365);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapPost("/auth/login", async (HttpContext ctx, DichVuXacThucTaiKhoan auth) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var username = form["username"].ToString();
    var password = form["password"].ToString();

    var clientIp = ctx.Connection.RemoteIpAddress?.ToString();
    var (ok, err, user, token) = await auth.DangNhapQuaApiAsync(username, password, clientIp);
    if (!ok || user is null || string.IsNullOrWhiteSpace(token))
        return Results.Redirect($"/login?error={Uri.EscapeDataString(err)}");

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.Username),
        new(ClaimTypes.Role, user.Role.ToString()),
        new("FullName", user.FullName),
        new("JwtToken", token)
    };
    if (user.TeacherId.HasValue) claims.Add(new("TeacherId", user.TeacherId.Value.ToString()));
    if (user.ClassGroupId.HasValue) claims.Add(new("ClassGroupId", user.ClassGroupId.Value.ToString()));
    if (user.DepartmentId.HasValue) claims.Add(new("DepartmentId", user.DepartmentId.Value.ToString()));

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity),
        new AuthenticationProperties { IsPersistent = true });

    return Results.Redirect("/");
}).DisableAntiforgery();

app.MapPost("/auth/refresh-session", async (HttpContext ctx) =>
{
    if (ctx.User.Identity?.IsAuthenticated != true)
        return Results.Unauthorized();
    var form = await ctx.Request.ReadFormAsync();
    var newToken = form["accessToken"].ToString();
    var newFullName = form["fullName"].ToString();
    var returnUrl = form["returnUrl"].ToString();
    if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/'))
        returnUrl = "/profile";

    var claims = ctx.User.Claims.ToList();
    if (!string.IsNullOrWhiteSpace(newToken))
    {
        claims.RemoveAll(c => c.Type == "JwtToken");
        claims.Add(new Claim("JwtToken", newToken));
    }
    if (!string.IsNullOrWhiteSpace(newFullName))
    {
        claims.RemoveAll(c => c.Type == "FullName");
        claims.Add(new Claim("FullName", newFullName.Trim()));
    }

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity),
        new AuthenticationProperties { IsPersistent = true });
    return Results.Redirect(returnUrl);
}).RequireAuthorization().DisableAntiforgery();

app.MapPost("/auth/logout", async (HttpContext ctx, IHttpClientFactory httpFactory) =>
{
    var token = ctx.User.FindFirstValue("JwtToken");
    if (!string.IsNullOrWhiteSpace(token))
    {
        try
        {
            using var client = httpFactory.CreateClient("QLDaoTaoApi");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            await client.PostAsync("api/auth/logout", null);
        }
        catch { }
    }
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

static async Task ProxyGetToApiAsync(HttpContext ctx, IHttpClientFactory httpFactory, string targetRelativePath)
{
    using var client = httpFactory.CreateClient("QLDaoTaoApi");
    var token = ctx.User.FindFirstValue("JwtToken");
    if (!string.IsNullOrWhiteSpace(token))
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    var url = targetRelativePath + ctx.Request.QueryString;
    using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
    ctx.Response.StatusCode = (int)resp.StatusCode;

    if (resp.Content.Headers.ContentType is { } ct)
        ctx.Response.ContentType = ct.ToString();
    if (resp.Content.Headers.ContentDisposition is { } cd)
        ctx.Response.Headers.ContentDisposition = cd.ToString();

    await resp.Content.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
}

app.MapGet("/api/export/{**rest}", (HttpContext ctx, string rest, IHttpClientFactory httpFactory)
    => ProxyGetToApiAsync(ctx, httpFactory, $"api/export/{rest}")).RequireAuthorization();

app.MapGet("/api/catalog/import/template/{entity}", (HttpContext ctx, string entity, IHttpClientFactory httpFactory)
    => ProxyGetToApiAsync(ctx, httpFactory, $"api/catalog/import/template/{entity}")).RequireAuthorization();

app.MapGet("/api/tts", (HttpContext ctx, IHttpClientFactory httpFactory)
    => ProxyGetToApiAsync(ctx, httpFactory, "api/tts")).RequireAuthorization();

app.MapGet("/uploads/{**rest}", (HttpContext ctx, string rest, IHttpClientFactory httpFactory)
    => ProxyGetToApiAsync(ctx, httpFactory, $"uploads/{rest}")).RequireAuthorization();

app.MapGet("/mcp/info", (HttpContext ctx, IHttpClientFactory httpFactory)
    => ProxyGetToApiAsync(ctx, httpFactory, "mcp/info")).RequireAuthorization();

app.MapPost("/mcp", async (HttpContext ctx, IHttpClientFactory httpFactory) =>
{
    using var client = httpFactory.CreateClient("QLDaoTaoApi");
    var token = ctx.User.FindFirstValue("JwtToken");
    if (!string.IsNullOrWhiteSpace(token))
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    using var bodyContent = new StreamContent(ctx.Request.Body);
    if (!string.IsNullOrWhiteSpace(ctx.Request.ContentType))
        bodyContent.Headers.TryAddWithoutValidation("Content-Type", ctx.Request.ContentType);

    using var resp = await client.PostAsync("mcp" + ctx.Request.QueryString, bodyContent, ctx.RequestAborted);
    ctx.Response.StatusCode = (int)resp.StatusCode;
    if (resp.Content.Headers.ContentType is { } ct)
        ctx.Response.ContentType = ct.ToString();
    await resp.Content.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
}).RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
