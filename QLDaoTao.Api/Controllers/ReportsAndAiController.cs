using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BaiTapLon.Controllers;

[ApiController]
[Authorize]
public class ReportsAndAiController(
    DichVuTraCuuVaBaoCao reports,
    DichVuTroLyAgent agent,
    DichVuLichSuChatAi chatHistory,
    CauHinhAiAgent aiConfig,
    DichVuMcpClient mcpClient) : ControllerBase
{
    public record AiChatDto(string Prompt, int TermId = 0, int VersionId = 0, bool ExecuteImmediately = false, string? SessionId = null);
    public record ChatTurnDto(string Role, string Content);
    public record AiAgentRequestDto(int TermId, int VersionId, List<ChatTurnDto> History, bool ExecuteImmediately = false);
    public record AiConfigDto(string BaseUrl, string? Model);
    public record AiTitleRequestDto(string Question, string Answer);
    public record SaveChatMessageDto(string? SessionId, int TermId, string? AcademicYear, int VersionId, string? VersionName, TinNhanChatAi Message);
    public record UpdateChatTitleDto(string Title, bool AiTitled = true);
    public record MarkActionExecutedDto(DateTime MsgTimestamp);

    [HttpGet("api/reports/overview")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> Overview([FromServices] DichVuQuanLyDanhMuc catalog, [FromQuery] int termId)
    {
        if (!(await catalog.LayDanhSachNamHocAsync()).Any(t => t.Id == termId))
            return NotFound(new { error = "Không tìm thấy năm học." });
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        int? deptId = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        return Ok(await reports.LayThongKeTongQuanAsync(termId, deptId));
    }

    /// <summary>Tra cứu Thời khóa biểu dạng JSON hỗ trợ 5 góc nhìn (Lớp/GV/Khoa/Tòa nhà/Học viên).</summary>
    [HttpGet("api/reports/timetable")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> GetTimetable(
        [FromServices] DichVuQuanLyDanhMuc catalog,
        [FromQuery] int termId,
        [FromQuery] int? classId,
        [FromQuery] int? teacherId,
        [FromQuery] int? roomId,
        [FromQuery] int? subjectId,
        [FromQuery] bool makeupOnly = false,
        [FromQuery] bool includeExams = true,
        [FromQuery] int? versionId = null,
        [FromQuery] int? fromWeek = null,
        [FromQuery] int? toWeek = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] string? building = null,
        [FromQuery] int? studentUserId = null,
        [FromQuery] bool includeRelatedClasses = true,
        [FromQuery] DateTime? date = null)
    {
        var term = (await catalog.LayDanhSachNamHocAsync()).FirstOrDefault(t => t.Id == termId);
        if (term is null) return NotFound(new { error = "Không tìm thấy năm học." });
        if (!BoLocXuatLich.KhoangTuanHopLe(fromWeek, toWeek, term.TotalWeeks))
            return BadRequest(new { error = $"Khoảng tuần phải tăng dần và nằm trong tuần 1–{term.TotalWeeks}." });

        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        if (role == UserRole.GiaoVien)
        {
            var myTeacher = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
            if (!myTeacher.HasValue) return Forbid();
            teacherId = myTeacher.Value;
            classId = roomId = departmentId = studentUserId = null;
            building = null;
        }
        else if (role == UserRole.SinhVien)
        {
            var myClass = ThongTinNguoiDungHelper.LayMaLopHoc(User);
            if (!myClass.HasValue) return Forbid();
            classId = myClass.Value;
            teacherId = roomId = departmentId = studentUserId = null;
            building = null;
        }
        else if (role == UserRole.Khoa)
        {
            var myDept = ThongTinNguoiDungHelper.LayMaKhoa(User);
            if (!myDept.HasValue || (departmentId.HasValue && departmentId != myDept)) return Forbid();
            departmentId = myDept;
        }

        var (okVer, resolvedVersionId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
        if (!okVer)
            return role is UserRole.GiaoVien or UserRole.SinhVien or UserRole.Khoa
                ? StatusCode(StatusCodes.Status403Forbidden, new { error = errVer })
                : BadRequest(new { error = errVer });

        var data = await reports.LayDuLieuThoiKhoaBieuNamAsync(
            termId, classId, teacherId, roomId, subjectId, makeupOnly, resolvedVersionId, includeExams, fromWeek, toWeek,
            departmentId, building, studentUserId, includeRelatedClasses, ngay: date);
        if (role is UserRole.SinhVien or UserRole.GiaoVien or UserRole.Khoa)
        {
            var myTeacher = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
            var myDept = ThongTinNguoiDungHelper.LayMaKhoa(User);
            ThongTinNguoiDungHelper.AnPiiGiaoVien(data.GiaoVienDangXem, role, myTeacher, myDept);
            foreach (var pc in data.DanhSachPhanCong)
                ThongTinNguoiDungHelper.AnPiiGiaoVien(pc.Teacher, role, myTeacher, myDept);
            ThongTinNguoiDungHelper.AnPiiBuoiHoc(data.DanhSachBuoiHoc, role, myTeacher, myDept);
        }
        return Ok(data);
    }

    [HttpGet("api/reports/upcoming")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> Upcoming([FromQuery] int termId, [FromQuery] int days = 7)
    {
        if (days < 1 || days > 365)
            return BadRequest(new { error = "Số ngày tra cứu phải từ 1 đến 365." });
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var teacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var classId = ThongTinNguoiDungHelper.LayMaLopHoc(User);
        var deptId = ThongTinNguoiDungHelper.LayMaKhoa(User);
        var list = await reports.LayLichSapToiAsync(termId, role, teacherId, classId, days, deptId);
        ThongTinNguoiDungHelper.AnPiiBuoiHoc(list, role, teacherId, deptId);
        return Ok(list);
    }

    [HttpGet("api/reports/class-progress")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> ClassProgress([FromQuery] int termId, [FromQuery] int? versionId)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        var (okVer, resolvedVerId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
        if (!okVer) return role == UserRole.Khoa ? StatusCode(403, new { error = errVer }) : BadRequest(new { error = errVer });
        return Ok(await reports.LayThongKeTienDoLopAsync(termId, resolvedVerId, deptId));
    }

    [HttpGet("api/reports/teacher-load")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> TeacherLoad([FromQuery] int termId, [FromQuery] int? versionId)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        var (okVer, resolvedVerId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
        if (!okVer) return role == UserRole.Khoa ? StatusCode(403, new { error = errVer }) : BadRequest(new { error = errVer });
        return Ok(await reports.LayThongKeTaiGiaoVienAsync(termId, resolvedVerId, deptId));
    }

    [HttpGet("api/reports/room-usage")]
    [Authorize(Roles = "Admin,LanhDao")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> RoomUsage([FromQuery] int termId, [FromQuery] int? versionId)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var (okVer, resolvedVerId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
        if (!okVer) return role == UserRole.Khoa ? StatusCode(403, new { error = errVer }) : BadRequest(new { error = errVer });
        return Ok(await reports.LayThongKeSuDungPhongAsync(termId, resolvedVerId));
    }

    [HttpGet("api/reports/students")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> GetStudentsForLookup()
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        return Ok(await reports.LayDanhSachHocVienTraCuuAsync(deptId));
    }

    [HttpGet("api/reports/qlxl/department-frequency")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> DepartmentFrequency([FromQuery] int termId, [FromQuery] int? departmentId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        if (role == UserRole.Khoa)
        {
            var myDept = ThongTinNguoiDungHelper.LayMaKhoa(User);
            if (!myDept.HasValue || (departmentId.HasValue && departmentId != myDept)) return Forbid();
            departmentId = myDept;
        }
        return Ok(await reports.LayThongKeTanSuatDonViAsync(termId, departmentId));
    }

    [HttpGet("api/reports/qlxl/subject-density")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> SubjectDensity([FromQuery] int termId, [FromQuery] int? departmentId = null, [FromQuery] int? subjectId = null, [FromQuery] int? versionId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        if (role == UserRole.Khoa)
        {
            var myDept = ThongTinNguoiDungHelper.LayMaKhoa(User);
            if (!myDept.HasValue || (departmentId.HasValue && departmentId != myDept)) return Forbid();
            departmentId = myDept;
        }
        var (okVer, resolvedVerId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
        if (!okVer) return role == UserRole.Khoa ? StatusCode(403, new { error = errVer }) : BadRequest(new { error = errVer });
        return Ok(await reports.LayThongKeMatDoMonHocAsync(termId, departmentId, subjectId, resolvedVerId));
    }

    [HttpGet("api/reports/qlxl/annual-density")]
    [Authorize(Roles = "Admin,LanhDao,Khoa")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> AnnualDensity([FromQuery] int termId, [FromQuery] int? versionId = null)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var deptId = role == UserRole.Khoa ? ThongTinNguoiDungHelper.LayMaKhoa(User) : null;
        if (role == UserRole.Khoa && !deptId.HasValue) return Forbid();
        var (okVer, resolvedVerId, errVer) = await reports.KiemTraVaGiaiQuyetPhienBanAsync(termId, versionId, role);
        if (!okVer) return role == UserRole.Khoa ? StatusCode(403, new { error = errVer }) : BadRequest(new { error = errVer });
        return Ok(await reports.LayThongKeMatDoTongTheNamAsync(termId, resolvedVerId, deptId));
    }

    [HttpGet("api/reports/makeup")]
    [Authorize(Roles = "Admin,LanhDao")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> MakeupReport([FromQuery] int termId)
        => Ok(await reports.LayThongKeHocBuAsync(termId));

    [HttpGet("api/reports/changes")]
    [Authorize(Roles = "Admin,LanhDao")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> ChangesReport([FromQuery] int termId)
        => Ok(await reports.LayThongKeDieuChinhAsync(termId));

    [HttpGet("api/reports/version-changes")]
    [Authorize(Roles = "Admin,LanhDao")]
    [Tags("Reports & Lookup (Tra cứu & Báo cáo)")]
    public async Task<IActionResult> VersionChanges([FromQuery] int termId, [FromQuery] int? versionId)
        => Ok(await reports.LayDanhSachDieuChinhPhienBanAsync(termId, versionId));

    [HttpGet("api/ai/status")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public async Task<IActionResult> AiStatus()
    {
        var (ok, models, selected, status) = await agent.KiemTraKetNoiAsync();
        return Ok(new { ok, selected, models, status });
    }

    [HttpGet("api/ai/config")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult GetAiConfig()
        => Ok(new { baseUrl = aiConfig.BaseUrl, model = aiConfig.Model, timeoutSeconds = aiConfig.TimeoutSeconds });

    [HttpPut("api/ai/config")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult UpdateAiConfig([FromBody] AiConfigDto req)
    {
        var (ok, msg) = aiConfig.CapNhat(req.BaseUrl, req.Model);
        return ok ? Ok(new KetQuaXuLy(true, msg)) : BadRequest(new KetQuaXuLy(false, msg));
    }

    /// <summary>Gửi câu hỏi/lệnh tới Trợ lý AI Agent (tùy chọn ExecuteImmediately = true để thực thi ghi CSDL).</summary>
    [HttpPost("api/ai/chat")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public async Task<IActionResult> AiChat([FromBody] AiChatDto req)
    {
        if (string.IsNullOrWhiteSpace(req.Prompt)) return BadRequest(new { error = "Prompt không được để trống." });
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var fullName = ThongTinNguoiDungHelper.LayHoTen(User);
        var existing = !string.IsNullOrWhiteSpace(req.SessionId) ? chatHistory.LayTheoId(req.SessionId, uid) : null;
        if (!string.IsNullOrWhiteSpace(req.SessionId) && existing is null) return NotFound();
        var history = existing?.Messages.Select(m => (m.Role, m.Content)).ToList() ?? new();
        history.Add(("user", req.Prompt.Trim()));

        var res = await agent.XuLyYeuCauAsync(req.TermId, req.VersionId, uid, history, req.ExecuteImmediately);
        if (!string.IsNullOrEmpty(res.Error)) return StatusCode(502, res);

        var sid = chatHistory.LuuTinNhan(req.SessionId, uid, fullName, res.ResolvedTermId, res.ResolvedYear, res.ResolvedVersionId, res.ResolvedVersionName,
            new TinNhanChatAi("user", req.Prompt.Trim(), DateTime.UtcNow, null, new()));
        chatHistory.LuuTinNhan(sid, uid, fullName, res.ResolvedTermId, res.ResolvedYear, res.ResolvedVersionId, res.ResolvedVersionName,
            new TinNhanChatAi("assistant", res.Reply, DateTime.UtcNow, res.ModelUsed, res.Traces, res.SuggestedAction));

        return Ok(new { sessionId = sid, res });
    }

    /// <summary>Gọi trực tiếp AI Agent với toàn bộ lịch sử hội thoại từ Web UI.</summary>
    [HttpPost("api/ai/agent")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public async Task<IActionResult> RunAgent([FromBody] AiAgentRequestDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var history = req.History.Select(h => (h.Role, h.Content)).ToList();
        var res = await agent.XuLyYeuCauAsync(req.TermId, req.VersionId, uid, history, req.ExecuteImmediately);
        return Ok(res);
    }

    /// <summary>Sinh lời nhắc hướng dẫn bước tiếp theo khi xác nhận hoàn thành giai đoạn.</summary>
    [HttpPost("api/ai/coach")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public async Task<IActionResult> GenerateCoachTip([FromBody] ThongBaoBuocAi tb)
        => Ok(new { message = await agent.TaoLoiHuongDanBuocTiepAsync(tb) });

    /// <summary>Tự đặt tiêu đề ngắn cho cuộc trò chuyện AI.</summary>
    [HttpPost("api/ai/title")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public async Task<IActionResult> GenerateTitle([FromBody] AiTitleRequestDto req)
        => Ok(new { title = await agent.TaoTieuDeHoiThoaiAsync(req.Question, req.Answer) });

    [HttpGet("api/ai/history")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult GetAiHistory([FromQuery] string? q, [FromQuery] int? termId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        return string.IsNullOrWhiteSpace(q) && !termId.HasValue && !from.HasValue && !to.HasValue
            ? Ok(chatHistory.LayTatCa(uid))
            : Ok(chatHistory.TimKiem(q, termId, from, to, uid));
    }

    [HttpGet("api/ai/history/{sessionId}")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult GetAiHistoryById(string sessionId)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var session = chatHistory.LayTheoId(sessionId, uid);
        return session is null ? NotFound() : Ok(session);
    }

    [HttpPost("api/ai/history/messages")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult SaveAiMessage([FromBody] SaveChatMessageDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var fullName = ThongTinNguoiDungHelper.LayHoTen(User);
        if (!string.IsNullOrWhiteSpace(req.SessionId) && chatHistory.LayTheoId(req.SessionId, uid) is null)
            return NotFound();
        var sid = chatHistory.LuuTinNhan(
            req.SessionId, uid, fullName,
            req.TermId, req.AcademicYear ?? "",
            req.VersionId, req.VersionName ?? "",
            req.Message);
        return Ok(new { sessionId = sid });
    }

    [HttpPut("api/ai/history/{sessionId}/title")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult UpdateAiTitle(string sessionId, [FromBody] UpdateChatTitleDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        if (chatHistory.LayTheoId(sessionId, uid) is null) return NotFound();
        chatHistory.CapNhatTieuDe(sessionId, req.Title, req.AiTitled, uid);
        return Ok(new { ok = true });
    }

    [HttpPost("api/ai/history/{sessionId}/action-executed")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult MarkAiActionExecuted(string sessionId, [FromBody] MarkActionExecutedDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        if (chatHistory.LayTheoId(sessionId, uid) is null) return NotFound();
        chatHistory.DanhDauDaThucHien(sessionId, req.MsgTimestamp, uid);
        return Ok(new { ok = true });
    }

    [HttpDelete("api/ai/history/{sessionId}")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult DeleteAiHistory(string sessionId)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        return chatHistory.XoaPhien(sessionId, uid) ? Ok(new { ok = true }) : NotFound();
    }

    [HttpDelete("api/ai/history")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult ClearAiHistory()
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        chatHistory.XoaTatCa(uid);
        return Ok(new { ok = true });
    }

    [HttpGet("api/ai/mcp/status")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public async Task<IActionResult> McpStatus([FromQuery] int termId = 0, [FromQuery] int versionId = 0)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var (tools, resources, externalServers) = await agent.LayTrangThaiMcpAsync(new McpContext(termId, versionId, uid));
        return Ok(new { tools, resources, externalServers });
    }

    [HttpGet("api/ai/mcp/servers")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult GetMcpServers() => Ok(mcpClient.LayDanhSachMayChu()
        .Select(s => new McpServerConfig(s.Name, s.Url, s.Enabled, string.IsNullOrWhiteSpace(s.BearerToken) ? null : "***")));

    [HttpPost("api/ai/mcp/servers")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult SaveMcpServer([FromBody] McpServerConfig cfg)
    {
        var (ok, msg) = mcpClient.LuuMayChu(cfg);
        return ok ? Ok(new KetQuaXuLy(true, msg)) : BadRequest(new KetQuaXuLy(false, msg));
    }

    [HttpDelete("api/ai/mcp/servers/{name}")]
    [Authorize(Roles = "Admin")]
    [Tags("AI Assistant")]
    public IActionResult DeleteMcpServer(string name)
    {
        mcpClient.XoaMayChu(name);
        return Ok(new { ok = true });
    }
}
