using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BaiTapLon.Models;
using Microsoft.IdentityModel.Tokens;

namespace BaiTapLon.Services;

/// <summary>
/// Tạo và xác thực JWT Bearer token cho Swagger UI và các client REST API.
/// </summary>
public static class JwtTokenHelper
{
    public const string DefaultKey = "QLDaoTao_ANND_52Tuan_JwtSecretKey_2026_Min32Chars!";

        public static (string Token, DateTime ExpiresAtUtc) CreateToken(AppUser user, IConfiguration config)
    {
        var keyStr = config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(keyStr) || keyStr.Length < 32) keyStr = DefaultKey;
        var issuer = config["Jwt:Issuer"] ?? "QLDaoTao.Api";
        var audience = config["Jwt:Audience"] ?? "QLDaoTao.Clients";
        var hours = int.TryParse(config["Jwt:ExpireHours"], out var h) && h > 0 ? h : 8;

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("FullName", user.FullName),
            new("SecurityStamp", user.SecurityStamp ?? "")
        };
        if (user.TeacherId.HasValue) claims.Add(new("TeacherId", user.TeacherId.Value.ToString()));
        if (user.ClassGroupId.HasValue) claims.Add(new("ClassGroupId", user.ClassGroupId.Value.ToString()));
        if (user.DepartmentId.HasValue) claims.Add(new("DepartmentId", user.DepartmentId.Value.ToString()));

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyStr));
        var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var expiresAtUtc = DateTime.UtcNow.AddHours(hours);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }

    public static TokenValidationParameters GetValidationParameters(IConfiguration config)
    {
        var keyStr = config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(keyStr) || keyStr.Length < 32) keyStr = DefaultKey;
        var issuer = config["Jwt:Issuer"] ?? "QLDaoTao.Api";
        var audience = config["Jwt:Audience"] ?? "QLDaoTao.Clients";

        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyStr)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    }
}
