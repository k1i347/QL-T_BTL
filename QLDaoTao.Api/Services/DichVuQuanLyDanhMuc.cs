using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public record YeuCauChuyenTiepNamHoc(
    int SourceTermId,
    string AcademicYear,
    string Name,
    DateTime StartDate,
    DateTime EndDate,
    int TotalWeeks,
    bool IsCurrent = true,
    bool CopyScheduleConfig = true,
    bool CopyStudyPhases = true,
    bool CopyTrainingPrograms = true,
    bool CopyAssignments = false,
    bool CopyHolidays = false,
    bool CopyPublishedSchedule = false,
    List<int>? ClassGroupIds = null);

/// <summary>
/// Dịch vụ quản lý 6 nhóm danh mục dùng chung (1.1 Lớp, 1.2 Giáo viên, 1.3 Môn học, 1.4 Phòng học, 1.5 Khoa/Đơn vị, 1.6 Năm học).
/// </summary>
public class DichVuQuanLyDanhMuc
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;

    public DichVuQuanLyDanhMuc(IDbContextFactory<UngDungDbContext> nhaMayDb)
    {
        _nhaMayDb = nhaMayDb;
    }

    // ==================== 1.5 KHOA / ĐƠN VỊ ====================

    public async Task<List<Department>> LayDanhSachKhoaAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Departments.OrderBy(khoa => khoa.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuKhoaAsync(Department thongTinKhoa)
    {
        if (string.IsNullOrWhiteSpace(thongTinKhoa.Code) || string.IsNullOrWhiteSpace(thongTinKhoa.Name))
            return KetQuaXuLy.Loi("Mã khoa và tên khoa không được để trống.");
        if (thongTinKhoa.Code.Trim().Length > 20 || thongTinKhoa.Name.Trim().Length > 150)
            return KetQuaXuLy.Loi("Mã khoa tối đa 20 ký tự và tên khoa tối đa 150 ký tự.");
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var maKhoaChuan = thongTinKhoa.Code.Trim().ToUpperInvariant();
        if (await csdl.Departments.AnyAsync(khoa => khoa.Code == maKhoaChuan && khoa.Id != thongTinKhoa.Id))
            return KetQuaXuLy.Loi($"Mã khoa '{maKhoaChuan}' đã tồn tại.");

        thongTinKhoa.Code = maKhoaChuan;
        thongTinKhoa.Name = thongTinKhoa.Name.Trim();
        if (thongTinKhoa.Id == 0) csdl.Departments.Add(thongTinKhoa);
        else csdl.Departments.Update(thongTinKhoa);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu thông tin khoa/đơn vị.");
    }

    public async Task<KetQuaXuLy> XoaKhoaAsync(int maKhoa)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var dangDuocSuDung = await csdl.ClassGroups.AnyAsync(lop => lop.DepartmentId == maKhoa)
                          || await csdl.Teachers.AnyAsync(gv => gv.DepartmentId == maKhoa)
                          || await csdl.Subjects.AnyAsync(mon => mon.DepartmentId == maKhoa)
                          || await csdl.Lessons.AnyAsync(l => l.HostDepartmentId == maKhoa)
                          || await csdl.Users.AnyAsync(u => u.DepartmentId == maKhoa);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa khoa/đơn vị đang được tham chiếu.");

        var khoaCanXoa = await csdl.Departments.FindAsync(maKhoa);
        if (khoaCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy dữ liệu.");

        csdl.Departments.Remove(khoaCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa khoa/đơn vị.");
    }

    // ==================== 1.6 NĂM HỌC / HỌC KỲ ====================

    public async Task<List<AcademicTerm>> LayDanhSachNamHocAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.AcademicTerms
            .OrderByDescending(namHoc => namHoc.IsCurrent)
            .ThenByDescending(namHoc => namHoc.StartDate)
            .ToListAsync();
    }

    public async Task<AcademicTerm?> LayNamHocHienHanhAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.AcademicTerms
            .OrderByDescending(namHoc => namHoc.IsCurrent)
            .ThenByDescending(namHoc => namHoc.Id)
            .FirstOrDefaultAsync();
    }

    private static string? KiemTraThoiGianNamHoc(DateTime start, DateTime end, int weeks)
    {
        if (start.DayOfWeek != DayOfWeek.Monday)
            return "Ngày bắt đầu phải là thứ Hai để các buổi học khớp với thứ trong tuần.";
        if (end.Date < start.Date || weeks is < 1 or > 60)
            return "Kiểm tra ngày bắt đầu, ngày kết thúc và số tuần học (1–60).";
        int soTuan = (end.Date - start.Date).Days / 7 + 1;
        return weeks == soTuan ? null : $"Khoảng ngày đã chọn có {soTuan} tuần, khác với số tuần đã nhập ({weeks}).";
    }

    public async Task<KetQuaXuLy> LuuNamHocAsync(AcademicTerm thongTinNamHoc)
    {
        if (string.IsNullOrWhiteSpace(thongTinNamHoc.AcademicYear) || string.IsNullOrWhiteSpace(thongTinNamHoc.Name))
            return KetQuaXuLy.Loi("Niên khóa và tên năm học không được để trống.");
        var loi = KiemTraThoiGianNamHoc(thongTinNamHoc.StartDate, thongTinNamHoc.EndDate, thongTinNamHoc.TotalWeeks);
        if (loi is not null) return KetQuaXuLy.Loi(loi);
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        if (thongTinNamHoc.IsCurrent)
        {
            var cacNamKhac = await csdl.AcademicTerms
                .Where(namHoc => namHoc.IsCurrent && namHoc.Id != thongTinNamHoc.Id)
                .ToListAsync();
            foreach (var namKhac in cacNamKhac) namKhac.IsCurrent = false;
        }

        if (thongTinNamHoc.Id == 0) csdl.AcademicTerms.Add(thongTinNamHoc);
        else csdl.AcademicTerms.Update(thongTinNamHoc);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu thông tin năm học.");
    }

    public async Task<KetQuaXuLy> DatNamHocHienHanhAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var danhSachNamHoc = await csdl.AcademicTerms.ToListAsync();
        var namHocMucTieu = danhSachNamHoc.FirstOrDefault(namHoc => namHoc.Id == maNamHoc);
        if (namHocMucTieu is null) return KetQuaXuLy.Loi("Không tìm thấy năm học.");

        foreach (var namHoc in danhSachNamHoc)
            namHoc.IsCurrent = namHoc.Id == maNamHoc;

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã chọn '{namHocMucTieu.AcademicYear} - {namHocMucTieu.Name}' làm năm học hiện hành.");
    }

    public async Task<KetQuaXuLy> XoaNamHocAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var dangDuocSuDung = await csdl.TeachingAssignments.AnyAsync(pc => pc.AcademicTermId == maNamHoc)
                          || await csdl.TimetableVersions.AnyAsync(pb => pb.AcademicTermId == maNamHoc)
                          || await csdl.TrainingPrograms.AnyAsync(tp => tp.AcademicTermId == maNamHoc)
                          || await csdl.StudyPhases.AnyAsync(sp => sp.AcademicTermId == maNamHoc)
                          || await csdl.ScheduleConfigs.AnyAsync(sc => sc.AcademicTermId == maNamHoc)
                          || await csdl.TimetablePlans.AnyAsync(tp => tp.AcademicTermId == maNamHoc)
                          || await csdl.ClassLeaveEvents.AnyAsync(cl => cl.AcademicTermId == maNamHoc)
                          || await csdl.EmergencyEvents.AnyAsync(ev => ev.AcademicTermId == maNamHoc);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa năm học đã có dữ liệu đào tạo, cấu hình, kế hoạch hoặc thời khóa biểu.");

        var namHocCanXoa = await csdl.AcademicTerms.FindAsync(maNamHoc);
        if (namHocCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy năm học.");

        csdl.AcademicTerms.Remove(namHocCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa năm học.");
    }

    public async Task<(KetQuaXuLy KetQua, AcademicTerm? NewTerm)> TaoNamHocTuNamCuAsync(YeuCauChuyenTiepNamHoc req, int userId)
    {
        if (string.IsNullOrWhiteSpace(req.AcademicYear) || string.IsNullOrWhiteSpace(req.Name))
            return (KetQuaXuLy.Loi("Niên khóa và tên năm học mới không được để trống."), null);
        if (req.AcademicYear.Trim().Length > 30 || req.Name.Trim().Length > 80)
            return (KetQuaXuLy.Loi("Niên khóa tối đa 30 ký tự và tên kỳ tối đa 80 ký tự."), null);
        var loi = KiemTraThoiGianNamHoc(req.StartDate, req.EndDate, req.TotalWeeks);
        if (loi is not null) return (KetQuaXuLy.Loi(loi), null);

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var src = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.SourceTermId);
        if (src is null) return (KetQuaXuLy.Loi("Không tìm thấy năm học nguồn."), null);

        await using var tx = await csdl.Database.BeginTransactionAsync();
        TimetableVersion? pub = null;
        if (req.CopyPublishedSchedule)
        {
            pub = await csdl.TimetableVersions.AsNoTracking().Include(v => v.Slots)
                .Where(v => v.AcademicTermId == src.Id && v.Status == TimetableStatus.Published)
                .OrderByDescending(v => v.ApprovedAt ?? v.SignedAt ?? v.CreatedAt)
                .ThenByDescending(v => v.Id)
                .FirstOrDefaultAsync();
            if (pub is null)
                return (KetQuaXuLy.Loi("Kỳ nguồn chưa có lịch công bố. Chọn kỳ khác hoặc bỏ chọn sao chép lịch."), null);
        }
        if (req.IsCurrent)
        {
            foreach (var t in await csdl.AcademicTerms.Where(x => x.IsCurrent).ToListAsync())
                t.IsCurrent = false;
        }

        var newTerm = new AcademicTerm
        {
            AcademicYear = req.AcademicYear.Trim(),
            Name = req.Name.Trim(),
            StartDate = req.StartDate.Date,
            EndDate = req.EndDate.Date,
            TotalWeeks = req.TotalWeeks,
            IsCurrent = req.IsCurrent
        };
        csdl.AcademicTerms.Add(newTerm);
        await csdl.SaveChangesAsync();

        if (req.CopyScheduleConfig)
        {
            var cfg = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == src.Id);
            csdl.ScheduleConfigs.Add(cfg is null
                ? new ScheduleConfig { AcademicTermId = newTerm.Id }
                : new ScheduleConfig
                {
                    AcademicTermId = newTerm.Id,
                    MorningPeriods = cfg.MorningPeriods,
                    AfternoonPeriods = cfg.AfternoonPeriods,
                    AllowedRegularDays = cfg.AllowedRegularDays,
                    AllowSaturdayMakeup = cfg.AllowSaturdayMakeup,
                    SaturdayAllowedSessions = cfg.SaturdayAllowedSessions,
                    AllowSunday = cfg.AllowSunday,
                    MaxPeriodsPerDayPerTeacher = cfg.MaxPeriodsPerDayPerTeacher,
                    SoftWeightMinimizeGaps = cfg.SoftWeightMinimizeGaps,
                    SoftWeightBalanceTeacherLoad = cfg.SoftWeightBalanceTeacherLoad,
                    SoftWeightMinimalDisruption = cfg.SoftWeightMinimalDisruption,
                    MinDaysBetweenExams = cfg.MinDaysBetweenExams,
                    MaxExamsPerDay = cfg.MaxExamsPerDay
                });
        }

        if (req.CopyStudyPhases)
        {
            var phases = await csdl.StudyPhases.AsNoTracking().Where(p => p.AcademicTermId == src.Id).ToListAsync();
            foreach (var p in phases)
            {
                if (p.StartWeek > newTerm.TotalWeeks) continue;
                csdl.StudyPhases.Add(new StudyPhase
                {
                    AcademicTermId = newTerm.Id,
                    PhaseNumber = p.PhaseNumber,
                    Name = p.Name,
                    StartWeek = p.StartWeek,
                    EndWeek = Math.Min(p.EndWeek, newTerm.TotalWeeks),
                    ScopeNote = p.ScopeNote
                });
            }
        }

        if (req.CopyTrainingPrograms)
        {
            var progs = await csdl.TrainingPrograms.AsNoTracking().Include(p => p.Items).Where(p => p.AcademicTermId == src.Id).ToListAsync();
            foreach (var p in progs)
            {
                var np = new TrainingProgram
                {
                    Code = p.Code,
                    MajorCode = p.MajorCode,
                    MajorName = p.MajorName,
                    CohortName = p.CohortName,
                    VersionName = p.VersionName,
                    AcademicTermId = newTerm.Id,
                    IsActive = p.IsActive
                };
                foreach (var it in p.Items)
                {
                    np.Items.Add(new CurriculumItem
                    {
                        AcademicTermId = newTerm.Id,
                        ClassGroupId = it.ClassGroupId,
                        SubjectId = it.SubjectId,
                        Semester = it.Semester,
                        Credits = it.Credits,
                        PlannedTotalPeriods = it.PlannedTotalPeriods,
                        PeriodsPerWeek = it.PeriodsPerWeek,
                        RoomType = it.RoomType,
                        IsRequired = it.IsRequired,
                        Notes = it.Notes
                    });
                }
                csdl.TrainingPrograms.Add(np);
            }
        }

        var classFilter = req.ClassGroupIds is { Count: > 0 } ? req.ClassGroupIds.ToHashSet() : null;
        var copiedAssignments = new Dictionary<int, TeachingAssignment>();
        if (req.CopyAssignments)
        {
            var assigns = await csdl.TeachingAssignments.AsNoTracking().Where(a => a.AcademicTermId == src.Id).ToListAsync();
            foreach (var a in assigns.Where(x => classFilter is null || classFilter.Contains(x.ClassGroupId)))
            {
                var copy = new TeachingAssignment
                {
                    AcademicTermId = newTerm.Id,
                    ClassGroupId = a.ClassGroupId,
                    SubjectId = a.SubjectId,
                    TeacherId = a.TeacherId,
                    LessonId = a.LessonId,
                    PeriodsPerWeek = a.PeriodsPerWeek,
                    TotalPeriods = a.TotalPeriods,
                    SessionLength = a.SessionLength,
                    RequiredRoomType = a.RequiredRoomType,
                    RequiredRoomCapacity = a.RequiredRoomCapacity,
                    PreferredPhase = a.PreferredPhase,
                    Semester = a.Semester,
                    IsManualOnly = a.IsManualOnly,
                    Priority = a.Priority,
                    IsTeacherAssigned = a.IsTeacherAssigned,
                    Notes = a.Notes
                };
                copiedAssignments.Add(a.Id, copy);
                csdl.TeachingAssignments.Add(copy);
            }
        }

        if (req.CopyHolidays)
        {
            int yearOffset = newTerm.StartDate.Year - src.StartDate.Year;
            var holidays = await csdl.AnnualCalendarEvents.AsNoTracking().Where(e => e.AcademicTermId == src.Id).ToListAsync();
            foreach (var h in holidays)
            {
                // Giữ mốc đầu/cuối kỳ và ngày dương lịch. Lễ âm lịch cần đối chiếu khi duyệt năm mới.
                var duration = h.EndDate.Date - h.StartDate.Date;
                var start = h.StartDate.Date.AddYears(yearOffset);
                var end = h.EndDate.Date.AddYears(yearOffset);
                if (h.StartDate.Date == src.StartDate.Date)
                {
                    start = newTerm.StartDate;
                    end = start + duration;
                }
                else if (h.EndDate.Date == src.EndDate.Date)
                {
                    end = newTerm.EndDate;
                    start = end - duration;
                }
                if (end < newTerm.StartDate || start > newTerm.EndDate) continue;
                csdl.AnnualCalendarEvents.Add(new AnnualCalendarEvent
                {
                    AcademicTermId = newTerm.Id,
                    StartDate = start < newTerm.StartDate ? newTerm.StartDate : start,
                    EndDate = end > newTerm.EndDate ? newTerm.EndDate : end,
                    Title = string.IsNullOrWhiteSpace(src.AcademicYear) ? h.Title : h.Title.Replace(src.AcademicYear, newTerm.AcademicYear),
                    BlocksClasses = h.BlocksClasses,
                    IsApproved = false
                });
            }
            int soNgayNghi = csdl.AnnualCalendarEvents.Local.Count(e => e.AcademicTermId == newTerm.Id);
            if (soNgayNghi > 0)
            {
                csdl.SystemNotifications.Add(new SystemNotification
                {
                    Title = "Lịch nghỉ chuyển tiếp chờ phê duyệt",
                    Message = $"Năm học {newTerm.AcademicYear} có {soNgayNghi} lịch nghỉ chuyển tiếp. Vui lòng đối chiếu ngày nghỉ, đặc biệt các dịp lễ âm lịch.",
                    TargetRole = UserRole.LanhDao,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        if (pub is not null)
        {
            var ver = new TimetableVersion
            {
                AcademicTermId = newTerm.Id,
                Name = $"Lịch chuyển tiếp {newTerm.AcademicYear} - {newTerm.Name}",
                Status = TimetableStatus.Draft,
                CreatedByUserId = userId,
                CreatedAt = DateTime.UtcNow,
                Notes = $"Sao chép từ {src.AcademicYear}, phiên bản {pub.Id}: {pub.Name}"
            };
            foreach (var s in pub.Slots.Where(x => x.Status != SlotStatus.CancelledByEvent &&
                x.WeekNumber <= newTerm.TotalWeeks && (classFilter is null || classFilter.Contains(x.ClassGroupId))))
            {
                if (HienThiNhanTiengViet.TinhNgayTuTuanVaThu(newTerm.StartDate, s.WeekNumber, s.DayOfWeek) > newTerm.EndDate)
                    continue;
                // EF gán khóa của phân công mới khi lưu cả bản nháp trong cùng giao dịch.
                ver.Slots.Add(new ScheduleSlot
                {
                    TeachingAssignment = s.TeachingAssignmentId is int id ? copiedAssignments.GetValueOrDefault(id) : null,
                    ClassGroupId = s.ClassGroupId,
                    SubjectId = s.SubjectId,
                    TeacherId = s.TeacherId,
                    SecondProctorId = s.SecondProctorId,
                    LessonId = s.LessonId,
                    RoomId = s.RoomId,
                    WeekNumber = s.WeekNumber,
                    DayOfWeek = s.DayOfWeek,
                    SessionBlock = s.SessionBlock,
                    StartPeriod = s.StartPeriod,
                    PeriodCount = s.PeriodCount,
                    IsExam = s.IsExam,
                    IsMakeup = false,
                    Status = SlotStatus.Active,
                    IsLocked = s.IsLocked,
                    Notes = s.Notes
                });
            }
            csdl.TimetableVersions.Add(ver);
        }

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return (KetQuaXuLy.Ok($"Đã khởi tạo năm học '{newTerm.AcademicYear}' từ '{src.AcademicYear}'."), newTerm);
    }

    // ==================== 1.1 LỚP HỌC ====================

    public async Task<List<ClassGroup>> LayDanhSachLopHocAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.ClassGroups.Include(lop => lop.Department).OrderBy(lop => lop.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuLopHocAsync(ClassGroup thongTinLop)
    {
        if (string.IsNullOrWhiteSpace(thongTinLop.Code) || string.IsNullOrWhiteSpace(thongTinLop.Name))
            return KetQuaXuLy.Loi("Mã lớp và tên lớp không được để trống.");
        if (thongTinLop.Code.Trim().Length > 30 || thongTinLop.Name.Trim().Length > 150)
            return KetQuaXuLy.Loi("Mã lớp tối đa 30 ký tự và tên lớp tối đa 150 ký tự.");
        if (thongTinLop.StudentCount <= 0)
            return KetQuaXuLy.Loi("Sĩ số lớp học phải lớn hơn 0.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var maLopChuan = thongTinLop.Code.Trim().ToUpperInvariant();
        if (await csdl.ClassGroups.AnyAsync(lop => lop.Code == maLopChuan && lop.Id != thongTinLop.Id))
            return KetQuaXuLy.Loi($"Mã lớp '{maLopChuan}' đã tồn tại.");

        thongTinLop.Code = maLopChuan;
        thongTinLop.Department = null;
        if (thongTinLop.Id == 0) csdl.ClassGroups.Add(thongTinLop);
        else csdl.ClassGroups.Update(thongTinLop);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu thông tin lớp học.");
    }

    public async Task<KetQuaXuLy> XoaLopHocAsync(int maLop)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var dangDuocSuDung = await csdl.TeachingAssignments.AnyAsync(pc => pc.ClassGroupId == maLop)
                          || await csdl.ScheduleSlots.AnyAsync(buoi => buoi.ClassGroupId == maLop)
                          || await csdl.ClassRelations.AnyAsync(r => r.ParentClassId == maLop || r.ChildClassId == maLop)
                          || await csdl.EmergencyEventClasses.AnyAsync(e => e.ClassGroupId == maLop)
                          || await csdl.CurriculumItems.AnyAsync(c => c.ClassGroupId == maLop)
                          || await csdl.Users.AnyAsync(u => u.ClassGroupId == maLop)
                          || await csdl.RoomBookingRequests.AnyAsync(r => r.ClassGroupId == maLop);
        if (!dangDuocSuDung)
        {
            var leaves = await csdl.ClassLeaveEvents.AsNoTracking().Select(x => x.ClassIdsJson).ToListAsync();
            dangDuocSuDung = leaves.Any(j => BoiCanhXepLich.TachDanhSachLopId(j).Contains(maLop));
        }
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa lớp đang có phân công, lịch học, tài khoản học viên hoặc sự kiện liên quan.");

        var lopCanXoa = await csdl.ClassGroups.FindAsync(maLop);
        if (lopCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy lớp học.");

        csdl.ClassGroups.Remove(lopCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa lớp học.");
    }

    // ==================== 1.2 GIÁO VIÊN ====================

    public async Task<List<Teacher>> LayDanhSachGiaoVienAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Teachers.Include(gv => gv.Department).OrderBy(gv => gv.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuGiaoVienAsync(Teacher thongTinGiaoVien)
    {
        if (string.IsNullOrWhiteSpace(thongTinGiaoVien.Code) || string.IsNullOrWhiteSpace(thongTinGiaoVien.FullName))
            return KetQuaXuLy.Loi("Mã giáo viên và họ tên không được để trống.");
        if (thongTinGiaoVien.Code.Trim().Length > 30 || thongTinGiaoVien.FullName.Trim().Length > 150)
            return KetQuaXuLy.Loi("Mã giáo viên tối đa 30 ký tự và họ tên tối đa 150 ký tự.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var maGvChuan = thongTinGiaoVien.Code.Trim().ToUpperInvariant();
        if (await csdl.Teachers.AnyAsync(gv => gv.Code == maGvChuan && gv.Id != thongTinGiaoVien.Id))
            return KetQuaXuLy.Loi($"Mã giáo viên '{maGvChuan}' đã tồn tại.");

        thongTinGiaoVien.Code = maGvChuan;
        thongTinGiaoVien.Department = null;
        bool laThemMoi = thongTinGiaoVien.Id == 0;

        if (laThemMoi) csdl.Teachers.Add(thongTinGiaoVien);
        else csdl.Teachers.Update(thongTinGiaoVien);
        await csdl.SaveChangesAsync();

        // Đảm bảo cấp ngay tài khoản riêng cho giáo viên mới (phối hợp cùng Trigger SQL Server)
        if (laThemMoi)
        {
            var tenDangNhapMoi = maGvChuan.ToLowerInvariant();
            if (!await csdl.Users.AnyAsync(tk => tk.Username.ToLower() == tenDangNhapMoi))
            {
                csdl.Users.Add(new AppUser
                {
                    Username = tenDangNhapMoi,
                    PasswordHash = BamMatKhauHelper.BamMatKhau("123456"),
                    FullName = thongTinGiaoVien.FullName,
                    Email = thongTinGiaoVien.Email,
                    Phone = thongTinGiaoVien.Phone,
                    Role = UserRole.GiaoVien,
                    IsActive = true,
                    MustChangePassword = true,
                    SecurityStamp = Guid.NewGuid().ToString("N"),
                    TeacherId = thongTinGiaoVien.Id,
                    CreatedAt = DateTime.UtcNow
                });
                await csdl.SaveChangesAsync();
            }
        }

        return KetQuaXuLy.Ok(laThemMoi
            ? $"Đã thêm giáo viên và tự động cấp tài khoản '{maGvChuan.ToLowerInvariant()}' (mật khẩu: 123456)."
            : "Đã cập nhật thông tin giáo viên.");
    }

    public async Task<KetQuaXuLy> XoaGiaoVienAsync(int maGiaoVien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var dangDuocSuDung = await csdl.TeachingAssignments.AnyAsync(pc => pc.TeacherId == maGiaoVien)
                          || await csdl.ScheduleSlots.AnyAsync(buoi => buoi.TeacherId == maGiaoVien || buoi.SecondProctorId == maGiaoVien)
                          || await csdl.TeacherLessons.AnyAsync(tl => tl.TeacherId == maGiaoVien)
                          || await csdl.TeacherUnavailabilities.AnyAsync(tu => tu.TeacherId == maGiaoVien)
                          || await csdl.TeacherSubjects.AnyAsync(ts => ts.TeacherId == maGiaoVien);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa giáo viên đang được phân công giảng dạy hoặc gắn chuyên môn.");

        var taiKhoanLienKet = await csdl.Users.Where(u => u.TeacherId == maGiaoVien).ToListAsync();
        if (taiKhoanLienKet.Any(u => u.IsActive))
            return KetQuaXuLy.Loi("Không thể xóa giáo viên đang có tài khoản đăng nhập hoạt động. Vui lòng khóa tài khoản liên kết trước.");
        foreach (var tk in taiKhoanLienKet)
        {
            tk.TeacherId = null;
            tk.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        var giaoVienCanXoa = await csdl.Teachers.FindAsync(maGiaoVien);
        if (giaoVienCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy giáo viên.");

        csdl.Teachers.Remove(giaoVienCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa giáo viên.");
    }

    // ==================== 1.3 MÔN HỌC ====================

    public async Task<List<Subject>> LayDanhSachMonHocAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Subjects.Include(mon => mon.Department).OrderBy(mon => mon.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuMonHocAsync(Subject thongTinMonHoc)
    {
        if (string.IsNullOrWhiteSpace(thongTinMonHoc.Code) || string.IsNullOrWhiteSpace(thongTinMonHoc.Name))
            return KetQuaXuLy.Loi("Mã môn và tên môn học không được để trống.");
        if (thongTinMonHoc.Code.Trim().Length > 30 || (thongTinMonHoc.ShortCode ?? "").Trim().Length > 20 || thongTinMonHoc.Name.Trim().Length > 150)
            return KetQuaXuLy.Loi("Mã môn tối đa 30 ký tự, tên viết tắt tối đa 20 ký tự và tên môn tối đa 150 ký tự.");
        if (thongTinMonHoc.Credits <= 0 || thongTinMonHoc.DefaultTotalPeriods <= 0)
            return KetQuaXuLy.Loi("Số tín chỉ và tổng số tiết của môn học phải lớn hơn 0.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var maMonChuan = thongTinMonHoc.Code.Trim().ToUpperInvariant();
        if (await csdl.Subjects.AnyAsync(mon => mon.Code == maMonChuan && mon.Id != thongTinMonHoc.Id))
            return KetQuaXuLy.Loi($"Mã môn học '{maMonChuan}' đã tồn tại.");

        thongTinMonHoc.Code = maMonChuan;
        thongTinMonHoc.Department = null;
        if (thongTinMonHoc.Id == 0) csdl.Subjects.Add(thongTinMonHoc);
        else csdl.Subjects.Update(thongTinMonHoc);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu môn học.");
    }

    public async Task<KetQuaXuLy> XoaMonHocAsync(int maMonHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var dangDuocSuDung = await csdl.TeachingAssignments.AnyAsync(pc => pc.SubjectId == maMonHoc)
                          || await csdl.ScheduleSlots.AnyAsync(buoi => buoi.SubjectId == maMonHoc)
                          || await csdl.Lessons.AnyAsync(l => l.SubjectId == maMonHoc)
                          || await csdl.CurriculumItems.AnyAsync(ci => ci.SubjectId == maMonHoc)
                          || await csdl.MonChuongTrinhKhung.AnyAsync(ci => ci.SubjectId == maMonHoc)
                          || await csdl.TeacherSubjects.AnyAsync(ts => ts.SubjectId == maMonHoc)
                          || await csdl.Subjects.AnyAsync(s => s.PrerequisiteSubjectId == maMonHoc);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa môn học đang được sử dụng (phân công, TKB, bài học, CTĐT, chuyên môn GV hoặc môn tiên quyết).");

        var monCanXoa = await csdl.Subjects.FindAsync(maMonHoc);
        if (monCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy môn học.");

        csdl.Subjects.Remove(monCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa môn học.");
    }

    // ==================== 1.4 PHÒNG HỌC ====================

    public async Task<List<Room>> LayDanhSachPhongHocAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.Rooms.OrderBy(phong => phong.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuPhongHocAsync(Room thongTinPhong)
    {
        if (string.IsNullOrWhiteSpace(thongTinPhong.Code) || string.IsNullOrWhiteSpace(thongTinPhong.Name))
            return KetQuaXuLy.Loi("Mã phòng và tên phòng học không được để trống.");
        if (thongTinPhong.Code.Trim().Length > 30 || thongTinPhong.Name.Trim().Length > 150)
            return KetQuaXuLy.Loi("Mã phòng tối đa 30 ký tự và tên phòng tối đa 150 ký tự.");
        if (thongTinPhong.Capacity <= 0)
            return KetQuaXuLy.Loi("Sức chứa phòng học phải lớn hơn 0.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var maPhongChuan = thongTinPhong.Code.Trim().ToUpperInvariant();
        if (await csdl.Rooms.AnyAsync(phong => phong.Code == maPhongChuan && phong.Id != thongTinPhong.Id))
            return KetQuaXuLy.Loi($"Mã phòng '{maPhongChuan}' đã tồn tại.");

        thongTinPhong.Code = maPhongChuan;
        if (thongTinPhong.Id == 0) csdl.Rooms.Add(thongTinPhong);
        else csdl.Rooms.Update(thongTinPhong);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu phòng học.");
    }

    public async Task<KetQuaXuLy> XoaPhongHocAsync(int maPhong)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var dangDuocSuDung = await csdl.ScheduleSlots.AnyAsync(buoi => buoi.RoomId == maPhong)
                          || await csdl.MakeupProposals.AnyAsync(mp => mp.ProposedRoomId == maPhong)
                          || await csdl.RoomClosures.AnyAsync(rc => rc.RoomId == maPhong)
                          || await csdl.RoomBookingRequests.AnyAsync(rb => rb.RoomId == maPhong && rb.DeptStatus != ApprovalStepStatus.Rejected && rb.TrainingStatus != ApprovalStepStatus.Rejected)
                          || await csdl.ScheduleChangeRequests.AnyAsync(sc => sc.NewRoomId == maPhong && sc.SourceDeptStatus != ApprovalStepStatus.Rejected && sc.TargetDeptStatus != ApprovalStepStatus.Rejected && sc.TrainingDeptStatus != ApprovalStepStatus.Rejected);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa phòng học đã có lịch xếp, lịch khóa phòng hoặc phiếu mượn/đổi phòng đang hiệu lực.");

        var phongCanXoa = await csdl.Rooms.FindAsync(maPhong);
        if (phongCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy phòng học.");

        csdl.Rooms.Remove(phongCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa phòng học.");
    }
}
