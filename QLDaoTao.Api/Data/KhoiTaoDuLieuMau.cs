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
    public static string ChonChuoiKetNoiKhaDung(string chuoiKetNoi)
    {
        try
        {
            var sb = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(chuoiKetNoi) { ConnectTimeout = 2, InitialCatalog = "master" };
            using var conn = new Microsoft.Data.SqlClient.SqlConnection(sb.ConnectionString);
            conn.Open();
            return chuoiKetNoi;
        }
        catch
        {
            var sb = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(chuoiKetNoi)
            {
                DataSource = "(localdb)\\MSSQLLocalDB",
                IntegratedSecurity = true,
                TrustServerCertificate = true,
                ConnectTimeout = 5
            };
            var testSb = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sb.ConnectionString) { InitialCatalog = "master" };
            try
            {
                using var conn = new Microsoft.Data.SqlClient.SqlConnection(testSb.ConnectionString);
                conn.Open();
                Console.WriteLine("[DB] Khong ket noi duoc SQL Server mac dinh, tu dong chuyen sang (localdb)\\MSSQLLocalDB.");
                sb.ConnectTimeout = 15;
                return sb.ConnectionString;
            }
            catch
            {
                return chuoiKetNoi;
            }
        }
    }

    public static async Task KhoiTaoNeuChuaCoAsync(IServiceProvider dichVuHeThong, bool napDuLieuMau = true)
    {
        await KhoiTaoVaNangCapAsync(dichVuHeThong, napDuLieuMau);
        // Khung toàn khóa nhận các môn còn thiếu từ chương trình hiện có, không ghi đè định mức đã sửa.
        var factory = dichVuHeThong.GetRequiredService<IDbContextFactory<UngDungDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("""
            ;WITH Nguon AS (
                SELECT ct.MaChuyenNganh, ct.TenKhoaDaoTao, m.MonHocId, m.TongTietKeHoach,
                       m.SoTietMoiTuan, m.LoaiPhong, m.HocKy,
                       ROW_NUMBER() OVER (PARTITION BY ct.MaChuyenNganh, ct.TenKhoaDaoTao, m.MonHocId
                           ORDER BY ct.DangApDung DESC, ct.DaChot DESC, m.Id DESC) AS rn
                FROM dbo.ChiTietChuongTrinhDaoTao m
                JOIN dbo.ChuongTrinhDaoTao ct ON ct.Id = m.ChuongTrinhDaoTaoId
                WHERE m.TongTietKeHoach > 0 AND m.SoTietMoiTuan BETWEEN 1 AND 48
            )
            INSERT dbo.MonChuongTrinhKhung(MajorCode, CohortName, SubjectId, TotalPeriods, PeriodsPerWeek, RoomType, SemesterNumber)
            SELECT MaChuyenNganh, TenKhoaDaoTao, MonHocId, TongTietKeHoach, SoTietMoiTuan, LoaiPhong,
                   CASE WHEN HocKy = 'HK2' THEN 2 ELSE 1 END
            FROM Nguon n WHERE rn = 1 AND NOT EXISTS (
                SELECT 1 FROM dbo.MonChuongTrinhKhung k WITH (UPDLOCK, HOLDLOCK)
                WHERE k.MajorCode = n.MaChuyenNganh AND k.CohortName = n.TenKhoaDaoTao AND k.SubjectId = n.MonHocId);
            """);
    }

    private static async Task KhoiTaoVaNangCapAsync(IServiceProvider dichVuHeThong, bool napDuLieuMau)
    {
        await using var phamViDichVu = dichVuHeThong.CreateAsyncScope();
        var nhaMayDb = phamViDichVu.ServiceProvider.GetRequiredService<IDbContextFactory<UngDungDbContext>>();
        await using var csdl = await nhaMayDb.CreateDbContextAsync();

        await csdl.Database.EnsureCreatedAsync();
        await csdl.Database.ExecuteSqlRawAsync(NangCapLich.Sql.Replace("{", "{{").Replace("}", "}}"));
        await csdl.Database.ExecuteSqlRawAsync(NangCapLich.SqlQlxl.Replace("{", "{{").Replace("}", "}}"));
        await csdl.Database.ExecuteSqlRawAsync(NangCapLich.SqlDbTkb.Replace("{", "{{").Replace("}", "}}"));
        await DamBaoDoiTuongSqlServerAsync(csdl);
        if (!napDuLieuMau)
        {
            if (!await csdl.Users.AnyAsync())
            {
                var config = phamViDichVu.ServiceProvider.GetRequiredService<IConfiguration>();
                var initialPassword = config["Bootstrap:AdminPassword"];
                if (string.IsNullOrWhiteSpace(initialPassword) || initialPassword.Length < 12)
                    throw new InvalidOperationException("Cơ sở dữ liệu mới yêu cầu Bootstrap__AdminPassword (tối thiểu 12 ký tự).");
                csdl.Users.Add(new AppUser
                {
                    Username = "admin", FullName = "Quản trị hệ thống", Role = UserRole.Admin,
                    PasswordHash = BamMatKhauHelper.BamMatKhau(initialPassword),
                    IsActive = true, MustChangePassword = true, SecurityStamp = Guid.NewGuid().ToString("N")
                });
                await csdl.SaveChangesAsync();
            }
            return;
        }

        if (await csdl.Users.AnyAsync())
        {
            await DamBaoTaiKhoanLanhDaoAsync(csdl);
            await DamBaoDuLieuNangCapAsync(csdl);
            return;
        }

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

        // 5. Khởi tạo 22 Môn học (11 môn chung, 1 môn nền tảng chung ANM/CNTT, 10 môn đặc thù riêng từng chuyên ngành)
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
        var monDieuTraSo = new Subject { Code = "SUB16", ShortCode = "ĐTS", Name = "Điều tra số và thu thập chứng cứ điện tử", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Phòng máy" };
        var monKiemThuXamNhap = new Subject { Code = "SUB17", ShortCode = "KTXN", Name = "Kiểm thử xâm nhập và phòng thủ mạng", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Phòng máy" };
        var monMatMaHoc = new Subject { Code = "SUB18", ShortCode = "MMH", Name = "Mật mã học ứng dụng và bảo mật hệ thống", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Thi viết" };
        var monDienToanDamMay = new Subject { Code = "SUB19", ShortCode = "ĐTĐM", Name = "Điện toán đám mây và khai phá dữ liệu", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Phòng máy" };
        var monKienTrucPhanMem = new Subject { Code = "SUB20", ShortCode = "KTPM", Name = "Kiến trúc và thiết kế phần mềm", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.LyThuyet, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Thi viết" };
        var monKiemThuChatLuong = new Subject { Code = "SUB21", ShortCode = "KTCL", Name = "Kiểm thử và đảm bảo chất lượng phần mềm", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Phòng máy" };
        var monPhatTrienUngDung = new Subject { Code = "SUB22", ShortCode = "PTUD", Name = "Phát triển ứng dụng Web và Di động", Credits = 2, DefaultTotalPeriods = 42, DefaultRoomType = RoomType.PhongMay, DepartmentId = khoaNv7.Id, HasFinalExam = true, ExamFormat = "Phòng máy" };

        csdl.Subjects.AddRange(
            monNgoaiNgu3, monVoThuat, monQuocPhong, monCoSoToan, monCauTrucDuLieu, monCoSoDuLieu, monPhanTichHeThong,
            monCoSoAnToan, monMangMayTinh, monQuanTriMang, monCoQuanDacBiet, monXuLyMaDoc, monQuanLyNhaNuoc, monVanDeMoi, monThucTeChinhTri,
            monDieuTraSo, monKiemThuXamNhap, monMatMaHoc, monDienToanDamMay, monKienTrucPhanMem, monKiemThuChatLuong, monPhatTrienUngDung);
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

        // 7. Khởi tạo Tài khoản người dùng (admin, lanhdao, sv01..sv06 và gv01..gv30)
        var matKhauMacDinh = BamMatKhauHelper.BamMatKhau("123456");
        var danhSachTaiKhoan = new List<AppUser>
        {
            new() { Username = "admin", PasswordHash = matKhauMacDinh, FullName = "Quản trị viên Hệ thống (Phòng QLĐT)", Email = "admin@hvannd.edu.vn", Phone = "0989250395", Role = UserRole.Admin, IsActive = true, MustChangePassword = true, SecurityStamp = Guid.NewGuid().ToString("N") },
            TaoTaiKhoanLanhDaoMacDinh(matKhauMacDinh)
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
                IsActive = true,
                MustChangePassword = true,
                SecurityStamp = Guid.NewGuid().ToString("N")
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
                    IsActive = true,
                    MustChangePassword = true,
                    SecurityStamp = Guid.NewGuid().ToString("N")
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

        // 11. Phân công theo CTĐT từng chuyên ngành: ANM (16 môn), CNTT (15 môn), KTPM (14 môn) — tổng 92 phân công
        string[] tatCaNganh = ["ANM", "CNTT", "KTPM"];
        string[] nganhAnmCntt = ["ANM", "CNTT"];
        string[] riengAnm = ["ANM"];
        string[] riengCntt = ["CNTT"];
        string[] riengKtpm = ["KTPM"];

        var keHoachPhanCongMon = new (Subject MonHoc, int DotHoc, int SoTietMoiTuan, int SoTietMoiCa, int[] ChiSoGiaoVien, string[] ChuyenNganh, bool BatBuoc)[]
        {
            // 11 môn chung cho cả 3 chuyên ngành
            (monNgoaiNgu3,         1, 8,  2, new[] { 10, 11, 12 }, tatCaNganh, true),
            (monQuocPhong,         1, 8,  2, new[] { 13, 14, 24 }, tatCaNganh, true),
            (monCoQuanDacBiet,     1, 4,  2, new[] { 18, 19 },     tatCaNganh, true),
            (monCoSoToan,          2, 8,  2, new[] { 1, 22, 25 },  tatCaNganh, true),
            (monCoSoDuLieu,        3, 8,  2, new[] { 0, 7, 25 },   tatCaNganh, true),
            (monThucTeChinhTri,    9, 16, 2, new[] { 27, 28, 29 }, tatCaNganh, true),
            (monCauTrucDuLieu,     4, 8,  2, new[] { 0, 1, 25 },   tatCaNganh, true),
            (monPhanTichHeThong,   4, 8,  2, new[] { 4, 22, 26 },  tatCaNganh, true),
            (monMangMayTinh,       5, 8,  2, new[] { 3, 8, 26 },   tatCaNganh, true),
            (monQuanLyNhaNuoc,     6, 8,  2, new[] { 20, 21, 18 }, tatCaNganh, true),
            (monVoThuat,           7, 24, 3, new[] { 13, 14, 15, 16, 17, 24 }, tatCaNganh, true),
            // 1 môn nền tảng chung ANM & CNTT
            (monCoSoAnToan,        5, 8,  2, new[] { 2, 23, 5 },   nganhAnmCntt, true),
            // Môn đặc thù chuyên ngành ANM (4 môn -> tổng 16 môn, 36 TC, 851 tiết)
            (monMatMaHoc,          4, 8,  2, new[] { 2, 23, 1 },   riengAnm, false),
            (monDieuTraSo,         6, 8,  2, new[] { 2, 5, 9 },    riengAnm, true),
            (monXuLyMaDoc,         8, 8,  2, new[] { 5, 9, 23 },   riengAnm, true),
            (monKiemThuXamNhap,    8, 8,  2, new[] { 2, 3, 8 },    riengAnm, true),
            // Môn đặc thù chuyên ngành CNTT (3 môn -> tổng 15 môn, 34 TC, 809 tiết)
            (monQuanTriMang,       6, 8,  2, new[] { 3, 8, 26 },   riengCntt, true),
            (monVanDeMoi,          8, 8,  2, new[] { 6, 4, 26 },   riengCntt, false),
            (monDienToanDamMay,    8, 8,  2, new[] { 6, 7, 25 },   riengCntt, true),
            // Môn đặc thù chuyên ngành KTPM (3 môn -> tổng 14 môn, 32 TC, 767 tiết)
            (monKienTrucPhanMem,   5, 8,  2, new[] { 4, 22, 0 },   riengKtpm, true),
            (monKiemThuChatLuong,  6, 8,  2, new[] { 4, 6, 7 },    riengKtpm, true),
            (monPhatTrienUngDung,  8, 8,  2, new[] { 0, 7, 25 },   riengKtpm, true)
        };

        foreach (var chuongTrinh in danhSachChuongTrinhMau)
        {
            foreach (var cauHinhMon in keHoachPhanCongMon.Where(m => m.ChuyenNganh.Contains(chuongTrinh.MajorCode)))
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
                    IsRequired = cauHinhMon.BatBuoc,
                    Notes = $"Đợt {cauHinhMon.DotHoc} - {chuongTrinh.Code}"
                });
            }
        }

        var danhSachPhanCong = new List<TeachingAssignment>();
        for (int chiSoLop = 0; chiSoLop < danhSachLop.Count; chiSoLop++)
        {
            var lopHoc = danhSachLop[chiSoLop];
            foreach (var cauHinhMon in keHoachPhanCongMon.Where(m => m.ChuyenNganh.Contains(lopHoc.MajorCode)))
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
        await DamBaoDuLieuNangCapAsync(csdl);

        // 12. Chạy thuật toán xếp lịch học chính khóa 52 tuần, ký số PNG công bố & xếp riêng Lịch thi
        var dichVuXepLich = phamViDichVu.ServiceProvider.GetRequiredService<DichVuXepLichTuDong>();
        var dichVuQuyTrinh = phamViDichVu.ServiceProvider.GetRequiredService<DichVuQuyTrinhThoiKhoaBieu>();
        var taiKhoanAdmin = await csdl.Users.FirstAsync(u => u.Username == "admin");

        var ketQuaXepLich = await dichVuXepLich.XepLichTuDongCaNamAsync(
            namHoc2026.Id,
            taiKhoanAdmin.Id,
            "Lịch giảng dạy Năm học 2026-2027 (Chính thức)", kemThi: true);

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

            var submit = await dichVuQuyTrinh.TrinhPheDuyetAsync(ketQuaXepLich.PhienBanLich.Id, taiKhoanAdmin.Id);
            if (!submit.ThanhCong) throw new InvalidOperationException(submit.ThongBao);
            await dichVuQuyTrinh.PheDuyetVaCongBoAsync(
                ketQuaXepLich.PhienBanLich.Id,
                taiKhoanAdmin.Id,
                anhChuKyMau,
                taiKhoanAdmin.FullName,
                "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT");

            var dotMacDinh = await csdl.TimetablePlans.FirstOrDefaultAsync(p => p.AcademicTermId == namHoc2026.Id);
            if (dotMacDinh is not null && dotMacDinh.TimetableVersionId is null)
            {
                dotMacDinh.TimetableVersionId = ketQuaXepLich.PhienBanLich.Id;
                dotMacDinh.CurrentStep = WorkflowStep.HieuChinhCongBo;
                await csdl.SaveChangesAsync();
            }
        }
    }

    private static AppUser TaoTaiKhoanLanhDaoMacDinh(string matKhauBam) => new()
    {
        Username = "lanhdao",
        PasswordHash = matKhauBam,
        FullName = "Đại tá TS. Nguyễn Minh Tuấn (Trưởng Phòng QLĐT)",
        Email = "lanhdao@hvannd.edu.vn",
        Phone = "0989000002",
        Role = UserRole.LanhDao,
        IsActive = true,
        MustChangePassword = true,
        SecurityStamp = Guid.NewGuid().ToString("N")
    };

    private static async Task DamBaoTaiKhoanLanhDaoAsync(UngDungDbContext csdl)
    {
        if (await csdl.Users.AnyAsync(u => u.Role == UserRole.LanhDao || u.Username == "lanhdao"))
            return;

        csdl.Users.Add(TaoTaiKhoanLanhDaoMacDinh(BamMatKhauHelper.BamMatKhau("123456")));
        await csdl.SaveChangesAsync();
    }

    public static async Task DamBaoDuLieuNangCapAsync(UngDungDbContext csdl)
    {
        bool changed = false;

        // 1. Bảo đảm mọi tài khoản có SecurityStamp hợp lệ
        var usersNoStamp = await csdl.Users.Where(u => u.SecurityStamp == null || u.SecurityStamp == "").ToListAsync();
        foreach (var u in usersNoStamp)
        {
            u.SecurityStamp = Guid.NewGuid().ToString("N");
            changed = true;
        }

        // 2. Bảo đảm mỗi năm học có bảng Đợt học (DotHocNamHoc)
        var terms = await csdl.AcademicTerms.ToListAsync();
        foreach (var term in terms)
        {
            if (await csdl.StudyPhases.AnyAsync(p => p.AcademicTermId == term.Id)) continue;
            int maxW = Math.Max(1, term.TotalWeeks);
            var defaults = new (int SoDot, string TenDot, int BatDau, int KetThuc)[]
            {
                (1, "HK1 xuyên suốt", 1, Math.Min(15, maxW)),
                (2, "HK1 đầu", 1, Math.Min(7, maxW)),
                (3, "HK1 cuối", Math.Min(8, maxW), Math.Min(15, maxW)),
                (9, "Thực tế chính trị xã hội", Math.Min(17, maxW), Math.Min(19, maxW)),
                (4, "Giữa năm", Math.Min(20, maxW), Math.Min(25, maxW)),
                (5, "HK2 đầu", Math.Min(29, maxW), Math.Min(33, maxW)),
                (6, "HK2 giữa", Math.Min(34, maxW), Math.Min(38, maxW)),
                (7, "Võ thuật tập trung", Math.Min(39, maxW), Math.Min(42, maxW)),
                (8, "HK2 cuối", Math.Min(43, maxW), Math.Min(47, maxW))
            };
            foreach (var d in defaults)
            {
                if (d.BatDau > d.KetThuc) continue;
                csdl.StudyPhases.Add(new StudyPhase
                {
                    AcademicTermId = term.Id,
                    PhaseNumber = d.SoDot,
                    Name = d.TenDot,
                    StartWeek = d.BatDau,
                    EndWeek = d.KetThuc,
                    ScopeNote = "Toàn trường"
                });
            }
            changed = true;
        }

        // 3. Bảo đảm bảng GiaoVienMonHoc được điền đúng chuyên môn (không cho phép thay chéo chuyên môn trong Khoa NV7)
        if (!await csdl.TeacherSubjects.AnyAsync())
        {
            var teachers = await csdl.Teachers.ToListAsync();
            var subjects = await csdl.Subjects.Include(s => s.Department).ToListAsync();
            var assignments = await csdl.TeachingAssignments.AsNoTracking().ToListAsync();

            var pairs = new HashSet<(int TeacherId, int SubjectId)>();
            var primaryPairs = new HashSet<(int TeacherId, int SubjectId)>();

            foreach (var a in assignments)
            {
                pairs.Add((a.TeacherId, a.SubjectId));
                primaryPairs.Add((a.TeacherId, a.SubjectId));
            }

            // Ánh xạ chuyên môn chuẩn theo mã GV và mã viết tắt môn học
            var specialtyMap = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["CSDL"] = ["GV01", "GV08", "GV26"],
                ["CST"] = ["GV01", "GV02", "GV23", "GV26"],
                ["CTDL"] = ["GV01", "GV02", "GV23", "GV26"],
                ["PTHT"] = ["GV05", "GV23", "GV07"],
                ["CSAT"] = ["GV03", "GV24", "GV06"],
                ["MMT"] = ["GV04", "GV09", "GV27"],
                ["QTM"] = ["GV04", "GV09", "GV27"],
                ["XLMĐ"] = ["GV06", "GV10", "GV24"],
                ["VĐM"] = ["GV05", "GV07", "GV27"],
                ["ĐTS"] = ["GV03", "GV06", "GV10"],
                ["KTXN"] = ["GV03", "GV04", "GV09"],
                ["MMH"] = ["GV02", "GV03", "GV24"],
                ["ĐTĐM"] = ["GV07", "GV08", "GV26"],
                ["KTPM"] = ["GV01", "GV05", "GV23"],
                ["KTCL"] = ["GV05", "GV07", "GV08"],
                ["PTUD"] = ["GV01", "GV08", "GV26"]
            };

            var teacherByCode = teachers.ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
            foreach (var sub in subjects)
            {
                if (specialtyMap.TryGetValue(sub.ShortCode, out var gvCodes))
                {
                    foreach (var code in gvCodes)
                    {
                        if (teacherByCode.TryGetValue(code, out var t))
                            pairs.Add((t.Id, sub.Id));
                    }
                }
                else
                {
                    // Các khoa chuyên biệt (NN, QSVT, LLCT, NV6): các GV cùng khoa đủ điều kiện dạy môn của khoa
                    foreach (var t in teachers.Where(x => x.DepartmentId == sub.DepartmentId))
                        pairs.Add((t.Id, sub.Id));
                }
            }

            foreach (var (tid, sid) in pairs)
            {
                csdl.TeacherSubjects.Add(new TeacherSubject
                {
                    TeacherId = tid,
                    SubjectId = sid,
                    IsPrimary = primaryPairs.Contains((tid, sid))
                });
            }
            await csdl.SaveChangesAsync();
            changed = true;
        }

        // 4. Cập nhật hình thức thi mặc định theo loại phòng cho các môn phòng máy / thực hành nếu đang để mặc định
        var examSubs = await csdl.Subjects.Where(s => s.ExamFormat == "Thi viết" && s.DefaultRoomType != RoomType.LyThuyet).ToListAsync();
        foreach (var s in examSubs)
        {
            s.ExamFormat = s.DefaultRoomType == RoomType.PhongMay ? "Phòng máy" : "Thực hành";
            changed = true;
        }

        // 5. Bảo đảm 5 tài khoản đại diện Khoa (UserRole.Khoa, mật khẩu 123456)
        var khoaAccounts = new (string Username, string DeptCode, string FullName)[]
        {
            ("khoa_nv7", "NV7", "Giáo vụ Khoa Nghiệp vụ 7 (CNTT & ANM)"),
            ("khoa_nn", "NN", "Giáo vụ Khoa Ngoại ngữ"),
            ("khoa_qsvt", "QSVT", "Giáo vụ Khoa Quân sự - Võ thuật"),
            ("khoa_nv6", "NV6", "Giáo vụ Khoa Nghiệp vụ 6"),
            ("khoa_llct", "LLCT", "Giáo vụ Khoa LLCT & KHXHNV")
        };
        var depts = await csdl.Departments.ToListAsync();
        var existingUsernames = (await csdl.Users.Select(u => u.Username).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var defaultHash = BamMatKhauHelper.BamMatKhau("123456");
        foreach (var ka in khoaAccounts)
        {
            if (existingUsernames.Contains(ka.Username)) continue;
            var dept = depts.FirstOrDefault(d => d.Code.Equals(ka.DeptCode, StringComparison.OrdinalIgnoreCase));
            if (dept is null) continue;
            csdl.Users.Add(new AppUser
            {
                Username = ka.Username,
                PasswordHash = defaultHash,
                FullName = ka.FullName,
                Email = $"{ka.Username}@hvannd.edu.vn",
                Phone = "0989100000",
                Role = UserRole.Khoa,
                DepartmentId = dept.Id,
                IsActive = true,
                MustChangePassword = false,
                SecurityStamp = Guid.NewGuid().ToString("N")
            });
            changed = true;
        }

        // 6. Bảo đảm dữ liệu mẫu CTK Mức 2 (Bài học & GV giảng dạy bài)
        if (!await csdl.Lessons.AnyAsync())
        {
            var allSubs = await csdl.Subjects.ToListAsync();
            var lessonSeed = new Dictionary<string, (string Title, int Periods, RoomType Room)[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["CSDL"] = [
                    ("Bài 1: Tổng quan & Mô hình dữ liệu quan hệ", 12, RoomType.LyThuyet),
                    ("Bài 2: Đại số quan hệ & Ngôn ngữ SQL", 16, RoomType.PhongMay),
                    ("Bài 3: Chuẩn hóa lược đồ CSDL & Phụ thuộc hàm", 14, RoomType.LyThuyet),
                    ("Bài 4: Giao dịch, Khóa & An toàn dữ liệu", 12, RoomType.PhongMay),
                    ("Bài 5: Tối ưu hóa truy vấn & Thực hành tổng hợp", 8, RoomType.PhongMay)
                ],
                ["CSAT"] = [
                    ("Bài 1: Khái niệm cơ bản về An toàn thông tin", 10, RoomType.LyThuyet),
                    ("Bài 2: Mật mã đối xứng & Bất đối xứng", 12, RoomType.LyThuyet),
                    ("Bài 3: Hàm băm, Chữ ký số & PKI", 10, RoomType.LyThuyet),
                    ("Bài 4: Kiểm soát truy cập & Chính sách bảo mật", 10, RoomType.LyThuyet)
                ],
                ["MMT"] = [
                    ("Bài 1: Kiến trúc phân tầng OSI & TCP/IP", 10, RoomType.LyThuyet),
                    ("Bài 2: Địa chỉ IP, Chia mạng con & Định tuyến", 12, RoomType.PhongMay),
                    ("Bài 3: Giao thức tầng giao vận & Ứng dụng", 10, RoomType.LyThuyet),
                    ("Bài 4: Thực hành cấu hình thiết bị mạng", 10, RoomType.PhongMay)
                ],
                ["NN3"] = [
                    ("Unit 1: Law Enforcement & Cybersecurity Terminology", 20, RoomType.LyThuyet),
                    ("Unit 2: Digital Forensics & Evidence Handling", 20, RoomType.LyThuyet),
                    ("Unit 3: Incident Response & Reporting", 20, RoomType.LyThuyet),
                    ("Unit 4: International Police Cooperation", 20, RoomType.LyThuyet),
                    ("Unit 5: Oral Defense & Technical Presentation", 20, RoomType.LyThuyet)
                ]
            };

            var addedLessons = new List<Lesson>();
            foreach (var kv in lessonSeed)
            {
                var sub = allSubs.FirstOrDefault(s => s.ShortCode.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                if (sub is null) continue;
                int stt = 1;
                foreach (var item in kv.Value)
                {
                    var lesson = new Lesson
                    {
                        SubjectId = sub.Id,
                        OrderIndex = stt++,
                        Title = item.Title,
                        Periods = item.Periods,
                        RoomType = item.Room,
                        HostDepartmentId = sub.DepartmentId
                    };
                    csdl.Lessons.Add(lesson);
                    addedLessons.Add(lesson);
                }
            }
            if (addedLessons.Count > 0)
            {
                await csdl.SaveChangesAsync();
                changed = true;
            }
        }

        // Bổ sung idempotent phân công GV–bài học nếu chưa có dữ liệu (tự phục hồi cả CSDL cũ bị thiếu)
        if (!await csdl.TeacherLessons.AnyAsync() && await csdl.Lessons.AnyAsync())
        {
            var allLessons = await csdl.Lessons.AsNoTracking().ToListAsync();
            var tsList = await csdl.TeacherSubjects.AsNoTracking().ToListAsync();
            var addedTl = 0;
            foreach (var l in allLessons)
            {
                var tIds = tsList.Where(x => x.SubjectId == l.SubjectId)
                    .Select(x => (x.TeacherId, x.IsPrimary))
                    .Distinct()
                    .ToList();
                foreach (var (tid, isPri) in tIds)
                {
                    csdl.TeacherLessons.Add(new TeacherLesson { LessonId = l.Id, TeacherId = tid, IsPrimary = isPri });
                    addedTl++;
                }
            }
            if (addedTl > 0) changed = true;
        }

        // 7. Bảo đảm mỗi năm học có ít nhất 1 Đợt xếp TKB 7 bước mặc định
        if (!await csdl.TimetablePlans.AnyAsync())
        {
            var curTerm = terms.FirstOrDefault(t => t.IsCurrent) ?? terms.FirstOrDefault();
            if (curTerm is not null)
            {
                var clsIds = await csdl.ClassGroups.Where(c => c.ClassType == ClassType.Thuong).Select(c => c.Id).ToListAsync();
                var pubVer = await csdl.TimetableVersions
                    .Where(v => v.AcademicTermId == curTerm.Id)
                    .OrderByDescending(v => v.Status == TimetableStatus.Published)
                    .ThenByDescending(v => v.Id)
                    .FirstOrDefaultAsync();
                csdl.TimetablePlans.Add(new TimetablePlan
                {
                    AcademicTermId = curTerm.Id,
                    Name = $"Đợt xếp TKB Toàn khóa {curTerm.AcademicYear}",
                    CurrentStep = pubVer is not null ? WorkflowStep.HieuChinhCongBo : WorkflowStep.KhoiTao,
                    Semester1Start = curTerm.StartDate,
                    Semester1End = curTerm.StartDate.AddDays(19 * 7 - 1),
                    Exam1Start = curTerm.StartDate.AddDays(19 * 7),
                    Exam1End = curTerm.StartDate.AddDays(21 * 7 - 1),
                    Semester2Start = curTerm.StartDate.AddDays(25 * 7),
                    Semester2End = curTerm.StartDate.AddDays(47 * 7 - 1),
                    Exam2Start = curTerm.StartDate.AddDays(47 * 7),
                    Exam2End = curTerm.StartDate.AddDays(50 * 7 - 1),
                    Coordinators = "Phòng Quản lý đào tạo (C500)",
                    ClassIdsJson = System.Text.Json.JsonSerializer.Serialize(clsIds),
                    IsTeacherAssignmentLocked = pubVer is not null,
                    TimetableVersionId = pubVer?.Id,
                    Notes = "Đợt xếp lịch chuẩn 52 tuần khởi tạo tự động."
                });
                changed = true;
            }
        }

        // 8. Bổ sung Giám thị 2 cho các ca thi đã có nhưng chưa phân GiamThi2Id
        var examSlotsNoGt2 = await csdl.ScheduleSlots
            .Where(s => s.IsExam && s.SecondProctorId == null && s.Status != SlotStatus.CancelledByEvent)
            .ToListAsync();
        if (examSlotsNoGt2.Count > 0)
        {
            var allTeacherRows = await csdl.Teachers.AsNoTracking().Include(t => t.Department).OrderBy(t => t.Id).ToListAsync();
            var subjectDeptMap = await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.DepartmentId);
            var versionIds = examSlotsNoGt2.Select(s => s.TimetableVersionId).Distinct().ToList();
            var allVersionSlots = await csdl.ScheduleSlots
                .Where(s => versionIds.Contains(s.TimetableVersionId) && s.Status != SlotStatus.CancelledByEvent)
                .ToListAsync();

            foreach (var ex in examSlotsNoGt2)
            {
                int prefDeptId = subjectDeptMap.GetValueOrDefault(ex.SubjectId);
                int endP = ex.StartPeriod + ex.PeriodCount - 1;
                var busyIds = allVersionSlots
                    .Where(o => o.TimetableVersionId == ex.TimetableVersionId
                             && o.WeekNumber == ex.WeekNumber
                             && o.DayOfWeek == ex.DayOfWeek
                             && o.StartPeriod <= endP
                             && ex.StartPeriod <= o.StartPeriod + o.PeriodCount - 1)
                    .SelectMany(o => o.SecondProctorId.HasValue ? new[] { o.TeacherId, o.SecondProctorId.Value } : new[] { o.TeacherId })
                    .ToHashSet();

                var gt2 = allTeacherRows
                    .Where(t => t.Id != ex.TeacherId && !busyIds.Contains(t.Id))
                    .OrderBy(t => t.DepartmentId == prefDeptId ? 0 : 1)
                    .ThenBy(t => t.Id)
                    .FirstOrDefault();
                if (gt2 is not null)
                {
                    ex.SecondProctorId = gt2.Id;
                    changed = true;
                }
            }
        }

        if (changed)
            await csdl.SaveChangesAsync();
    }

    /// <summary>
    /// Nạp các đối tượng SQL Server (4 View, 5 Stored Procedure, 2 Trigger) từ tệp Database/02_TaoView_ThuTuc_Trigger.sql.
    /// Sử dụng DbCommand trực tiếp (không dùng ExecuteSqlRawAsync) để tránh lỗi System.FormatException khi SQL có dấu ngoặc nhọn JSON {}.
    /// </summary>
    private static async Task DamBaoDoiTuongSqlServerAsync(UngDungDbContext csdl)
    {
        var danhSachDuongDanThu = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "02_TaoView_ThuTuc_Trigger.sql")),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "Database", "02_TaoView_ThuTuc_Trigger.sql")),
            @"C:\Users\MSI\Desktop\BIG EXERCISE\Database\02_TaoView_ThuTuc_Trigger.sql"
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
