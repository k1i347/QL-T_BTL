using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ quản lý dữ liệu đào tạo & ràng buộc (Chương trình đào tạo, Phân công + Sức chứa phòng, Lịch bận GV, Mốc nghỉ 52 tuần, Cấu hình khung giờ).
/// </summary>
public class DichVuDaoTaoVaRangBuoc
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;

    public DichVuDaoTaoVaRangBuoc(IDbContextFactory<UngDungDbContext> nhaMayDb)
    {
        _nhaMayDb = nhaMayDb;
    }

    // ==================== CHƯƠNG TRÌNH ĐÀO TẠO (CHUYÊN NGÀNH + KHÓA + PHIÊN BẢN) ====================

    public async Task<List<TrainingProgram>> LayDanhSachChuongTrinhAsync(int? maNamHoc = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var truyVan = csdl.TrainingPrograms
            .Include(ct => ct.AcademicTerm)
            .Include(ct => ct.Items).ThenInclude(hm => hm.Subject).ThenInclude(mon => mon!.Department)
            .AsQueryable();

        if (maNamHoc.HasValue)
            truyVan = truyVan.Where(ct => ct.AcademicTermId == maNamHoc.Value);

        return await truyVan
            .OrderBy(ct => ct.CohortName)
            .ThenBy(ct => ct.MajorCode)
            .ThenByDescending(ct => ct.IsActive)
            .ThenBy(ct => ct.Id)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuChuongTrinhMoiAsync(TrainingProgram chuongTrinh)
    {
        if (string.IsNullOrWhiteSpace(chuongTrinh.MajorCode) || string.IsNullOrWhiteSpace(chuongTrinh.MajorName))
            return KetQuaXuLy.Loi("Chuyên ngành không được để trống.");
        if (string.IsNullOrWhiteSpace(chuongTrinh.CohortName))
            return KetQuaXuLy.Loi("Khóa đào tạo không được để trống.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        if (chuongTrinh.AcademicTermId <= 0)
        {
            chuongTrinh.AcademicTermId = await csdl.AcademicTerms.AsNoTracking()
                .OrderByDescending(t => t.IsCurrent)
                .Select(t => t.Id)
                .FirstOrDefaultAsync();
        }
        if (chuongTrinh.AcademicTermId <= 0)
            return KetQuaXuLy.Loi("Chưa có năm học áp dụng trong hệ thống.");

        chuongTrinh.MajorCode = chuongTrinh.MajorCode.Trim().ToUpperInvariant();
        chuongTrinh.CohortName = chuongTrinh.CohortName.Trim().ToUpperInvariant();
        chuongTrinh.MajorName = chuongTrinh.MajorName.Trim();
        chuongTrinh.VersionName = string.IsNullOrWhiteSpace(chuongTrinh.VersionName)
            ? "Phiên bản 1 – Đang áp dụng"
            : chuongTrinh.VersionName.Trim();
        chuongTrinh.Code = string.IsNullOrWhiteSpace(chuongTrinh.Code)
            ? $"CTĐT {chuongTrinh.CohortName} – {chuongTrinh.MajorCode}"
            : chuongTrinh.Code.Trim();

        chuongTrinh.AcademicTerm = null;
        chuongTrinh.Items = new List<CurriculumItem>();

        if (chuongTrinh.Id == 0)
        {
            chuongTrinh.IsLocked = false;
            chuongTrinh.LockedAt = null;
            chuongTrinh.LockedBy = null;
            csdl.TrainingPrograms.Add(chuongTrinh);
        }
        else
        {
            var existing = await csdl.TrainingPrograms.FindAsync(chuongTrinh.Id);
            if (existing is null) return KetQuaXuLy.Loi("Không tìm thấy chương trình đào tạo.");
            if (existing.IsLocked) return KetQuaXuLy.Loi("Chương trình đào tạo đã chốt khóa.");
            if (existing.AcademicTermId != chuongTrinh.AcademicTermId)
                return KetQuaXuLy.Loi("Không được chuyển chương trình đào tạo sang năm học khác.");
            chuongTrinh.IsLocked = existing.IsLocked;
            chuongTrinh.LockedAt = existing.LockedAt;
            chuongTrinh.LockedBy = existing.LockedBy;
            csdl.Entry(existing).CurrentValues.SetValues(chuongTrinh);
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã lưu chương trình đào tạo '{chuongTrinh.Code}'.");
    }

    public async Task<KetQuaXuLy> XoaChuongTrinhAsync(int maChuongTrinh)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var chuongTrinh = await csdl.TrainingPrograms.FindAsync(maChuongTrinh);
        if (chuongTrinh is null) return KetQuaXuLy.Loi("Không tìm thấy chương trình đào tạo.");
        if (chuongTrinh.IsLocked) return KetQuaXuLy.Loi("Chương trình đào tạo đã chốt khóa.");
        if (await csdl.CurriculumItems.AnyAsync(ci => ci.TrainingProgramId == maChuongTrinh))
            return KetQuaXuLy.Loi("Không thể xóa chương trình đào tạo đang còn môn học bên trong. Vui lòng xóa các môn học trước.");

        csdl.TrainingPrograms.Remove(chuongTrinh);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa chương trình đào tạo.");
    }

    public async Task<List<CurriculumItem>> LayChuongTrinhDaoTaoAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.CurriculumItems
            .Include(hangMuc => hangMuc.TrainingProgram)
            .Include(hangMuc => hangMuc.ClassGroup)
            .Include(hangMuc => hangMuc.Subject).ThenInclude(mon => mon!.Department)
            .Where(hangMuc => hangMuc.AcademicTermId == maNamHoc)
            .OrderBy(hangMuc => hangMuc.Semester)
            .ThenBy(hangMuc => hangMuc.SortOrder)
            .ThenBy(hangMuc => hangMuc.Id)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuChuongTrinhDaoTaoAsync(CurriculumItem hangMucDaoTao)
    {
        if (hangMucDaoTao.PeriodsPerWeek <= 0 || hangMucDaoTao.PlannedTotalPeriods <= 0 || hangMucDaoTao.Credits <= 0)
            return KetQuaXuLy.Loi("Số tín chỉ, tổng số tiết và tiết/tuần phải lớn hơn 0.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        if (hangMucDaoTao.Semester is not ("HK1" or "HK2" or "Cả năm" or "CaNam"))
            return KetQuaXuLy.Loi("Chọn HK1, HK2 hoặc Cả năm.");
        if (hangMucDaoTao.Id != 0)
        {
            var original = await csdl.CurriculumItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == hangMucDaoTao.Id);
            if (original is null) return KetQuaXuLy.Loi("Không tìm thấy học phần.");
            if (original.TrainingProgramId.HasValue && await csdl.TrainingPrograms.AnyAsync(x => x.Id == original.TrainingProgramId && x.IsLocked))
                return KetQuaXuLy.Loi("Học phần gốc thuộc chương trình đã chốt.");
            if (original.Semester != hangMucDaoTao.Semester)
            {
                var last = await csdl.CurriculumItems.Where(x => x.TrainingProgramId == original.TrainingProgramId &&
                    x.AcademicTermId == original.AcademicTermId && x.Semester == hangMucDaoTao.Semester)
                    .MaxAsync(x => (int?)x.SortOrder);
                hangMucDaoTao.SortOrder = (last ?? 0) + 1;
            }
            else hangMucDaoTao.SortOrder = original.SortOrder;
            if (original.AcademicTermId != hangMucDaoTao.AcademicTermId)
                return KetQuaXuLy.Loi("Không được chuyển học phần sang năm học khác.");
        }
        if (hangMucDaoTao.TrainingProgramId.HasValue)
        {
            var ctKhoa = await csdl.TrainingPrograms.AsNoTracking().FirstOrDefaultAsync(ct => ct.Id == hangMucDaoTao.TrainingProgramId.Value);
            if (ctKhoa is null || ctKhoa.AcademicTermId != hangMucDaoTao.AcademicTermId)
                return KetQuaXuLy.Loi("Chương trình không tồn tại hoặc không thuộc năm học.");
            if (ctKhoa.IsLocked)
                return KetQuaXuLy.Loi($"Chương trình đào tạo '{ctKhoa.Code}' đã được chốt khóa. Vui lòng mở chốt trước khi chỉnh sửa.");

            var biTrungMon = await csdl.CurriculumItems.AnyAsync(hm =>
                hm.TrainingProgramId == hangMucDaoTao.TrainingProgramId &&
                hm.SubjectId == hangMucDaoTao.SubjectId &&
                hm.Id != hangMucDaoTao.Id);
            if (biTrungMon)
                return KetQuaXuLy.Loi("Môn học này đã có trong chương trình đào tạo đang chọn.");
            if (!await csdl.MonChuongTrinhKhung.AnyAsync(r => r.MajorCode == ctKhoa.MajorCode &&
                r.CohortName == ctKhoa.CohortName && r.SubjectId == hangMucDaoTao.SubjectId))
            {
                if (hangMucDaoTao.PeriodsPerWeek > 48)
                    return KetQuaXuLy.Loi("Số tiết mỗi tuần không được vượt quá 48.");
                csdl.MonChuongTrinhKhung.Add(new MonChuongTrinhKhung {
                    MajorCode = ctKhoa.MajorCode, CohortName = ctKhoa.CohortName, SubjectId = hangMucDaoTao.SubjectId,
                    TotalPeriods = hangMucDaoTao.PlannedTotalPeriods, PeriodsPerWeek = hangMucDaoTao.PeriodsPerWeek,
                    RoomType = hangMucDaoTao.RoomType, SemesterNumber = hangMucDaoTao.Semester == "HK2" ? 2 : 1
                });
            }
        }

        hangMucDaoTao.TrainingProgram = null;
        hangMucDaoTao.ClassGroup = null;
        hangMucDaoTao.Subject = null;
        hangMucDaoTao.AcademicTerm = null;

        if (hangMucDaoTao.Id == 0) csdl.CurriculumItems.Add(hangMucDaoTao);
        else csdl.CurriculumItems.Update(hangMucDaoTao);

        await csdl.SaveChangesAsync();

        // Đồng bộ lại các phân công của những lớp đang áp dụng chương trình đào tạo này
        if (hangMucDaoTao.TrainingProgramId.HasValue)
        {
            var chuongTrinh = await csdl.TrainingPrograms.FindAsync(hangMucDaoTao.TrainingProgramId.Value);
            if (chuongTrinh is not null && chuongTrinh.IsActive)
            {
                var cacMaLopApDung = await csdl.ClassGroups
                    .Where(lop => lop.MajorCode == chuongTrinh.MajorCode && lop.CohortName == chuongTrinh.CohortName)
                    .Select(lop => lop.Id)
                    .ToListAsync();

                var cacPhanCongLienQuan = await csdl.TeachingAssignments
                    .Where(pc => pc.AcademicTermId == hangMucDaoTao.AcademicTermId &&
                                 pc.SubjectId == hangMucDaoTao.SubjectId &&
                                 cacMaLopApDung.Contains(pc.ClassGroupId))
                    .ToListAsync();

                foreach (var phanCong in cacPhanCongLienQuan)
                {
                    if (phanCong.IsYearPlanLocked || await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, phanCong.AcademicTermId, phanCong.ClassGroupId))
                        return KetQuaXuLy.Loi("Phân công liên quan đã khóa. Hãy mở khóa trước khi sửa CTK.");
                    if ((phanCong.Semester != hangMucDaoTao.Semester || phanCong.TotalPeriods != hangMucDaoTao.PlannedTotalPeriods ||
                        phanCong.RequiredRoomType != hangMucDaoTao.RoomType || phanCong.PeriodsPerWeek != hangMucDaoTao.PeriodsPerWeek) &&
                        await csdl.ScheduleSlots.AnyAsync(s => s.TimetableVersion!.AcademicTermId == phanCong.AcademicTermId &&
                            s.TimetableVersion.Status != TimetableStatus.Archived && s.ClassGroupId == phanCong.ClassGroupId && s.SubjectId == phanCong.SubjectId))
                        return KetQuaXuLy.Loi("Học phần đã có lịch. Kiểm tra lịch trước khi đổi học kỳ hoặc thời lượng.");
                    if (phanCong.Semester != hangMucDaoTao.Semester)
                        phanCong.PreferredPhase = hangMucDaoTao.Semester == "HK2" ? 5 : 1;
                    phanCong.Semester = hangMucDaoTao.Semester;
                    phanCong.TotalPeriods = hangMucDaoTao.PlannedTotalPeriods;
                    phanCong.PeriodsPerWeek = hangMucDaoTao.PeriodsPerWeek;
                    phanCong.RequiredRoomType = hangMucDaoTao.RoomType;
                }
                if (cacPhanCongLienQuan.Count > 0)
                    await csdl.SaveChangesAsync();
            }
        }

        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã lưu môn học trong chương trình đào tạo.");
    }

    public async Task<KetQuaXuLy> XoaChuongTrinhDaoTaoAsync(int maHangMuc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var hangMucCanXoa = await csdl.CurriculumItems.FindAsync(maHangMuc);
        if (hangMucCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy dữ liệu.");

        if (hangMucCanXoa.TrainingProgramId.HasValue)
        {
            var ctKhoa = await csdl.TrainingPrograms.AsNoTracking().FirstOrDefaultAsync(ct => ct.Id == hangMucCanXoa.TrainingProgramId.Value);
            if (ctKhoa is not null && ctKhoa.IsLocked)
                return KetQuaXuLy.Loi($"Chương trình đào tạo '{ctKhoa.Code}' đã được chốt khóa. Vui lòng mở chốt trước khi xóa môn.");
            if (ctKhoa is not null)
            {
                var cacMaLopApDung = await csdl.ClassGroups
                    .Where(lop => lop.MajorCode == ctKhoa.MajorCode && lop.CohortName == ctKhoa.CohortName)
                    .Select(lop => lop.Id)
                    .ToListAsync();
                var cacPhanCongLienQuan = await csdl.TeachingAssignments
                    .Where(pc => pc.AcademicTermId == hangMucCanXoa.AcademicTermId &&
                                 pc.SubjectId == hangMucCanXoa.SubjectId &&
                                 cacMaLopApDung.Contains(pc.ClassGroupId))
                    .ToListAsync();
                foreach (var pc in cacPhanCongLienQuan)
                {
                    if (pc.IsYearPlanLocked || await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, pc.AcademicTermId, pc.ClassGroupId))
                        return KetQuaXuLy.Loi("Phân công liên quan đã khóa. Hãy mở khóa trước khi xóa môn khỏi CTK.");
                }
            }
        }

        csdl.CurriculumItems.Remove(hangMucCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa môn học khỏi chương trình đào tạo.");
    }

    // ==================== 2.2, 2.6 PHÂN CÔNG GIẢNG DẠY & SỨC CHỨA PHÒNG ====================

    public async Task<List<TeachingAssignment>> LayDanhSachPhanCongAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.TeachingAssignments
            .Include(phanCong => phanCong.ClassGroup)
            .Include(phanCong => phanCong.Subject).ThenInclude(mon => mon!.Department)
            .Include(phanCong => phanCong.Teacher).ThenInclude(gv => gv!.Department)
            .Where(phanCong => phanCong.AcademicTermId == maNamHoc)
            .OrderBy(phanCong => phanCong.ClassGroup!.Code)
            .ThenBy(phanCong => phanCong.PreferredPhase)
            .ThenBy(phanCong => phanCong.Subject!.Code)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuPhanCongAsync(TeachingAssignment phanCong)
    {
        if (phanCong.TotalPeriods <= 0 || phanCong.PeriodsPerWeek <= 0 || phanCong.SessionLength <= 0 || phanCong.SessionLength > 4)
            return KetQuaXuLy.Loi("Tổng số tiết, tiết/tuần và tiết/ca (1–4) phải hợp lệ.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var original = phanCong.Id == 0 ? null : await csdl.TeachingAssignments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == phanCong.Id);
        if (phanCong.Id != 0 && original is null) return KetQuaXuLy.Loi("Không tìm thấy phân công.");
        if (original is not null && (original.AcademicTermId != phanCong.AcademicTermId ||
            original.IsYearPlanLocked || await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, original.AcademicTermId, original.ClassGroupId)))
            return KetQuaXuLy.Loi("Phân công đã khóa hoặc không được chuyển sang năm học khác.");
        if (await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, phanCong.AcademicTermId, phanCong.ClassGroupId))
            return KetQuaXuLy.Loi("Phân công của lớp đã khóa.");
        var biTrungPhanCong = await csdl.TeachingAssignments.AnyAsync(pc =>
            pc.AcademicTermId == phanCong.AcademicTermId &&
            pc.ClassGroupId == phanCong.ClassGroupId &&
            pc.SubjectId == phanCong.SubjectId &&
            pc.Id != phanCong.Id);
        if (biTrungPhanCong)
            return KetQuaXuLy.Loi("Lớp này đã được phân công môn học tương ứng trong năm học.");

        var lopHoc = await csdl.ClassGroups.FindAsync(phanCong.ClassGroupId);
        var monHoc = await csdl.Subjects.FindAsync(phanCong.SubjectId);

        if (phanCong.RequiredRoomCapacity <= 0 && lopHoc is not null)
            phanCong.RequiredRoomCapacity = lopHoc.StudentCount;

        if (phanCong.Id == 0)
        {
            if (monHoc is not null && !Enum.IsDefined(phanCong.RequiredRoomType))
                phanCong.RequiredRoomType = monHoc.DefaultRoomType;
            phanCong.ClassGroup = null;
            phanCong.Subject = null;
            phanCong.Teacher = null;
            phanCong.AcademicTerm = null;
            csdl.TeachingAssignments.Add(phanCong);
        }
        else
        {
            var existing = await csdl.TeachingAssignments.FindAsync(phanCong.Id);
            if (existing is null) return KetQuaXuLy.Loi("Không tìm thấy phân công.");
            existing.ClassGroupId = phanCong.ClassGroupId;
            existing.SubjectId = phanCong.SubjectId;
            existing.TeacherId = phanCong.TeacherId;
            existing.PeriodsPerWeek = phanCong.PeriodsPerWeek;
            existing.TotalPeriods = phanCong.TotalPeriods;
            existing.SessionLength = phanCong.SessionLength;
            existing.PreferredPhase = phanCong.PreferredPhase;
            existing.RequiredRoomCapacity = phanCong.RequiredRoomCapacity;
            if (Enum.IsDefined(phanCong.RequiredRoomType))
                existing.RequiredRoomType = phanCong.RequiredRoomType;
            if (!string.IsNullOrWhiteSpace(phanCong.Semester))
                existing.Semester = phanCong.Semester;
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu phân công giảng dạy.");
    }

    public async Task<KetQuaXuLy> XoaPhanCongAsync(int maPhanCong)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var daCoTrongLich = await csdl.ScheduleSlots.AnyAsync(buoi => buoi.TeachingAssignmentId == maPhanCong);
        if (daCoTrongLich) return KetQuaXuLy.Loi("Không thể xóa phân công đã có trong thời khóa biểu.");

        var phanCongCanXoa = await csdl.TeachingAssignments.FindAsync(maPhanCong);
        if (phanCongCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy phân công.");
        if (phanCongCanXoa.IsYearPlanLocked || await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, phanCongCanXoa.AcademicTermId, phanCongCanXoa.ClassGroupId))
            return KetQuaXuLy.Loi("Phân công đã khóa.");

        csdl.TeachingAssignments.Remove(phanCongCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa phân công giảng dạy.");
    }

    // ==================== 2.5 LỊCH BẬN GIÁO VIÊN ====================

    public async Task<List<TeacherUnavailability>> LayLichBanGiaoVienAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var list = await csdl.TeacherUnavailabilities
            .Include(lichBan => lichBan.Teacher)
            .Where(lichBan => lichBan.AcademicTermId == maNamHoc)
            .OrderBy(lichBan => lichBan.Teacher!.FullName)
            .ThenBy(lichBan => lichBan.DayOfWeek)
            .ThenBy(lichBan => lichBan.StartPeriod)
            .ToListAsync();

        // gv8: Phân biệt phiếu "Chờ duyệt" với phiếu "Đã hủy duyệt" qua AuditLog mới nhất (không đổi schema DB).
        var unapprovedIds = list.Where(x => !x.IsApproved).Select(x => x.Id).ToList();
        if (unapprovedIds.Count > 0)
        {
            var logs = await csdl.ScheduleAuditLogs.AsNoTracking()
                .Where(l => l.EntityType == nameof(TeacherUnavailability) &&
                            unapprovedIds.Contains(l.EntityId) &&
                            (l.ActionType == "RejectTeacherLeave" || l.ActionType == "ApproveTeacherLeave"))
                .OrderByDescending(l => l.Timestamp).ThenByDescending(l => l.Id)
                .ToListAsync();
            foreach (var lb in list.Where(x => !x.IsApproved))
            {
                var latest = logs.FirstOrDefault(l => l.EntityId == lb.Id);
                if (latest is { ActionType: "RejectTeacherLeave" })
                {
                    lb.DaBiHuyDuyet = true;
                    lb.LyDoHuyDuyet = latest.Reason;
                    lb.NguoiHuyDuyet = string.IsNullOrWhiteSpace(latest.ApprovedByName) ? latest.PerformedByName : latest.ApprovedByName;
                    lb.ThoiGianHuyDuyet = latest.Timestamp;
                }
            }
        }
        return list;
    }

    public async Task<int?> LayMaGiaoVienCuaLichBanAsync(int maLichBan)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.TeacherUnavailabilities.AsNoTracking()
            .Where(x => x.Id == maLichBan)
            .Select(x => (int?)x.TeacherId)
            .FirstOrDefaultAsync();
    }

    public async Task<KetQuaXuLy> LuuLichBanGiaoVienAsync(TeacherUnavailability lichBan)
    {
        if (!lichBan.SpecificDate.HasValue)
            return KetQuaXuLy.Loi("Vui lòng chọn ngày bận cụ thể.");
        if (string.IsNullOrWhiteSpace(lichBan.Reason))
            return KetQuaXuLy.Loi("Vui lòng nhập lý do báo bận.");
        if (lichBan.StartPeriod > lichBan.EndPeriod || lichBan.StartPeriod < 1)
            return KetQuaXuLy.Loi("Tiết bắt đầu phải nhỏ hơn hoặc bằng tiết kết thúc.");

        lichBan.SpecificDate = lichBan.SpecificDate.Value.Date;
        lichBan.Reason = lichBan.Reason.Trim();

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var term = lichBan.AcademicTermId > 0
            ? await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == lichBan.AcademicTermId)
            : null;
        if (term is null)
        {
            term = await csdl.AcademicTerms.AsNoTracking()
                .OrderByDescending(t => t.IsCurrent)
                .FirstOrDefaultAsync();
            if (term is not null)
                lichBan.AcademicTermId = term.Id;
        }

        var cfg = lichBan.AcademicTermId > 0
            ? await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == lichBan.AcademicTermId)
            : null;
        int maxPeriods = Math.Max(1, (cfg?.MorningPeriods ?? 4) + (cfg?.AfternoonPeriods ?? 4));
        if (lichBan.EndPeriod > maxPeriods)
            return KetQuaXuLy.Loi($"Tiết kết thúc không được vượt quá {maxPeriods}.");

        if (term is not null)
        {
            var ngayBatDau = term.StartDate.Date;
            var ngayKetThucTheoTuan = ngayBatDau.AddDays(Math.Max(1, term.TotalWeeks) * 7 - 1);
            var ngayKetThuc = term.EndDate.Date > ngayKetThucTheoTuan ? term.EndDate.Date : ngayKetThucTheoTuan;
            if (lichBan.SpecificDate.Value < ngayBatDau || lichBan.SpecificDate.Value > ngayKetThuc)
                return KetQuaXuLy.Loi($"Ngày bận phải nằm trong năm học {term.AcademicYear} ({ngayBatDau:dd/MM/yyyy} – {ngayKetThuc:dd/MM/yyyy}).");
        }

        var dw = lichBan.SpecificDate.Value.DayOfWeek;
        lichBan.DayOfWeek = dw == System.DayOfWeek.Sunday ? 8 : (int)dw + 1;

        bool biDatLaiChoDuyet = false;
        if (lichBan.Id > 0)
        {
            var banCu = await csdl.TeacherUnavailabilities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == lichBan.Id);
            if (banCu is not null && banCu.IsApproved)
            {
                bool thayDoiQuanTrong = banCu.SpecificDate?.Date != lichBan.SpecificDate.Value.Date
                    || banCu.DayOfWeek != lichBan.DayOfWeek
                    || banCu.StartPeriod != lichBan.StartPeriod
                    || banCu.EndPeriod != lichBan.EndPeriod
                    || !string.Equals(banCu.Reason.Trim(), lichBan.Reason.Trim(), StringComparison.Ordinal);
                if (thayDoiQuanTrong)
                {
                    lichBan.IsApproved = false;
                    biDatLaiChoDuyet = true;
                }
            }
        }

        lichBan.Teacher = null;
        lichBan.AcademicTerm = null;

        if (lichBan.Id == 0) csdl.TeacherUnavailabilities.Add(lichBan);
        else csdl.TeacherUnavailabilities.Update(lichBan);

        if (!lichBan.IsApproved)
        {
            var giaoVien = await csdl.Teachers.AsNoTracking().FirstOrDefaultAsync(g => g.Id == lichBan.TeacherId);
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = biDatLaiChoDuyet ? "Lịch nghỉ / bận GV đã sửa và cần duyệt lại" : "Có đăng ký lịch nghỉ / bận GV chờ duyệt",
                Message = $"Giảng viên {giaoVien?.FullName ?? $"GV#{lichBan.TeacherId}"} đăng ký bận ngày {lichBan.SpecificDate.Value:dd/MM/yyyy} (tiết {lichBan.StartPeriod}–{lichBan.EndPeriod}): {lichBan.Reason}.",
                TargetRole = UserRole.LanhDao,
                CreatedAt = DateTime.UtcNow
            });
            if (biDatLaiChoDuyet)
            {
                csdl.SystemNotifications.Add(new SystemNotification
                {
                    Title = "Lịch bận GV đã duyệt bị chỉnh sửa — cần xử lý lại",
                    Message = $"Giảng viên {giaoVien?.FullName ?? $"GV#{lichBan.TeacherId}"} đã thay đổi lịch bận ngày {lichBan.SpecificDate.Value:dd/MM/yyyy} (tiết {lichBan.StartPeriod}–{lichBan.EndPeriod}). Trạng thái đã tự động chuyển về Chờ duyệt.",
                    TargetRole = UserRole.Admin,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(biDatLaiChoDuyet
            ? $"Đã cập nhật lịch bận ngày {lichBan.SpecificDate.Value:dd/MM/yyyy} và đặt lại trạng thái Chờ duyệt."
            : $"Đã lưu lịch bận giáo viên ngày {lichBan.SpecificDate.Value:dd/MM/yyyy}.");
    }

    public record GoiYThayTheLichBan(int TeacherId, string TeacherCode, string TeacherName);
    public record GoiYHocBuLichBan(int WeekNumber, int DayOfWeek, int StartPeriod, int RoomId, string RoomCode, string Label);
    public record BuoiAnhHuongLichBanDto(
        int SlotId,
        int Revision,
        int ClassGroupId,
        string ClassCode,
        int SubjectId,
        string SubjectName,
        int WeekNumber,
        int DayOfWeek,
        int StartPeriod,
        int PeriodCount,
        int RoomId,
        string RoomCode,
        List<GoiYThayTheLichBan> DanhSachGvThayThe,
        List<GoiYHocBuLichBan> DanhSachLichBuGoiY,
        string VaiTroPhuTrach = "Giảng viên",
        bool IsExam = false);

    public async Task<List<BuoiAnhHuongLichBanDto>> QuetBuoiAnhHuongLichBanAsync(int maLichBan)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var lb = await csdl.TeacherUnavailabilities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == maLichBan);
        if (lb is null) return new();

        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == lb.AcademicTermId);
        if (term is null) return new();

        var banCongBo = await csdl.TimetableVersions.AsNoTracking()
            .Include(v => v.Slots).ThenInclude(s => s.ClassGroup)
            .Include(v => v.Slots).ThenInclude(s => s.Subject)
            .Include(v => v.Slots).ThenInclude(s => s.Room)
            .FirstOrDefaultAsync(v => v.AcademicTermId == lb.AcademicTermId && v.Status == TimetableStatus.Published);
        if (banCongBo is null) return new();

        var buoiHieuLuc = banCongBo.Slots.Where(s => s.Status != SlotStatus.CancelledByEvent).ToList();
        var anhHuong = buoiHieuLuc
            .Where(s => BoKiemTraXungDotLich.BuoiThuocGiaoVien(s, lb.TeacherId) &&
                        BoKiemTraXungDotLich.KhopLichBan(lb, term, s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount))
            .OrderBy(s => s.WeekNumber).ThenBy(s => s.DayOfWeek).ThenBy(s => s.StartPeriod)
            .ToList();
        if (anhHuong.Count == 0) return new();

        var cauHinh = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == lb.AcademicTermId)
                      ?? new ScheduleConfig { AcademicTermId = lb.AcademicTermId };
        var teachers = await csdl.Teachers.AsNoTracking().ToListAsync();
        var rooms = await csdl.Rooms.AsNoTracking().Where(r => r.IsAvailable).ToListAsync();
        var teacherSubjects = await csdl.TeacherSubjects.AsNoTracking().ToListAsync();
        var allBusy = await csdl.TeacherUnavailabilities.AsNoTracking()
            .Where(x => x.AcademicTermId == lb.AcademicTermId && x.IsApproved)
            .ToListAsync();
        var holidays = await csdl.AnnualCalendarEvents.AsNoTracking()
            .Where(x => x.AcademicTermId == lb.AcademicTermId && x.BlocksClasses && x.IsApproved)
            .ToListAsync();
        var closures = await csdl.RoomClosures.AsNoTracking()
            .Where(x => x.AcademicTermId == lb.AcademicTermId)
            .ToListAsync();
        var regularDays = TachDanhSachThu(cauHinh.AllowedRegularDays);
        if (cauHinh.AllowSaturdayMakeup && !regularDays.Contains(7)) regularDays.Add(7);
        if (cauHinh.AllowSunday && !regularDays.Contains(8)) regularDays.Add(8);

        var ketQua = new List<BuoiAnhHuongLichBanDto>();
        foreach (var s in anhHuong)
        {
            // 1. Tìm GV đủ chuyên môn rảnh tại đúng khung giờ đó
            var qualifiedIds = teacherSubjects.Where(ts => ts.SubjectId == s.SubjectId).Select(ts => ts.TeacherId).ToHashSet();
            if (qualifiedIds.Count == 0 && s.Subject is not null)
                qualifiedIds = teachers.Where(t => t.DepartmentId == s.Subject.DepartmentId).Select(t => t.Id).ToHashSet();

            var gvThayThe = teachers
                .Where(t => t.Id != s.TeacherId && t.Id != s.SecondProctorId && (s.IsExam || qualifiedIds.Contains(t.Id)))
                .Where(t => !buoiHieuLuc.Any(o =>
                    BoKiemTraXungDotLich.BuoiThuocGiaoVien(o, t.Id) && o.WeekNumber == s.WeekNumber && o.DayOfWeek == s.DayOfWeek &&
                    BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(o.StartPeriod, o.PeriodCount, s.StartPeriod, s.PeriodCount)))
                .Where(t => !allBusy.Any(b => b.TeacherId == t.Id &&
                    BoKiemTraXungDotLich.KhopLichBan(b, term, s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount)))
                .Select(t => new GoiYThayTheLichBan(t.Id, t.Code, t.FullName))
                .ToList();

            // 2. Tìm tối đa 3 khung lịch bù tương lai hợp lệ
            var goiYBu = new List<GoiYHocBuLichBan>();
            int maxWeek = Math.Max(1, term.TotalWeeks);
            int minCapacity = s.ClassGroup?.StudentCount ?? 45;
            var requiredRoomType = s.Subject?.DefaultRoomType ?? RoomType.LyThuyet;
            var matchingRooms = rooms
                .Where(r => r.Capacity >= minCapacity && KiemTraLoaiPhongPhuHop(requiredRoomType, r.RoomType))
                .OrderBy(r => r.Id == s.RoomId ? 0 : 1).ThenBy(r => r.Capacity)
                .ToList();

            for (int w = s.WeekNumber; w <= Math.Min(maxWeek, s.WeekNumber + 2) && goiYBu.Count < 3; w++)
            {
                foreach (var d in regularDays)
                {
                    if (goiYBu.Count >= 3) break;
                    if (w == s.WeekNumber && d <= s.DayOfWeek) continue;
                    var date = term.StartDate.Date.AddDays((w - 1) * 7 + (d - 2));
                    if (holidays.Any(h => date >= h.StartDate.Date && date <= h.EndDate.Date)) continue;

                    for (int p = 1; p + s.PeriodCount - 1 <= cauHinh.MorningPeriods + cauHinh.AfternoonPeriods && goiYBu.Count < 3; p++)
                    {
                        if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(p, s.PeriodCount, cauHinh.MorningPeriods, cauHinh.AfternoonPeriods)) continue;
                        if (buoiHieuLuc.Any(o => o.WeekNumber == w && o.DayOfWeek == d &&
                            (o.ClassGroupId == s.ClassGroupId ||
                             BoKiemTraXungDotLich.BuoiThuocGiaoVien(o, s.TeacherId) ||
                             (s.IsExam && s.SecondProctorId.HasValue && BoKiemTraXungDotLich.BuoiThuocGiaoVien(o, s.SecondProctorId.Value))) &&
                            BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(o.StartPeriod, o.PeriodCount, p, s.PeriodCount)))
                            continue;
                        if (allBusy.Any(b => (b.TeacherId == s.TeacherId || (s.IsExam && b.TeacherId == s.SecondProctorId)) &&
                            BoKiemTraXungDotLich.KhopLichBan(b, term, w, d, p, s.PeriodCount)))
                            continue;

                        var freeRoom = matchingRooms.FirstOrDefault(r =>
                            !closures.Any(c => c.RoomId == r.Id && c.FromDate <= date && c.ToDate >= date && c.FromPeriod < p + s.PeriodCount && c.ToPeriod >= p) &&
                            !buoiHieuLuc.Any(o => o.RoomId == r.Id && o.WeekNumber == w && o.DayOfWeek == d &&
                                BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(o.StartPeriod, o.PeriodCount, p, s.PeriodCount)));
                        if (freeRoom is not null)
                        {
                            goiYBu.Add(new GoiYHocBuLichBan(w, d, p, freeRoom.Id, freeRoom.Code,
                                $"Tuần {w}, {HienThiNhanTiengViet.LayTenThu(d)}, {CauHinhKhungGio.LayNhanKhoangTiet(p, s.PeriodCount)}, phòng {freeRoom.Code}"));
                        }
                    }
                }
            }

            ketQua.Add(new BuoiAnhHuongLichBanDto(
                s.Id, s.Revision, s.ClassGroupId, s.ClassGroup?.Code ?? "", s.SubjectId, s.Subject?.Name ?? "",
                s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount, s.RoomId, s.Room?.Code ?? "",
                gvThayThe, goiYBu,
                BoKiemTraXungDotLich.LayVaiTroTrongBuoi(s, lb.TeacherId), s.IsExam));
        }

        return ketQua;
    }

    public async Task<List<TeacherSubject>> LayChuyenMonGiaoVienAsync(int? teacherId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var q = csdl.TeacherSubjects.AsNoTracking()
            .Include(x => x.Teacher)
            .Include(x => x.Subject)
            .AsQueryable();
        if (teacherId.HasValue) q = q.Where(x => x.TeacherId == teacherId.Value);
        return await q.OrderBy(x => x.Teacher!.Code).ThenBy(x => x.Subject!.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuChuyenMonGiaoVienAsync(int teacherId, int subjectId, bool isPrimary = true)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var existing = await csdl.TeacherSubjects.FirstOrDefaultAsync(x => x.TeacherId == teacherId && x.SubjectId == subjectId);
        if (existing is null)
            csdl.TeacherSubjects.Add(new TeacherSubject { TeacherId = teacherId, SubjectId = subjectId, IsPrimary = isPrimary });
        else
            existing.IsPrimary = isPrimary;
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật chuyên môn giảng dạy.");
    }

    public async Task<KetQuaXuLy> XoaChuyenMonGiaoVienAsync(int id)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var deleted = await csdl.TeacherSubjects.Where(x => x.Id == id).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã xóa phân quyền chuyên môn.") : KetQuaXuLy.Loi("Không tìm thấy bản ghi.");
    }

    public async Task<List<StudyPhase>> LayDanhSachDotHocAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.StudyPhases.AsNoTracking()
            .Where(x => x.AcademicTermId == maNamHoc)
            .OrderBy(x => x.StartWeek).ThenBy(x => x.PhaseNumber)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuDotHocAsync(StudyPhase dotHoc)
    {
        if (dotHoc.PhaseNumber <= 0)
            return KetQuaXuLy.Loi("Số thứ tự đợt học phải lớn hơn 0.");
        if (string.IsNullOrWhiteSpace(dotHoc.Name))
            return KetQuaXuLy.Loi("Tên đợt học không được để trống.");
        if (dotHoc.StartWeek < 1 || dotHoc.EndWeek < dotHoc.StartWeek)
            return KetQuaXuLy.Loi("Tuần bắt đầu và tuần kết thúc không hợp lệ.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == dotHoc.AcademicTermId);
        if (term is not null && dotHoc.EndWeek > term.TotalWeeks)
            return KetQuaXuLy.Loi($"Tuần kết thúc không được vượt quá {term.TotalWeeks} tuần của năm học.");
        if (await csdl.StudyPhases.AnyAsync(p => p.AcademicTermId == dotHoc.AcademicTermId && p.PhaseNumber == dotHoc.PhaseNumber && p.Id != dotHoc.Id))
            return KetQuaXuLy.Loi($"Đợt số {dotHoc.PhaseNumber} đã tồn tại trong năm học này.");

        dotHoc.AcademicTerm = null;
        dotHoc.Name = dotHoc.Name.Trim();
        dotHoc.ScopeNote = string.IsNullOrWhiteSpace(dotHoc.ScopeNote) ? "Toàn trường" : dotHoc.ScopeNote.Trim();
        if (dotHoc.Id == 0) csdl.StudyPhases.Add(dotHoc);
        else csdl.StudyPhases.Update(dotHoc);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu cấu hình đợt học.");
    }

    public async Task<KetQuaXuLy> XoaDotHocAsync(int id)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var deleted = await csdl.StudyPhases.Where(x => x.Id == id).ExecuteDeleteAsync();
        return deleted > 0 ? KetQuaXuLy.Ok("Đã xóa đợt học.") : KetQuaXuLy.Loi("Không tìm thấy đợt học.");
    }

    public async Task<KetQuaXuLy> DuyetLichBanGiaoVienAsync(int maLichBan, bool daDuyet = true, int? maNguoiDuyet = null, string? ghiChu = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        AppUser? nguoiDuyet = null;
        if (maNguoiDuyet.HasValue)
        {
            nguoiDuyet = await csdl.Users.FindAsync(maNguoiDuyet.Value);
            if (nguoiDuyet is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiDuyet.Role))
                return KetQuaXuLy.Loi("Chỉ Lãnh đạo Phòng QLĐT hoặc Quản trị viên mới có quyền phê duyệt lịch nghỉ/bận giảng viên.");
        }

        var lb = await csdl.TeacherUnavailabilities.Include(x => x.Teacher).FirstOrDefaultAsync(x => x.Id == maLichBan);
        if (lb is null) return KetQuaXuLy.Loi("Không tìm thấy lịch bận.");

        bool trangThaiCu = lb.IsApproved;
        lb.IsApproved = daDuyet;

        if (nguoiDuyet is not null)
        {
            var mocNgay = lb.SpecificDate.HasValue ? lb.SpecificDate.Value.ToString("dd/MM/yyyy") : HienThiNhanTiengViet.LayTenThu(lb.DayOfWeek);
            csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = lb.AcademicTermId,
                EntityType = nameof(TeacherUnavailability),
                EntityId = lb.Id,
                ActionType = daDuyet ? "ApproveTeacherLeave" : "RejectTeacherLeave",
                OldValueJson = JsonSerializer.Serialize(new { DaDuyet = trangThaiCu }),
                NewValueJson = JsonSerializer.Serialize(new { DaDuyet = daDuyet }),
                Reason = string.IsNullOrWhiteSpace(ghiChu)
                    ? $"{(daDuyet ? "Phê duyệt" : "Hủy duyệt")} lịch bận GV {lb.Teacher?.FullName} ({mocNgay} tiết {lb.StartPeriod}–{lb.EndPeriod})"
                    : ghiChu.Trim(),
                PerformedByUserId = nguoiDuyet.Id,
                PerformedByName = nguoiDuyet.FullName,
                ApprovedByUserId = nguoiDuyet.Id,
                ApprovedByName = nguoiDuyet.FullName,
                Timestamp = DateTime.UtcNow
            });
        }

        var taiKhoanGv = await csdl.Users.AsNoTracking().FirstOrDefaultAsync(u => u.TeacherId == lb.TeacherId);
        var ngayText = lb.SpecificDate.HasValue ? lb.SpecificDate.Value.ToString("dd/MM/yyyy") : HienThiNhanTiengViet.LayTenThu(lb.DayOfWeek);
        var tieuDe = daDuyet ? "Lịch nghỉ / bận GV đã được phê duyệt" : "Lịch nghỉ / bận GV bị hủy duyệt";
        var noiDung = $"Lịch bận ngày {ngayText} (tiết {lb.StartPeriod}–{lb.EndPeriod}) của {lb.Teacher?.FullName ?? $"GV#{lb.TeacherId}"} đã được {(daDuyet ? "phê duyệt áp dụng" : "chuyển về chờ duyệt / từ chối")}{(string.IsNullOrWhiteSpace(ghiChu) ? "" : $". Ghi chú: {ghiChu.Trim()}")}.";

        if (taiKhoanGv is not null)
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = tieuDe,
                Message = noiDung,
                TargetUserId = taiKhoanGv.Id,
                CreatedAt = DateTime.UtcNow
            });
        }
        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = tieuDe,
            Message = noiDung,
            TargetRole = UserRole.Admin,
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();

        if (daDuyet)
        {
            var anhHuong = await QuetBuoiAnhHuongLichBanAsync(lb.Id);
            if (anhHuong.Count > 0)
            {
                var moTaBuoi = string.Join(", ", anhHuong.Take(5).Select(a => $"{a.ClassCode} ({a.SubjectName}{(a.IsExam ? $" - {a.VaiTroPhuTrach}" : "")}, T{a.WeekNumber} {HienThiNhanTiengViet.LayTenThu(a.DayOfWeek)})"));
                var msgAnhHuong = $"Lịch bận đã duyệt ({ngayText}) trùng {anhHuong.Count} ca trong TKB chính thức: {moTaBuoi}. Vào mục Điều chỉnh để mở bản điều chỉnh hoặc đổi người thay thế.";
                csdl.SystemNotifications.Add(new SystemNotification
                {
                    Title = $"Cần điều chỉnh {anhHuong.Count} ca dạy/coi thi do GV {lb.Teacher?.FullName} báo bận",
                    Message = msgAnhHuong,
                    TargetRole = UserRole.Admin,
                    RequiresConfirmation = true,
                    CreatedAt = DateTime.UtcNow
                });
                if (taiKhoanGv is not null)
                {
                    csdl.SystemNotifications.Add(new SystemNotification
                    {
                        Title = $"Cảnh báo trùng {anhHuong.Count} ca dạy/coi thi với lịch bận của bạn",
                        Message = msgAnhHuong,
                        TargetUserId = taiKhoanGv.Id,
                        RequiresConfirmation = true,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                await csdl.SaveChangesAsync();
                return KetQuaXuLy.Ok($"Đã duyệt lịch bận giáo viên. Phát hiện {anhHuong.Count} ca học/thi trên TKB chính thức bị ảnh hưởng và đã gửi thông báo xử lý.");
            }
        }

        return KetQuaXuLy.Ok(daDuyet ? "Đã duyệt áp dụng lịch bận giáo viên." : "Đã hủy duyệt lịch bận.");
    }

    public async Task<KetQuaXuLy> XoaLichBanGiaoVienAsync(int maLichBan)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var lichBanCanXoa = await csdl.TeacherUnavailabilities.FindAsync(maLichBan);
        if (lichBanCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy lịch bận.");

        csdl.TeacherUnavailabilities.Remove(lichBanCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa lịch bận giáo viên.");
    }

    // ==================== MỐC NGHỈ LỄ & SỰ KIỆN NĂM HỌC ====================

    public async Task<List<AnnualCalendarEvent>> LaySuKienNamHocAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.AnnualCalendarEvents
            .Where(suKien => suKien.AcademicTermId == maNamHoc)
            .OrderBy(suKien => suKien.StartDate)
            .ThenBy(suKien => suKien.EndDate)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuSuKienNamHocAsync(AnnualCalendarEvent suKienNamHoc)
    {
        if (string.IsNullOrWhiteSpace(suKienNamHoc.Title))
            return KetQuaXuLy.Loi("Tên sự kiện/lịch nghỉ không được để trống.");
        if (suKienNamHoc.EndDate.Date < suKienNamHoc.StartDate.Date)
            return KetQuaXuLy.Loi("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        suKienNamHoc.StartDate = suKienNamHoc.StartDate.Date;
        suKienNamHoc.EndDate = suKienNamHoc.EndDate.Date;
        suKienNamHoc.Title = suKienNamHoc.Title.Trim();
        suKienNamHoc.AcademicTerm = null;

        if (suKienNamHoc.Id == 0) csdl.AnnualCalendarEvents.Add(suKienNamHoc);
        else csdl.AnnualCalendarEvents.Update(suKienNamHoc);

        if (!suKienNamHoc.IsApproved)
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = "Có lịch nghỉ toàn trường chờ phê duyệt",
                Message = $"Lịch nghỉ '{suKienNamHoc.Title}' ({suKienNamHoc.StartDate:dd/MM/yyyy} – {suKienNamHoc.EndDate:dd/MM/yyyy}) đang chờ Lãnh đạo Phòng QLĐT phê duyệt.",
                TargetRole = UserRole.LanhDao,
                CreatedAt = DateTime.UtcNow
            });
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(suKienNamHoc.IsApproved ? "Đã lưu lịch nghỉ / sự kiện năm học." : "Đã lưu lịch nghỉ ở trạng thái chờ Lãnh đạo Phòng QLĐT phê duyệt.");
    }

    public async Task<KetQuaXuLy> DuyetSuKienNamHocAsync(int maSuKien, bool daDuyet, int? maNguoiDuyet = null, string? ghiChu = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        AppUser? nguoiDuyet = null;
        if (maNguoiDuyet.HasValue)
        {
            nguoiDuyet = await csdl.Users.FindAsync(maNguoiDuyet.Value);
            if (nguoiDuyet is null || !ThongTinNguoiDungHelper.CoQuyenPheDuyet(nguoiDuyet.Role))
                return KetQuaXuLy.Loi("Chỉ Lãnh đạo Phòng QLĐT hoặc Quản trị viên mới có quyền phê duyệt lịch nghỉ năm học.");
        }

        var suKien = await csdl.AnnualCalendarEvents.FindAsync(maSuKien);
        if (suKien is null) return KetQuaXuLy.Loi("Không tìm thấy lịch nghỉ / sự kiện năm học.");

        bool trangThaiCu = suKien.IsApproved;
        suKien.IsApproved = daDuyet;

        if (nguoiDuyet is not null)
        {
            csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
            {
                AcademicTermId = suKien.AcademicTermId,
                EntityType = nameof(AnnualCalendarEvent),
                EntityId = suKien.Id,
                ActionType = daDuyet ? "ApproveHoliday" : "RejectHoliday",
                OldValueJson = JsonSerializer.Serialize(new { DaDuyet = trangThaiCu }),
                NewValueJson = JsonSerializer.Serialize(new { DaDuyet = daDuyet }),
                Reason = string.IsNullOrWhiteSpace(ghiChu)
                    ? $"{(daDuyet ? "Phê duyệt" : "Hủy duyệt")} lịch nghỉ '{suKien.Title}' ({suKien.StartDate:dd/MM/yyyy} – {suKien.EndDate:dd/MM/yyyy})"
                    : ghiChu.Trim(),
                PerformedByUserId = nguoiDuyet.Id,
                PerformedByName = nguoiDuyet.FullName,
                ApprovedByUserId = nguoiDuyet.Id,
                ApprovedByName = nguoiDuyet.FullName,
                Timestamp = DateTime.UtcNow
            });
        }

        if (daDuyet)
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = $"Phê duyệt lịch nghỉ: {suKien.Title}",
                Message = $"Lịch nghỉ '{suKien.Title}' từ {suKien.StartDate:dd/MM/yyyy} đến {suKien.EndDate:dd/MM/yyyy} đã được phê duyệt áp dụng.",
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = $"Chưa phê duyệt lịch nghỉ: {suKien.Title}",
                Message = $"Lịch nghỉ '{suKien.Title}' ({suKien.StartDate:dd/MM/yyyy} – {suKien.EndDate:dd/MM/yyyy}) đã được chuyển về trạng thái chờ duyệt{(string.IsNullOrWhiteSpace(ghiChu) ? "" : $". Ghi chú: {ghiChu.Trim()}")}.",
                TargetRole = UserRole.Admin,
                CreatedAt = DateTime.UtcNow
            });
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(daDuyet ? $"Đã phê duyệt lịch nghỉ '{suKien.Title}'." : $"Đã hủy duyệt lịch nghỉ '{suKien.Title}'.");
    }

    public async Task<KetQuaXuLy> XoaSuKienNamHocAsync(int maSuKien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var suKienCanXoa = await csdl.AnnualCalendarEvents.FindAsync(maSuKien);
        if (suKienCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy sự kiện.");

        csdl.AnnualCalendarEvents.Remove(suKienCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa sự kiện năm học.");
    }

    // ==================== 3.1 CẤU HÌNH KHUNG GIỜ & RÀNG BUỘC ====================

    public async Task<ScheduleConfig> LayHoacTaoCauHinhLichAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var cauHinh = await csdl.ScheduleConfigs.FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc);
        if (cauHinh is not null) return cauHinh;

        cauHinh = new ScheduleConfig { AcademicTermId = maNamHoc };
        csdl.ScheduleConfigs.Add(cauHinh);
        await csdl.SaveChangesAsync();
        return cauHinh;
    }

    public async Task<KetQuaXuLy> LuuCauHinhLichAsync(ScheduleConfig cauHinhMoi)
    {
        if (cauHinhMoi.MorningPeriods is < 1 or > 6 || cauHinhMoi.AfternoonPeriods is < 1 or > 6)
            return KetQuaXuLy.Loi("Số tiết buổi sáng và buổi chiều phải nằm trong khoảng từ 1 đến 6.");
        if (cauHinhMoi.MaxPeriodsPerDayPerTeacher is < 1 or > 12)
            return KetQuaXuLy.Loi("Số tiết tối đa mỗi ngày của giảng viên phải từ 1 đến 12.");
        if (cauHinhMoi.MaxExamsPerDay is < 1 or > 4)
            return KetQuaXuLy.Loi("Số môn thi tối đa mỗi ngày phải từ 1 đến 4.");
        if (cauHinhMoi.MinDaysBetweenExams is < 0 or > 30)
            return KetQuaXuLy.Loi("Khoảng cách tối thiểu giữa hai môn thi phải từ 0 đến 30 ngày.");
        var days = TachDanhSachThu(cauHinhMoi.AllowedRegularDays);
        if (days.Count == 0)
            return KetQuaXuLy.Loi("Phải chọn ít nhất một ngày học chính khóa hợp lệ (Thứ 2 đến CN).");
        var satSess = (cauHinhMoi.SaturdayAllowedSessions ?? "").Trim();
        if (satSess.Length > 0 &&
            !satSess.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .All(s => s.Equals("Sang", StringComparison.OrdinalIgnoreCase) || s.Equals("Chieu", StringComparison.OrdinalIgnoreCase) || s.Equals("CaNgay", StringComparison.OrdinalIgnoreCase)))
            return KetQuaXuLy.Loi("Cấu hình ca Thứ Bảy không hợp lệ (chỉ hỗ trợ Sang, Chieu, CaNgay).");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        cauHinhMoi.AcademicTerm = null;

        if (cauHinhMoi.Id == 0) csdl.ScheduleConfigs.Add(cauHinhMoi);
        else csdl.ScheduleConfigs.Update(cauHinhMoi);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu cấu hình khung giờ và ràng buộc.");
    }

    // ==================== KIỂM TRA HỢP LỆ DỮ LIỆU ĐẦU VÀO XẾP LỊCH ====================

    public async Task<List<string>> KiemTraDuLieuDauVaoXepLichAsync(int maNamHoc, HashSet<int>? classScope = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var danhSachLoi = new List<string>();

        var namHoc = await csdl.AcademicTerms.FindAsync(maNamHoc);
        if (namHoc is null)
        {
            danhSachLoi.Add("Không tìm thấy năm học/học kỳ.");
            return danhSachLoi;
        }

        var cauHinh = await csdl.ScheduleConfigs.FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc);
        if (cauHinh is null)
        {
            danhSachLoi.Add("Chưa thiết lập cấu hình khung giờ cho năm học.");
            return danhSachLoi;
        }

        var danhSachPhanCong = await csdl.TeachingAssignments
            .Include(pc => pc.ClassGroup)
            .Include(pc => pc.Subject)
            .Include(pc => pc.Teacher)
            .Where(pc => pc.AcademicTermId == maNamHoc && (classScope == null || classScope.Contains(pc.ClassGroupId)))
            .ToListAsync();

        if (danhSachPhanCong.Count == 0)
        {
            danhSachLoi.Add("Chưa có dữ liệu phân công giảng dạy trong năm học.");
            return danhSachLoi;
        }

        var danhSachPhongKhaDung = await csdl.Rooms.Where(phong => phong.IsAvailable).ToListAsync();
        if (danhSachPhongKhaDung.Count == 0)
        {
            danhSachLoi.Add("Không có phòng học nào ở trạng thái sẵn sàng sử dụng.");
            return danhSachLoi;
        }

        var ngayHocChinhKhoa = TachDanhSachThu(cauHinh.AllowedRegularDays);
        int soTietMotNgay = cauHinh.MorningPeriods + cauHinh.AfternoonPeriods;
        int tongTietTuan = 0;
        foreach (var thu in ngayHocChinhKhoa)
        {
            if (thu == 7 && cauHinh.SaturdayAllowedSessions is { Length: > 0 } satCfg)
            {
                bool s = satCfg.Contains("Sang", StringComparison.OrdinalIgnoreCase) || satCfg.Contains("CaNgay", StringComparison.OrdinalIgnoreCase);
                bool c = satCfg.Contains("Chieu", StringComparison.OrdinalIgnoreCase) || satCfg.Contains("CaNgay", StringComparison.OrdinalIgnoreCase);
                tongTietTuan += (s ? cauHinh.MorningPeriods : 0) + (c ? cauHinh.AfternoonPeriods : 0);
            }
            else tongTietTuan += soTietMotNgay;
        }
        int tongKhungTietCaNam = Math.Max(1, namHoc.TotalWeeks) * tongTietTuan;

        // Kiểm tra từng phân công có ít nhất 1 phòng đáp ứng sức chứa yêu cầu & loại phòng
        foreach (var phanCong in danhSachPhanCong)
        {
            if (!phanCong.IsTeacherAssigned)
                danhSachLoi.Add($"Lớp {phanCong.ClassGroup?.Code} - môn {phanCong.Subject?.Name}: chưa xác nhận giảng viên.");
            int sucChuaToiThieu = Math.Max(phanCong.ClassGroup!.StudentCount, phanCong.RequiredRoomCapacity);
            bool coPhongPhuHop = danhSachPhongKhaDung.Any(phong =>
                phong.Capacity >= sucChuaToiThieu &&
                KiemTraLoaiPhongPhuHop(phanCong.RequiredRoomType, phong.RoomType));

            if (!coPhongPhuHop)
            {
                danhSachLoi.Add(
                    $"Lớp {phanCong.ClassGroup.Code} - môn {phanCong.Subject!.Name}: không có phòng '{phanCong.RequiredRoomType.ToLabel()}' đủ sức chứa >= {sucChuaToiThieu} học viên."
                );
            }
        }

        // Kiểm tra tổng số tiết cả năm của từng lớp
        foreach (var nhomTheoLop in danhSachPhanCong.GroupBy(pc => pc.ClassGroup!))
        {
            int tongSoTietLop = nhomTheoLop.Sum(pc => pc.TotalPeriods);
            if (tongSoTietLop > tongKhungTietCaNam)
                danhSachLoi.Add($"Lớp {nhomTheoLop.Key.Code} có tổng {tongSoTietLop} tiết/năm vượt quá khung {tongKhungTietCaNam} tiết.");
        }

        // Kiểm tra tổng số tiết cả năm của từng giáo viên
        foreach (var nhomTheoGiaoVien in danhSachPhanCong.GroupBy(pc => pc.Teacher!))
        {
            int tongSoTietGiaoVien = nhomTheoGiaoVien.Sum(pc => pc.TotalPeriods);
            if (tongSoTietGiaoVien > tongKhungTietCaNam)
                danhSachLoi.Add($"Giáo viên {nhomTheoGiaoVien.Key.FullName} được phân công {tongSoTietGiaoVien} tiết/năm vượt quá khung {tongKhungTietCaNam} tiết.");
        }

        return danhSachLoi;
    }

    /// <summary>
    /// Chuyển chuỗi ngày học dạng "2,3,4,5,6" thành danh sách số nguyên [2, 3, 4, 5, 6].
    /// </summary>
    public static List<int> TachDanhSachThu(string chuoiThuCsv)
    {
        return chuoiThuCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(phanTu => int.TryParse(phanTu, out var thu) ? thu : -1)
            .Where(thu => thu >= 2 && thu <= 8)
            .Distinct()
            .OrderBy(thu => thu)
            .ToList();
    }

    /// <summary>
    /// Kiểm tra phòng thực tế có đáp ứng yêu cầu loại phòng hay không (Hội trường có thể dùng dạy Lý thuyết).
    /// </summary>
    public static bool KiemTraLoaiPhongPhuHop(RoomType loaiPhongYeuCau, RoomType loaiPhongThucTe)
    {
        if (loaiPhongYeuCau == loaiPhongThucTe) return true;
        if (loaiPhongYeuCau == RoomType.LyThuyet && loaiPhongThucTe == RoomType.HoiTruong) return true;
        return false;
    }
}
