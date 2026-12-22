using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public record LoiDongNhap(int Dong, string Truong, string ThongBao);

public class KetQuaXemTruocNhap
{
    public bool HopLe => DanhSachLoi.Count == 0 && TongDong > 0;
    public int TongDong { get; set; }
    public int DongHopLe { get; set; }
    public List<LoiDongNhap> DanhSachLoi { get; set; } = new();
    public List<Dictionary<string, string>> DuLieuXemTruoc { get; set; } = new();
}

/// <summary>
/// Dịch vụ nhập dữ liệu hàng loạt từ Excel (.xlsx) hoặc CSV (UTF-8):
/// kiểm tra mã trùng, tham chiếu hợp lệ, báo lỗi chính xác theo dòng và giao dịch an toàn (rollback toàn bộ nếu có lỗi).
/// </summary>
public class DichVuNhapDuLieuHangLoat(IDbContextFactory<UngDungDbContext> nhaMayDb)
{
    public static (byte[] Content, string FileName) TaoMauCsv(string entity)
    {
        var sb = new StringBuilder();
        switch (entity.Trim().ToLowerInvariant())
        {
            case "classes":
                sb.AppendLine("MaLop,TenLop,SiSo,NamNhapHoc,MaKhoa,MaChuyenNganh,TenKhoaDaoTao");
                sb.AppendLine("D57.B1.ANM,Khóa D57 - Lớp B1 An ninh mạng,45,2027,NV7,ANM,D57");
                return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "Mau_Nhap_LopHoc.csv");
            case "teachers":
                sb.AppendLine("MaGV,HoTen,Email,SoDienThoai,ChuyenMon,MaKhoa");
                sb.AppendLine("GV31,TS. Nguyễn Minh Hải,gv31@hvannd.edu.vn,0901000031,Cơ sở dữ liệu,NV7");
                return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "Mau_Nhap_GiangVien.csv");
            case "rooms":
                sb.AppendLine("MaPhong,TenPhong,SucChua,LoaiPhong,ToaNha,SanSang");
                sb.AppendLine("GĐ303,Giảng đường 303,60,LyThuyet,Nhà H3,1");
                return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "Mau_Nhap_PhongHoc.csv");
            case "curriculum":
                sb.AppendLine("MaChuongTrinh,MaChuyenNganh,TenKhoaDaoTao,MaMonHoc,HocKy,SoTinChi,TongTiet,TietMoiTuan");
                sb.AppendLine("CTĐT D56 – ANM,ANM,D56,SUB01,HK1,4,100,8");
                return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "Mau_Nhap_ChuongTrinh.csv");
            default:
                sb.AppendLine("MaLop,MaMonHoc,MaGV,TietMoiTuan,TongSoTiet,TietMoiCa,DotHoc");
                sb.AppendLine("D56.B8.ANM,SUB01,GV11,8,100,2,1");
                return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "Mau_Nhap_PhanCong.csv");
        }
    }

    public async Task<KetQuaXemTruocNhap> XemTruocNhapAsync(string entity, int termId, Stream fileStream, string fileName)
    {
        var (headers, rows, parseErr) = await DocBangDuLieuAsync(fileStream, fileName);
        if (parseErr is null) (headers, rows, parseErr) = ChuanHoaCot(entity, headers, rows);
        if (parseErr is not null)
            return new KetQuaXemTruocNhap { DanhSachLoi = { new LoiDongNhap(1, "File", parseErr) } };

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        return await KiemTraDuLieuAsync(csdl, entity, termId, headers, rows);
    }

    public async Task<KetQuaXuLy> ThucHienNhapAsync(string entity, int termId, Stream fileStream, string fileName, int userId)
    {
        var (headers, rows, parseErr) = await DocBangDuLieuAsync(fileStream, fileName);
        if (parseErr is null) (headers, rows, parseErr) = ChuanHoaCot(entity, headers, rows);
        if (parseErr is not null) return KetQuaXuLy.Loi(parseErr);

        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var check = await KiemTraDuLieuAsync(csdl, entity, termId, headers, rows);
            if (!check.HopLe)
            {
                var errSummary = string.Join(" | ", check.DanhSachLoi.Take(5).Select(e => $"Dòng {e.Dong} ({e.Truong}): {e.ThongBao}"));
                return KetQuaXuLy.Loi($"Dữ liệu có {check.DanhSachLoi.Count} lỗi, đã hủy nhập toàn bộ để bảo đảm toàn vẹn: {errSummary}");
            }

            var kind = entity.Trim().ToLowerInvariant();
            if (kind == "classes")
            {
                var depts = await csdl.Departments.ToDictionaryAsync(d => d.Code.ToUpperInvariant(), d => d.Id);
                foreach (var r in rows)
                {
                    var code = r[0].Trim().ToUpperInvariant();
                    var deptId = depts[r[4].Trim().ToUpperInvariant()];
                    csdl.ClassGroups.Add(new ClassGroup
                    {
                        Code = code,
                        Name = r[1].Trim(),
                        StudentCount = int.Parse(r[2].Trim()),
                        CohortYear = r.Length > 3 && int.TryParse(r[3].Trim(), out var cy) ? cy : 2026,
                        DepartmentId = deptId,
                        MajorCode = r.Length > 5 && !string.IsNullOrWhiteSpace(r[5]) ? r[5].Trim().ToUpperInvariant() : "ANM",
                        CohortName = r.Length > 6 && !string.IsNullOrWhiteSpace(r[6]) ? r[6].Trim().ToUpperInvariant() : "D56"
                    });
                }
            }
            else if (kind == "teachers")
            {
                var depts = await csdl.Departments.ToDictionaryAsync(d => d.Code.ToUpperInvariant(), d => d.Id);
                var defaultHash = BamMatKhauHelper.BamMatKhau("123456");
                var newTeachers = new List<Teacher>();
                foreach (var r in rows)
                {
                    var t = new Teacher
                    {
                        Code = r[0].Trim().ToUpperInvariant(),
                        FullName = r[1].Trim(),
                        Email = r.Length > 2 ? r[2].Trim() : "",
                        Phone = r.Length > 3 ? r[3].Trim() : "",
                        Specialization = r.Length > 4 ? r[4].Trim() : "",
                        DepartmentId = depts[r[5].Trim().ToUpperInvariant()]
                    };
                    csdl.Teachers.Add(t);
                    newTeachers.Add(t);
                }
                await csdl.SaveChangesAsync();

                foreach (var t in newTeachers)
                {
                    var uname = t.Code.ToLowerInvariant();
                    if (!await csdl.Users.AnyAsync(u => u.Username.ToLower() == uname))
                    {
                        csdl.Users.Add(new AppUser
                        {
                            Username = uname,
                            PasswordHash = defaultHash,
                            FullName = t.FullName,
                            Email = t.Email,
                            Phone = t.Phone,
                            Role = UserRole.GiaoVien,
                            TeacherId = t.Id,
                            IsActive = true,
                            MustChangePassword = true,
                            SecurityStamp = Guid.NewGuid().ToString("N"),
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
            }
            else if (kind == "rooms")
            {
                foreach (var r in rows)
                {
                    csdl.Rooms.Add(new Room
                    {
                        Code = r[0].Trim().ToUpperInvariant(),
                        Name = r[1].Trim(),
                        Capacity = int.Parse(r[2].Trim()),
                        RoomType = Enum.Parse<RoomType>(r[3].Trim(), true),
                        Building = r.Length > 4 ? r[4].Trim() : "",
                        IsAvailable = string.IsNullOrWhiteSpace(r[5]) || r[5].Trim().ToLowerInvariant() is "1" or "true" or "có"
                    });
                }
            }
            else if (kind == "curriculum")
            {
                var programs = await csdl.TrainingPrograms.Where(p => p.AcademicTermId == termId).ToListAsync();
                var subjects = await csdl.Subjects.ToDictionaryAsync(s => s.Code.ToUpperInvariant());
                foreach (var r in rows)
                {
                    var progCode = r[0].Trim();
                    var majorCode = r[1].Trim().ToUpperInvariant();
                    var cohortName = r[2].Trim().ToUpperInvariant();
                    var sub = subjects[r[3].Trim().ToUpperInvariant()];
                    var prog = programs.FirstOrDefault(p => p.Code.Equals(progCode, StringComparison.OrdinalIgnoreCase));
                    if (prog?.IsLocked == true)
                        return KetQuaXuLy.Loi($"Chương trình {prog.Code} đã chốt khóa.");
                    if (prog is null)
                    {
                        prog = new TrainingProgram
                        {
                            Code = progCode,
                            MajorCode = majorCode,
                            MajorName = majorCode,
                            CohortName = cohortName,
                            AcademicTermId = termId,
                            IsActive = true
                        };
                        csdl.TrainingPrograms.Add(prog);
                        await csdl.SaveChangesAsync();
                        programs.Add(prog);
                    }
                    csdl.CurriculumItems.Add(new CurriculumItem
                    {
                        AcademicTermId = termId,
                        TrainingProgramId = prog.Id,
                        SubjectId = sub.Id,
                        Semester = r.Length > 4 && !string.IsNullOrWhiteSpace(r[4]) ? r[4].Trim() : "HK1",
                        Credits = r.Length > 5 && int.TryParse(r[5].Trim(), out var cr) ? cr : sub.Credits,
                        PlannedTotalPeriods = r.Length > 6 && int.TryParse(r[6].Trim(), out var tp) ? tp : sub.DefaultTotalPeriods,
                        PeriodsPerWeek = r.Length > 7 && int.TryParse(r[7].Trim(), out var pw) ? pw : 8,
                        RoomType = sub.DefaultRoomType,
                        IsRequired = true
                    });
                }
            }
            else if (kind == "assignments")
            {
                var classes = await csdl.ClassGroups.ToDictionaryAsync(c => c.Code.ToUpperInvariant());
                var subjects = await csdl.Subjects.ToDictionaryAsync(s => s.Code.ToUpperInvariant());
                var teachers = await csdl.Teachers.ToDictionaryAsync(t => t.Code.ToUpperInvariant());

                foreach (var r in rows)
                {
                    var lop = classes[r[0].Trim().ToUpperInvariant()];
                    var mon = subjects[r[1].Trim().ToUpperInvariant()];
                    var gv = teachers[r[2].Trim().ToUpperInvariant()];
                    if (await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, termId, lop.Id))
                        return KetQuaXuLy.Loi($"Phân công lớp {lop.Code} đã khóa.");
                    int sl = r.Length > 5 && int.TryParse(r[5].Trim(), out var slVal) ? slVal : 2;
                    int ph = r.Length > 6 && int.TryParse(r[6].Trim(), out var phVal) ? phVal : 1;
                    if (sl < 1 || sl > 4) return KetQuaXuLy.Loi($"Tiết/buổi không hợp lệ ({sl}) cho lớp {lop.Code} - {mon.Code}. Phải từ 1 đến 4.");
                    if (ph < 1 || ph > 9) return KetQuaXuLy.Loi($"Đợt ưu tiên không hợp lệ ({ph}) cho lớp {lop.Code} - {mon.Code}. Phải từ 1 đến 9.");
                    csdl.TeachingAssignments.Add(new TeachingAssignment
                    {
                        AcademicTermId = termId,
                        ClassGroupId = lop.Id,
                        SubjectId = mon.Id,
                        TeacherId = gv.Id,
                        PeriodsPerWeek = int.Parse(r[3].Trim()),
                        TotalPeriods = int.Parse(r[4].Trim()),
                        SessionLength = sl,
                        PreferredPhase = ph,
                        RequiredRoomType = mon.DefaultRoomType,
                        RequiredRoomCapacity = lop.StudentCount,
                        IsTeacherAssigned = true
                    });
                }
            }

            await csdl.SaveChangesAsync();
            await tx.CommitAsync();
            return KetQuaXuLy.Ok($"Đã nhập thành công {rows.Count} dòng dữ liệu '{entity}'.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return KetQuaXuLy.Loi($"Lỗi khi lưu dữ liệu (đã hoàn tác toàn bộ): {ex.Message}");
        }
    }

    private async Task<KetQuaXemTruocNhap> KiemTraDuLieuAsync(UngDungDbContext csdl, string entity, int termId, string[] headers, List<string[]> rows)
    {
        var kq = new KetQuaXemTruocNhap { TongDong = rows.Count };
        if (rows.Count == 0)
        {
            kq.DanhSachLoi.Add(new LoiDongNhap(1, "Dữ liệu", "Tệp không có dòng dữ liệu nào."));
            return kq;
        }

        var kind = entity.Trim().ToLowerInvariant();
        if (kind is "curriculum" or "assignments" && !await csdl.AcademicTerms.AnyAsync(t => t.Id == termId))
        {
            kq.DanhSachLoi.Add(new(1, "Năm học", "Không tìm thấy năm học đã chọn."));
            return kq;
        }
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var depts = (await csdl.Departments.AsNoTracking().Select(d => d.Code.ToUpper()).ToListAsync()).ToHashSet();
        var existingClasses = (await csdl.ClassGroups.AsNoTracking().Select(c => c.Code.ToUpper()).ToListAsync()).ToHashSet();
        var existingTeachers = (await csdl.Teachers.AsNoTracking().Select(t => t.Code.ToUpper()).ToListAsync()).ToHashSet();
        var existingSubjects = (await csdl.Subjects.AsNoTracking().Select(s => s.Code.ToUpper()).ToListAsync()).ToHashSet();
        var existingRooms = (await csdl.Rooms.AsNoTracking().Select(r => r.Code.ToUpper()).ToListAsync()).ToHashSet();
        var existingAssign = (await csdl.TeachingAssignments.AsNoTracking()
            .Include(a => a.ClassGroup).Include(a => a.Subject)
            .Where(a => a.AcademicTermId == termId)
            .Select(a => $"{a.ClassGroup!.Code.ToUpper()}|{a.Subject!.Code.ToUpper()}")
            .ToListAsync()).ToHashSet();
        var programs = kind == "curriculum"
            ? await csdl.TrainingPrograms.AsNoTracking().Where(p => p.AcademicTermId == termId).ToListAsync()
            : new List<TrainingProgram>();
        var existingCurriculum = kind == "curriculum"
            ? (await csdl.CurriculumItems.AsNoTracking().Where(c => c.AcademicTermId == termId)
                .Select(c => new { c.TrainingProgramId, c.SubjectId }).ToListAsync()).Select(c => (c.TrainingProgramId, c.SubjectId)).ToHashSet()
            : new HashSet<(int?, int)>();
        var subjectIds = kind == "curriculum"
            ? await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Code.ToUpper(), s => s.Id)
            : new Dictionary<string, int>();
        var programMetadata = new Dictionary<string, (string Major, string Cohort)>(StringComparer.OrdinalIgnoreCase);
        var classIds = kind == "assignments"
            ? await csdl.ClassGroups.AsNoTracking().ToDictionaryAsync(c => c.Code.ToUpper(), c => c.Id)
            : new Dictionary<string, int>();
        var lockedClasses = new Dictionary<int, bool>();

        for (int i = 0; i < rows.Count; i++)
        {
            int lineNo = i + 2;
            var r = rows[i];
            int errBefore = kq.DanhSachLoi.Count;

            if (kind == "classes")
            {
                if (r.Length < 5) { kq.DanhSachLoi.Add(new(lineNo, "Cột", "Thiếu cột bắt buộc (cần tối thiểu 5 cột).")); continue; }
                var code = r[0].Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(code)) kq.DanhSachLoi.Add(new(lineNo, "MaLop", "Mã lớp trống."));
                else if (!seenKeys.Add(code) || existingClasses.Contains(code)) kq.DanhSachLoi.Add(new(lineNo, "MaLop", $"Mã lớp '{code}' bị trùng."));
                if (string.IsNullOrWhiteSpace(r[1])) kq.DanhSachLoi.Add(new(lineNo, "TenLop", "Tên lớp trống."));
                if (!int.TryParse(r[2].Trim(), out var siso) || siso <= 0) kq.DanhSachLoi.Add(new(lineNo, "SiSo", "Sĩ số phải là số dương."));
                if (!string.IsNullOrWhiteSpace(r[3]) && (!int.TryParse(r[3].Trim(), out var nam) || nam <= 0)) kq.DanhSachLoi.Add(new(lineNo, "NamNhapHoc", "Năm nhập học phải là số dương."));
                if (!depts.Contains(r[4].Trim().ToUpperInvariant())) kq.DanhSachLoi.Add(new(lineNo, "MaKhoa", $"Không tìm thấy khoa '{r[4]}'."));
            }
            else if (kind == "teachers")
            {
                if (r.Length < 6) { kq.DanhSachLoi.Add(new(lineNo, "Cột", "Thiếu cột bắt buộc (cần 6 cột).")); continue; }
                var code = r[0].Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(code)) kq.DanhSachLoi.Add(new(lineNo, "MaGV", "Mã GV trống."));
                else if (!seenKeys.Add(code) || existingTeachers.Contains(code)) kq.DanhSachLoi.Add(new(lineNo, "MaGV", $"Mã GV '{code}' bị trùng."));
                if (string.IsNullOrWhiteSpace(r[1])) kq.DanhSachLoi.Add(new(lineNo, "HoTen", "Họ tên trống."));
                if (!depts.Contains(r[5].Trim().ToUpperInvariant())) kq.DanhSachLoi.Add(new(lineNo, "MaKhoa", $"Không tìm thấy khoa '{r[5]}'."));
            }
            else if (kind == "rooms")
            {
                if (r.Length < 4) { kq.DanhSachLoi.Add(new(lineNo, "Cột", "Thiếu cột bắt buộc (cần tối thiểu 4 cột).")); continue; }
                var code = r[0].Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(code)) kq.DanhSachLoi.Add(new(lineNo, "MaPhong", "Mã phòng trống."));
                else if (!seenKeys.Add(code) || existingRooms.Contains(code)) kq.DanhSachLoi.Add(new(lineNo, "MaPhong", $"Mã phòng '{code}' bị trùng."));
                if (string.IsNullOrWhiteSpace(r[1])) kq.DanhSachLoi.Add(new(lineNo, "TenPhong", "Tên phòng trống."));
                if (!int.TryParse(r[2].Trim(), out var cap) || cap <= 0) kq.DanhSachLoi.Add(new(lineNo, "SucChua", "Sức chứa phải > 0."));
                if (!Enum.TryParse<RoomType>(r[3].Trim(), true, out var roomType) || !Enum.IsDefined(roomType)) kq.DanhSachLoi.Add(new(lineNo, "LoaiPhong", $"Loại phòng '{r[3]}' không hợp lệ."));
                if (!string.IsNullOrWhiteSpace(r[5]) && r[5].Trim().ToLowerInvariant() is not ("1" or "0" or "true" or "false" or "có" or "không"))
                    kq.DanhSachLoi.Add(new(lineNo, "SanSang", "Trạng thái phải là 1/0, true/false hoặc Có/Không."));
            }
            else if (kind == "curriculum")
            {
                if (r.Length < 4) { kq.DanhSachLoi.Add(new(lineNo, "Cột", "Thiếu cột bắt buộc (cần tối thiểu 4 cột).")); continue; }
                var progKey = r[0].Trim().ToUpperInvariant();
                var subKey = r[3].Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(progKey)) kq.DanhSachLoi.Add(new(lineNo, "MaChuongTrinh", "Mã chương trình trống."));
                if (!existingSubjects.Contains(subKey)) kq.DanhSachLoi.Add(new(lineNo, "MaMonHoc", $"Không tìm thấy môn '{r[3]}'."));
                if (!seenKeys.Add($"CTK|{progKey}|{subKey}")) kq.DanhSachLoi.Add(new(lineNo, "TrungCTK", $"Trùng môn '{subKey}' trong chương trình '{progKey}'."));
                var major = r[1].Trim().ToUpperInvariant();
                var cohort = r[2].Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(major) || string.IsNullOrWhiteSpace(cohort))
                    kq.DanhSachLoi.Add(new(lineNo, "ChuongTrinh", "Mã chuyên ngành và tên khóa đào tạo không được trống."));
                if (programMetadata.TryGetValue(progKey, out var metadata) && metadata != (major, cohort))
                    kq.DanhSachLoi.Add(new(lineNo, "ChuongTrinh", "Các dòng có cùng mã chương trình phải cùng chuyên ngành và khóa đào tạo."));
                else programMetadata[progKey] = (major, cohort);
                var program = programs.FirstOrDefault(p => p.Code.Equals(progKey, StringComparison.OrdinalIgnoreCase));
                if (program is not null)
                {
                    if (program.IsLocked) kq.DanhSachLoi.Add(new(lineNo, "MaChuongTrinh", $"Chương trình '{progKey}' đã chốt khóa."));
                    if (!string.Equals(program.MajorCode, major, StringComparison.OrdinalIgnoreCase) || !string.Equals(program.CohortName, cohort, StringComparison.OrdinalIgnoreCase))
                        kq.DanhSachLoi.Add(new(lineNo, "ChuongTrinh", "Chuyên ngành hoặc khóa đào tạo không khớp chương trình đã có."));
                    if (subjectIds.TryGetValue(subKey, out var subjectId) && existingCurriculum.Contains((program.Id, subjectId)))
                        kq.DanhSachLoi.Add(new(lineNo, "MaMonHoc", $"Môn '{subKey}' đã tồn tại trong chương trình '{progKey}'."));
                }
                if (!string.IsNullOrWhiteSpace(r[5]) && (!int.TryParse(r[5].Trim(), out var credits) || credits < 0)) kq.DanhSachLoi.Add(new(lineNo, "SoTinChi", "Số tín chỉ không được âm."));
                if (!string.IsNullOrWhiteSpace(r[6]) && (!int.TryParse(r[6].Trim(), out var periods) || periods <= 0)) kq.DanhSachLoi.Add(new(lineNo, "TongTiet", "Tổng tiết phải > 0."));
                if (!string.IsNullOrWhiteSpace(r[7]) && (!int.TryParse(r[7].Trim(), out var weekly) || weekly <= 0)) kq.DanhSachLoi.Add(new(lineNo, "TietMoiTuan", "Tiết/tuần phải > 0."));
            }
            else if (kind == "assignments")
            {
                if (r.Length < 5) { kq.DanhSachLoi.Add(new(lineNo, "Cột", "Thiếu cột bắt buộc (cần tối thiểu 5 cột).")); continue; }
                var lopCode = r[0].Trim().ToUpperInvariant();
                var monCode = r[1].Trim().ToUpperInvariant();
                var gvCode = r[2].Trim().ToUpperInvariant();
                if (!existingClasses.Contains(lopCode)) kq.DanhSachLoi.Add(new(lineNo, "MaLop", $"Không tìm thấy lớp '{lopCode}'."));
                if (!existingSubjects.Contains(monCode)) kq.DanhSachLoi.Add(new(lineNo, "MaMonHoc", $"Không tìm thấy môn '{monCode}'."));
                if (!existingTeachers.Contains(gvCode)) kq.DanhSachLoi.Add(new(lineNo, "MaGV", $"Không tìm thấy GV '{gvCode}'."));
                var pairKey = $"{lopCode}|{monCode}";
                if (!seenKeys.Add(pairKey) || existingAssign.Contains(pairKey)) kq.DanhSachLoi.Add(new(lineNo, "PhanCong", $"Trùng phân công {lopCode} - {monCode}."));
                if (!int.TryParse(r[3].Trim(), out var pw) || pw <= 0) kq.DanhSachLoi.Add(new(lineNo, "TietMoiTuan", "Tiết/tuần phải > 0."));
                if (!int.TryParse(r[4].Trim(), out var tp) || tp <= 0) kq.DanhSachLoi.Add(new(lineNo, "TongSoTiet", "Tổng số tiết phải > 0."));
                if (!string.IsNullOrWhiteSpace(r[5]) && (!int.TryParse(r[5].Trim(), out var sl) || sl is < 1 or > 4)) kq.DanhSachLoi.Add(new(lineNo, "TietMoiCa", "Tiết/buổi phải từ 1 đến 4."));
                if (!string.IsNullOrWhiteSpace(r[6]) && (!int.TryParse(r[6].Trim(), out var phase) || phase is < 1 or > 9)) kq.DanhSachLoi.Add(new(lineNo, "DotHoc", "Đợt ưu tiên phải từ 1 đến 9."));
                if (classIds.TryGetValue(lopCode, out var classId))
                {
                    if (!lockedClasses.TryGetValue(classId, out var locked))
                        lockedClasses[classId] = locked = await DichVuTienTrinhVaKhaThi.PhanCongDaKhoaAsync(csdl, termId, classId);
                    if (locked) kq.DanhSachLoi.Add(new(lineNo, "MaLop", $"Phân công lớp '{lopCode}' đã khóa."));
                }
            }
            else
            {
                kq.DanhSachLoi.Add(new(lineNo, "Entity", $"Loại dữ liệu '{entity}' không hỗ trợ."));
                break;
            }

            if (kq.DanhSachLoi.Count == errBefore) kq.DongHopLe++;
            if (kq.DuLieuXemTruoc.Count < 15)
            {
                var dict = new Dictionary<string, string>();
                for (int c = 0; c < Math.Min(headers.Length, r.Length); c++)
                    dict[headers[c]] = r[c];
                kq.DuLieuXemTruoc.Add(dict);
            }
        }

        return kq;
    }

    private static (string[] Headers, List<string[]> Rows, string? Error) ChuanHoaCot(string entity, string[] headers, List<string[]> rows)
    {
        var (columns, required) = entity.Trim().ToLowerInvariant() switch
        {
            "classes" => (new[] { "MaLop", "TenLop", "SiSo", "NamNhapHoc", "MaKhoa", "MaChuyenNganh", "TenKhoaDaoTao" }, 5),
            "teachers" => (new[] { "MaGV", "HoTen", "Email", "SoDienThoai", "ChuyenMon", "MaKhoa" }, 6),
            "rooms" => (new[] { "MaPhong", "TenPhong", "SucChua", "LoaiPhong", "ToaNha", "SanSang" }, 4),
            "curriculum" => (new[] { "MaChuongTrinh", "MaChuyenNganh", "TenKhoaDaoTao", "MaMonHoc", "HocKy", "SoTinChi", "TongTiet", "TietMoiTuan" }, 4),
            "assignments" => (new[] { "MaLop", "MaMonHoc", "MaGV", "TietMoiTuan", "TongSoTiet", "TietMoiCa", "DotHoc" }, 5),
            _ => (Array.Empty<string>(), 0)
        };
        if (columns.Length == 0) return (headers, rows, $"Loại dữ liệu '{entity}' không hỗ trợ.");
        var normalized = headers.Select(h => h.Trim()).ToArray();
        var indices = new int[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            var matches = Enumerable.Range(0, normalized.Length).Where(n => string.Equals(normalized[n], column, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length > 1) return (headers, rows, $"Cột '{column}' xuất hiện nhiều lần.");
            if (matches.Length == 0 && i < required) return (headers, rows, $"Thiếu cột bắt buộc '{column}'.");
            indices[i] = matches.Length == 0 ? -1 : matches[0];
        }
        var normalizedRows = rows.Select(row => indices.Select(i => i >= 0 && i < row.Length ? row[i] : "").ToArray()).ToList();
        return (columns, normalizedRows, null);
    }

    private static async Task<(string[] Headers, List<string[]> Rows, string? Error)> DocBangDuLieuAsync(Stream stream, string fileName)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        ms.Position = 0;

        if (fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return DocXlsx(ms);

        using var reader = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var content = await reader.ReadToEndAsync();
        var records = TachBanGhiCsv(content)
            .Where(r => r.Any(cell => !string.IsNullOrWhiteSpace(cell)))
            .ToList();
        if (records.Count == 0) return (Array.Empty<string>(), new(), "Tệp CSV rỗng.");

        return (records[0], records.Skip(1).ToList(), null);
    }

    private static List<string[]> TachBanGhiCsv(string content)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    sb.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                fields.Add(sb.ToString());
                sb.Clear();
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < content.Length && content[i + 1] == '\n') i++;
                fields.Add(sb.ToString());
                sb.Clear();
                records.Add(fields.ToArray());
                fields.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        if (fields.Count > 0 || sb.Length > 0)
        {
            fields.Add(sb.ToString());
            records.Add(fields.ToArray());
        }
        return records;
    }

    private static (string[] Headers, List<string[]> Rows, string? Error) DocXlsx(MemoryStream ms)
    {
        try
        {
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
            var sharedStrings = new List<string>();
            var ssEntry = zip.GetEntry("xl/sharedStrings.xml");
            if (ssEntry is not null)
            {
                using var ssStream = ssEntry.Open();
                var ssDoc = XDocument.Load(ssStream);
                XNamespace ns = ssDoc.Root?.Name.Namespace ?? XNamespace.None;
                foreach (var si in ssDoc.Descendants(ns + "si"))
                    sharedStrings.Add(string.Concat(si.Descendants(ns + "t").Select(t => t.Value)));
            }

            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
                ?? zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
            if (sheetEntry is null) return (Array.Empty<string>(), new(), "Không tìm thấy trang tính (worksheet) trong tệp .xlsx.");

            using var shStream = sheetEntry.Open();
            var shDoc = XDocument.Load(shStream);
            XNamespace sns = shDoc.Root?.Name.Namespace ?? XNamespace.None;

            var parsedRows = new List<string[]>();
            foreach (var rowEl in shDoc.Descendants(sns + "row"))
            {
                var cells = new List<string>();
                foreach (var c in rowEl.Elements(sns + "c"))
                {
                    var refAttr = c.Attribute("r")?.Value ?? "";
                    int colIdx = LayChiSoCotExcel(refAttr);
                    while (colIdx >= 0 && cells.Count < colIdx) cells.Add("");

                    var type = c.Attribute("t")?.Value;
                    string val;
                    if (type == "inlineStr")
                        val = string.Concat(c.Descendants(sns + "t").Select(t => t.Value));
                    else
                    {
                        var raw = c.Element(sns + "v")?.Value ?? "";
                        if (type == "s" && int.TryParse(raw, out var idx) && idx >= 0 && idx < sharedStrings.Count)
                            val = sharedStrings[idx];
                        else
                            val = raw;
                    }
                    cells.Add(val);
                }
                if (cells.Any(x => !string.IsNullOrWhiteSpace(x)))
                    parsedRows.Add(cells.ToArray());
            }

            if (parsedRows.Count == 0) return (Array.Empty<string>(), new(), "Trang tính Excel rỗng.");
            return (parsedRows[0], parsedRows.Skip(1).ToList(), null);
        }
        catch (Exception ex)
        {
            return (Array.Empty<string>(), new(), $"Không đọc được tệp .xlsx: {ex.Message}");
        }
    }

    private static int LayChiSoCotExcel(string cellRef)
    {
        if (string.IsNullOrWhiteSpace(cellRef)) return -1;
        int idx = 0;
        foreach (char ch in cellRef)
        {
            if (char.IsLetter(ch))
                idx = idx * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            else break;
        }
        return idx - 1;
    }
}
