using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BaiTapLon.Services;

public record McpServerConfig(string Name, string Url, bool Enabled = true, string? BearerToken = null);

public class DichVuMcpClient(DichVuMcpServer localServer, IHttpClientFactory httpFactory)
{
    private readonly string _tepLuu = Path.Combine(Directory.GetCurrentDirectory(), "mcp-servers.json");
    private readonly object _khoa = new();

    public List<McpServerConfig> LayDanhSachMayChu()
    {
        lock (_khoa)
        {
            if (!File.Exists(_tepLuu)) return new();
            try
            {
                return JsonSerializer.Deserialize<List<McpServerConfig>>(File.ReadAllText(_tepLuu)) ?? new();
            }
            catch { return new(); }
        }
    }

    internal static bool LaUrlAnToan(string? raw, bool choPhepLoopback)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        var host = uri.Host;
        if (host.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase) || host.Equals("metadata.google.internal", StringComparison.OrdinalIgnoreCase))
            return false;
        if (System.Net.IPAddress.TryParse(host, out var ip))
        {
            var bytes = ip.GetAddressBytes();
            if (bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254) return false; // Link-local / cloud metadata
            if (bytes.Length == 4 && bytes[0] == 0) return false;
            if (!choPhepLoopback && System.Net.IPAddress.IsLoopback(ip)) return false;
        }
        else if (!choPhepLoopback && host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return true;
    }

    public (bool Ok, string Message) LuuMayChu(McpServerConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.Name))
            return (false, "Tên MCP Server không được trống.");
        var cleanName = new string(cfg.Name.Trim().Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        var cleanUrl = cfg.Url?.Trim().TrimEnd('/') ?? "";
        if (!LaUrlAnToan(cleanUrl, choPhepLoopback: true))
            return (false, "URL MCP không hợp lệ hoặc trỏ tới địa chỉ bị chặn (169.254.x.x / 0.0.0.0 / metadata).");

        lock (_khoa)
        {
            var list = LayDanhSachMayChu();
            var existing = list.FirstOrDefault(x => x.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase));
            var token = string.IsNullOrWhiteSpace(cfg.BearerToken) ? null
                : (cfg.BearerToken == "***" ? existing?.BearerToken : cfg.BearerToken.Trim());
            list.RemoveAll(x => x.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase));
            list.Add(new McpServerConfig(cleanName, cleanUrl, cfg.Enabled, token));
            File.WriteAllText(_tepLuu, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        return (true, $"Đã lưu MCP Server '{cleanName}' ({cleanUrl}).");
    }

    public void XoaMayChu(string name)
    {
        lock (_khoa)
        {
            var list = LayDanhSachMayChu();
            if (list.RemoveAll(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 0)
                File.WriteAllText(_tepLuu, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    public IReadOnlyList<McpResourceDefinition> DanhSachTaiNguyen() => localServer.DanhSachTaiNguyen();

    public async Task<string> DocNguCanhTaiNguyenAsync(McpContext ctx)
    {
        var rulesText = await localServer.DocTaiNguyenAsync("qlbtl://rules/scheduling", ctx);
        var termText = await localServer.DocTaiNguyenAsync("qlbtl://term/active", ctx);
        var catalogText = await localServer.DocTaiNguyenAsync("qlbtl://catalog/snapshot", ctx);
        return $"{termText}\n{catalogText}\n{rulesText}";
    }

    public async Task<List<McpToolDefinition>> LietKeCongCuAsync(McpContext ctx)
    {
        var all = new List<McpToolDefinition>(localServer.DanhSachCongCu());
        foreach (var srv in LayDanhSachMayChu().Where(s => s.Enabled))
        {
            try
            {
                using var client = CreateClient(srv);
                var req = new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } };
                using var resp = await client.PostAsJsonAsync(srv.Url, req);
                if (!resp.IsSuccessStatusCode) continue;
                var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
                if (!json.TryGetProperty("result", out var res) || !res.TryGetProperty("tools", out var tools) || tools.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (var t in tools.EnumerateArray())
                {
                    var toolName = t.GetProperty("name").GetString() ?? "";
                    if (string.IsNullOrEmpty(toolName)) continue;
                    var desc = t.TryGetProperty("description", out var d) ? (d.GetString() ?? "") : "";
                    var schema = t.TryGetProperty("inputSchema", out var s) ? (object)s.Clone() : new { type = "object", properties = new { } };
                    all.Add(new McpToolDefinition($"ext__{srv.Name}__{toolName}", $"[{srv.Name}] {desc}", schema, true, srv.Name));
                }
            }
            catch { }
        }
        return all;
    }

    public async Task<(McpCallResult Result, string ServerName)> GoiCongCuAsync(string name, JsonElement args, McpContext ctx)
    {
        if (!name.StartsWith("ext__", StringComparison.Ordinal))
        {
            var res = await localServer.GoiCongCuAsync(name, args, ctx);
            return (res, "ql-daotao-mcp");
        }

        var parts = name.Split("__", 3, StringSplitOptions.None);
        if (parts.Length < 3)
            return (new McpCallResult(false, "{\"ok\":false,\"error\":\"Tên tool MCP ngoài không hợp lệ.\"}", "Sai định dạng", false), "external");

        var srv = LayDanhSachMayChu().FirstOrDefault(s => s.Name.Equals(parts[1], StringComparison.OrdinalIgnoreCase) && s.Enabled);
        if (srv is null)
            return (new McpCallResult(false, "{\"ok\":false,\"error\":\"MCP Server không tồn tại hoặc đang tắt.\"}", "Không tìm thấy server", false), parts[1]);

        try
        {
            using var client = CreateClient(srv);
            var req = new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = parts[2], arguments = args } };
            using var resp = await client.PostAsJsonAsync(srv.Url, req);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
            var result = json.GetProperty("result");
            bool isErr = result.TryGetProperty("isError", out var e) && e.ValueKind == JsonValueKind.True;
            var text = result.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array && c.GetArrayLength() > 0
                ? (c[0].TryGetProperty("text", out var txt) ? txt.GetString() ?? "{}" : c[0].ToString())
                : result.ToString();
            return (new McpCallResult(!isErr, text, isErr ? "Lỗi từ MCP ngoài" : $"Đã gọi {parts[2]}", true), srv.Name);
        }
        catch (Exception ex)
        {
            return (new McpCallResult(false, JsonSerializer.Serialize(new { ok = false, error = ex.Message }), ex.Message, false), srv.Name);
        }
    }

    private HttpClient CreateClient(McpServerConfig srv)
    {
        var client = httpFactory.CreateClient("mcp");
        if (!string.IsNullOrWhiteSpace(srv.BearerToken))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", srv.BearerToken);
        return client;
    }
}
