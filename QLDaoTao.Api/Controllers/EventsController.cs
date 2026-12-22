using BaiTapLon.Data;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Controllers;

[ApiController]
[Route("api/events")]
[Authorize]
[Tags("Emergency Events & Makeup (Sự kiện đột xuất & Học bù)")]
public class EventsController(
    DichVuSuKienDotXuatVaHocBu events,
    DieuChinhLich edits,
    IDbContextFactory<UngDungDbContext> dbFactory,
    DichVuDaoTaoVaRangBuoc training,
    DichVuTraCuuVaBaoCao reports) : ControllerBase
{
    public record RecordEventDto(
        int TermId,
        string Title,
        string? Reason,
        DateTime EventDate,
        int WeekNumber,
        int DayOfWeek,
        int StartPeriod,
        int EndPeriod,
        List<int> ClassGroupIds);

    [HttpGet]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> GetEvents([FromQuery] int termId)
        => Ok(await events.LayDanhSachSuKienAsync(termId));

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RecordEvent([FromBody] RecordEventDto req)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await events.GhiNhanSuKienDotXuatAsync(
            req.TermId, req.Title, req.Reason ?? "", req.EventDate,
            req.WeekNumber, req.DayOfWeek, req.StartPeriod, req.EndPeriod,
            req.ClassGroupIds, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpGet("{id:int}/affected-slots")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> AffectedSlots(int id)
        => Ok(await events.LayCacBuoiBiAnhHuongCuaSuKienAsync(id));

    [HttpPost("{id:int}/proposals")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> FindProposals(int id, [FromQuery] int maxPerSlot = 5, [FromQuery] bool allowEarlier = false)
    {
        var res = await events.TimPhuongAnHocBuAsync(id, maxPerSlot, allowEarlier);
        if (!res.ThanhCong && res.DanhSachDeXuat.Count == 0)
        {
            if (res.LyDoKhongKhaThi.Any(x => x.Contains("Không tìm thấy sự kiện", StringComparison.OrdinalIgnoreCase)))
                return NotFound(res);
            if (res.LyDoKhongKhaThi.Any(x => x.Contains("đang chờ duyệt", StringComparison.OrdinalIgnoreCase) || x.Contains("đã phê duyệt", StringComparison.OrdinalIgnoreCase)))
                return BadRequest(res);
        }
        return Ok(res);
    }

    /// <summary>Danh sách tổng hợp yêu cầu báo bận GV và sự kiện học bù theo năm học.</summary>
    [HttpGet("requests")]
    [Authorize(Roles = "Admin,LanhDao,GiaoVien")]
    public async Task<IActionResult> GetUnifiedRequests([FromQuery] int termId)
    {
        var role = ThongTinNguoiDungHelper.LayVaiTro(User);
        var myTeacherId = ThongTinNguoiDungHelper.LayMaGiaoVien(User);
        var leaves = await training.LayLichBanGiaoVienAsync(termId);
        if (role == UserRole.GiaoVien)
            leaves = myTeacherId.HasValue ? leaves.Where(x => x.TeacherId == myTeacherId.Value).ToList() : new();

        var evs = await events.LayDanhSachSuKienAsync(termId);
        if (role == UserRole.GiaoVien)
        {
            if (!myTeacherId.HasValue)
                evs = new List<EmergencyEvent>();
            else
            {
                var relatedIds = new HashSet<int>();
                foreach (var ev in evs)
                {
                    if (ev.Proposals.Any(p => p.AffectedSlot is not null && (p.AffectedSlot.TeacherId == myTeacherId.Value || p.AffectedSlot.SecondProctorId == myTeacherId.Value)))
                        relatedIds.Add(ev.Id);
                }
                evs = evs.Where(ev => relatedIds.Contains(ev.Id)).ToList();
            }
        }

        var list = new List<object>();
        foreach (var lb in leaves)
        {
            list.Add(new
            {
                Loai = "BaoBanGV",
                Id = lb.Id,
                TieuDe = $"Báo bận: {lb.Teacher?.FullName ?? $"GV#{lb.TeacherId}"}",
                MoTa = lb.Reason,
                Ngay = lb.SpecificDate?.ToString("dd/MM/yyyy") ?? HienThiNhanTiengViet.LayTenThu(lb.DayOfWeek),
                KhoangTiet = $"Tiết {lb.StartPeriod}–{lb.EndPeriod}",
                TrangThai = lb.IsApproved ? "Đã duyệt" : "Chờ duyệt",
                DaDuyet = lb.IsApproved
            });
        }
        foreach (var ev in evs)
        {
            list.Add(new
            {
                Loai = "SuKienHocBu",
                Id = ev.Id,
                TieuDe = ev.Title,
                MoTa = ev.Reason,
                Ngay = ev.EventDate.ToString("dd/MM/yyyy"),
                KhoangTiet = $"Tiết {ev.StartPeriod}–{ev.EndPeriod}",
                TrangThai = ev.Status.ToLabel(),
                DaDuyet = ev.Status == EventStatus.Approved
            });
        }
        return Ok(list);
    }

    [HttpPost("proposals/{proposalId:int}/select")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SelectProposal(int proposalId)
    {
        var res = await events.ChonPhuongAnHocBuAsync(proposalId);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("{id:int}/submit-makeup")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SubmitMakeup(int id)
    {
        var res = await events.TrinhDuyetHocBuAsync(id);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpPost("{id:int}/approve-makeup")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> ApproveMakeup(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await events.PheDuyetVaApDungHocBuAsync(id, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteEvent(int id)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaSuKienDotXuat(id, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    [HttpDelete("proposals/{proposalId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteProposal(int proposalId)
    {
        var uid = ThongTinNguoiDungHelper.LayMaNguoiDung(User);
        var res = await edits.XoaDeXuatHocBu(proposalId, uid);
        return res.ThanhCong ? Ok(res) : BadRequest(res);
    }

    /// <summary>Thống kê tổng hợp sự kiện đột xuất và lịch bận giảng viên kèm số buổi xung đột.</summary>
    [HttpGet("statistics")]
    [Authorize(Roles = "Admin,LanhDao")]
    public async Task<IActionResult> GetEventStatistics([FromQuery] int termId)
    {
        var rows = new List<DongSuKienThongKe>();
        await using var db = await dbFactory.CreateDbContextAsync();
        var termEntity = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId);

        var changes = await db.ScheduleChanges
            .Where(x => x.EventId != null && db.TimetableVersions.Any(v => v.AcademicTermId == termId && v.Id == x.VersionId))
            .ToListAsync();
        foreach (var c in changes)
        {
            rows.Add(new DongSuKienThongKe
            {
                IsTeacherBusy = false,
                ScheduleChangeId = c.Id,
                EventId = c.EventId,
                Title = c.Title,
                Details = c.Details,
                ClassName = c.ClassName,
                SubjectName = c.SubjectName,
                TeacherName = c.TeacherName,
                EventDate = c.EventDate,
                SortKey = c.EventDate
            });
        }

        var legacy = await db.EmergencyEvents.AsNoTracking()
            .Where(x => x.AcademicTermId == termId && !db.ScheduleChanges.Any(c => c.EventId == x.Id))
            .Include(x => x.AffectedClasses).ThenInclude(c => c.ClassGroup)
            .Include(x => x.Proposals).ThenInclude(p => p.AffectedSlot).ThenInclude(s => s!.Subject)
            .Include(x => x.Proposals).ThenInclude(p => p.AffectedSlot).ThenInclude(s => s!.Teacher)
            .ToListAsync();
        foreach (var ev in legacy)
        {
            foreach (var c in ev.AffectedClasses)
            {
                var slots = ev.Proposals.Select(p => p.AffectedSlot).Where(s => s?.ClassGroupId == c.ClassGroupId).DistinctBy(s => s!.Id).DefaultIfEmpty();
                foreach (var s in slots)
                {
                    rows.Add(new DongSuKienThongKe
                    {
                        IsTeacherBusy = false,
                        EventId = ev.Id,
                        Title = ev.Title,
                        Details = ev.Reason,
                        ClassName = c.ClassGroup?.Code ?? "",
                        SubjectName = s?.Subject?.Name ?? "",
                        TeacherName = s?.Teacher?.FullName ?? "",
                        EventDate = ev.EventDate,
                        SortKey = ev.EventDate
                    });
                }
            }
        }

        var busyList = await training.LayLichBanGiaoVienAsync(termId);
        int? activeVerId = termId > 0 ? await reports.LayMaPhienBanHienThiAsync(termId) : null;
        var activeSlots = (activeVerId.HasValue && termId > 0)
            ? (await reports.LayDuLieuThoiKhoaBieuNamAsync(termId, maPhienBanCuThe: activeVerId.Value)).DanhSachBuoiHoc
                .Where(s => s.Status != SlotStatus.CancelledByEvent).ToList()
            : new List<ScheduleSlot>();

        foreach (var lb in busyList)
        {
            var matched = termEntity is null
                ? new List<ScheduleSlot>()
                : activeSlots.Where(s => s.TeacherId == lb.TeacherId &&
                    BoKiemTraXungDotLich.KhopLichBan(lb, termEntity, s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount)).ToList();

            var classList = string.Join(", ", matched.Select(s => s.ClassGroup?.Code).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(4));
            var subList = string.Join(", ", matched.Select(s => s.Subject?.ShortCode ?? s.Subject?.Name).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(3));

            rows.Add(new DongSuKienThongKe
            {
                IsTeacherBusy = true,
                UnavailabilityId = lb.Id,
                Title = "Đăng ký lịch bận giáo viên",
                Details = string.IsNullOrWhiteSpace(lb.Reason) ? "Giáo viên báo bận" : lb.Reason,
                ClassName = classList,
                SubjectName = subList,
                TeacherName = lb.Teacher?.FullName ?? $"GV#{lb.TeacherId}",
                EventDate = lb.SpecificDate,
                DateLabel = $"Hằng tuần · {HienThiNhanTiengViet.LayTenThu(lb.DayOfWeek)}",
                PeriodText = $"Tiết {lb.StartPeriod}–{lb.EndPeriod}",
                DayOfWeek = lb.DayOfWeek,
                IsApproved = lb.IsApproved,
                ConflictCount = matched.Count,
                SortKey = lb.SpecificDate ?? (termEntity?.StartDate.Date.AddDays(lb.DayOfWeek - 2) ?? DateTime.Today)
            });
        }

        return Ok(rows);
    }
}
