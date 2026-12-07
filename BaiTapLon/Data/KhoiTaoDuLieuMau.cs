using System.Data;
using System.Text.RegularExpressions;
using BaiTapLon.Models;
using BaiTapLon.Services;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Data;

/// <summary>
/// Tự động tạo Cơ sở dữ liệu SQL Server, nạp View/Stored Procedure/Trigger cho SSMS
/// và khởi tạo dữ liệu mẫu quy mô lớn (6 lớp, 27 giáo viên, 14 môn học, 21 phòng học, lịch 52 tuần).
/// </summary>
public static class KhoiTaoDuLieuMau
{
    public static async Task KhoiTaoNeuChuaCoAsync(IServiceProvider dichVuHeThong)
    {
        await using var phamViDichVu = dichVuHeThong.CreateAsyncScope();
        var nhaMayDb = phamViDichVu.ServiceProvider.GetRequiredService<IDbContextFactory<UngDungDbContext>>();
        await using var csdl = await nhaMayDb.CreateDbContextAsync();

        await csdl.Database.EnsureCreatedAsync();
        await DamBaoDoiTuongSqlServerAsync(csdl);

        if (await csdl.Users.AnyAsync()) return;

        // 1. Khởi tạo 7 Khoa / Đơn vị theo chuẩn Học viện ANND (bổ sung Khoa LLCT & KHXHNV)
        var khoaNv7 = new Department { Code = "NV7", Name = "Khoa Nghiệp vụ 7 (CNTT & ANM)", Description = "Công nghệ thông tin & An ninh mạng" };
        var khoaNv6 = new Department { Code = "NV6", Name = "Khoa Nghiệp vụ 6", Description = "Nghiệp vụ An ninh" };
        var khoaNgoaiNgu = new Department { Code = "NN", Name = "Khoa Ngoại ngữ", Description = "Đào tạo Ngoại ngữ chuyên ngành" };
        var khoaQsvt = new Department { Code = "QSVT", Name = "Khoa Quân sự - Võ thuật", Description = "Giáo dục QP & Võ thuật CAND" };
        var khoaNv5 = new Department { Code = "NV5", Name = "Khoa Nghiệp vụ 5", Description = "Quản lý nhà nước về ANTT" };
        var khoaCoBan = new Department { Code = "KCB", Name = "Khoa Cơ bản", Description = "Toán & Khoa học cơ bản" };
        var khoaLlct = new Department { Code = "LLCT", Name = "Khoa Lý luận chính trị & KHXHNV (LLCT & KHXHNV)", Description = "Lý luận chính trị, KHXHNV và Thực tế chính trị xã hội" };
        csdl.Departments.AddRange(khoaNv7, khoaNv6, khoaNgoaiNgu, khoaQsvt, khoaNv5, khoaCoBan, khoaLlct);
        await csdl.SaveChangesAsync();

        // 2. Khởi tạo Năm học 2026-2027 (52 tuần: 03/08/2026 - 01/08/2027)
        var namHoc2026 = new AcademicTerm
        {
            AcademicYear = "2026-2027",
            Name = "Cả năm học (52 tuần)",
            StartDate = new DateTime(2026, 8, 3),
            EndDate = new DateTime(2027, 8, 1),
            TotalWeeks = 52,
            IsCurrent = true
        };
        csdl.AcademicTerms.Add(namHoc2026);
        await csdl.SaveChangesAsync();

        // 3. Khởi tạo 6 Lớp học quy mô lớn (gắn Chuyên ngành + Khóa để dùng chung Chương trình đào tạo)
        var danhSachLop = new List<ClassGroup>
        {
            new() { Code = "D56.B8.ANM", Name = "Khóa D56 - Lớp B8 An ninh mạng", StudentCount = 48, CohortYear = 2026, DepartmentId = khoaNv7.Id, MajorCode = "ANM", MajorName = "An ninh mạng và phòng chống tội phạm", CohortName = "D56" },
            new() { Code = "D56.B9.ANM", Name = "Khóa D56 - Lớp B9 An ninh mạng", StudentCount = 46, CohortYear = 2026, DepartmentId = khoaNv7.Id, MajorCode = "ANM", MajorName = "An ninh mạng và phòng chống tội phạm", CohortName = "D56" },
            new() { Code = "D56.B10.ANM", Name = "Khóa D56 - Lớp B10 An ninh mạng", StudentCount = 45, CohortYear = 2026, DepartmentId = khoaNv7.Id, MajorCode = "ANM", MajorName = "An ninh mạng và phòng chống tội phạm", CohortName = "D56" },
            new() { Code = "D56.B1.CNTT", Name = "Khóa D56 - Lớp B1 Công nghệ thông tin", StudentCount = 50, CohortYear = 2026, DepartmentId = khoaNv7.Id, MajorCode = "CNTT", MajorName = "Công nghệ thông tin", CohortName = "D56" },
            new() { Code = "D56.B2.CNTT", Name = "Khóa D56 - Lớp B2 Công nghệ thông tin", StudentCount = 44, CohortYear = 2026, DepartmentId = khoaNv7.Id, MajorCode = "CNTT", MajorName = "Công nghệ thông tin", CohortName = "D56" },
            new() { Code = "D56.B3.KTPM", Name = "Khóa D56 - Lớp B3 Kỹ thuật phần mềm", StudentCount = 42, CohortYear = 2026, DepartmentId = khoaNv7.Id, MajorCode = "KTPM", MajorName = "Kỹ thuật phần mềm", CohortName = "D56" }
        };
        csdl.ClassGroups.AddRange(danhSachLop);
        await csdl.SaveChangesAsync();

        // 4. Khởi tạo 27 Giáo viên (đủ 6 GV QSVT cho đợt VÕ tập trung và chia đều các môn cho 6 lớp)
        var danhSachGiaoVien = new List<Teacher>
        {
            new() { Code = "GV01", FullName = "TS. Nguyễn Văn An", Email = "gv01@hvannd.edu.vn", Phone = "0901000001", Specialization = "Cơ sở dữ liệu & Giải thuật", DepartmentId = khoaNv7.Id },
            new() { Code = "GV02", FullName = "ThS. Trần Thị Bình", Email = "gv02@hvannd.edu.vn", Phone = "0901000002", Specialization = "Cơ sở toán & CTDL", DepartmentId = khoaNv7.Id },
            new() { Code = "GV03", FullName = "TS. Lê Hoàng Cường", Email = "gv03@hvannd.edu.vn", Phone = "0901000003", Specialization = "An toàn thông tin", DepartmentId = khoaNv7.Id },
            new() { Code = "GV04", FullName = "ThS. Phạm Minh Dung", Email = "gv04@hvannd.edu.vn", Phone = "0901000004", Specialization = "Mạng máy tính & QTM", DepartmentId = khoaNv7.Id },
            new() { Code = "GV05", FullName = "PGS.TS. Hoàng Quốc Em", Email = "gv05@hvannd.edu.vn", Phone = "0901000005", Specialization = "Phân tích thiết kế HT", DepartmentId = khoaNv7.Id },
            new() { Code = "GV06", FullName = "TS. Vũ Thị Phương", Email = "gv06@hvannd.edu.vn", Phone = "0901000006", Specialization = "Phân tích xử lý mã độc", DepartmentId = khoaNv7.Id },
            new() { Code = "GV07", FullName = "ThS. Đặng Văn Giang", Email = "gv07@hvannd.edu.vn", Phone = "0901000007", Specialization = "Công nghệ mới CNTT", DepartmentId = khoaNv7.Id },
            new() { Code = "GV08", FullName = "TS. Bùi Thị Hoa", Email = "gv08@hvannd.edu.vn", Phone = "0901000008", Specialization = "Cơ sở dữ liệu", DepartmentId = khoaNv7.Id },
            new() { Code = "GV09", FullName = "ThS. Đỗ Quang Huy", Email = "gv09@hvannd.edu.vn", Phone = "0901000009", Specialization = "Mạng máy tính", DepartmentId = khoaNv7.Id },
            new() { Code = "GV10", FullName = "TS. Ngô Thanh Lan", Email = "gv10@hvannd.edu.vn", Phone = "0901000010", Specialization = "Xử lý mã độc", DepartmentId = khoaNv7.Id },
            new() { Code = "GV11", FullName = "ThS. Trịnh Bảo Long", Email = "gv11@hvannd.edu.vn", Phone = "0901000011", Specialization = "Ngoại ngữ 3 (Tiếng Anh)", DepartmentId = khoaNgoaiNgu.Id },
            new() { Code = "GV12", FullName = "ThS. Phan Thu Mai", Email = "gv12@hvannd.edu.vn", Phone = "0901000012", Specialization = "Ngoại ngữ 3 (Tiếng Anh)", DepartmentId = khoaNgoaiNgu.Id },
            new() { Code = "GV13", FullName = "ThS. Lý Minh Nghĩa", Email = "gv13@hvannd.edu.vn", Phone = "0901000013", Specialization = "Ngoại ngữ 3 (Tiếng Anh)", DepartmentId = khoaNgoaiNgu.Id },
            new() { Code = "GV14", FullName = "Trung tá Nguyễn Tấn Phát", Email = "gv14@hvannd.edu.vn", Phone = "0901000014", Specialization = "Giáo dục quốc phòng & Võ", DepartmentId = khoaQsvt.Id },
            new() { Code = "GV15", FullName = "Thiếu tá Trần Văn Quân", Email = "gv15@hvannd.edu.vn", Phone = "0901000015", Specialization = "Giáo dục quốc phòng & Võ", DepartmentId = khoaQsvt.Id },
            new() { Code = "GV16", FullName = "Thượng tá Lê Đức Sơn", Email = "gv16@hvannd.edu.vn", Phone = "0901000016", Specialization = "Võ thuật CAND", DepartmentId = khoaQsvt.Id },
            new() { Code = "GV17", FullName = "Đại úy Phạm Anh Tài", Email = "gv17@hvannd.edu.vn", Phone = "0901000017", Specialization = "Võ thuật CAND", DepartmentId = khoaQsvt.Id },
            new() { Code = "GV18", FullName = "Thiếu tá Hoàng Thị Thảo", Email = "gv18@hvannd.edu.vn", Phone = "0901000018", Specialization = "Võ thuật CAND", DepartmentId = khoaQsvt.Id },
            new() { Code = "GV19", FullName = "TS. Vương Đình Thắng", Email = "gv19@hvannd.edu.vn", Phone = "0901000019", Specialization = "Đấu tranh XPANQG (CQĐB)", DepartmentId = khoaNv6.Id },
            new() { Code = "GV20", FullName = "TS. Chu Thị Trang", Email = "gv20@hvannd.edu.vn", Phone = "0901000020", Specialization = "Đấu tranh XPANQG (CQĐB)", DepartmentId = khoaNv6.Id },
            new() { Code = "GV21", FullName = "ThS. Mai Quốc Tuấn", Email = "gv21@hvannd.edu.vn", Phone = "0901000021", Specialization = "QLNN về ANTT", DepartmentId = khoaNv6.Id },
            new() { Code = "GV22", FullName = "TS. Đào Hải Yến", Email = "gv22@hvannd.edu.vn", Phone = "0901000022", Specialization = "QLNN về ANTT", DepartmentId = khoaNv6.Id },
            new() { Code = "GV23", FullName = "ThS. Kiều Minh Khôi", Email = "gv23@hvannd.edu.vn", Phone = "0901000023", Specialization = "Cơ sở toán & PTHT", DepartmentId = khoaNv7.Id },
            new() { Code = "GV24", FullName = "TS. Tạ Bích Ngọc", Email = "gv24@hvannd.edu.vn", Phone = "0901000024", Specialization = "An toàn thông tin", DepartmentId = khoaNv7.Id },
            new() { Code = "GV25", FullName = "Đại úy Nguyễn Hữu Vinh", Email = "gv25@hvannd.edu.vn", Phone = "0901000025", Specialization = "Giáo dục quốc phòng & Võ", DepartmentId = khoaQsvt.Id },
            new() { Code = "GV26", FullName = "TS. Lâm Thanh Tùng", Email = "gv26@hvannd.edu.vn", Phone = "0901000026", Specialization = "Cơ sở dữ liệu & Giải thuật", DepartmentId = khoaNv7.Id },
            new() { Code = "GV27", FullName = "ThS. Cao Nhật Linh", Email = "gv27@hvannd.edu.vn", Phone = "0901000027", Specialization = "Công nghệ mới & Mạng", DepartmentId = khoaNv7.Id },
            new() { Code = "GV28", FullName = "TS. Nguyễn Quang Minh", Email = "gv28@hvannd.edu.vn", Phone = "0901000028", Specialization = "Thực tế chính trị xã hội & LLCT", DepartmentId = khoaLlct.Id },
            new() { Code = "GV29", FullName = "ThS. Đinh Thị Lan Anh", Email = "gv29@hvannd.edu.vn", Phone = "0901000029", Specialization = "Thực tế chính trị xã hội & KHXHNV", DepartmentId = khoaLlct.Id },
            new() { Code = "GV30", FullName = "TS. Bùi Xuân Trường", Email = "gv30@hvannd.edu.vn", Phone = "0901000030", Specialization = "Lý luận chính trị & Dân vận", DepartmentId = khoaLlct.Id }
        };
        csdl.Teachers.AddRange(danhSachGiaoVien);
        await csdl.SaveChangesAsync();

        // 5. Khởi tạo 15 Môn học chuẩn theo biểu mẫu thời khóa biểu cả năm (gồm môn Thực tế chính trị xã hội thuộc khoa LLCT & KHXHNV)
        var monNgoaiNgu3 = new Subject { Code = "SUB01", ShortCode = "NN3", Name = "Ngoại ngữ 3", Credits = 4, DefaultTotalPeriods = 100, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNgoaiNgu.Id, HasFinalExam = true };
        var monVoThuat = new Subject { Code = "SUB02", ShortCode = "VÕ", Name = "Võ thuật Công an nhân dân", Credits = 2, DefaultTotalPeriods = 84, DefaultRoomType = RoomType.ThucHanh, DepartmentId = khoaQsvt.Id, HasFinalExam = true };
        var monQuocPhong = new Subject { Code = "SUB03", ShortCode = "QP", Name = "Giáo dục quốc phòng", Credits = 2, DefaultTotalPeriods = 75, DefaultRoomType = RoomType.ThucHanh, DepartmentId = khoaQsvt.Id, HasFinalExam = true };
        var monCoSoToan = new Subject { Code = "SUB04", ShortCode = "CST", Name = "Cơ sở toán trong tin học", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monCauTrucDuLieu = new Subject { Code = "SUB05", ShortCode = "CTDL", Name = "Cấu trúc dữ liệu và giải thuật", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monCoSoDuLieu = new Subject { Code = "SUB06", ShortCode = "CSDL", Name = "Hệ cơ sở dữ liệu", Credits = 3, DefaultTotalPeriods = 62, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monPhanTichHeThong = new Subject { Code = "SUB07", ShortCode = "PTHT", Name = "Phân tích và thiết kế hệ thống thông tin", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monCoSoAnToan = new Subject { Code = "SUB08", ShortCode = "CSAT", Name = "Cơ sở an toàn thông tin", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monMangMayTinh = new Subject { Code = "SUB09", ShortCode = "MMT", Name = "Mạng máy tính và thiết bị", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monQuanTriMang = new Subject { Code = "SUB10", ShortCode = "QTM", Name = "Quản trị mạng máy tính", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monCoQuanDacBiet = new Subject { Code = "SUB11", ShortCode = "CQĐB", Name = "Những VĐCB về đấu tranh với hoạt động XPANQG của CQĐBNN", Credits = 3, DefaultTotalPeriods = 62, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv6.Id, HasFinalExam = true };
        var monXuLyMaDoc = new Subject { Code = "SUB12", ShortCode = "XLMĐ", Name = "Phát hiện, phân tích, xử lý mã độc", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monQuanLyNhaNuoc = new Subject { Code = "SUB13", ShortCode = "QLNN1", Name = "Những VĐCB về QLNN về ANTT", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv6.Id, HasFinalExam = true };
        var monVanDeMoi = new Subject { Code = "SUB14", ShortCode = "VĐM", Name = "Những vấn đề mới về công nghệ thông tin", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv7.Id, HasFinalExam = true };
        var monThucTeChinhTri = new Subject { Code = "SUB15", ShortCode = "TTCT", Name = "Thực tế chính trị xã hội", Credits = 2, DefaultTotalPeriods = 48, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaLlct.Id, HasFinalExam = false };

        csdl.Subjects.AddRange(
            monNgoaiNgu3, monVoThuat, monQuocPhong, monCoSoToan, monCauTrucDuLieu, monCoSoDuLieu, monPhanTichHeThong,
            monCoSoAnToan, monMangMayTinh, monQuanTriMang, monCoQuanDacBiet, monXuLyMaDoc, monQuanLyNhaNuoc, monVanDeMoi, monThucTeChinhTri);
        await csdl.SaveChangesAsync();

        // 6. Khởi tạo 21 Phòng học (8 Lý thuyết, 6 Phòng máy, 6 Sân tập/Võ đường, 1 Hội trường)
        var danhSachPhong = new List<Room>
        {
            new() { Code = "GĐ201", Name = "Giảng đường 201", Capacity = 60, RoomType = RoomType.LyThuyet, Building = "Nhà H2", IsAvailable = true },
            new() { Code = "GĐ202", Name = "Giảng đường 202", Capacity = 60, RoomType = RoomType.LyThuyet, Building = "Nhà H2", IsAvailable = true },
            new() { Code = "GĐ203", Name = "Giảng đường 203", Capacity = 60, RoomType = RoomType.LyThuyet, Building = "Nhà H2", IsAvailable = true },
            new() { Code = "GĐ204", Name = "Giảng đường 204", Capacity = 55, RoomType = RoomType.LyThuyet, Building = "Nhà H2", IsAvailable = true },
            new() { Code = "GĐ205", Name = "Giảng đường 205", Capacity = 55, RoomType = RoomType.LyThuyet, Building = "Nhà H2", IsAvailable = true },
            new() { Code = "GĐ206", Name = "Giảng đường 206", Capacity = 55, RoomType = RoomType.LyThuyet, Building = "Nhà H2", IsAvailable = true },
            new() { Code = "GĐ301", Name = "Giảng đường 301", Capacity = 65, RoomType = RoomType.LyThuyet, Building = "Nhà H3", IsAvailable = true },
            new() { Code = "GĐ302", Name = "Giảng đường 302", Capacity = 65, RoomType = RoomType.LyThuyet, Building = "Nhà H3", IsAvailable = true },
            new() { Code = "PM01", Name = "Phòng máy thực hành 01", Capacity = 55, RoomType = RoomType.PhongMay, Building = "Nhà CNTT", IsAvailable = true },
            new() { Code = "PM02", Name = "Phòng máy thực hành 02", Capacity = 55, RoomType = RoomType.PhongMay, Building = "Nhà CNTT", IsAvailable = true },
            new() { Code = "PM03", Name = "Phòng máy thực hành 03", Capacity = 55, RoomType = RoomType.PhongMay, Building = "Nhà CNTT", IsAvailable = true },
            new() { Code = "PM04", Name = "Phòng máy thực hành 04", Capacity = 55, RoomType = RoomType.PhongMay, Building = "Nhà CNTT", IsAvailable = true },
            new() { Code = "PM05", Name = "Phòng máy thực hành 05", Capacity = 60, RoomType = RoomType.PhongMay, Building = "Nhà CNTT", IsAvailable = true },
            new() { Code = "PM06", Name = "Phòng máy thực hành 06", Capacity = 60, RoomType = RoomType.PhongMay, Building = "Nhà CNTT", IsAvailable = true },
            new() { Code = "SAN01", Name = "Sân tập / Võ đường 01", Capacity = 100, RoomType = RoomType.ThucHanh, Building = "Khu QSVT", IsAvailable = true },
            new() { Code = "SAN02", Name = "Sân tập / Võ đường 02", Capacity = 100, RoomType = RoomType.ThucHanh, Building = "Khu QSVT", IsAvailable = true },
            new() { Code = "SAN03", Name = "Sân tập / Võ đường 03", Capacity = 100, RoomType = RoomType.ThucHanh, Building = "Khu QSVT", IsAvailable = true },
            new() { Code = "SAN04", Name = "Thao trường QP 04", Capacity = 100, RoomType = RoomType.ThucHanh, Building = "Khu QSVT", IsAvailable = true },
            new() { Code = "SAN05", Name = "Thao trường QP 05", Capacity = 100, RoomType = RoomType.ThucHanh, Building = "Khu QSVT", IsAvailable = true },
            new() { Code = "SAN06", Name = "Thao trường QP 06", Capacity = 100, RoomType = RoomType.ThucHanh, Building = "Khu QSVT", IsAvailable = true },
            new() { Code = "HT01", Name = "Hội trường lớn HT01", Capacity = 150, RoomType = RoomType.HoiTruong, Building = "Nhà Trung tâm", IsAvailable = true }
        };
        csdl.Rooms.AddRange(danhSachPhong);
        await csdl.SaveChangesAsync();

        // 7. Khởi tạo Tài khoản người dùng (admin gộp Phòng ĐT, sv01..sv06 và gv01..gv30)
        var matKhauMacDinh = BamMatKhauHelper.BamMatKhau("123456");
        var danhSachTaiKhoan = new List<AppUser>
        {
            new() { Username = "admin", PasswordHash = matKhauMacDinh, FullName = "Quản trị viên Hệ thống (Phòng QLĐT)", Email = "admin@hvannd.edu.vn", Phone = "0989250395", Role = UserRole.Admin, IsActive = true }
        };

        for (int chiSoLop = 0; chiSoLop < danhSachLop.Count; chiSoLop++)
        {
            danhSachTaiKhoan.Add(new AppUser
            {
                Username = $"sv0{chiSoLop + 1}",
                PasswordHash = matKhauMacDinh,
                FullName = $"Học viên {danhSachLop[chiSoLop].Code}",
                Email = $"sv0{chiSoLop + 1}@hvannd.edu.vn",
                Phone = $"091000000{chiSoLop + 1}",
                Role = UserRole.SinhVien,
                ClassGroupId = danhSachLop[chiSoLop].Id,
                IsActive = true
            });
        }

        foreach (var giaoVien in danhSachGiaoVien)
        {
            var tenDangNhapGv = giaoVien.Code.ToLowerInvariant();
            if (!await csdl.Users.AnyAsync(u => u.Username == tenDangNhapGv))
            {
                danhSachTaiKhoan.Add(new AppUser
                {
                    Username = tenDangNhapGv,
                    PasswordHash = matKhauMacDinh,
                    FullName = giaoVien.FullName,
                    Email = giaoVien.Email,
                    Phone = giaoVien.Phone,
                    Role = UserRole.GiaoVien,
                    TeacherId = giaoVien.Id,
                    IsActive = true
                });
            }
        }

        csdl.Users.AddRange(danhSachTaiKhoan);
        await csdl.SaveChangesAsync();

        // 8. Cấu hình khung giờ chuẩn (4 tiết Sáng + 4 tiết Chiều)
        csdl.ScheduleConfigs.Add(new ScheduleConfig
        {
            AcademicTermId = namHoc2026.Id,
            MorningPeriods = 4,
            AfternoonPeriods = 4,
            AllowedRegularDays = "2,3,4,5,6",
            AllowSaturdayMakeup = true,
            SaturdayAllowedSessions = "Sang",
            AllowSunday = false,
            MaxPeriodsPerDayPerTeacher = 8,
            SoftWeightMinimizeGaps = 10,
            SoftWeightBalanceTeacherLoad = 8,
            SoftWeightMinimalDisruption = 15
        });

        // 9. Các mốc nghỉ lễ & sự kiện năm học 52 tuần (lưu theo khoảng Từ ngày → Đến ngày)
        csdl.AnnualCalendarEvents.AddRange(
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2026, 8, 3),  EndDate = new DateTime(2026, 8, 3),  Title = "Sinh hoạt chính trị đầu năm", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2026, 8, 19), EndDate = new DateTime(2026, 8, 19), Title = "Nghỉ 19/8", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2026, 9, 1),  EndDate = new DateTime(2026, 9, 2),  Title = "Nghỉ lễ 2/9", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2026, 11, 20), EndDate = new DateTime(2026, 11, 20), Title = "Kỷ niệm 20/11", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2027, 1, 1),  EndDate = new DateTime(2027, 1, 1),  Title = "Nghỉ Tết Dương lịch", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2027, 1, 25), EndDate = new DateTime(2027, 2, 14), Title = "Nghỉ Tết Nguyên Đán", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2027, 4, 16), EndDate = new DateTime(2027, 4, 16), Title = "Nghỉ Giỗ Tổ Hùng Vương (10/3 AL)", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2027, 4, 30), EndDate = new DateTime(2027, 5, 3),  Title = "Nghỉ lễ 30/4 – 01/5", BlocksClasses = true },
            new AnnualCalendarEvent { AcademicTermId = namHoc2026.Id, StartDate = new DateTime(2027, 7, 5),  EndDate = new DateTime(2027, 8, 1),  Title = "Nghỉ hè 2026-2027", BlocksClasses = true }
        );

        // 10. Khởi tạo Chương trình đào tạo dùng chung theo Chuyên ngành + Khóa đào tạo (không tạo bản sao theo từng lớp)
        var danhSachChuongTrinhMau = new List<TrainingProgram>
        {
            new() { Code = "CTĐT D56 – ANM", MajorCode = "ANM", MajorName = "An ninh mạng và phòng chống tội phạm", CohortName = "D56", VersionName = "Phiên bản 1 – Đang áp dụng", AcademicTermId = namHoc2026.Id, IsActive = true },
            new() { Code = "CTĐT D56 – CNTT", MajorCode = "CNTT", MajorName = "Công nghệ thông tin", CohortName = "D56", VersionName = "Phiên bản 1 – Đang áp dụng", AcademicTermId = namHoc2026.Id, IsActive = true },
            new() { Code = "CTĐT D56 – KTPM", MajorCode = "KTPM", MajorName = "Kỹ thuật phần mềm", CohortName = "D56", VersionName = "Phiên bản 1 – Đang áp dụng", AcademicTermId = namHoc2026.Id, IsActive = true }
        };
        csdl.TrainingPrograms.AddRange(danhSachChuongTrinhMau);
        await csdl.SaveChangesAsync();

        // 11. Phân công 15 môn cho cả 6 lớp (90 phân công), cân bằng tải cho 30 giáo viên
        var keHoachPhanCongMon = new (Subject MonHoc, int DotHoc, int SoTietMoiTuan, int SoTietMoiCa, int[] ChiSoGiaoVien)[]
        {
            (monNgoaiNgu3,       1, 8,  2, new[] { 10, 11, 12 }),
            (monQuocPhong,       1, 8,  2, new[] { 13, 14, 24 }),
            (monCoQuanDacBiet,   1, 4,  2, new[] { 18, 19 }),
            (monCoSoToan,        2, 8,  2, new[] { 1, 22, 25 }),
            (monCoSoDuLieu,      3, 8,  2, new[] { 0, 7, 25 }),
            (monThucTeChinhTri,  9, 16, 2, new[] { 27, 28, 29 }),
            (monCauTrucDuLieu,   4, 8,  2, new[] { 0, 1, 25 }),
            (monPhanTichHeThong, 4, 8,  2, new[] { 4, 22, 26 }),
            (monMangMayTinh,     5, 8,  2, new[] { 3, 8, 26 }),
            (monCoSoAnToan,      5, 8,  2, new[] { 2, 23, 5 }),
            (monQuanTriMang,     6, 8,  2, new[] { 3, 8, 26 }),
            (monQuanLyNhaNuoc,   6, 8,  2, new[] { 20, 21, 18 }),
            (monVoThuat,         7, 24, 3, new[] { 13, 14, 15, 16, 17, 24 }),
            (monXuLyMaDoc,       8, 8,  2, new[] { 5, 9, 23 }),
            (monVanDeMoi,        8, 8,  2, new[] { 6, 4, 26 })
        };

        foreach (var chuongTrinh in danhSachChuongTrinhMau)
        {
            foreach (var cauHinhMon in keHoachPhanCongMon)
            {
                csdl.CurriculumItems.Add(new CurriculumItem
                {
                    AcademicTermId = namHoc2026.Id,
                    TrainingProgramId = chuongTrinh.Id,
                    ClassGroupId = null,
                    SubjectId = cauHinhMon.MonHoc.Id,
                    Semester = cauHinhMon.DotHoc is 1 or 2 or 3 or 9 ? "HK1" : "HK2",
                    Credits = cauHinhMon.MonHoc.Credits,
                    PlannedTotalPeriods = cauHinhMon.MonHoc.DefaultTotalPeriods,
                    PeriodsPerWeek = cauHinhMon.SoTietMoiTuan,
                    RoomType = cauHinhMon.MonHoc.DefaultRoomType,
                    IsRequired = cauHinhMon.MonHoc.ShortCode != "VĐM",
                    Notes = $"Đợt {cauHinhMon.DotHoc} - {chuongTrinh.Code}"
                });
            }
        }

        var danhSachPhanCong = new List<TeachingAssignment>();
        for (int chiSoLop = 0; chiSoLop < danhSachLop.Count; chiSoLop++)
        {
            var lopHoc = danhSachLop[chiSoLop];
            foreach (var cauHinhMon in keHoachPhanCongMon)
            {
                int chiSoGv = cauHinhMon.ChiSoGiaoVien[chiSoLop % cauHinhMon.ChiSoGiaoVien.Length];
                var giaoVienPhuTrach = danhSachGiaoVien[chiSoGv];

                danhSachPhanCong.Add(new TeachingAssignment
                {
                    AcademicTermId = namHoc2026.Id,
                    ClassGroupId = lopHoc.Id,
                    SubjectId = cauHinhMon.MonHoc.Id,
                    TeacherId = giaoVienPhuTrach.Id,
                    PeriodsPerWeek = cauHinhMon.SoTietMoiTuan,
                    TotalPeriods = cauHinhMon.MonHoc.DefaultTotalPeriods,
                    SessionLength = cauHinhMon.SoTietMoiCa,
                    RequiredRoomType = cauHinhMon.MonHoc.DefaultRoomType,
                    RequiredRoomCapacity = lopHoc.StudentCount,
                    PreferredPhase = cauHinhMon.DotHoc
                });
            }
        }
        csdl.TeachingAssignments.AddRange(danhSachPhanCong);

        csdl.TeacherUnavailabilities.AddRange(
            new TeacherUnavailability { AcademicTermId = namHoc2026.Id, TeacherId = danhSachGiaoVien[0].Id, DayOfWeek = 2, StartPeriod = 1, EndPeriod = 4, Reason = "Họp giao ban Khoa NV7 sáng Thứ 2", IsApproved = true },
            new TeacherUnavailability { AcademicTermId = namHoc2026.Id, TeacherId = danhSachGiaoVien[2].Id, DayOfWeek = 4, StartPeriod = 5, EndPeriod = 8, Reason = "Nghiên cứu khoa học chiều Thứ 4", IsApproved = true },
            new TeacherUnavailability { AcademicTermId = namHoc2026.Id, TeacherId = danhSachGiaoVien[10].Id, DayOfWeek = 6, StartPeriod = 5, EndPeriod = 8, Reason = "Bồi dưỡng chuyên môn chiều Thứ 6", IsApproved = true }
        );

        await csdl.SaveChangesAsync();

        // 12. Chạy thuật toán xếp lịch học chính khóa 52 tuần, ký số PNG công bố & xếp riêng Lịch thi
        var dichVuXepLich = phamViDichVu.ServiceProvider.GetRequiredService<DichVuXepLichTuDong>();
        var dichVuQuyTrinh = phamViDichVu.ServiceProvider.GetRequiredService<DichVuQuyTrinhThoiKhoaBieu>();
        var taiKhoanAdmin = await csdl.Users.FirstAsync(u => u.Username == "admin");

        var ketQuaXepLich = await dichVuXepLich.XepLichTuDongCaNamAsync(
            namHoc2026.Id,
            taiKhoanAdmin.Id,
            "Lịch giảng dạy Năm học 2026-2027 (Chính thức)");

        if (ketQuaXepLich.ThanhCong && ketQuaXepLich.PhienBanLich is not null)
        {
            byte[]? anhChuKyMau = null;
            var duongDanChuKyMau = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "chu-ky-mau.png"),
                Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", "chu-ky-mau.png"),
                @"C:\Users\MSI\Desktop\BIG EXERCISE\BaiTapLon\wwwroot\images\chu-ky-mau.png"
            }.FirstOrDefault(File.Exists);
            if (duongDanChuKyMau is not null)
                anhChuKyMau = await File.ReadAllBytesAsync(duongDanChuKyMau);

            await dichVuQuyTrinh.PheDuyetVaCongBoAsync(
                ketQuaXepLich.PhienBanLich.Id,
                taiKhoanAdmin.Id,
                anhChuKyMau,
                taiKhoanAdmin.FullName,
                "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT");
            await dichVuXepLich.XepLichThiTuDongChoLopAsync(namHoc2026.Id, maLopHoc: null, taiKhoanAdmin.Id);
        }
    }

    /// <summary>
    /// Nạp các đối tượng SQL Server (4 View, 5 Stored Procedure, 2 Trigger) từ tệp Database/02_Views_Procedures_Triggers.sql.
    /// Sử dụng DbCommand trực tiếp (không dùng ExecuteSqlRawAsync) để tránh lỗi System.FormatException khi SQL có dấu ngoặc nhọn JSON {}.
    /// </summary>
    private static async Task DamBaoDoiTuongSqlServerAsync(UngDungDbContext csdl)
    {
        var danhSachDuongDanThu = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "02_Views_Procedures_Triggers.sql")),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "Database", "02_Views_Procedures_Triggers.sql")),
            @"C:\Users\MSI\Desktop\BIG EXERCISE\Database\02_Views_Procedures_Triggers.sql"
        };

        var duongDanScript = danhSachDuongDanThu.FirstOrDefault(File.Exists);
        if (duongDanScript is null) return;

        var noiDungSql = await File.ReadAllTextAsync(duongDanScript);
        var cacKhoiLenhSql = Regex.Split(noiDungSql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

        var ketNoiSql = csdl.Database.GetDbConnection();
        bool phaiDongKetNoi = ketNoiSql.State != ConnectionState.Open;
        if (phaiDongKetNoi)
            await ketNoiSql.OpenAsync();

        try
        {
            foreach (var khoiLenh in cacKhoiLenhSql)
            {
                var cauLenhSach = khoiLenh.Trim();
                if (string.IsNullOrWhiteSpace(cauLenhSach)) continue;

                // Bỏ qua khối lệnh chứa USE [TenDB] (kể cả có dòng chú thích -- phía trên) để chạy đúng trên CSDL đang kết nối
                if (Regex.IsMatch(cauLenhSach, @"^\s*USE\s+\[", RegexOptions.IgnoreCase | RegexOptions.Multiline)) continue;

                await using var lenhSql = ketNoiSql.CreateCommand();
                lenhSql.CommandText = cauLenhSach;
                lenhSql.CommandType = CommandType.Text;
                await lenhSql.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            if (phaiDongKetNoi && ketNoiSql.State == ConnectionState.Open)
                await ketNoiSql.CloseAsync();
        }
    }
}
