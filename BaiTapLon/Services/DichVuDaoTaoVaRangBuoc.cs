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
        chuongTrinh.MajorCode = chuongTrinh.MajorCode.Trim().ToUpperInvariant();
        chuongTrinh.CohortName = chuongTrinh.CohortName.Trim().ToUpperInvariant();
        chuongTrinh.MajorName = chuongTrinh.MajorName.Trim();
        chuongTrinh.VersionName = string.IsNullOrWhiteSpace(chuongTrinh.VersionName)
            ? "Phiên bản 1 – Đang áp dụng"
            : chuongTrinh.VersionName.Trim();
        if (string.IsNullOrWhiteSpace(chuongTrinh.Code))
            chuongTrinh.Code = $"CTĐT {chuongTrinh.CohortName} – {chuongTrinh.MajorCode}";

        chuongTrinh.AcademicTerm = null;
        chuongTrinh.Items = new List<CurriculumItem>();

        if (chuongTrinh.Id == 0) csdl.TrainingPrograms.Add(chuongTrinh);
        else csdl.TrainingPrograms.Update(chuongTrinh);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã lưu chương trình đào tạo '{chuongTrinh.Code}'.");
    }

    public async Task<KetQuaXuLy> XoaChuongTrinhAsync(int maChuongTrinh)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var chuongTrinh = await csdl.TrainingPrograms.FindAsync(maChuongTrinh);
        if (chuongTrinh is null) return KetQuaXuLy.Loi("Không tìm thấy chương trình đào tạo.");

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
            .ThenBy(hangMuc => hangMuc.Subject!.Code)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuChuongTrinhDaoTaoAsync(CurriculumItem hangMucDaoTao)
    {
        if (hangMucDaoTao.PeriodsPerWeek <= 0 || hangMucDaoTao.PlannedTotalPeriods <= 0 || hangMucDaoTao.Credits <= 0)
            return KetQuaXuLy.Loi("Số tín chỉ, tổng số tiết và tiết/tuần phải lớn hơn 0.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        if (hangMucDaoTao.TrainingProgramId.HasValue)
        {
            var biTrungMon = await csdl.CurriculumItems.AnyAsync(hm =>
                hm.TrainingProgramId == hangMucDaoTao.TrainingProgramId &&
                hm.SubjectId == hangMucDaoTao.SubjectId &&
                hm.Id != hangMucDaoTao.Id);
            if (biTrungMon)
                return KetQuaXuLy.Loi("Môn học này đã có trong chương trình đào tạo đang chọn.");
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
                    phanCong.TotalPeriods = hangMucDaoTao.PlannedTotalPeriods;
                    phanCong.PeriodsPerWeek = hangMucDaoTao.PeriodsPerWeek;
                    phanCong.RequiredRoomType = hangMucDaoTao.RoomType;
                }
                if (cacPhanCongLienQuan.Count > 0)
                    await csdl.SaveChangesAsync();
            }
        }

        return KetQuaXuLy.Ok("Đã lưu môn học trong chương trình đào tạo.");
    }

    public async Task<KetQuaXuLy> XoaChuongTrinhDaoTaoAsync(int maHangMuc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var hangMucCanXoa = await csdl.CurriculumItems.FindAsync(maHangMuc);
        if (hangMucCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy dữ liệu.");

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

        if (monHoc is not null)
            phanCong.RequiredRoomType = monHoc.DefaultRoomType;

        phanCong.ClassGroup = null;
        phanCong.Subject = null;
        phanCong.Teacher = null;
        phanCong.AcademicTerm = null;

        if (phanCong.Id == 0) csdl.TeachingAssignments.Add(phanCong);
        else csdl.TeachingAssignments.Update(phanCong);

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

        csdl.TeachingAssignments.Remove(phanCongCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa phân công giảng dạy.");
    }

    // ==================== 2.5 LỊCH BẬN GIÁO VIÊN ====================

    public async Task<List<TeacherUnavailability>> LayLichBanGiaoVienAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.TeacherUnavailabilities
            .Include(lichBan => lichBan.Teacher)
            .Where(lichBan => lichBan.AcademicTermId == maNamHoc)
            .OrderBy(lichBan => lichBan.Teacher!.FullName)
            .ThenBy(lichBan => lichBan.DayOfWeek)
            .ThenBy(lichBan => lichBan.StartPeriod)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuLichBanGiaoVienAsync(TeacherUnavailability lichBan)
    {
        if (!lichBan.SpecificDate.HasValue)
            return KetQuaXuLy.Loi("Vui lòng chọn ngày bận cụ thể.");
        if (lichBan.StartPeriod > lichBan.EndPeriod || lichBan.StartPeriod < 1)
            return KetQuaXuLy.Loi("Tiết bắt đầu phải nhỏ hơn hoặc bằng tiết kết thúc.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var term = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == lichBan.AcademicTermId);
        if (term is not null && (lichBan.SpecificDate.Value.Date < term.StartDate.Date || lichBan.SpecificDate.Value.Date > term.EndDate.Date))
            return KetQuaXuLy.Loi($"Ngày bận phải nằm trong năm học {term.AcademicYear} ({term.StartDate:dd/MM/yyyy} – {term.EndDate:dd/MM/yyyy}).");

        var dw = lichBan.SpecificDate.Value.DayOfWeek;
        lichBan.DayOfWeek = dw == System.DayOfWeek.Sunday ? 8 : (int)dw + 1;

        lichBan.Teacher = null;
        lichBan.AcademicTerm = null;

        if (lichBan.Id == 0) csdl.TeacherUnavailabilities.Add(lichBan);
        else csdl.TeacherUnavailabilities.Update(lichBan);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã lưu lịch bận giáo viên ngày {lichBan.SpecificDate.Value:dd/MM/yyyy}.");
    }

    public async Task<KetQuaXuLy> DuyetLichBanGiaoVienAsync(int maLichBan, bool daDuyet = true)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var lb = await csdl.TeacherUnavailabilities.FindAsync(maLichBan);
        if (lb is null) return KetQuaXuLy.Loi("Không tìm thấy lịch bận.");
        lb.IsApproved = daDuyet;
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok(daDuyet ? "Đã duyệt áp dụng lịch bận giáo viên." : "Đã bỏ duyệt lịch bận.");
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

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu lịch nghỉ / sự kiện năm học.");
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
        if (cauHinhMoi.MorningPeriods < 1 || cauHinhMoi.AfternoonPeriods < 1)
            return KetQuaXuLy.Loi("Số tiết buổi sáng và buổi chiều phải lớn hơn 0.");

        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        cauHinhMoi.AcademicTerm = null;

        if (cauHinhMoi.Id == 0) csdl.ScheduleConfigs.Add(cauHinhMoi);
        else csdl.ScheduleConfigs.Update(cauHinhMoi);

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu cấu hình khung giờ và ràng buộc.");
    }

    // ==================== KIỂM TRA HỢP LỆ DỮ LIỆU ĐẦU VÀO XẾP LỊCH ====================

    public async Task<List<string>> KiemTraDuLieuDauVaoXepLichAsync(int maNamHoc)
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
            .Where(pc => pc.AcademicTermId == maNamHoc)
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
        int tongKhungTietCaNam = Math.Max(1, namHoc.TotalWeeks) * ngayHocChinhKhoa.Count * soTietMotNgay;

        // Kiểm tra từng phân công có ít nhất 1 phòng đáp ứng sức chứa yêu cầu & loại phòng
        foreach (var phanCong in danhSachPhanCong)
        {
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
