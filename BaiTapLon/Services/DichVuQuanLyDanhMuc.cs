using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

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
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var maKhoaChuan = thongTinKhoa.Code.Trim().ToUpperInvariant();
        if (await csdl.Departments.AnyAsync(khoa => khoa.Code == maKhoaChuan && khoa.Id != thongTinKhoa.Id))
            return KetQuaXuLy.Loi($"Mã khoa '{maKhoaChuan}' đã tồn tại.");

        thongTinKhoa.Code = maKhoaChuan;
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
                          || await csdl.Subjects.AnyAsync(mon => mon.DepartmentId == maKhoa);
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

    public async Task<KetQuaXuLy> LuuNamHocAsync(AcademicTerm thongTinNamHoc)
    {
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
                          || await csdl.TimetableVersions.AnyAsync(pb => pb.AcademicTermId == maNamHoc);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa năm học đã có dữ liệu phân công hoặc thời khóa biểu.");

        var namHocCanXoa = await csdl.AcademicTerms.FindAsync(maNamHoc);
        if (namHocCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy năm học.");

        csdl.AcademicTerms.Remove(namHocCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa năm học.");
    }

    // ==================== 1.1 LỚP HỌC ====================

    public async Task<List<ClassGroup>> LayDanhSachLopHocAsync()
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.ClassGroups.Include(lop => lop.Department).OrderBy(lop => lop.Code).ToListAsync();
    }

    public async Task<KetQuaXuLy> LuuLopHocAsync(ClassGroup thongTinLop)
    {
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
                          || await csdl.ScheduleSlots.AnyAsync(buoi => buoi.ClassGroupId == maLop);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa lớp đang có phân công hoặc lịch học.");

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
                          || await csdl.ScheduleSlots.AnyAsync(buoi => buoi.TeacherId == maGiaoVien);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa giáo viên đang được phân công giảng dạy.");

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
                          || await csdl.ScheduleSlots.AnyAsync(buoi => buoi.SubjectId == maMonHoc);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa môn học đang được sử dụng.");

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
        var dangDuocSuDung = await csdl.ScheduleSlots.AnyAsync(buoi => buoi.RoomId == maPhong);
        if (dangDuocSuDung)
            return KetQuaXuLy.Loi("Không thể xóa phòng học đã có lịch xếp.");

        var phongCanXoa = await csdl.Rooms.FindAsync(maPhong);
        if (phongCanXoa is null) return KetQuaXuLy.Loi("Không tìm thấy phòng học.");

        csdl.Rooms.Remove(phongCanXoa);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa phòng học.");
    }
}
