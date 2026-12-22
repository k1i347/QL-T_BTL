using System.Text;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public record McpContext(int TermId, int VersionId, int UserId);
public record McpToolDefinition(string Name, string Description, object InputSchema, bool IsWrite, string ServerName = "ql-daotao-mcp");
public record McpResourceDefinition(string Uri, string Name, string Description, string MimeType = "text/plain");
public record McpCallResult(bool Ok, string JsonContent, string Summary, bool IsWrite);

public class DichVuMcpServer(
    IDbContextFactory<UngDungDbContext> dbFactory,
    DichVuQuanLyDanhMuc catalog,
    DichVuDaoTaoVaRangBuoc training,
    DichVuTraCuuVaBaoCao reports,
    DichVuQuyTrinhThoiKhoaBieu workflow,
    DichVuXepLichTuDong scheduler,
    DichVuSuKienDotXuatVaHocBu emergency,
    BoKiemTraXungDotLich rules,
    DieuChinhLich edits)
{
    private static readonly List<McpToolDefinition> BuiltInTools = BuildTools();
    private static readonly List<McpResourceDefinition> BuiltInResources = new()
    {
        new("qlbtl://rules/scheduling", "Quy tắc xếp lịch BR01–BR12", "Hệ quy tắc cứng/mềm, cấu trúc 52 tuần và quy đổi ca S1/S2/C1/C2."),
        new("qlbtl://term/active", "Năm học & Phiên bản hiện hành", "Thông tin năm học, khoảng ngày và phiên bản lịch đang thao tác."),
        new("qlbtl://catalog/snapshot", "Ảnh chụp danh mục đào tạo", "Danh sách khoa, lớp học, phòng học và số lượng giáo viên/môn học."),
        new("qlbtl://reports/summary", "Tổng hợp tiến độ & phòng học", "Thống kê tiến độ từng lớp và hiệu suất sử dụng phòng học.")
    };

    public IReadOnlyList<McpToolDefinition> DanhSachCongCu() => BuiltInTools;
    public IReadOnlyList<McpResourceDefinition> DanhSachTaiNguyen() => BuiltInResources;

    public async Task<object> XuLyJsonRpcAsync(JsonElement req, McpContext ctx)
    {
        JsonElement? idEl = req.TryGetProperty("id", out var rawId) ? rawId.Clone() : null;
        string method = req.TryGetProperty("method", out var m) ? (m.GetString() ?? "") : "";
        JsonElement prms = req.TryGetProperty("params", out var p) ? p : default;

        try
        {
            object? result = method switch
            {
                "initialize" => new
                {
                    protocolVersion = "2024-11-05",
                    capabilities = new { tools = new { listChanged = false }, resources = new { listChanged = false }, prompts = new { listChanged = false } },
                    serverInfo = new { name = "ql-daotao-mcp", version = "1.0.0" }
                },
                "notifications/initialized" or "ping" => new { },
                "tools/list" => new
                {
                    tools = BuiltInTools.Select(t => new { name = t.Name, description = t.Description, inputSchema = t.InputSchema })
                },
                "tools/call" => await HandleToolsCallAsync(prms, ctx),
                "resources/list" => new
                {
                    resources = BuiltInResources.Select(r => new { uri = r.Uri, name = r.Name, description = r.Description, mimeType = r.MimeType })
                },
                "resources/read" => await HandleResourcesReadAsync(prms, ctx),
                "prompts/list" => new
                {
                    prompts = new object[]
                    {
                        new { name = "audit_schedule", description = "Kiểm tra toàn diện xung đột, tiết thiếu và phân bổ phòng của phiên bản hiện tại." },
                        new { name = "resolve_conflicts", description = "Phân tích xung đột phòng/lịch học và tự động sửa các xung đột phòng khả thi." },
                        new { name = "plan_makeup_event", description = "Ghi nhận sự kiện đột xuất và đề xuất phương án học bù phù hợp." }
                    }
                },
                "prompts/get" => HandlePromptGet(prms),
                _ => throw new InvalidOperationException($"Phương thức MCP không hỗ trợ: {method}")
            };

            return new { jsonrpc = "2.0", id = idEl, result };
        }
        catch (Exception ex)
        {
            return new { jsonrpc = "2.0", id = idEl, error = new { code = -32603, message = ex.Message } };
        }
    }

    private async Task<object> HandleToolsCallAsync(JsonElement prms, McpContext ctx)
    {
        var name = prms.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
        var args = prms.TryGetProperty("arguments", out var a) ? a : JsonDocument.Parse("{}").RootElement;
        var res = await GoiCongCuAsync(name, args, ctx);
        return new
        {
            content = new[] { new { type = "text", text = res.JsonContent } },
            isError = !res.Ok
        };
    }

    private async Task<object> HandleResourcesReadAsync(JsonElement prms, McpContext ctx)
    {
        var uri = prms.TryGetProperty("uri", out var u) ? (u.GetString() ?? "") : "";
        var text = await DocTaiNguyenAsync(uri, ctx);
        return new { contents = new[] { new { uri, mimeType = "text/plain", text } } };
    }

    private static object HandlePromptGet(JsonElement prms)
    {
        var name = prms.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
        var prompt = name switch
        {
            "audit_schedule" => "Hãy gọi get_version_overview, check_conflicts và list_missing_sessions rồi tổng hợp báo cáo tình trạng phiên bản hiện tại.",
            "resolve_conflicts" => "Hãy gọi check_conflicts và auto_fix_room_conflicts rồi báo cáo số xung đột đã xử lý và những mục còn cần xử lý tay.",
            "plan_makeup_event" => "Hãy kiểm tra query_slots cho các lớp bị ảnh hưởng rồi dùng record_event_and_propose_makeup để ghi nhận và tìm lịch bù.",
            _ => "Hãy đọc dữ liệu qua MCP tools trước khi trả lời."
        };
        return new { description = name, messages = new[] { new { role = "user", content = new { type = "text", text = prompt } } } };
    }

    public async Task<string> DocTaiNguyenAsync(string uri, McpContext ctx)
    {
        ctx = await ResolveContextAsync(default, ctx);
        switch (uri)
        {
            case "qlbtl://rules/scheduling":
                return "Quy tắc xếp lịch Học viện ANND (52 tuần):\n" +
                       "- Ca học: S1 (tiết 1–2), S2 (tiết 3–4), C1 (tiết 5–6), C2 (tiết 7–8); Tối (tiết 9+).\n" +
                       "- Thứ trong tuần: 2..7 (Thứ 2..Thứ 7), 8 = Chủ nhật.\n" +
                       "- Ràng buộc cứng: Không trùng lớp (BR01), không trùng giáo viên (BR02), không trùng phòng (BR03), đủ sức chứa & đúng loại phòng (BR04/BR05), tránh lịch bận GV & ngày nghỉ (BR06/BR07), phòng không bị khóa theo khoảng ngày/tiết.\n" +
                       "- Phiên bản Đã công bố chỉ đọc — mọi điều chỉnh phải tạo bản điều chỉnh/dự thảo, kiểm tra xung đột và trình Lãnh đạo phê duyệt (bản cũ chuyển Lưu trữ).";
            case "qlbtl://term/active":
            {
                await using var db = await dbFactory.CreateDbContextAsync();
                var allTerms = await db.AcademicTerms.OrderByDescending(t => t.IsCurrent).ThenByDescending(t => t.Id).ToListAsync();
                var allVersions = await db.TimetableVersions
                    .Select(v => new { v.Id, v.AcademicTermId, v.Name, v.Status, SlotCount = v.Slots.Count, Signed = !string.IsNullOrEmpty(v.SignatureHash) })
                    .OrderByDescending(v => v.Id)
                    .ToListAsync();

                var sb = new StringBuilder();
                sb.AppendLine($"Tất cả năm học ({allTerms.Count}):");
                foreach (var t in allTerms)
                    sb.AppendLine($"- Năm {t.AcademicYear} (ID={t.Id}, {(t.IsCurrent ? "Hiện hành" : "Khác")}, {t.StartDate:dd/MM/yyyy}–{t.EndDate:dd/MM/yyyy}, {t.TotalWeeks} tuần)");

                sb.AppendLine($"Tất cả phiên bản lịch ({allVersions.Count}):");
                foreach (var v in allVersions)
                {
                    var y = allTerms.FirstOrDefault(t => t.Id == v.AcademicTermId)?.AcademicYear ?? v.AcademicTermId.ToString();
                    sb.AppendLine($"- #{v.Id} [{y}] '{v.Name}' · {v.Status.ToLabel()} · {v.SlotCount} buổi{(v.Signed ? " · Đã ký số" : "")}");
                }

                if (ctx.TermId > 0)
                {
                    var curTerm = allTerms.FirstOrDefault(t => t.Id == ctx.TermId);
                    var curVer = ctx.VersionId > 0 ? allVersions.FirstOrDefault(v => v.Id == ctx.VersionId) : null;
                    sb.AppendLine(curVer is not null
                        ? $"Ngữ cảnh mặc định: Năm {curTerm?.AcademicYear} · Phiên bản #{curVer.Id} '{curVer.Name}' ({curVer.Status.ToLabel()})."
                        : $"Ngữ cảnh mặc định: Năm {curTerm?.AcademicYear ?? ctx.TermId.ToString()} · Chưa có phiên bản lịch nào.");
                }
                return sb.ToString();
            }
            case "qlbtl://catalog/snapshot":
            {
                var depts = await catalog.LayDanhSachKhoaAsync();
                var classes = await catalog.LayDanhSachLopHocAsync();
                var rooms = await catalog.LayDanhSachPhongHocAsync();
                var teachers = await catalog.LayDanhSachGiaoVienAsync();
                var subjects = await catalog.LayDanhSachMonHocAsync();
                await using var db = await dbFactory.CreateDbContextAsync();
                var programs = await db.TrainingPrograms.CountAsync();
                var assignments = ctx.TermId > 0 ? await db.TeachingAssignments.CountAsync(x => x.AcademicTermId == ctx.TermId) : 0;
                var events = ctx.TermId > 0 ? await db.EmergencyEvents.CountAsync(x => x.AcademicTermId == ctx.TermId) : 0;
                var closures = ctx.TermId > 0 ? await db.RoomClosures.CountAsync(x => x.AcademicTermId == ctx.TermId) : 0;
                var holidays = ctx.TermId > 0 ? await db.AnnualCalendarEvents.CountAsync(x => x.AcademicTermId == ctx.TermId) : 0;
                return $"Khoa ({depts.Count}): {string.Join(", ", depts.Select(d => $"{d.Code}({d.Name})"))}\n" +
                       $"Lớp ({classes.Count}): {string.Join(", ", classes.Select(c => $"{c.Code}[{c.StudentCount}sv]"))}\n" +
                       $"Phòng ({rooms.Count}): {string.Join(", ", rooms.Select(r => $"{r.Code}({r.Capacity},{r.RoomType.ToLabel()})"))}\n" +
                       $"Tổng giáo viên: {teachers.Count} · Môn học: {subjects.Count} · CTĐT: {programs} · Phân công năm chọn: {assignments}\n" +
                       $"Sự kiện đột xuất: {events} · Khóa phòng: {closures} · Lịch nghỉ lễ năm: {holidays}";
            }
            case "qlbtl://reports/summary":
            {
                if (ctx.TermId <= 0 || ctx.VersionId <= 0)
                    return "Năm học đang chọn chưa có phiên bản lịch nào để thống kê tiến độ.";
                var cls = await reports.LayThongKeTienDoLopAsync(ctx.TermId, ctx.VersionId);
                var rms = await reports.LayThongKeSuDungPhongAsync(ctx.TermId, ctx.VersionId);
                var sb = new StringBuilder();
                sb.AppendLine("Tiến độ lớp:");
                foreach (var c in cls) sb.AppendLine($"- {c.MaLop}: {c.SoTietChinhKhoa}/{c.TongTietKeHoach} tiết CK, {c.SoTietHocBu} tiết bù, {c.SoBuoiThi} buổi thi");
                sb.AppendLine($"Phòng ({rms.Count}): TB sử dụng {(rms.Count > 0 ? rms.Average(r => r.TyLeSuDungPhanTram) : 0):F1}%");
                return sb.ToString();
            }
            default:
                return $"Không tìm thấy tài nguyên: {uri}";
        }
    }

    private async Task<McpContext> ResolveContextAsync(JsonElement args, McpContext ctx)
    {
        int termId = ctx.TermId;
        int versionId = ctx.VersionId;
        var argTerm = GetInt(args, "term_id");
        var argYear = GetStr(args, "academic_year");
        var argVer = GetInt(args, "version_id");

        await using var db = await dbFactory.CreateDbContextAsync();
        if (!string.IsNullOrWhiteSpace(argYear))
        {
            var matchedTerm = await db.AcademicTerms.FirstOrDefaultAsync(t => t.AcademicYear == argYear.Trim());
            if (matchedTerm is not null) termId = matchedTerm.Id;
        }
        else if (argTerm.HasValue && argTerm.Value > 0)
        {
            termId = argTerm.Value;
        }
        else if (termId <= 0)
        {
            termId = await db.AcademicTerms.OrderByDescending(t => t.IsCurrent).ThenByDescending(t => t.Id).Select(t => t.Id).FirstOrDefaultAsync();
        }

        if (argVer.HasValue && argVer.Value > 0)
        {
            versionId = argVer.Value;
            var verTerm = await db.TimetableVersions.Where(v => v.Id == versionId).Select(v => v.AcademicTermId).FirstOrDefaultAsync();
            if (verTerm > 0) termId = verTerm;
        }
        else if (termId != ctx.TermId || versionId <= 0)
        {
            versionId = termId > 0 ? (await reports.LayMaPhienBanHienThiAsync(termId) ?? 0) : 0;
        }

        return new McpContext(termId, versionId, ctx.UserId);
    }

    public async Task<McpCallResult> GoiCongCuAsync(string name, JsonElement args, McpContext ctx)
    {
        ctx = await ResolveContextAsync(args, ctx);
        var tool = BuiltInTools.FirstOrDefault(t => t.Name == name);
        bool isWrite = tool?.IsWrite ?? false;

        try
        {
            object payload;
            bool ok = true;
            string summary;

            switch (name)
            {
                case "get_version_overview":
                {
                    if (ctx.TermId <= 0 || ctx.VersionId <= 0)
                    {
                        payload = new { ok = true, hasVersion = false, message = "Năm học hiện tại chưa có phiên bản lịch nào." };
                        summary = "Chưa có phiên bản lịch";
                        break;
                    }
                    var data = await reports.LayDuLieuThoiKhoaBieuNamAsync(ctx.TermId, maPhienBanCuThe: ctx.VersionId);
                    var bc = await scheduler.XayDungBoiCanhXepLichAsync(ctx.TermId);
                    var active = data.DanhSachBuoiHoc.Where(x => x.Status != SlotStatus.CancelledByEvent).ToList();
                    var issues = await workflow.KiemTraPhienBanAsync(ctx.VersionId);
                    payload = new
                    {
                        ok = true,
                        hasVersion = true,
                        academicYear = data.NamHoc?.AcademicYear,
                        version = new { data.PhienBanLich?.Id, data.PhienBanLich?.Name, Status = data.PhienBanLich?.Status.ToLabel() },
                        totalActiveSlots = active.Count,
                        examSlots = active.Count(s => s.IsExam),
                        makeupSlots = active.Count(s => s.IsMakeup),
                        hardConflicts = issues.DanhSachXungDotCung.Count,
                        softPenalty = issues.DiemPhatRangBuocMem,
                        gapPeriods = issues.SoTietTrong,
                        classes = bc.DanhMucLop.Values.OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Name, Slots = active.Count(s => s.ClassGroupId == c.Id) }),
                        rooms = bc.DanhMucPhongHoc.Values.OrderBy(r => r.Code).Select(r => new { r.Id, r.Code, r.Name, r.Capacity, Type = r.RoomType.ToLabel() })
                    };
                    summary = $"{active.Count} buổi, {issues.DanhSachXungDotCung.Count} xung đột";
                    break;
                }
                case "query_slots":
                {
                    if (ctx.TermId <= 0 || ctx.VersionId <= 0)
                    {
                        payload = new { ok = true, hasVersion = false, totalMatched = 0, slots = Array.Empty<object>(), message = "Năm học chưa có phiên bản lịch." };
                        summary = "Chưa có phiên bản lịch";
                        break;
                    }
                    var data = await reports.LayDuLieuThoiKhoaBieuNamAsync(ctx.TermId, maPhienBanCuThe: ctx.VersionId);
                    var qClass = GetStr(args, "class_code");
                    var qSub = GetStr(args, "subject");
                    var qTeacher = GetStr(args, "teacher");
                    var qRoom = GetStr(args, "room_code");
                    var qWeek = GetInt(args, "week");
                    var qDay = GetInt(args, "day_of_week");
                    var qExam = GetBool(args, "is_exam");
                    var limit = Math.Clamp(GetInt(args, "limit") ?? 30, 1, 60);

                    var matched = data.DanhSachBuoiHoc
                        .Where(s => s.Status != SlotStatus.CancelledByEvent)
                        .Where(s => qWeek == null || s.WeekNumber == qWeek)
                        .Where(s => qDay == null || s.DayOfWeek == qDay)
                        .Where(s => qExam == null || s.IsExam == qExam)
                        .Where(s => string.IsNullOrEmpty(qClass) || (s.ClassGroup?.Code.Contains(qClass, StringComparison.OrdinalIgnoreCase) ?? false))
                        .Where(s => string.IsNullOrEmpty(qRoom) || (s.Room?.Code.Contains(qRoom, StringComparison.OrdinalIgnoreCase) ?? false))
                        .Where(s => string.IsNullOrEmpty(qSub) || (s.Subject?.Name.Contains(qSub, StringComparison.OrdinalIgnoreCase) ?? false) || (s.Subject?.ShortCode.Contains(qSub, StringComparison.OrdinalIgnoreCase) ?? false))
                        .Where(s => string.IsNullOrEmpty(qTeacher) || (s.Teacher?.FullName.Contains(qTeacher, StringComparison.OrdinalIgnoreCase) ?? false))
                        .OrderBy(s => s.WeekNumber).ThenBy(s => s.DayOfWeek).ThenBy(s => s.StartPeriod)
                        .ToList();

                    payload = new
                    {
                        ok = true,
                        totalMatched = matched.Count,
                        slots = matched.Take(limit).Select(s => new
                        {
                            slotId = s.Id,
                            revision = s.Revision,
                            classCode = s.ClassGroup?.Code,
                            subject = s.Subject?.Name,
                            shortCode = s.Subject?.ShortCode,
                            teacher = s.Teacher?.FullName,
                            roomCode = s.Room?.Code,
                            week = s.WeekNumber,
                            day = s.DayOfWeek,
                            startPeriod = s.StartPeriod,
                            periods = s.PeriodCount,
                            isExam = s.IsExam,
                            isMakeup = s.IsMakeup
                        })
                    };
                    summary = $"Tìm thấy {matched.Count} buổi";
                    break;
                }
                case "check_conflicts":
                {
                    if (ctx.VersionId <= 0)
                    {
                        payload = new { ok = true, hasVersion = false, hasHardConflicts = false, hardCount = 0, conflicts = Array.Empty<object>(), message = "Chưa có phiên bản lịch nào để kiểm tra." };
                        summary = "Chưa có phiên bản lịch";
                        break;
                    }
                    var report = await workflow.KiemTraPhienBanAsync(ctx.VersionId);
                    payload = new
                    {
                        ok = true,
                        hasHardConflicts = report.CoXungDotCung,
                        hardCount = report.DanhSachXungDotCung.Count,
                        gapPeriods = report.SoTietTrong,
                        softPenalty = report.DiemPhatRangBuocMem,
                        conflicts = report.DanhSachXungDotCung.Take(25).Select(c => new { c.MaQuyTac, c.MaBuoiHoc, c.MoTaChiTiet })
                    };
                    summary = $"{report.DanhSachXungDotCung.Count} xung đột cứng";
                    break;
                }
                case "find_free_slots":
                {
                    var slotId = GetInt(args, "slot_id");
                    var fromWeek = Math.Max(1, GetInt(args, "from_week") ?? 1);
                    var toWeek = Math.Min(52, GetInt(args, "to_week") ?? fromWeek + 4);
                    if (slotId is null) { ok = false; payload = new { ok = false, error = "Thiếu slot_id." }; summary = "Thiếu slot_id"; break; }

                    var bc = await scheduler.XayDungBoiCanhXepLichAsync(ctx.TermId);
                    var slots = (await reports.LayDuLieuThoiKhoaBieuNamAsync(ctx.TermId, maPhienBanCuThe: ctx.VersionId)).DanhSachBuoiHoc;
                    var slot = slots.FirstOrDefault(s => s.Id == slotId.Value);
                    if (slot is null) { ok = false; payload = new { ok = false, error = $"Không thấy buổi {slotId}." }; summary = "Không thấy buổi"; break; }

                    var options = new List<object>();
                    var byDay = slots.ToLookup(x => (x.WeekNumber, x.DayOfWeek));
                    var rooms = bc.DanhMucPhongHoc.Values.OrderByDescending(r => r.Id == slot.RoomId).ThenBy(r => r.Capacity).ToList();
                    for (int w = fromWeek; w <= toWeek && options.Count < 15; w++)
                    for (int d = 2; d <= 7 && options.Count < 15; d++)
                    for (int ca = 1; ca <= 4 && options.Count < 15; ca++)
                    {
                        int p = (ca - 1) * 2 + 1;
                        if (w == slot.WeekNumber && d == slot.DayOfWeek && p == slot.StartPeriod) continue;
                        var others = byDay[(w, d)];
                        foreach (var r in rooms)
                        {
                            var cand = DieuChinhLich.Chuyen(slot, new(slot.Id, slot.Revision, w, d, p, r.Id), bc);
                            if (!rules.KiemTraMotBuoiHoc(cand, others, bc, true).CoXungDotCung)
                            {
                                options.Add(new { week = w, day = d, startPeriod = p, roomId = r.Id, roomCode = r.Code, date = DieuChinhLich.Ngay(bc.NamHoc, w, d).ToString("dd/MM/yyyy") });
                                break;
                            }
                        }
                    }
                    payload = new { ok = true, slotId, options };
                    summary = $"{options.Count} phương án trống";
                    break;
                }
                case "find_free_rooms":
                {
                    var slotId = GetInt(args, "slot_id");
                    if (slotId is null) { ok = false; payload = new { ok = false, error = "Thiếu slot_id." }; summary = "Thiếu slot_id"; break; }
                    var bc = await scheduler.XayDungBoiCanhXepLichAsync(ctx.TermId);
                    var slots = (await reports.LayDuLieuThoiKhoaBieuNamAsync(ctx.TermId, maPhienBanCuThe: ctx.VersionId)).DanhSachBuoiHoc;
                    var slot = slots.FirstOrDefault(s => s.Id == slotId.Value);
                    if (slot is null) { ok = false; payload = new { ok = false, error = $"Không thấy buổi {slotId}." }; summary = "Không thấy buổi"; break; }

                    var others = slots.Where(x => x.WeekNumber == slot.WeekNumber && x.DayOfWeek == slot.DayOfWeek).ToList();
                    var freeRooms = bc.DanhMucPhongHoc.Values
                        .Where(r => r.Id != slot.RoomId && !rules.KiemTraMotBuoiHoc(DieuChinhLich.Chuyen(slot, new(slot.Id, slot.Revision, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, r.Id), bc), others, bc, slot.IsMakeup).CoXungDotCung)
                        .OrderBy(r => r.Capacity)
                        .Select(r => new { r.Id, r.Code, r.Name, r.Capacity, Type = r.RoomType.ToLabel() })
                        .ToList();
                    payload = new { ok = true, slotId, freeRooms };
                    summary = $"{freeRooms.Count} phòng trống";
                    break;
                }
                case "list_missing_sessions":
                {
                    if (ctx.TermId <= 0 || ctx.VersionId <= 0)
                    {
                        payload = new { ok = true, hasVersion = false, count = 0, items = Array.Empty<object>(), message = "Chưa có phiên bản lịch để kiểm tra tiết thiếu." };
                        summary = "Chưa có phiên bản lịch";
                        break;
                    }
                    var qClass = GetStr(args, "class_code");
                    var bc = await scheduler.XayDungBoiCanhXepLichAsync(ctx.TermId);
                    var slots = (await reports.LayDuLieuThoiKhoaBieuNamAsync(ctx.TermId, maPhienBanCuThe: ctx.VersionId)).DanhSachBuoiHoc
                        .Where(x => x.Status != SlotStatus.CancelledByEvent).ToList();
                    var missing = new List<object>();
                    foreach (var pc in bc.DanhSachPhanCong)
                    {
                        var lop = bc.DanhMucLop[pc.ClassGroupId];
                        if (!string.IsNullOrEmpty(qClass) && !lop.Code.Contains(qClass, StringComparison.OrdinalIgnoreCase)) continue;
                        var mon = bc.DanhMucMonHoc[pc.SubjectId];
                        var ofPc = slots.Where(s => s.TeachingAssignmentId == pc.Id).ToList();
                        int thieuTiet = pc.TotalPeriods - ofPc.Where(s => !s.IsExam).Sum(s => s.PeriodCount);
                        bool thieuThi = mon.HasFinalExam && !ofPc.Any(s => s.IsExam);
                        if (thieuTiet > 0 || thieuThi)
                            missing.Add(new { assignmentId = pc.Id, classCode = lop.Code, subject = mon.Name, missingPeriods = Math.Max(0, thieuTiet), missingExam = thieuThi });
                    }
                    payload = new { ok = true, count = missing.Count, items = missing.Take(30) };
                    summary = $"{missing.Count} hạng mục còn thiếu";
                    break;
                }
                case "list_events_and_closures":
                {
                    await using var db = await dbFactory.CreateDbContextAsync();
                    var closures = await db.RoomClosures.Where(x => x.AcademicTermId == ctx.TermId).OrderBy(x => x.FromDate).ToListAsync();
                    var events = await db.EmergencyEvents.Where(x => x.AcademicTermId == ctx.TermId).OrderByDescending(x => x.EventDate).ToListAsync();
                    var rooms = await db.Rooms.ToDictionaryAsync(r => r.Id, r => r.Code);
                    payload = new
                    {
                        ok = true,
                        roomClosures = closures.Select(c => new { closureId = c.Id, roomCode = rooms.GetValueOrDefault(c.RoomId), from = c.FromDate.ToString("yyyy-MM-dd"), to = c.ToDate.ToString("yyyy-MM-dd"), c.FromPeriod, c.ToPeriod, c.Reason }),
                        emergencyEvents = events.Select(e => new { eventId = e.Id, e.Title, e.Reason, date = e.EventDate.ToString("yyyy-MM-dd"), e.WeekNumber, e.DayOfWeek })
                    };
                    summary = $"{events.Count} sự kiện, {closures.Count} khóa phòng";
                    break;
                }
                case "query_catalog":
                {
                    var entity = (GetStr(args, "entity") ?? "").Trim().ToLowerInvariant();
                    var q = GetStr(args, "filter") ?? "";
                    bool Hit(params string?[] vals) => string.IsNullOrWhiteSpace(q) || vals.Any(v => v?.Contains(q, StringComparison.OrdinalIgnoreCase) == true);
                    await using var dbCat = await dbFactory.CreateDbContextAsync();

                    object items = entity switch
                    {
                        "terms" => (await catalog.LayDanhSachNamHocAsync()).Where(x => Hit(x.AcademicYear, x.Name)).Select(x => new { termId = x.Id, x.AcademicYear, x.Name, x.IsCurrent, startDate = x.StartDate.ToString("yyyy-MM-dd"), endDate = x.EndDate.ToString("yyyy-MM-dd"), x.TotalWeeks }),
                        "programs" => (await dbCat.TrainingPrograms.AsNoTracking().ToListAsync()).Where(x => Hit(x.Code, x.MajorCode, x.MajorName)).Select(x => new { x.Id, x.Code, x.MajorCode, x.MajorName, x.AcademicTermId }),
                        "users" => (await dbCat.Users.AsNoTracking().ToListAsync()).Where(x => Hit(x.Username, x.FullName, x.Role.ToLabel())).Select(x => new { x.Id, x.Username, x.FullName, Role = x.Role.ToLabel(), x.IsActive }),
                        "departments" => (await catalog.LayDanhSachKhoaAsync()).Where(x => Hit(x.Code, x.Name)).Select(x => new { x.Id, x.Code, x.Name }),
                        "classes" => (await catalog.LayDanhSachLopHocAsync()).Where(x => Hit(x.Code, x.Name, x.MajorCode)).Select(x => new { x.Id, x.Code, x.Name, x.StudentCount, Dept = x.Department?.Code }),
                        "teachers" => (await catalog.LayDanhSachGiaoVienAsync()).Where(x => Hit(x.Code, x.FullName, x.Specialization)).Select(x => new { x.Id, x.Code, x.FullName, x.Specialization, Dept = x.Department?.Code }).Take(35),
                        "subjects" => (await catalog.LayDanhSachMonHocAsync()).Where(x => Hit(x.Code, x.ShortCode, x.Name)).Select(x => new { x.Id, x.ShortCode, x.Name, x.Credits, x.HasFinalExam, Dept = x.Department?.Code }),
                        "rooms" => (await catalog.LayDanhSachPhongHocAsync()).Where(x => Hit(x.Code, x.Name, x.Building)).Select(x => new { x.Id, x.Code, x.Name, x.Capacity, Type = x.RoomType.ToLabel() }),
                        "assignments" => (await training.LayDanhSachPhanCongAsync(ctx.TermId)).Where(x => Hit(x.ClassGroup?.Code, x.Subject?.Name, x.Subject?.ShortCode, x.Teacher?.FullName))
                            .Select(x => new { assignmentId = x.Id, classCode = x.ClassGroup?.Code, subject = x.Subject?.Name, teacher = x.Teacher?.FullName, x.TotalPeriods, x.PeriodsPerWeek, x.SessionLength }).Take(40),
                        "unavailabilities" => (await training.LayLichBanGiaoVienAsync(ctx.TermId)).Where(x => Hit(x.Teacher?.FullName, x.Teacher?.Code, x.Reason))
                            .Select(x => new { unavailabilityId = x.Id, teacher = x.Teacher?.FullName, teacherCode = x.Teacher?.Code, specificDate = x.SpecificDate?.ToString("yyyy-MM-dd"), x.DayOfWeek, x.StartPeriod, x.EndPeriod, x.Reason, x.IsApproved }),
                        "holidays" => (await training.LaySuKienNamHocAsync(ctx.TermId)).Where(x => Hit(x.Title))
                            .Select(x => new { holidayId = x.Id, x.Title, from = x.StartDate.ToString("yyyy-MM-dd"), to = x.EndDate.ToString("yyyy-MM-dd"), x.BlocksClasses }),
                        "versions" => (await workflow.LayDanhSachPhienBanAsync(ctx.TermId)).Where(x => Hit(x.Name, x.Notes))
                            .Select(x => new { versionId = x.Id, x.Name, Status = x.Status.ToLabel(), Slots = x.Slots.Count, x.ParentVersionId }),
                        _ => Array.Empty<object>()
                    };
                    if (entity is not ("terms" or "programs" or "users" or "departments" or "classes" or "teachers" or "subjects" or "rooms" or "assignments" or "unavailabilities" or "holidays" or "versions"))
                    {
                        ok = false; payload = new { ok = false, error = "entity phải là: terms, programs, users, departments, classes, teachers, subjects, rooms, assignments, unavailabilities, holidays, versions." }; summary = "Sai entity"; break;
                    }
                    var list = ((IEnumerable<object>)items).ToList();
                    payload = new { ok = true, entity, count = list.Count, items = list };
                    summary = $"{entity}: {list.Count} mục";
                    break;
                }
                case "get_reports_summary":
                {
                    if (ctx.TermId <= 0 || ctx.VersionId <= 0)
                    {
                        payload = new { ok = true, hasVersion = false, message = "Năm học hiện tại chưa có phiên bản lịch nào để thống kê." };
                        summary = "Chưa có phiên bản lịch";
                        break;
                    }
                    var cls = await reports.LayThongKeTienDoLopAsync(ctx.TermId, ctx.VersionId);
                    var rms = await reports.LayThongKeSuDungPhongAsync(ctx.TermId, ctx.VersionId);
                    var tch = await reports.LayThongKeTaiGiaoVienAsync(ctx.TermId, ctx.VersionId);
                    payload = new
                    {
                        ok = true,
                        classes = cls,
                        topTeachers = tch.OrderByDescending(t => t.TongTietHieuLuc).Take(10),
                        topRooms = rms.OrderByDescending(r => r.TyLeSuDungPhanTram).Take(10),
                        avgRoomUsagePercent = rms.Count > 0 ? Math.Round(rms.Average(r => r.TyLeSuDungPhanTram), 1) : 0
                    };
                    summary = $"Thống kê {cls.Count} lớp, {rms.Count} phòng";
                    break;
                }
                case "create_academic_term":
                {
                    var yearStr = (GetStr(args, "academic_year") ?? "").Trim();
                    var dateStr = GetStr(args, "start_date");
                    var nameStr = (GetStr(args, "name") ?? "Cả năm học").Trim();
                    if (string.IsNullOrWhiteSpace(yearStr) || !DateTime.TryParse(dateStr, out var startDate))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu academic_year (VD: 2027-2028) hoặc start_date (yyyy-MM-dd)." }; summary = "Thiếu tham số"; break;
                    }
                    while (startDate.DayOfWeek != DayOfWeek.Monday) startDate = startDate.AddDays(1);
                    var existing = (await catalog.LayDanhSachNamHocAsync()).FirstOrDefault(t => t.AcademicYear == yearStr);
                    if (existing is not null)
                    {
                        ok = false; payload = new { ok = false, error = $"Năm học {yearStr} đã tồn tại (ID={existing.Id})." }; summary = "Đã tồn tại"; break;
                    }
                    var term = new AcademicTerm { AcademicYear = yearStr, Name = nameStr, StartDate = startDate, EndDate = startDate.AddDays(363), TotalWeeks = 52 };
                    var res = await catalog.LuuNamHocAsync(term);
                    ok = res.ThanhCong;
                    payload = new { ok, termId = term.Id, term.AcademicYear, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "run_auto_schedule":
                {
                    var nameOpt = GetStr(args, "name");
                    var excludeRaw = GetStr(args, "exclude_weeks") ?? "";
                    var excludeReason = (GetStr(args, "exclude_reason") ?? "Tạm nghỉ theo kế hoạch trường").Trim();

                    var excludeWeeks = excludeRaw
                        .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(s => int.TryParse(s, out var w) ? w : 0)
                        .Where(w => w >= 1 && w <= 52)
                        .Distinct()
                        .OrderBy(w => w)
                        .ToList();

                    var blockedWeeks = new List<object>();
                    var tempHolidayIds = new List<int>();
                    if (excludeWeeks.Count > 0)
                    {
                        await using var dbTerm = await dbFactory.CreateDbContextAsync();
                        var termObj = await dbTerm.AcademicTerms.FirstOrDefaultAsync(t => t.Id == ctx.TermId);
                        if (termObj is null)
                        {
                            ok = false; payload = new { ok = false, error = "Không tìm thấy năm học để chặn tuần." }; summary = "Không thấy năm học"; break;
                        }
                        foreach (var w in excludeWeeks)
                        {
                            if (w > termObj.TotalWeeks) continue;
                            var d1 = termObj.StartDate.Date.AddDays((w - 1) * 7);
                            var d2 = d1.AddDays(6);
                            var ensured = await EnsureAnnualHolidayAsync(ctx.TermId, excludeReason, d1, d2, block: true);
                            if (!ensured.Ok)
                            {
                                foreach (var hid in tempHolidayIds) await training.XoaSuKienNamHocAsync(hid);
                                ok = false; payload = new { ok = false, error = ensured.Message }; summary = ensured.Message; goto DoneTool;
                            }
                            if (!ensured.AlreadyExisted && ensured.HolidayId > 0) tempHolidayIds.Add(ensured.HolidayId);
                            blockedWeeks.Add(new { week = w, holidayId = ensured.HolidayId, from = d1.ToString("yyyy-MM-dd"), to = d2.ToString("yyyy-MM-dd"), title = ensured.Title });
                        }
                    }

                    var res = await scheduler.XepLichTuDongCaNamAsync(ctx.TermId, ctx.UserId, nameOpt, kemThi: true);
                    ok = res.ThanhCong;
                    if (!res.ThanhCong || res.PhienBanLich is null)
                    {
                        foreach (var hid in tempHolidayIds) await training.XoaSuKienNamHocAsync(hid);
                        var errMsg = string.Join("; ", res.DanhSachLyDoThatBai);
                        payload = new { ok = false, message = errMsg, blockedWeeks };
                        summary = errMsg;
                        break;
                    }

                    var check = await workflow.KiemTraPhienBanAsync(res.PhienBanLich.Id);
                    var excludedWeekSlotCounts = new Dictionary<int, int>();
                    if (excludeWeeks.Count > 0)
                    {
                        await using var dbCheck = await dbFactory.CreateDbContextAsync();
                        foreach (var w in excludeWeeks)
                        {
                            excludedWeekSlotCounts[w] = await dbCheck.ScheduleSlots
                                .CountAsync(s => s.TimetableVersionId == res.PhienBanLich.Id && s.Status != SlotStatus.CancelledByEvent && s.WeekNumber == w);
                        }
                    }

                    var msg = $"Đã xếp xong '{res.PhienBanLich.Name}' (#{res.PhienBanLich.Id}, {res.TongSoBuoiDaTao} buổi). {res.ThongTinTienDo} {res.ThongTinThi}".Trim();
                    payload = new
                    {
                        ok = true,
                        message = msg,
                        newVersionId = res.PhienBanLich.Id,
                        newVersionName = res.PhienBanLich.Name,
                        totalSlots = res.TongSoBuoiDaTao,
                        progress = res.ThongTinTienDo,
                        examInfo = res.ThongTinThi,
                        hardConflicts = check.DanhSachXungDotCung.Count,
                        blockedWeeks,
                        excludedWeekSlotCounts
                    };
                    summary = msg;
                    break;
                }
                case "record_event_and_propose_makeup":
                {
                    var title = GetStr(args, "title");
                    var reason = GetStr(args, "reason") ?? "";
                    var dateStr = GetStr(args, "event_date");
                    var week = GetInt(args, "week");
                    var day = GetInt(args, "day_of_week");
                    var p1 = GetInt(args, "start_period") ?? 1;
                    var p2 = GetInt(args, "end_period") ?? 4;
                    var codesRaw = GetStr(args, "class_codes") ?? "";
                    if (string.IsNullOrWhiteSpace(title) || !DateTime.TryParse(dateStr, out var evDate) || week is null || day is null)
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu title, event_date (yyyy-MM-dd), week hoặc day_of_week." }; summary = "Thiếu tham số"; break;
                    }
                    var allClasses = await catalog.LayDanhSachLopHocAsync();
                    var wanted = codesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var classIds = wanted.Length == 0
                        ? allClasses.Select(c => c.Id).ToList()
                        : allClasses.Where(c => wanted.Any(w => c.Code.Equals(w, StringComparison.OrdinalIgnoreCase))).Select(c => c.Id).ToList();
                    if (classIds.Count == 0) { ok = false; payload = new { ok = false, error = "Không khớp mã lớp nào." }; summary = "Sai mã lớp"; break; }

                    var rec = await emergency.GhiNhanSuKienDotXuatAsync(ctx.TermId, title, reason, evDate, week.Value, day.Value, p1, p2, classIds, ctx.UserId);
                    if (!rec.ThanhCong || rec.SuKien is null) { ok = false; payload = new { ok = false, message = rec.ThongBao }; summary = rec.ThongBao; break; }
                    var prop = await emergency.TimPhuongAnHocBuAsync(rec.SuKien.Id);
                    payload = new
                    {
                        ok = true,
                        eventId = rec.SuKien.Id,
                        message = rec.ThongBao,
                        affectedCount = rec.CacBuoiBiAnhHuong.Count,
                        proposalsCount = prop.DanhSachDeXuat.Count,
                        proposals = prop.DanhSachDeXuat.Take(10).Select(dx => new { dx.Id, dx.AffectedSlotId, dx.ProposedWeekNumber, dx.ProposedDayOfWeek, dx.ProposedStartPeriod, dx.ProposedRoomId, dx.IsSaturday, dx.Notes }),
                        infeasibleReasons = prop.LyDoKhongKhaThi
                    };
                    summary = $"Sự kiện #{rec.SuKien.Id}: {rec.CacBuoiBiAnhHuong.Count} buổi ảnh hưởng";
                    break;
                }
                case "move_slot":
                {
                    var slotId = GetInt(args, "slot_id");
                    var week = GetInt(args, "week");
                    var day = GetInt(args, "day_of_week");
                    var startPeriod = GetInt(args, "start_period");
                    var roomCode = GetStr(args, "room_code");
                    var title = GetStr(args, "title");
                    if (string.IsNullOrWhiteSpace(title)) title = "Điều chỉnh bởi AI Agent MCP";
                    var detail = GetStr(args, "reason") ?? "Thực hiện theo yêu cầu cán bộ";
                    if (slotId is null || week is null || day is null || startPeriod is null)
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu slot_id, week, day_of_week hoặc start_period." }; summary = "Thiếu tham số"; break;
                    }
                    await using var db = await dbFactory.CreateDbContextAsync();
                    var slot = await db.ScheduleSlots.FirstOrDefaultAsync(x => x.Id == slotId.Value && x.TimetableVersionId == ctx.VersionId);
                    if (slot is null) { ok = false; payload = new { ok = false, error = $"Không tìm thấy buổi {slotId}." }; summary = "Không thấy buổi"; break; }
                    int roomId = slot.RoomId;
                    if (!string.IsNullOrWhiteSpace(roomCode))
                    {
                        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Code.ToLower() == roomCode.Trim().ToLower());
                        if (room is null) { ok = false; payload = new { ok = false, error = $"Không tìm thấy phòng {roomCode}." }; summary = "Sai mã phòng"; break; }
                        roomId = room.Id;
                    }
                    var res = await edits.Luu(ctx.VersionId, new() { new(slot.Id, slot.Revision, week.Value, day.Value, startPeriod.Value, roomId) }, title, detail, ctx.UserId, rooms: false);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "change_room":
                {
                    var slotId = GetInt(args, "slot_id");
                    var roomCode = GetStr(args, "room_code");
                    var reason = GetStr(args, "reason") ?? "Đổi phòng qua AI Agent MCP";
                    if (slotId is null || string.IsNullOrWhiteSpace(roomCode))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu slot_id hoặc room_code." }; summary = "Thiếu tham số"; break;
                    }
                    await using var db = await dbFactory.CreateDbContextAsync();
                    var slot = await db.ScheduleSlots.FirstOrDefaultAsync(x => x.Id == slotId.Value && x.TimetableVersionId == ctx.VersionId);
                    var room = await db.Rooms.FirstOrDefaultAsync(r => r.Code.ToLower() == roomCode.Trim().ToLower());
                    if (slot is null || room is null) { ok = false; payload = new { ok = false, error = "Không tìm thấy buổi hoặc phòng học." }; summary = "Không tìm thấy"; break; }
                    var res = await edits.Luu(ctx.VersionId, new() { new(slot.Id, slot.Revision, slot.WeekNumber, slot.DayOfWeek, slot.StartPeriod, room.Id) }, reason, "", ctx.UserId, rooms: true);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "change_slot_teacher":
                {
                    var slotId = GetInt(args, "slot_id");
                    var teacherQuery = GetStr(args, "teacher");
                    var reason = GetStr(args, "reason") ?? "Đổi giảng viên cùng Khoa qua AI Agent";
                    if (slotId is null || string.IsNullOrWhiteSpace(teacherQuery))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu slot_id hoặc teacher (mã/tên GV cùng Khoa)." }; summary = "Thiếu tham số"; break;
                    }
                    await using var db = await dbFactory.CreateDbContextAsync();
                    var slot = await db.ScheduleSlots.FirstOrDefaultAsync(x => x.Id == slotId.Value && x.TimetableVersionId == ctx.VersionId);
                    if (slot is null) { ok = false; payload = new { ok = false, error = $"Không tìm thấy buổi {slotId}." }; summary = "Không tìm thấy"; break; }
                    var teachers = await catalog.LayDanhSachGiaoVienAsync();
                    var gv = teachers.FirstOrDefault(t => t.Code.Equals(teacherQuery.Trim(), StringComparison.OrdinalIgnoreCase))
                          ?? teachers.FirstOrDefault(t => t.FullName.Contains(teacherQuery.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (gv is null) { ok = false; payload = new { ok = false, error = $"Không tìm thấy giảng viên '{teacherQuery}'." }; summary = "Không thấy GV"; break; }
                    var res = await edits.DoiGiaoVienBuoi(ctx.VersionId, slot.Id, slot.Revision, gv.Id, reason, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "add_session":
                {
                    var assignmentId = GetInt(args, "assignment_id");
                    var isExam = GetBool(args, "is_exam") ?? false;
                    var week = GetInt(args, "week");
                    var day = GetInt(args, "day_of_week");
                    var startPeriod = GetInt(args, "start_period");
                    var length = GetInt(args, "periods") ?? 2;
                    var roomCode = GetStr(args, "room_code");
                    if (assignmentId is null || week is null || day is null || startPeriod is null || string.IsNullOrWhiteSpace(roomCode))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu assignment_id, week, day_of_week, start_period hoặc room_code." }; summary = "Thiếu tham số"; break;
                    }
                    await using var db = await dbFactory.CreateDbContextAsync();
                    var room = await db.Rooms.FirstOrDefaultAsync(r => r.Code.ToLower() == roomCode.Trim().ToLower());
                    if (room is null) { ok = false; payload = new { ok = false, error = $"Không tìm thấy phòng {roomCode}." }; summary = "Sai mã phòng"; break; }
                    var res = await edits.BoSung(ctx.VersionId, assignmentId.Value, isExam, isExam ? 2 : length, new(0, 0, week.Value, day.Value, startPeriod.Value, room.Id), ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "delete_slot":
                {
                    var slotId = GetInt(args, "slot_id");
                    var reason = GetStr(args, "reason") ?? "Xóa qua AI Agent MCP";
                    if (slotId is null) { ok = false; payload = new { ok = false, error = "Thiếu slot_id." }; summary = "Thiếu slot_id"; break; }
                    var res = await edits.XoaBuoi(ctx.VersionId, slotId.Value, reason, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "add_room_closure":
                {
                    var roomCode = GetStr(args, "room_code");
                    var fromStr = GetStr(args, "from_date");
                    var toStr = GetStr(args, "to_date") ?? fromStr;
                    var p1 = GetInt(args, "from_period") ?? 1;
                    var p2 = GetInt(args, "to_period") ?? 8;
                    var reason = GetStr(args, "reason") ?? "Khóa phòng";
                    if (string.IsNullOrWhiteSpace(roomCode) || !DateTime.TryParse(fromStr, out var d1) || !DateTime.TryParse(toStr, out var d2))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu room_code hoặc ngày yyyy-MM-dd không hợp lệ." }; summary = "Sai tham số"; break;
                    }
                    await using var db = await dbFactory.CreateDbContextAsync();
                    var room = await db.Rooms.FirstOrDefaultAsync(r => r.Code.ToLower() == roomCode.Trim().ToLower());
                    if (room is null) { ok = false; payload = new { ok = false, error = $"Không thấy phòng {roomCode}." }; summary = "Sai mã phòng"; break; }
                    var res = await edits.ThemKhoaPhong(ctx.TermId, room.Id, d1, d2, p1, p2, reason, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "delete_room_closure":
                {
                    var closureId = GetInt(args, "closure_id");
                    if (closureId is null) { ok = false; payload = new { ok = false, error = "Thiếu closure_id." }; summary = "Thiếu closure_id"; break; }
                    var res = await edits.XoaKhoaPhong(closureId.Value, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "add_teacher_unavailability":
                {
                    var teacherQuery = GetStr(args, "teacher");
                    var dateStr = GetStr(args, "specific_date");
                    var p1 = GetInt(args, "start_period") ?? 1;
                    var p2 = GetInt(args, "end_period") ?? 8;
                    var reason = GetStr(args, "reason") ?? "Bận công tác";
                    if (string.IsNullOrWhiteSpace(teacherQuery) || !DateTime.TryParse(dateStr, out var specificDate))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu teacher (mã/tên GV) hoặc specific_date (yyyy-MM-dd)." }; summary = "Thiếu tham số"; break;
                    }
                    int day = specificDate.DayOfWeek == System.DayOfWeek.Sunday ? 8 : (int)specificDate.DayOfWeek + 1;
                    var teachers = await catalog.LayDanhSachGiaoVienAsync();
                    var gv = teachers.FirstOrDefault(t => t.Code.Equals(teacherQuery.Trim(), StringComparison.OrdinalIgnoreCase))
                          ?? teachers.FirstOrDefault(t => t.FullName.Contains(teacherQuery.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (gv is null) { ok = false; payload = new { ok = false, error = $"Không tìm thấy giáo viên '{teacherQuery}'." }; summary = "Không thấy GV"; break; }
                    var res = await training.LuuLichBanGiaoVienAsync(new TeacherUnavailability
                    {
                        AcademicTermId = ctx.TermId,
                        TeacherId = gv.Id,
                        DayOfWeek = day,
                        SpecificDate = specificDate.Date,
                        StartPeriod = p1,
                        EndPeriod = p2,
                        Reason = reason,
                        IsApproved = true
                    });
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = $"{gv.Code}: {res.ThongBao}";
                    break;
                }
                case "delete_teacher_unavailability":
                {
                    if (GetBool(args, "confirm") != true) { ok = false; payload = new { ok = false, error = "Thao tác xóa qua MCP cần truyền confirm=true." }; summary = "Chưa xác nhận confirm=true"; break; }
                    var id = GetInt(args, "unavailability_id");
                    if (id is null) { ok = false; payload = new { ok = false, error = "Thiếu unavailability_id." }; summary = "Thiếu ID"; break; }
                    var res = await training.XoaLichBanGiaoVienAsync(id.Value);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "add_annual_holiday":
                {
                    var title = (GetStr(args, "title") ?? "").Trim();
                    var startStr = GetStr(args, "start_date");
                    var endStr = GetStr(args, "end_date") ?? startStr;
                    var week = GetInt(args, "week");
                    var fromWeek = GetInt(args, "from_week") ?? week;
                    var toWeek = GetInt(args, "to_week") ?? fromWeek;
                    var block = GetBool(args, "block_schedule") ?? true;
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu title." }; summary = "Thiếu tên sự kiện"; break;
                    }

                    DateTime d1, d2;
                    if (fromWeek.HasValue)
                    {
                        await using var dbTerm = await dbFactory.CreateDbContextAsync();
                        var termObj = await dbTerm.AcademicTerms.FirstOrDefaultAsync(t => t.Id == ctx.TermId);
                        if (termObj is null) { ok = false; payload = new { ok = false, error = "Không thấy năm học." }; summary = "Không thấy năm học"; break; }
                        int w1 = Math.Clamp(fromWeek.Value, 1, termObj.TotalWeeks);
                        int w2 = Math.Clamp(toWeek ?? w1, w1, termObj.TotalWeeks);
                        d1 = termObj.StartDate.Date.AddDays((w1 - 1) * 7);
                        d2 = termObj.StartDate.Date.AddDays((w2 - 1) * 7 + 6);
                    }
                    else if (DateTime.TryParse(startStr, out d1) && DateTime.TryParse(endStr, out d2))
                    {
                        d1 = d1.Date;
                        d2 = d2.Date;
                    }
                    else
                    {
                        ok = false; payload = new { ok = false, error = "Cần cung cấp week (1..52) hoặc start_date (yyyy-MM-dd)." }; summary = "Sai tham số"; break;
                    }

                    var ensured = await EnsureAnnualHolidayAsync(ctx.TermId, title, d1, d2, block);
                    ok = ensured.Ok;
                    payload = new
                    {
                        ok,
                        holidayId = ensured.HolidayId,
                        title = ensured.Title,
                        startDate = d1.ToString("yyyy-MM-dd"),
                        endDate = d2.ToString("yyyy-MM-dd"),
                        blocksClasses = block,
                        alreadyExisted = ensured.AlreadyExisted,
                        message = ensured.Message
                    };
                    summary = ensured.Message;
                    break;
                }
                case "delete_annual_holiday":
                {
                    var id = GetInt(args, "holiday_id");
                    if (id is null) { ok = false; payload = new { ok = false, error = "Thiếu holiday_id." }; summary = "Thiếu ID"; break; }
                    var res = await training.XoaSuKienNamHocAsync(id.Value);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "delete_emergency_event":
                {
                    var eventId = GetInt(args, "event_id");
                    if (eventId is null) { ok = false; payload = new { ok = false, error = "Thiếu event_id." }; summary = "Thiếu event_id"; break; }
                    var res = await edits.XoaSuKienDotXuat(eventId.Value, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "rename_version":
                {
                    var targetId = GetInt(args, "version_id") ?? (ctx.VersionId > 0 ? ctx.VersionId : null);
                    var newName = (GetStr(args, "name") ?? "").Trim();
                    var notes = GetStr(args, "notes");
                    if (targetId is null || string.IsNullOrWhiteSpace(newName))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu version_id hoặc name." }; summary = "Thiếu tham số"; break;
                    }
                    var res = await edits.CapNhatPhienBan(targetId.Value, newName, notes, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, versionId = targetId.Value, name = newName, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "clone_version":
                {
                    var sourceId = GetInt(args, "source_version_id") ?? (ctx.VersionId > 0 ? ctx.VersionId : null);
                    var newName = (GetStr(args, "name") ?? "").Trim();
                    var notes = GetStr(args, "notes");
                    if (sourceId is null || string.IsNullOrWhiteSpace(newName))
                    {
                        ok = false; payload = new { ok = false, error = "Thiếu source_version_id hoặc name." }; summary = "Thiếu tham số"; break;
                    }
                    var (res, ver) = await edits.TaoPhienBanThuCong(ctx.TermId, newName, notes, ctx.UserId, sourceId.Value);
                    ok = res.ThanhCong;
                    payload = new { ok, newVersionId = ver?.Id, newVersionName = ver?.Name, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "delete_draft_version":
                {
                    if (GetBool(args, "confirm") != true) { ok = false; payload = new { ok = false, error = "Thao tác xóa qua MCP cần truyền confirm=true." }; summary = "Chưa xác nhận confirm=true"; break; }
                    var targetVersionId = GetInt(args, "version_id");
                    if (targetVersionId is null) { ok = false; payload = new { ok = false, error = "Thiếu version_id." }; summary = "Thiếu version_id"; break; }
                    var res = await edits.XoaPhienBan(targetVersionId.Value, ctx.UserId);
                    ok = res.ThanhCong;
                    payload = new { ok, message = res.ThongBao };
                    summary = res.ThongBao;
                    break;
                }
                case "auto_fix_room_conflicts":
                {
                    var targetWeek = GetInt(args, "week");
                    var bc = await scheduler.XayDungBoiCanhXepLichAsync(ctx.TermId);
                    var all = (await reports.LayDuLieuThoiKhoaBieuNamAsync(ctx.TermId, maPhienBanCuThe: ctx.VersionId)).DanhSachBuoiHoc
                        .Where(x => x.Status != SlotStatus.CancelledByEvent).ToList();
                    var working = all.Select(x => x.Copy()).ToList();
                    var moves = new List<DichDen>();
                    int unresolved = 0;

                    var candidates = working.Where(s => targetWeek == null || s.WeekNumber == targetWeek.Value).ToList();
                    foreach (var s in candidates)
                    {
                        var sameDay = working.Where(x => x.WeekNumber == s.WeekNumber && x.DayOfWeek == s.DayOfWeek).ToList();
                        var check = rules.KiemTraMotBuoiHoc(s, sameDay, bc, s.IsMakeup);
                        if (!check.DanhSachXungDotCung.Any(x => x.MaQuyTac is "BR03" or "BR04" or "BR05")) continue;

                        var next = bc.DanhMucPhongHoc.Values.OrderBy(r => r.Capacity)
                            .Where(r => r.Id != s.RoomId)
                            .Select(r => new DichDen(s.Id, s.Revision, s.WeekNumber, s.DayOfWeek, s.StartPeriod, r.Id))
                            .FirstOrDefault(m => !rules.KiemTraMotBuoiHoc(DieuChinhLich.Chuyen(s, m, bc), sameDay, bc, s.IsMakeup).CoXungDotCung);

                        if (next is null) { unresolved++; continue; }
                        moves.Add(next);
                        int idx = working.FindIndex(x => x.Id == s.Id);
                        if (idx >= 0) working[idx] = DieuChinhLich.Chuyen(s, next, bc);
                    }

                    if (moves.Count == 0)
                    {
                        payload = new { ok = true, fixedCount = 0, unresolved, message = unresolved > 0 ? $"Có {unresolved} buổi xung đột nhưng chưa tìm được phòng thay thế." : "Không phát hiện xung đột phòng." };
                        summary = $"0 buổi sửa ({unresolved} chưa xử lý)";
                        break;
                    }
                    var res = await edits.Luu(ctx.VersionId, moves, "Tự động xử lý xung đột phòng (MCP Agent)", "", ctx.UserId, rooms: true);
                    ok = res.ThanhCong;
                    payload = new { ok, fixedCount = moves.Count, unresolved, message = res.ThongBao };
                    summary = $"{moves.Count} buổi đã đổi phòng";
                    break;
                }
                default:
                    ok = false;
                    payload = new { ok = false, error = $"MCP tool không tồn tại: {name}" };
                    summary = "Tool không hợp lệ";
                    break;
            }

            DoneTool:
            if (isWrite)
            {
                try
                {
                    await using var dbAudit = await dbFactory.CreateDbContextAsync();
                    dbAudit.ScheduleAuditLogs.Add(new ScheduleAuditLog
                    {
                        AcademicTermId = ctx.TermId > 0 ? ctx.TermId : null,
                        EntityType = "McpTool",
                        EntityId = ctx.VersionId,
                        ActionType = "McpWriteTool",
                        OldValueJson = JsonSerializer.Serialize(new { tool = name }),
                        NewValueJson = JsonSerializer.Serialize(new { ok, summary }),
                        Reason = $"MCP tool '{name}': {summary}",
                        PerformedByUserId = ctx.UserId,
                        PerformedByName = $"MCP (user #{ctx.UserId})",
                        Timestamp = DateTime.UtcNow
                    });
                    await dbAudit.SaveChangesAsync();
                }
                catch { /* Không làm vỡ kết quả tool nếu log lỗi phụ */ }
            }
            return new McpCallResult(ok, JsonSerializer.Serialize(payload), summary, isWrite);
        }
        catch (Exception ex)
        {
            return new McpCallResult(false, JsonSerializer.Serialize(new { ok = false, error = ex.Message }), ex.Message, isWrite);
        }
    }

    private async Task<(bool Ok, int HolidayId, string Title, bool AlreadyExisted, string Message)> EnsureAnnualHolidayAsync(
        int termId, string title, DateTime startDate, DateTime endDate, bool block)
    {
        var existingList = await training.LaySuKienNamHocAsync(termId);
        var match = existingList.FirstOrDefault(x =>
            x.StartDate.Date == startDate.Date &&
            x.EndDate.Date == endDate.Date &&
            x.BlocksClasses == block);
        if (match is not null)
        {
            if (!string.Equals(match.Title, title.Trim(), StringComparison.Ordinal))
            {
                match.Title = title.Trim();
                var upd = await training.LuuSuKienNamHocAsync(match);
                return (upd.ThanhCong, match.Id, match.Title, true, upd.ThongBao);
            }
            return (true, match.Id, match.Title, true, $"Đã có sự kiện '{match.Title}' ({startDate:dd/MM/yyyy}–{endDate:dd/MM/yyyy}).");
        }

        var item = new AnnualCalendarEvent
        {
            AcademicTermId = termId,
            Title = title.Trim(),
            StartDate = startDate.Date,
            EndDate = endDate.Date,
            BlocksClasses = block
        };
        var res = await training.LuuSuKienNamHocAsync(item);
        return (res.ThanhCong, item.Id, item.Title, false, res.ThongBao);
    }

    private static string? GetStr(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s)) return s;
        return null;
    }

    private static bool? GetBool(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.True) return true;
        if (v.ValueKind == JsonValueKind.False) return false;
        if (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out var b)) return b;
        return null;
    }

    private static List<McpToolDefinition> BuildTools() => new()
    {
        T("get_version_overview", "Đọc tổng quan phiên bản lịch hiện tại (số buổi, xung đột, danh sách lớp và phòng).", new { }, Array.Empty<string>(), false),
        T("query_slots", "Tìm buổi học/thi trong phiên bản hiện tại theo lớp, môn, giảng viên, phòng, tuần, thứ hoặc loại thi.", new
        {
            class_code = Str("Mã lớp, VD: D56.B8.ANM"),
            subject = Str("Tên hoặc viết tắt môn học"),
            teacher = Str("Tên giảng viên"),
            room_code = Str("Mã phòng học"),
            week = Int("Số tuần 1..52"),
            day_of_week = Int("Thứ 2..7"),
            is_exam = Bool("true nếu chỉ lấy lịch thi, false nếu chỉ lịch học"),
            limit = Int("Số kết quả tối đa (1..60)")
        }, Array.Empty<string>(), false),
        T("check_conflicts", "Kiểm tra ràng buộc cứng/mềm toàn phiên bản và liệt kê các xung đột.", new { }, Array.Empty<string>(), false),
        T("find_free_slots", "Tìm tối đa 15 ô thời gian + phòng trống hợp lệ để dời 1 buổi học/thi.", new
        {
            slot_id = Int("ID buổi cần tìm chỗ trống"),
            from_week = Int("Tuần bắt đầu tìm (1..52)"),
            to_week = Int("Tuần kết thúc tìm (1..52)")
        }, new[] { "slot_id" }, false),
        T("find_free_rooms", "Tìm tất cả phòng trống hợp lệ cùng ngày và ca cho 1 buổi học/thi.", new { slot_id = Int("ID buổi cần tìm phòng trống") }, new[] { "slot_id" }, false),
        T("list_missing_sessions", "Liệt kê các môn/lớp còn thiếu tiết chính khóa hoặc thiếu buổi thi.", new { class_code = Str("Lọc theo mã lớp (tùy chọn)") }, Array.Empty<string>(), false),
        T("list_events_and_closures", "Xem danh sách sự kiện đột xuất và lịch khóa phòng trong năm học.", new { }, Array.Empty<string>(), false),
        T("query_catalog", "Đọc danh mục CSDL: terms, programs, users, departments, classes, teachers, subjects, rooms, assignments, unavailabilities, holidays, versions.", new
        {
            entity = Str("Một trong: terms, programs, users, departments, classes, teachers, subjects, rooms, assignments, unavailabilities, holidays, versions"),
            filter = Str("Từ khóa lọc (tùy chọn)"),
            academic_year = Str("Niên khóa (tùy chọn, VD: 2026-2027)")
        }, new[] { "entity" }, false),
        T("get_reports_summary", "Xem thống kê tiến độ lớp, tải giảng viên và hiệu suất sử dụng phòng.", new { academic_year = Str("Niên khóa (tùy chọn)") }, Array.Empty<string>(), false),

        T("create_academic_term", "Thêm năm học 52 tuần mới vào Danh mục.", new
        {
            academic_year = Str("Niên khóa, VD: 2027-2028"),
            start_date = Str("Ngày thứ Hai đầu năm học yyyy-MM-dd"),
            name = Str("Tên năm học (mặc định: Cả năm học)")
        }, new[] { "academic_year", "start_date" }, true),
        T("run_auto_schedule", "Chạy thuật toán xếp lịch tự động cả năm (lịch học + lịch thi + phòng phù hợp) tạo bản dự thảo mới; có thể chặn trước các tuần nghỉ/tập.", new
        {
            name = Str("Tên phương án dự thảo (tùy chọn)"),
            academic_year = Str("Niên khóa cần xếp lịch (tùy chọn, VD: 2026-2027)"),
            exclude_weeks = Str("Danh sách số tuần không được xếp học/thi, cách nhau dấu phẩy (VD: '2' hoặc '2,5')"),
            exclude_reason = Str("Lý do chặn các tuần trên (VD: 'Tập dự bị chiến đấu')")
        }, Array.Empty<string>(), true),
        T("auto_fix_room_conflicts", "Tự động tìm phòng trống hợp lệ và đổi phòng cho các buổi bị xung đột phòng/khóa phòng.", new { week = Int("Chỉ xử lý tuần này (bỏ trống để xử lý cả năm)") }, Array.Empty<string>(), true),
        T("record_event_and_propose_makeup", "Ghi nhận sự kiện đột xuất và tìm đề xuất học bù hợp lệ.", new
        {
            title = Str("Tên sự kiện đột xuất"),
            reason = Str("Lý do chi tiết"),
            event_date = Str("Ngày xảy ra yyyy-MM-dd"),
            week = Int("Tuần 1..52"),
            day_of_week = Int("Thứ 2..7"),
            start_period = Int("Từ tiết 1..8"),
            end_period = Int("Đến tiết 1..8"),
            class_codes = Str("Danh sách mã lớp cách nhau dấu phẩy (bỏ trống = tất cả lớp)")
        }, new[] { "title", "event_date", "week", "day_of_week" }, true),

        T("move_slot", "Dời một buổi học/thi sang tuần, thứ, tiết bắt đầu và phòng khác.", new
        {
            slot_id = Int("ID buổi cần dời"),
            week = Int("Tuần mới 1..52"),
            day_of_week = Int("Thứ mới 2..7"),
            start_period = Int("Tiết bắt đầu mới (1,3,5,7)"),
            room_code = Str("Mã phòng mới (bỏ qua nếu giữ nguyên phòng)"),
            title = Str("Tên sự kiện/lý do ngắn"),
            reason = Str("Chi tiết lý do")
        }, new[] { "slot_id", "week", "day_of_week", "start_period" }, true),
        T("change_room", "Đổi phòng cho 1 buổi giữ nguyên tuần/thứ/tiết.", new
        {
            slot_id = Int("ID buổi cần đổi phòng"),
            room_code = Str("Mã phòng mới"),
            reason = Str("Lý do đổi phòng")
        }, new[] { "slot_id", "room_code" }, true),
        T("change_slot_teacher", "Đổi giảng viên giảng dạy cùng Khoa cho một buổi học/thi cụ thể.", new
        {
            slot_id = Int("ID buổi cần đổi giảng viên"),
            teacher = Str("Mã GV hoặc họ tên giảng viên cùng Khoa thay thế"),
            reason = Str("Lý do đổi giảng viên")
        }, new[] { "slot_id", "teacher" }, true),
        T("add_session", "Bổ sung một buổi học hoặc buổi thi còn thiếu vào lịch.", new
        {
            assignment_id = Int("ID phân công từ list_missing_sessions"),
            is_exam = Bool("true nếu là buổi thi, false nếu buổi học"),
            week = Int("Tuần 1..52"),
            day_of_week = Int("Thứ 2..7"),
            start_period = Int("Tiết bắt đầu 1..8"),
            periods = Int("Số tiết (1..4, buổi thi mặc định 2)"),
            room_code = Str("Mã phòng học")
        }, new[] { "assignment_id", "week", "day_of_week", "start_period", "room_code" }, true),
        T("delete_slot", "Xóa một buổi học hoặc buổi thi khỏi bản dự thảo.", new { slot_id = Int("ID buổi cần xóa"), reason = Str("Lý do xóa") }, new[] { "slot_id" }, true),
        T("add_room_closure", "Khóa phòng theo khoảng ngày và tiết để không xếp lịch vào phòng đó.", new
        {
            room_code = Str("Mã phòng cần khóa"),
            from_date = Str("Ngày bắt đầu yyyy-MM-dd"),
            to_date = Str("Ngày kết thúc yyyy-MM-dd"),
            from_period = Int("Từ tiết 1..8"),
            to_period = Int("Đến tiết 1..8"),
            reason = Str("Lý do khóa phòng")
        }, new[] { "room_code", "from_date", "reason" }, true),
        T("delete_room_closure", "Mở khóa (xóa) một lịch khóa phòng theo closure_id.", new { closure_id = Int("ID khóa phòng") }, new[] { "closure_id" }, true),
        T("add_teacher_unavailability", "Thêm lịch bận theo ngày cụ thể cho giảng viên.", new
        {
            teacher = Str("Mã GV hoặc họ tên giảng viên"),
            specific_date = Str("Ngày bận cụ thể yyyy-MM-dd"),
            start_period = Int("Từ tiết 1..8"),
            end_period = Int("Đến tiết 1..8"),
            reason = Str("Lý do bận")
        }, new[] { "teacher", "specific_date" }, true),
        T("delete_teacher_unavailability", "Xóa một lịch bận của giảng viên theo unavailability_id.", new { unavailability_id = Int("ID lịch bận") }, new[] { "unavailability_id" }, true),
        T("add_annual_holiday", "Thêm lịch nghỉ lễ / sự kiện chặn xếp lịch theo tuần (week/from_week..to_week) hoặc theo khoảng ngày yyyy-MM-dd.", new
        {
            title = Str("Tên kỳ nghỉ/sự kiện năm (VD: 'Tập dự bị chiến đấu')"),
            week = Int("Chặn trọn 1 tuần số 1..52 (tùy chọn, thay thế start_date/end_date)"),
            from_week = Int("Tuần bắt đầu 1..52 (tùy chọn)"),
            to_week = Int("Tuần kết thúc 1..52 (tùy chọn)"),
            start_date = Str("Ngày bắt đầu yyyy-MM-dd (nếu không truyền week)"),
            end_date = Str("Ngày kết thúc yyyy-MM-dd (mặc định bằng start_date)"),
            block_schedule = Bool("true để chặn xếp lịch trong khoảng thời gian này (mặc định true)")
        }, new[] { "title" }, true),
        T("rename_version", "Đổi tên hoặc cập nhật ghi chú một phiên bản dự thảo.", new
        {
            version_id = Int("ID phiên bản cần đổi tên"),
            name = Str("Tên mới của phiên bản"),
            notes = Str("Ghi chú mới (tùy chọn)")
        }, new[] { "version_id", "name" }, true),
        T("clone_version", "Nhân bản một phiên bản lịch sẵn có thành bản dự thảo mới để chỉnh sửa an toàn.", new
        {
            source_version_id = Int("ID phiên bản gốc cần nhân bản"),
            name = Str("Tên bản dự thảo mới"),
            notes = Str("Ghi chú (tùy chọn)")
        }, new[] { "source_version_id", "name" }, true),
        T("delete_annual_holiday", "Xóa một sự kiện nghỉ lễ năm học theo holiday_id.", new { holiday_id = Int("ID sự kiện năm") }, new[] { "holiday_id" }, true),
        T("delete_emergency_event", "Xóa một sự kiện đột xuất theo event_id.", new { event_id = Int("ID sự kiện đột xuất") }, new[] { "event_id" }, true),
        T("delete_draft_version", "Xóa một phiên bản dự thảo (không xóa được bản đã công bố).", new { version_id = Int("ID phiên bản cần xóa") }, new[] { "version_id" }, true)
    };

    private static McpToolDefinition T(string name, string description, object properties, string[] required, bool isWrite) =>
        new(name, description, new { type = "object", properties, required }, isWrite);
    private static object Str(string description) => new { type = "string", description };
    private static object Int(string description) => new { type = "integer", description };
    private static object Bool(string description) => new { type = "boolean", description };
}
