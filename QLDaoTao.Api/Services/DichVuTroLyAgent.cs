using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BaiTapLon.Models;

namespace BaiTapLon.Services;

public record AgentToolTrace(string ToolName, string Summary, bool IsWrite, bool Success, string ServerName = "ql-daotao-mcp");

public record KetQuaAgent(
    string Reply,
    string ModelUsed,
    List<AgentToolTrace> Traces,
    List<string> Warnings,
    bool DataMutated,
    string? Error = null,
    DeXuatThucHienAi? SuggestedAction = null,
    int ResolvedTermId = 0,
    string ResolvedYear = "",
    int ResolvedVersionId = 0,
    string ResolvedVersionName = "");

public class DichVuTroLyAgent(
    IHttpClientFactory httpFactory,
    CauHinhAiAgent aiConfig,
    DichVuMcpClient mcpClient,
    DichVuQuyTrinhThoiKhoaBieu workflow,
    DichVuQuanLyDanhMuc catalog,
    DichVuTraCuuVaBaoCao reports)
{
    private static readonly string[] ModelUuTien = { "ql-daotao-agent", "qwen3.6:35b", "qwen3.5:35b", "qwen3:32b", "qwen3:30b-a3b", "qwen3.5:27b", "gemma4:31b", "qwen3:14b", "qwen3.5:9b", "qwen3:8b", "qwen3:4b", "qwen2.5:32b", "qwen2.5:14b", "qwen2.5:7b" };

    private static object TaoTuyChonOllama(string model, int numPredict, double temperature) =>
        new { num_ctx = 16384, num_predict = numPredict, temperature, presence_penalty = 0.0 };

    private static bool LaModelCoSuyLuan(string model) =>
        model.StartsWith("ql-daotao-agent", StringComparison.OrdinalIgnoreCase) ||
        model.StartsWith("qwen3", StringComparison.OrdinalIgnoreCase) ||
        model.StartsWith("deepseek-r1", StringComparison.OrdinalIgnoreCase);

    private static bool LaLoiParseToolCall(int statusCode, string errText) =>
        statusCode == 500 &&
        (errText.Contains("expected element type", StringComparison.OrdinalIgnoreCase) ||
         errText.Contains("<function>", StringComparison.OrdinalIgnoreCase) ||
         errText.Contains("<parameter>", StringComparison.OrdinalIgnoreCase) ||
         errText.Contains("tool", StringComparison.OrdinalIgnoreCase) ||
         errText.Contains("parse", StringComparison.OrdinalIgnoreCase) ||
         errText.Contains("xml", StringComparison.OrdinalIgnoreCase) ||
         errText.Contains("unmarshal", StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, object> TaoBodyChat(
        string model, List<object> messages, object[]? tools,
        bool includeThink, bool think, int numPredict, double temperature)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = messages,
            ["stream"] = false,
            ["options"] = TaoTuyChonOllama(model, numPredict, temperature)
        };
        if (tools is not null)
            body["tools"] = tools;
        if (includeThink)
            body["think"] = think;
        return body;
    }

    public async Task<(bool Ok, List<string> Models, string SelectedModel, string Status)> KiemTraKetNoiAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var client = httpFactory.CreateClient("ollama");
            var tags = await client.GetFromJsonAsync<JsonElement>($"{aiConfig.BaseUrl}/api/tags", cts.Token);
            var models = tags.GetProperty("models").EnumerateArray()
                .Where(x => !x.TryGetProperty("remote_host", out _))
                .Select(x => x.GetProperty("name").GetString() ?? "")
                .Where(n => !string.IsNullOrEmpty(n) && !n.Contains("cloud", StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();

            if (models.Count == 0)
                return (false, models, "", "Đã nối tới Ollama nhưng chưa có model cục bộ nào.");

            string picked = PickBestModel(models, aiConfig.Model);
            return (true, models, picked, $"Đã kết nối {aiConfig.BaseUrl} · {models.Count} model (đang chọn: {picked})");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return (false, new(), "", $"Chưa kết nối được tới {aiConfig.BaseUrl}. Kiểm tra Ollama cục bộ hoặc URL Cloudflare Tunnel từ Colab.");
        }
    }

    public async Task<(List<McpToolDefinition> Tools, IReadOnlyList<McpResourceDefinition> Resources, List<McpServerConfig> ExternalServers)> LayTrangThaiMcpAsync(McpContext ctx)
    {
        var tools = await mcpClient.LietKeCongCuAsync(ctx);
        return (tools, mcpClient.DanhSachTaiNguyen(), mcpClient.LayDanhSachMayChu());
    }

    private static string PickBestModel(List<string> available, string preferred)
    {
        var hit = available.FirstOrDefault(m => m.Equals(preferred, StringComparison.OrdinalIgnoreCase))
               ?? available.FirstOrDefault(m => m.StartsWith(preferred + ":", StringComparison.OrdinalIgnoreCase));
        if (hit is not null) return hit;

        foreach (var candidate in ModelUuTien)
        {
            var m = available.FirstOrDefault(x => x.Equals(candidate, StringComparison.OrdinalIgnoreCase) || x.StartsWith(candidate + ":", StringComparison.OrdinalIgnoreCase));
            if (m is not null) return m;
        }
        return available[0];
    }

    private async Task<(int TermId, string Year, int VersionId, string VersionName)> GiaiQuyetNguCanhAsync(
        int termId, int versionId, List<(string Role, string Content)> history)
    {
        var terms = await catalog.LayDanhSachNamHocAsync();
        if (terms.Count == 0) return (0, "", 0, "Chưa có năm học");

        AcademicTerm? chosenTerm = null;
        var lastUserMsg = history.LastOrDefault(x => x.Role == "user").Content ?? "";
        foreach (var t in terms)
        {
            if (!string.IsNullOrWhiteSpace(t.AcademicYear) && lastUserMsg.Contains(t.AcademicYear, StringComparison.OrdinalIgnoreCase))
            {
                chosenTerm = t;
                break;
            }
        }
        if (chosenTerm is null)
        {
            foreach (var h in history.AsEnumerable().Reverse())
            {
                chosenTerm = terms.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.AcademicYear) && h.Content.Contains(t.AcademicYear, StringComparison.OrdinalIgnoreCase));
                if (chosenTerm is not null) break;
            }
        }
        chosenTerm ??= terms.FirstOrDefault(t => t.Id == termId)
                    ?? terms.FirstOrDefault(t => t.IsCurrent)
                    ?? terms.First();

        var versions = await workflow.LayDanhSachPhienBanAsync(chosenTerm.Id);
        TimetableVersion? chosenVer = null;

        var idMatch = Regex.Match(lastUserMsg, @"#(\d+)\b");
        if (idMatch.Success && int.TryParse(idMatch.Groups[1].Value, out var explicitId))
            chosenVer = versions.FirstOrDefault(v => v.Id == explicitId);

        chosenVer ??= versions.FirstOrDefault(v => v.Id == versionId);
        if (chosenVer is null)
        {
            var preferredId = await reports.LayMaPhienBanHienThiAsync(chosenTerm.Id);
            if (preferredId.HasValue)
                chosenVer = versions.FirstOrDefault(v => v.Id == preferredId.Value);
            chosenVer ??= versions.FirstOrDefault();
        }

        return (chosenTerm.Id, chosenTerm.AcademicYear, chosenVer?.Id ?? 0, chosenVer?.Name ?? "Chưa có phiên bản");
    }

    public async Task<KetQuaAgent> XuLyYeuCauAsync(
        int termId,
        int versionId,
        int userId,
        List<(string Role, string Content)> history,
        bool thucThiTuDong = false)
    {
        var traces = new List<AgentToolTrace>();
        var conn = await KiemTraKetNoiAsync();
        if (!conn.Ok)
            return new KetQuaAgent("", "", traces, new(), false, conn.Status);

        var (resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName) = await GiaiQuyetNguCanhAsync(termId, versionId, history);
        var ctx = new McpContext(resolvedTerm, resolvedVersion, userId);
        var resourceContext = await mcpClient.DocNguCanhTaiNguyenAsync(ctx);
        var allMcpTools = await mcpClient.LietKeCongCuAsync(ctx);
        var activeTools = thucThiTuDong
            ? allMcpTools
            : allMcpTools.Where(t => !t.IsWrite).ToList();

        var warnings = new List<string>();
        BaoCaoXungDot? issues = null;
        if (resolvedVersion > 0)
        {
            issues = await workflow.KiemTraPhienBanAsync(resolvedVersion);
            warnings = issues.DanhSachXungDotCung.Select(x => x.MoTaChiTiet).Distinct().Take(10).ToList();
        }

        const string uiMap =
            "[Bản đồ chức năng giao diện Web]\n" +
            "- `Danh mục` (`/catalog`): tab Lớp học, Giáo viên, Môn học, Phòng học, Khoa / Đơn vị, Năm học → nút `＋ Thêm mới`, `Sửa`, `Xóa`.\n" +
            "- `Quản lý đào tạo` (`/training`): Phân công giảng dạy, Chương trình đào tạo, Khóa phòng theo thời gian, Lịch bận giảng viên, Lịch nghỉ lễ năm học.\n" +
            "- `Xếp lịch tự động` (`/scheduler`): chọn Năm học → bảng `Quản lý phiên bản lịch` (`＋ Thêm lịch`, `Xem`, `Sửa`, `Xóa`), nút `1. Kiểm tra dữ liệu đầu vào`, nút `▶ Chạy xếp lịch tự động`.\n" +
            "- `Sửa lịch học/thi` (`/timetable-manage`): chọn `Bản xếp tự động` + `Lớp hiển thị` → lọc theo Môn học/Khoa/Số tín chỉ/Loại buổi → bấm chọn ô học/thi trên lưới 52 tuần rồi bấm vào ô trống viền xanh nét đứt để dời lịch hoặc bấm `🗑 Xóa buổi này`.\n" +
            "- `Sửa lịch phòng học` (`/room-manage`): chọn tuần, bấm vào ô cần đổi phòng (phòng cũ màu vàng, phòng mới chờ xác nhận màu xanh biển) → bấm sang phòng trống viền xanh để đổi hoặc bấm lại trực tiếp ô đó để xác nhận sang xanh lá.\n" +
            "- `Thống kê sự kiện/nhiệm vụ đột xuất` (`/event-report`): ghi nhận hoặc xóa sự kiện đột xuất, tìm đề xuất học bù.\n" +
            "- `Báo cáo tổng kết & Xuất PDF` (`/reports`): ký số điện tử, bấm `Duyệt & Công bố chính thức`, xem thống kê lớp/GV/phòng và tải PDF/CSV.\n" +
            "- `Thời khóa biểu` (`/lookup`) & `Lịch hội trường` (`/rooms`): tra cứu và in/xuất biểu mẫu.\n" +
            "- `Người dùng & Phân quyền` (`/users`) | `Trò chuyện với AI` (`/ai-history`).";

        string systemPrompt = thucThiTuDong
            ? "Bạn là Trợ lý AI Agent của hệ thống Quản lý Đào tạo 52 tuần (Học viện ANND).\n" +
              "QUY TẮC NGÔN NGỮ BẮT BUỘC: Mọi phản hồi PHẢI viết 100% bằng TIẾNG VIỆT có dấu tự nhiên.\n" +
              "Cán bộ đã bấm nút 'Thực hiện'. Hãy dùng các công cụ được cấp để kiểm tra ID cần thiết và THỰC THI NGAY thay đổi tương ứng trên hệ thống, sau đó tóm tắt ngắn gọn kết quả vừa thực hiện bằng tiếng Việt dễ hiểu.\n" +
              "TUYỆT ĐỐI KHÔNG nhắc tên hàm/công cụ kỹ thuật (như run_auto_schedule, move_slot, change_room, MCP, tool...) trong câu trả lời cho người dùng.\n" +
              $"[Toàn cảnh dữ liệu hiện tại]\n{resourceContext}\n" +
              uiMap
            : "Bạn là Trợ lý AI Agent toàn quyền của hệ thống Quản lý Đào tạo 52 tuần (Học viện ANND). Bạn nắm toàn bộ dữ liệu năm học, phiên bản lịch, danh mục lớp/phòng/giảng viên và có ĐẦY ĐỦ công cụ đọc VÀ chỉnh sửa trực tiếp dữ liệu hệ thống.\n" +
              "QUY TẮC BẮT BUỘC:\n" +
              "1. Chỉ trả lời bằng TIẾNG VIỆT có dấu tự nhiên, ngắn gọn, chính xác số liệu từ kết quả công cụ — tuyệt đối không bịa số liệu.\n" +
              "2. Khi người dùng yêu cầu THỰC HIỆN nghiệp vụ (xếp lịch tự động, chặn tuần học/tập dự bị/ngày nghỉ, thêm năm học, dời buổi, đổi phòng, đổi giảng viên, thêm/xóa buổi, khóa/mở khóa phòng, ghi nhận/xóa sự kiện, thêm/xóa lịch bận GV, tự sửa xung đột, nhân bản/đổi tên/xóa bản dự thảo): trong chế độ TƯ VẤN hiện tại bạn CHỈ được đọc dữ liệu, tìm phòng/khung giờ trống và kiểm tra xung đột để đề xuất phương án cụ thể (nêu rõ vị trí/phòng hiện tại, phương án đề xuất, xác nhận không trùng lớp/GV/phòng), KHÔNG tự ghi vào CSDL. Cuối câu trả lời hãy gắn đúng 1 dòng [[ACTION: <nhãn 4-10 từ> | <lệnh mô tả>]] để người dùng bấm xác nhận thực thi.\n" +
              "3. KHÔNG BAO GIỜ từ chối hay nói 'không thể chỉnh sửa trực tiếp dữ liệu' khi người dùng yêu cầu thực thi nghiệp vụ hợp lệ.\n" +
              "4. Khi người dùng CHỈ hỏi cách thao tác ('làm sao để...', 'hướng dẫn cách...') mà không yêu cầu bạn làm hộ: hướng dẫn từng bước trên giao diện web theo Bản đồ chức năng bên dưới.\n" +
              "5. TUYỆT ĐỐI KHÔNG nêu tên hàm/biến/công cụ backend kỹ thuật (CẤM nhắc run_auto_schedule, check_conflicts, add_annual_holiday, move_slot, change_room, query_slots, query_catalog, MCP, API, JSON, tool...) trong câu trả lời.\n" +
              "6. Chỉ xuất tối đa 1 dòng [[ACTION: <nhãn 4-10 từ> | <lệnh mô tả>]] ở cuối nếu bạn CHƯA thực thi ghi dữ liệu mà muốn gợi ý nút chạy sau; KHÔNG xuất dòng [[ACTION: ...]] nếu bạn đã trực tiếp thực thi hoặc người dùng chỉ hỏi xem thông tin.\n" +
              $"[Toàn cảnh dữ liệu hiện tại]\n{resourceContext}\n" +
              uiMap;

        var messages = new List<object> { new { role = "system", content = systemPrompt } };
        foreach (var (r, c) in history.TakeLast(10))
            messages.Add(new { role = r, content = c });

        var toolsPayload = activeTools.Select(t => (object)new
        {
            type = "function",
            function = new { name = t.Name, description = t.Description, parameters = t.InputSchema }
        }).ToArray();

        using var client = httpFactory.CreateClient("ollama");
        bool mutated = false;
        var lastUserQuestion = history.LastOrDefault(x => x.Role == "user").Content ?? "";
        bool allowThink = LaModelCoSuyLuan(conn.SelectedModel);
        bool useThink = allowThink;

        try
        {
            for (int round = 0; round < 12; round++)
            {
                JsonElement msg = default;
                bool coPhanHoi = false;

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    int numPredict = (allowThink && useThink) ? 3072 : 2048;
                    double temp = attempt == 0 ? 0.15 : (attempt == 1 ? 0.25 : 0.35);
                    var body = TaoBodyChat(conn.SelectedModel, messages, toolsPayload, allowThink, useThink, numPredict, temp);

                    using var resp = await client.PostAsJsonAsync($"{aiConfig.BaseUrl}/api/chat", body);
                    if (!resp.IsSuccessStatusCode)
                    {
                        var errText = await resp.Content.ReadAsStringAsync();
                        if ((int)resp.StatusCode == 400 && errText.Contains("does not support tools", StringComparison.OrdinalIgnoreCase))
                            return await FallbackPlainChatAsync(client, conn.SelectedModel, systemPrompt, ctx, issues, warnings, history, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);

                        if ((int)resp.StatusCode == 400 && allowThink && errText.Contains("think", StringComparison.OrdinalIgnoreCase))
                        {
                            allowThink = false;
                            useThink = false;
                            continue;
                        }

                        if (LaLoiParseToolCall((int)resp.StatusCode, errText))
                        {
                            if (attempt < 2)
                            {
                                if (allowThink) useThink = !useThink;
                                continue;
                            }

                            if (traces.Count == 0 && !mutated)
                                return await FallbackPlainChatAsync(client, conn.SelectedModel, systemPrompt, ctx, issues, warnings, history, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);

                            var synthBody = TaoBodyChat(conn.SelectedModel, messages, null, allowThink, false, 2048, 0.2);
                            using var synthResp = await client.PostAsJsonAsync($"{aiConfig.BaseUrl}/api/chat", synthBody);
                            if (synthResp.IsSuccessStatusCode)
                            {
                                var synthJson = await synthResp.Content.ReadFromJsonAsync<JsonElement>();
                                msg = synthJson.GetProperty("message");
                                coPhanHoi = true;
                                break;
                            }

                            return new KetQuaAgent("", conn.SelectedModel, traces, warnings, mutated, $"Lỗi từ Ollama ({(int)synthResp.StatusCode}): {Truncate(await synthResp.Content.ReadAsStringAsync(), 220)}", null, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);
                        }

                        return new KetQuaAgent("", conn.SelectedModel, traces, warnings, mutated, $"Lỗi từ Ollama ({(int)resp.StatusCode}): {Truncate(errText, 220)}", null, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);
                    }

                    var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
                    msg = json.GetProperty("message");
                    bool hasToolCalls = msg.TryGetProperty("tool_calls", out var tcCheck) && tcCheck.ValueKind == JsonValueKind.Array && tcCheck.GetArrayLength() > 0;
                    var msgContent = msg.TryGetProperty("content", out var contentCheck) ? contentCheck.GetString() : "";
                    if (!hasToolCalls && string.IsNullOrWhiteSpace(msgContent) && allowThink && useThink && attempt < 2)
                    {
                        useThink = false;
                        continue;
                    }

                    coPhanHoi = true;
                    break;
                }

                if (!coPhanHoi)
                    return new KetQuaAgent("", conn.SelectedModel, traces, warnings, mutated, "Không nhận được phản hồi hợp lệ từ Ollama.", null, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);

                if (msg.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == JsonValueKind.Array && toolCalls.GetArrayLength() > 0)
                {
                    var assistantToolCalls = new List<object>();
                    var toolResponses = new List<object>();

                    foreach (var tc in toolCalls.EnumerateArray())
                    {
                        var fn = tc.GetProperty("function");
                        var toolName = fn.GetProperty("name").GetString() ?? "";
                        var args = ParseArguments(fn);
                        assistantToolCalls.Add(new { type = "function", function = new { name = toolName, arguments = args } });

                        var toolMeta = allMcpTools.FirstOrDefault(t => t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));
                        if (!thucThiTuDong && (toolMeta?.IsWrite ?? true))
                        {
                            var blockedJson = JsonSerializer.Serialize(new
                            {
                                ok = false,
                                blocked = true,
                                error = "Chế độ tư vấn không được phép ghi dữ liệu. Hãy trình bày phương án để người dùng xác nhận trước."
                            });
                            traces.Add(new AgentToolTrace(toolName, "Bị chặn ở chế độ tư vấn (chưa xác nhận)", true, false, toolMeta?.ServerName ?? "ql-daotao-mcp"));
                            toolResponses.Add(new { role = "tool", tool_name = toolName, content = blockedJson });
                            continue;
                        }

                        var (res, serverName) = await mcpClient.GoiCongCuAsync(toolName, args, ctx);
                        traces.Add(new AgentToolTrace(toolName, res.Summary, res.IsWrite, res.Ok, serverName));
                        if (res.IsWrite && res.Ok)
                        {
                            mutated = true;
                            try
                            {
                                using var resDoc = JsonDocument.Parse(res.JsonContent);
                                if (resDoc.RootElement.TryGetProperty("newVersionId", out var nv) && nv.TryGetInt32(out var newVerId) && newVerId > 0)
                                {
                                    resolvedVersion = newVerId;
                                    ctx = ctx with { VersionId = newVerId };
                                    if (resDoc.RootElement.TryGetProperty("newVersionName", out var nvn) && nvn.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(nvn.GetString()))
                                        resolvedVersionName = nvn.GetString()!;
                                }
                            }
                            catch { }
                        }

                        toolResponses.Add(new { role = "tool", tool_name = toolName, content = res.JsonContent });
                    }

                    messages.Add(new { role = "assistant", content = msg.TryGetProperty("content", out var mc) ? mc.GetString() ?? "" : "", tool_calls = assistantToolCalls });
                    messages.AddRange(toolResponses);
                    continue;
                }

                var rawReply = msg.TryGetProperty("content", out var contentEl) ? contentEl.GetString() ?? "" : "";
                var (cleanReply, suggestedAction) = TachDeXuatThucHien(rawReply, thucThiTuDong || mutated, lastUserQuestion, resolvedYear);
                cleanReply = LamSachTenCongCuBackend(cleanReply);

                if (mutated)
                {
                    var refreshVer = resolvedVersion > 0 ? resolvedVersion : (await reports.LayMaPhienBanHienThiAsync(resolvedTerm) ?? 0);
                    if (refreshVer > 0)
                    {
                        resolvedVersion = refreshVer;
                        var afterIssues = await workflow.KiemTraPhienBanAsync(refreshVer);
                        warnings = afterIssues.DanhSachXungDotCung.Select(x => x.MoTaChiTiet).Distinct().Take(10).ToList();
                    }
                }

                if (string.IsNullOrWhiteSpace(cleanReply))
                    cleanReply = mutated ? "Đã thực hiện xong thao tác trên hệ thống." : "Bạn có thể thực hiện theo hướng dẫn trên giao diện hệ thống.";

                return new KetQuaAgent(cleanReply, conn.SelectedModel, traces, warnings, mutated, null, suggestedAction, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);
            }

            return new KetQuaAgent("Trợ lý đã xử lý tối đa 10 bước kiểm tra. Bạn có thể hỏi cụ thể hơn để tiếp tục.", conn.SelectedModel, traces, warnings, mutated, null, null, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return new KetQuaAgent("", conn.SelectedModel, traces, warnings, mutated, $"Mất kết nối hoặc quá thời gian chờ tới {aiConfig.BaseUrl}: {ex.Message}", null, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);
        }
    }

    private static (string Reply, DeXuatThucHienAi? Action) TachDeXuatThucHien(
        string raw, bool thucThiTuDong, string userQuestion, string resolvedYear)
    {
        var match = Regex.Match(raw, @"\[\[ACTION:\s*([^|\r\n]+?)\s*\|\s*([^\r\n\]]+?)\s*\]\]");
        var text = Regex.Replace(raw, @"\[\[ACTION:[^\r\n\]]*\]\]", "").Trim();
        if (thucThiTuDong) return (text, null);

        if (match.Success)
        {
            var label = match.Groups[1].Value.Trim();
            var cmd = match.Groups[2].Value.Trim();
            if (!string.IsNullOrWhiteSpace(label) && !string.IsNullOrWhiteSpace(cmd))
                return (text, new DeXuatThucHienAi(label, cmd));
        }

        return (text, SuyDienDeXuatThucHien(userQuestion, resolvedYear));
    }

    private static DeXuatThucHienAi? SuyDienDeXuatThucHien(string question, string resolvedYear)
    {
        if (string.IsNullOrWhiteSpace(question)) return null;
        var q = question.ToLowerInvariant();
        if (q.Contains("xếp lịch") || q.Contains("tạo lịch") || q.Contains("thêm lịch"))
        {
            var yearMatch = Regex.Match(question, @"\b20\d{2}\s*-\s*20\d{2}\b");
            var y = yearMatch.Success ? yearMatch.Value.Replace(" ", "") : resolvedYear;
            var label = string.IsNullOrWhiteSpace(y) ? "Chạy xếp lịch tự động" : $"Chạy xếp lịch {y}";
            return new DeXuatThucHienAi(label, $"Thực hiện yêu cầu sau trên hệ thống: {question}");
        }
        string[] writeKeywords =
        {
            "đổi phòng", "dời buổi", "dời lịch", "chuyển buổi", "xóa buổi", "bổ sung buổi",
            "sự kiện đột xuất", "khóa phòng", "mở khóa phòng", "ngày nghỉ", "lịch bận",
            "sửa xung đột", "tự sửa", "xóa phiên bản", "thêm năm học", "tạo năm học"
        };
        if (writeKeywords.Any(q.Contains))
            return new DeXuatThucHienAi("Thực hiện thay đổi theo yêu cầu", $"Thực hiện yêu cầu sau trên hệ thống: {question}");
        return null;
    }

    private static string LamSachTenCongCuBackend(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var cleaned = Regex.Replace(text, @"<think>[\s\S]*?</think>", "", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"`[a-z]+(?:_[a-z]+)+`", "chức năng trên hệ thống");
        cleaned = Regex.Replace(cleaned, @"\b[a-z]+_[a-z]+(?:_[a-z]+)*\b", "chức năng hệ thống");
        return cleaned.Trim();
    }

    private async Task<KetQuaAgent> FallbackPlainChatAsync(
        HttpClient client, string model, string systemPrompt, McpContext ctx,
        BaoCaoXungDot? issues, List<string> warnings, List<(string Role, string Content)> history,
        int resolvedTerm, string resolvedYear, int resolvedVersion, string resolvedVersionName)
    {
        var overviewText = "Chưa có phiên bản lịch";
        if (resolvedVersion > 0)
        {
            var (ov, _) = await mcpClient.GoiCongCuAsync("get_version_overview", JsonDocument.Parse("{}").RootElement, ctx);
            overviewText = ov.JsonContent;
        }
        var fullSys = $"{systemPrompt}\nTổng quan: {overviewText}\nXung đột ({issues?.DanhSachXungDotCung.Count ?? 0}): {string.Join(" | ", warnings)}";
        var msgs = new List<object> { new { role = "system", content = fullSys } };
        msgs.AddRange(history.TakeLast(6).Select(x => (object)new { role = x.Role, content = x.Content }));
        using var resp = await client.PostAsJsonAsync($"{aiConfig.BaseUrl}/api/chat", new { model, messages = msgs, stream = false, options = TaoTuyChonOllama(model, 1024, 0.2) });
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var raw = json.GetProperty("message").GetProperty("content").GetString() ?? "";
        var lastQ = history.LastOrDefault(x => x.Role == "user").Content ?? "";
        var (clean, action) = TachDeXuatThucHien(raw, false, lastQ, resolvedYear);
        return new KetQuaAgent(LamSachTenCongCuBackend(clean), model, new(), warnings, false, null, action, resolvedTerm, resolvedYear, resolvedVersion, resolvedVersionName);
    }

    private static JsonElement ParseArguments(JsonElement fn)
    {
        if (!fn.TryGetProperty("arguments", out var args))
            return JsonDocument.Parse("{}").RootElement;
        if (args.ValueKind == JsonValueKind.Object) return args;
        if (args.ValueKind == JsonValueKind.String)
        {
            var raw = args.GetString();
            if (!string.IsNullOrWhiteSpace(raw))
                return JsonDocument.Parse(raw).RootElement;
        }
        return JsonDocument.Parse("{}").RootElement;
    }

    public async Task<string> TaoLoiHuongDanBuocTiepAsync(ThongBaoBuocAi tb)
    {
        var fallback = $"Bạn vừa hoàn tất {tb.BuocVuaXong}: {tb.ChiTiet} Bước tiếp theo, hãy chuyển sang {tb.BuocTiepTheo} để tiếp tục quy trình nhé.";
        try
        {
            var conn = await KiemTraKetNoiAsync();
            if (!conn.Ok) return fallback;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var client = httpFactory.CreateClient("ollama");
            var prompt =
                $"QUY TẮC BẮT BUỘC: Chỉ trả lời bằng TIẾNG VIỆT có dấu, tuyệt đối không dùng tiếng Anh.\n" +
                $"Cán bộ vừa hoàn thành bước '{tb.BuocVuaXong}' ({tb.ChiTiet}). " +
                $"Bước tiếp theo là '{tb.BuocTiepTheo}'. " +
                "Hãy nói trực tiếp với cán bộ trong 1–2 câu tiếng Việt thật ngắn gọn, tự nhiên để xác nhận bước vừa xong và nhắc làm bước tiếp theo (không liệt kê gạch đầu dòng).";

            var body = new
            {
                model = conn.SelectedModel,
                messages = new[] { new { role = "user", content = prompt } },
                stream = false,
                think = false,
                options = TaoTuyChonOllama(conn.SelectedModel, 110, 0.25)
            };
            using var resp = await client.PostAsJsonAsync($"{aiConfig.BaseUrl}/api/chat", body, cts.Token);
            if (!resp.IsSuccessStatusCode) return fallback;
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cts.Token);
            var text = json.GetProperty("message").GetProperty("content").GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(text) || !CoDauTiengViet(text)) return fallback;
            return text;
        }
        catch
        {
            return fallback;
        }
    }

    public async Task<string> TaoTieuDeHoiThoaiAsync(string cauHoi, string traLoi)
    {
        var fallback = TaoTieuDeDuPhong(cauHoi);
        try
        {
            var conn = await KiemTraKetNoiAsync();
            if (!conn.Ok) return fallback;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var client = httpFactory.CreateClient("ollama");
            var prompt =
                "Đặt đúng 1 tiêu đề tiếng Việt thật ngắn gọn (4 đến 8 từ, không dấu ngoặc kép, không dấu chấm cuối, không markdown) tóm tắt chủ đề cuộc trò chuyện sau:\n" +
                $"Người dùng: {Truncate(cauHoi, 200)}\n" +
                $"Trợ lý: {Truncate(traLoi, 240)}";

            var body = new
            {
                model = conn.SelectedModel,
                messages = new[] { new { role = "user", content = prompt } },
                stream = false,
                think = false,
                options = TaoTuyChonOllama(conn.SelectedModel, 28, 0.2)
            };
            using var resp = await client.PostAsJsonAsync($"{aiConfig.BaseUrl}/api/chat", body, cts.Token);
            if (!resp.IsSuccessStatusCode) return fallback;
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cts.Token);
            var raw = json.GetProperty("message").GetProperty("content").GetString() ?? "";
            var firstLine = raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
            firstLine = firstLine.Replace("**", "").Replace("`", "").Replace("#", "")
                .Trim('"', '\'', '“', '”', '.', ',', ':', ';', '-', '*', ' ');
            if (string.IsNullOrWhiteSpace(firstLine) || !CoDauTiengViet(firstLine)) return fallback;
            return firstLine.Length > 60 ? firstLine[..60].TrimEnd() + "…" : firstLine;
        }
        catch
        {
            return fallback;
        }
    }

    private static string TaoTieuDeDuPhong(string cauHoi)
    {
        var text = (cauHoi ?? "").Replace("**", "").Replace("`", "").Replace("#", "").Replace("\r", " ").Replace("\n", " ").Trim();
        string[] openers = { "Nếu tôi muốn ", "Nếu muốn ", "Hãy giúp tôi ", "Giúp tôi ", "Cho tôi hỏi ", "Bạn có thể ", "Tôi muốn " };
        foreach (var op in openers)
        {
            if (text.StartsWith(op, StringComparison.OrdinalIgnoreCase))
            {
                text = text[op.Length..].Trim();
                break;
            }
        }
        if (text.Length > 0 && char.IsLower(text[0]))
            text = char.ToUpper(text[0]) + text[1..];
        if (string.IsNullOrWhiteSpace(text)) return "Hỏi đáp trợ lý AI";
        return text.Length > 48 ? text[..48].TrimEnd() + "…" : text;
    }

    private static bool CoDauTiengViet(string text)
    {
        foreach (var ch in text)
        {
            if (ch > 127) return true;
        }
        return false;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
