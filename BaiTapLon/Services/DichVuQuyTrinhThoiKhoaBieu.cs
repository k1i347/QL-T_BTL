using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ quản lý vòng đời thời khóa biểu: kiểm tra xung đột, sửa thủ công, trình duyệt, phê duyệt/công bố,
/// nhật ký lưu vết (BR12), thông báo và sao lưu/phục hồi SQL Server (.bak).
/// </summary>
public class DichVuQuyTrinhThoiKhoaBieu
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;
    private readonly DichVuXepLichTuDong _dichVuXepLich;
    private readonly BoKiemTraXungDotLich _boKiemTraXungDot;
    private readonly IConfiguration _cauHinhHeThong;

    public DichVuQuyTrinhThoiKhoaBieu(
        IDbContextFactory<UngDungDbContext> nhaMayDb,
        DichVuXepLichTuDong dichVuXepLich,
        BoKiemTraXungDotLich boKiemTraXungDot,
        IConfiguration cauHinhHeThong)
    {
        _nhaMayDb = nhaMayDb;
        _dichVuXepLich = dichVuXepLich;
        _boKiemTraXungDot = boKiemTraXungDot;
        _cauHinhHeThong = cauHinhHeThong;
    }

    public async Task<List<TimetableVersion>> LayDanhSachPhienBanAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .Where(pb => pb.AcademicTermId == maNamHoc)
            .OrderByDescending(pb => pb.Status == TimetableStatus.Published)
            .ThenByDescending(pb => pb.Id)
            .ToListAsync();
    }

    public async Task<TimetableVersion?> LayPhienBanDaCongBoAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        return await csdl.TimetableVersions
            .Include(pb => pb.Slots).ThenInclude(b => b.ClassGroup)
            .Include(pb => pb.Slots).ThenInclude(b => b.Subject)
            .Include(pb => pb.Slots).ThenInclude(b => b.Teacher)
            .Include(pb => pb.Slots).ThenInclude(b => b.Room)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);
    }

    public async Task<BaoCaoXungDot> KiemTraPhienBanAsync(int maPhienBan)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var phienBan = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.Id == maPhienBan);

        if (phienBan is null)
        {
            return new BaoCaoXungDot
            {
                DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không tìm thấy phiên bản thời khóa biểu.") }
            };
        }

        var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(phienBan.AcademicTermId);
        var report = _boKiemTraXungDot.DanhGiaToanBoThoiKhoaBieu(phienBan.Slots, boiCanh, kiemTraDuTongSoTiet: true);
        var scheduledExams = phienBan.Slots.Where(x => x.IsExam && x.Status != SlotStatus.CancelledByEvent)
            .Select(x => x.TeachingAssignmentId).ToHashSet();
        foreach (var assignment in boiCanh.DanhSachPhanCong)
        {
            var subject = boiCanh.DanhMucMonHoc[assignment.SubjectId];
            if (subject.HasFinalExam && !scheduledExams.Contains(assignment.Id))
                report.DanhSachXungDotCung.Add(new("BR-THI", $"{boiCanh.DanhMucLop[assignment.ClassGroupId].Code} · {subject.Name}: thiếu buổi thi."));
        }
        return report;
    }

    public async Task<BaoCaoXungDot> XemTruocSuaThuCongAsync(
        int maBuoiHoc,
        int tuanMoi,
        int thuMoi,
        int tietBatDauMoi,
        int maPhongMoi)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var buoiHienTai = await csdl.ScheduleSlots.FirstOrDefaultAsync(b => b.Id == maBuoiHoc);
        if (buoiHienTai is null)
            return new BaoCaoXungDot { DanhSachXungDotCung = { new VanDeXungDot("SYS", "Không tìm thấy tiết học.") } };

        var phienBan = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstAsync(pb => pb.Id == buoiHienTai.TimetableVersionId);

        var boiCanh = await _dichVuXepLich.XayDungBoiCanhXepLichAsync(phienBan.AcademicTermId);
        var buoiUngVien = new ScheduleSlot
        {
            Id = buoiHienTai.Id,
            TimetableVersionId = buoiHienTai.TimetableVersionId,
            TeachingAssignmentId = buoiHienTai.TeachingAssignmentId,
            ClassGroupId = buoiHienTai.ClassGroupId,
            SubjectId = buoiHienTai.SubjectId,
            TeacherId = buoiHienTai.TeacherId,
            RoomId = maPhongMoi,
            WeekNumber = tuanMoi,
            DayOfWeek = thuMoi,
            SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDauMoi, boiCanh.CauHinhLich.MorningPeriods),
            StartPeriod = tietBatDauMoi,
            PeriodCount = buoiHienTai.PeriodCount,
            IsExam = buoiHienTai.IsExam,
            IsMakeup = buoiHienTai.IsMakeup,
            Status = buoiHienTai.Status
        };

        return _boKiemTraXungDot.KiemTraMotBuoiHoc(buoiUngVien, phienBan.Slots, boiCanh, laLichHocBu: buoiHienTai.IsMakeup);
    }

    public async Task<KetQuaXuLy> LuuSuaThuCongAsync(
        int maBuoiHoc,
        int tuanMoi,
        int thuMoi,
        int tietBatDauMoi,
        int maPhongMoi,
        string lyDoDieuChinh,
        int maNguoiThucHien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);
        if (nguoiThucHien is null || nguoiThucHien.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Bạn không có quyền chỉnh sửa thời khóa biểu.");

        var buoiHoc = await csdl.ScheduleSlots
            .Include(b => b.Room)
            .Include(b => b.ClassGroup)
            .Include(b => b.Subject)
            .FirstOrDefaultAsync(b => b.Id == maBuoiHoc);

        if (buoiHoc is null) return KetQuaXuLy.Loi("Không tìm thấy tiết học cần chỉnh sửa.");

        var phienBan = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstAsync(pb => pb.Id == buoiHoc.TimetableVersionId);

        if (phienBan.Status == TimetableStatus.Published && string.IsNullOrWhiteSpace(lyDoDieuChinh))
            return KetQuaXuLy.Loi("Lịch đã công bố bắt buộc phải nhập lý do khi điều chỉnh (BR12).");

        var baoCaoThu = await XemTruocSuaThuCongAsync(maBuoiHoc, tuanMoi, thuMoi, tietBatDauMoi, maPhongMoi);
        if (baoCaoThu.CoXungDotCung)
        {
            var chiTietLoi = string.Join(" | ", baoCaoThu.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
            return KetQuaXuLy.Loi("Không thể lưu do vi phạm ràng buộc cứng: " + chiTietLoi);
        }

        var cauHinh = await csdl.ScheduleConfigs.FirstOrDefaultAsync(c => c.AcademicTermId == phienBan.AcademicTermId);
        int soTietBuoiSang = cauHinh?.MorningPeriods ?? 4;

        var giaTriCuJson = JsonSerializer.Serialize(new
        {
            buoiHoc.WeekNumber,
            buoiHoc.DayOfWeek,
            buoiHoc.StartPeriod,
            buoiHoc.PeriodCount,
            buoiHoc.RoomId,
            MaPhong = buoiHoc.Room?.Code
        });

        var phongMoi = await csdl.Rooms.FindAsync(maPhongMoi);
        buoiHoc.WeekNumber = tuanMoi;
        buoiHoc.DayOfWeek = thuMoi;
        buoiHoc.StartPeriod = tietBatDauMoi;
        buoiHoc.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDauMoi, soTietBuoiSang);
        buoiHoc.RoomId = maPhongMoi;

        var giaTriMoiJson = JsonSerializer.Serialize(new
        {
            buoiHoc.WeekNumber,
            buoiHoc.DayOfWeek,
            buoiHoc.StartPeriod,
            buoiHoc.PeriodCount,
            buoiHoc.RoomId,
            MaPhong = phongMoi?.Code
        });

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(ScheduleSlot),
            EntityId = buoiHoc.Id,
            ActionType = phienBan.Status == TimetableStatus.Published ? "ManualEditPublished" : "ManualEditDraft",
            OldValueJson = giaTriCuJson,
            NewValueJson = giaTriMoiJson,
            Reason = string.IsNullOrWhiteSpace(lyDoDieuChinh) ? "Điều chỉnh thủ công" : lyDoDieuChinh.Trim(),
            PerformedByUserId = nguoiThucHien.Id,
            PerformedByName = nguoiThucHien.FullName,
            ApprovedByUserId = phienBan.Status == TimetableStatus.Published ? nguoiThucHien.Id : null,
            ApprovedByName = phienBan.Status == TimetableStatus.Published ? nguoiThucHien.FullName : null,
            Timestamp = DateTime.UtcNow
        });

        if (phienBan.Status == TimetableStatus.Published)
        {
            csdl.SystemNotifications.Add(new SystemNotification
            {
                Title = $"Điều chỉnh lịch học lớp {buoiHoc.ClassGroup?.Code}",
                Message = $"Môn {buoiHoc.Subject?.Name} được dời sang Tuần {tuanMoi}, {HienThiNhanTiengViet.LayTenThu(thuMoi)}, ca {HienThiNhanTiengViet.LayNhanCaHoc(buoiHoc.SessionBlock)} (tiết {tietBatDauMoi}–{tietBatDauMoi + buoiHoc.PeriodCount - 1}), phòng {phongMoi?.Code}. Lý do: {lyDoDieuChinh}",
                TargetClassGroupId = buoiHoc.ClassGroupId,
                CreatedAt = DateTime.UtcNow
            });
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã cập nhật tiết học và ghi nhận lịch sử điều chỉnh.");
    }

    public async Task<KetQuaXuLy> TrinhPheDuyetAsync(int maPhienBan, int maNguoiThucHien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);
        if (nguoiThucHien is null || nguoiThucHien.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Chỉ Quản trị viên (Phòng đào tạo) mới có thể trình duyệt.");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phương án thời khóa biểu.");

        var baoCao = await KiemTraPhienBanAsync(maPhienBan);
        if (baoCao.CoXungDotCung)
        {
            var chiTietLoi = string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
            return KetQuaXuLy.Loi("Phương án còn xung đột ràng buộc cứng, không thể trình duyệt: " + chiTietLoi);
        }

        var trangThaiCu = phienBan.Status.ToLabel();
        phienBan.Status = TimetableStatus.PendingApproval;

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "SubmitForApproval",
            OldValueJson = JsonSerializer.Serialize(new { TrangThai = trangThaiCu }),
            NewValueJson = JsonSerializer.Serialize(new { TrangThai = phienBan.Status.ToLabel() }),
            Reason = "Trình phê duyệt thời khóa biểu",
            PerformedByUserId = nguoiThucHien.Id,
            PerformedByName = nguoiThucHien.FullName,
            Timestamp = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã trình phương án thời khóa biểu chờ phê duyệt.");
    }

    public async Task<KetQuaXuLy> PheDuyetVaCongBoAsync(
        int maPhienBan,
        int maNguoiPheDuyet,
        byte[]? duLieuAnhChuKyPng = null,
        string? hoTenNguoiKy = null,
        string? chucDanhNguoiKy = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await DieuChinhLich.KhoaPhienBan(csdl,maPhienBan);
        var nguoiPheDuyet = await csdl.Users.FindAsync(maNguoiPheDuyet);
        if (nguoiPheDuyet is null || nguoiPheDuyet.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Từ chối thao tác: Chỉ Quản trị viên (Phòng đào tạo) mới có thẩm quyền phê duyệt & công bố lịch (BR11).");

        if (duLieuAnhChuKyPng is not null && !KiemTraDinhDangPngHopLe(duLieuAnhChuKyPng))
            return KetQuaXuLy.Loi("Tệp chữ ký phải là hình ảnh định dạng PNG hợp lệ (tối đa 2 MB).");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phương án thời khóa biểu.");

        if (phienBan.Status == TimetableStatus.Archived || (phienBan.ParentVersionId.HasValue &&
            !await csdl.TimetableVersions.AnyAsync(x => x.Id == phienBan.ParentVersionId && x.Status == TimetableStatus.Published)))
            return KetQuaXuLy.Loi("Bản chính thức đã thay đổi. Hãy mở bản điều chỉnh mới.");
        await csdl.Entry(phienBan).Collection(v=>v.Slots).LoadAsync();
        var baoCao = await KiemTraPhienBanAsync(maPhienBan);
        if (baoCao.CoXungDotCung)
        {
            var chiTietLoi = string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}"));
            return KetQuaXuLy.Loi("Từ chối công bố do phát hiện xung đột ràng buộc cứng: " + chiTietLoi);
        }

        var cacBanCongBoCu = await csdl.TimetableVersions
            .Where(pb => pb.AcademicTermId == phienBan.AcademicTermId && pb.Status == TimetableStatus.Published && pb.Id != phienBan.Id)
            .ToListAsync();

        foreach (var banCu in cacBanCongBoCu)
            banCu.Status = TimetableStatus.Archived;

        var trangThaiTruoc = phienBan.Status.ToLabel();
        phienBan.Status = TimetableStatus.Published;
        phienBan.ApprovedByUserId = nguoiPheDuyet.Id;
        phienBan.ApprovedAt = DateTime.UtcNow;

        if (duLieuAnhChuKyPng is not null)
            await GanThongTinKySoChoPhienBanAsync(phienBan, duLieuAnhChuKyPng, hoTenNguoiKy ?? nguoiPheDuyet.FullName, chucDanhNguoiKy);

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "ApproveAndPublish",
            OldValueJson = JsonSerializer.Serialize(new { TrangThai = trangThaiTruoc }),
            NewValueJson = JsonSerializer.Serialize(new
            {
                TrangThai = TimetableStatus.Published.ToLabel(),
                phienBan.Name,
                phienBan.SignedByName,
                phienBan.SignedByTitle,
                phienBan.DigitalSignaturePath,
                phienBan.SignatureHash
            }),
            Reason = duLieuAnhChuKyPng is not null
                ? $"Ký số điện tử ({phienBan.SignedByName}) và công bố thời khóa biểu chính thức"
                : "Phê duyệt và công bố thời khóa biểu chính thức",
            PerformedByUserId = nguoiPheDuyet.Id,
            PerformedByName = nguoiPheDuyet.FullName,
            ApprovedByUserId = nguoiPheDuyet.Id,
            ApprovedByName = nguoiPheDuyet.FullName,
            Timestamp = DateTime.UtcNow
        });

        var namHoc = await csdl.AcademicTerms.FindAsync(phienBan.AcademicTermId);
        csdl.SystemNotifications.Add(new SystemNotification
        {
            Title = "Công bố Lịch giảng dạy Năm học chính thức",
            Message = $"Phiên bản '{phienBan.Name}' ({namHoc?.AcademicYear} - {namHoc?.Name}) đã được ký duyệt và công bố bởi {phienBan.SignedByName ?? nguoiPheDuyet.FullName}.",
            CreatedAt = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok(duLieuAnhChuKyPng is not null
            ? $"Đã ký số và công bố '{phienBan.Name}' thành công (Mã xác thực: {phienBan.SignatureHash?[..12]}...)."
            : $"Đã phê duyệt và công bố '{phienBan.Name}' thành công.");
    }

    /// <summary>
    /// Thực hiện ký số hoặc cập nhật mẫu chữ ký hình ảnh PNG cho một phiên bản thời khóa biểu.
    /// </summary>
    public async Task<KetQuaXuLy> CapNhatChuKySoAsync(
        int maPhienBan,
        int maNguoiKy,
        byte[] duLieuAnhChuKyPng,
        string? hoTenNguoiKy,
        string? chucDanhNguoiKy)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var nguoiKy = await csdl.Users.FindAsync(maNguoiKy);
        if (nguoiKy is null || nguoiKy.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Chỉ Quản trị viên (Phòng đào tạo) mới có quyền ký số thời khóa biểu.");

        if (!KiemTraDinhDangPngHopLe(duLieuAnhChuKyPng))
            return KetQuaXuLy.Loi("Tệp chữ ký bắt buộc phải là hình ảnh định dạng PNG hợp lệ (tối đa 2 MB).");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phiên bản thời khóa biểu.");

        var duongDanCu = phienBan.DigitalSignaturePath;
        var maBamCu = phienBan.SignatureHash;

        await GanThongTinKySoChoPhienBanAsync(phienBan, duLieuAnhChuKyPng, hoTenNguoiKy ?? nguoiKy.FullName, chucDanhNguoiKy);

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "DigitalSignPublished",
            OldValueJson = JsonSerializer.Serialize(new { DuongDanCu = duongDanCu, MaBamCu = maBamCu }),
            NewValueJson = JsonSerializer.Serialize(new
            {
                phienBan.DigitalSignaturePath,
                phienBan.SignedByName,
                phienBan.SignedByTitle,
                phienBan.SignatureHash
            }),
            Reason = $"Ký số điện tử bằng mẫu chữ ký PNG ({phienBan.SignedByName})",
            PerformedByUserId = nguoiKy.Id,
            PerformedByName = nguoiKy.FullName,
            ApprovedByUserId = nguoiKy.Id,
            ApprovedByName = nguoiKy.FullName,
            Timestamp = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok($"Đã gắn chữ ký số PNG cho '{phienBan.Name}' (Mã: {phienBan.SignatureHash?[..12]}...).");
    }

    public static bool KiemTraDinhDangPngHopLe(byte[]? duLieu)
    {
        if (duLieu is null || duLieu.Length < 8 || duLieu.Length > 2 * 1024 * 1024)
            return false;

        return duLieu[0] == 0x89 && duLieu[1] == 0x50 && duLieu[2] == 0x4E && duLieu[3] == 0x47
            && duLieu[4] == 0x0D && duLieu[5] == 0x0A && duLieu[6] == 0x1A && duLieu[7] == 0x0A;
    }

    private static async Task GanThongTinKySoChoPhienBanAsync(
        TimetableVersion phienBan,
        byte[] duLieuAnhChuKyPng,
        string hoTenNguoiKy,
        string? chucDanhNguoiKy)
    {
        var thuMucWeb = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        if (!Directory.Exists(thuMucWeb))
        {
            var thuMucGocDuAn = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot"));
            thuMucWeb = Directory.Exists(thuMucGocDuAn)
                ? thuMucGocDuAn
                : Path.Combine(AppContext.BaseDirectory, "wwwroot");
        }

        var thuMucChuKy = Path.Combine(thuMucWeb, "uploads", "signatures");
        Directory.CreateDirectory(thuMucChuKy);

        var tenTep = $"chuky_v{phienBan.Id}_{DateTime.UtcNow:yyyyMMddHHmmssfff}.png";
        var duongDanVatLy = Path.Combine(thuMucChuKy, tenTep);
        await File.WriteAllBytesAsync(duongDanVatLy, duLieuAnhChuKyPng);

        var thoiGianKy = DateTime.UtcNow;
        var tenChuan = string.IsNullOrWhiteSpace(hoTenNguoiKy) ? "Trưởng Phòng QLĐT" : hoTenNguoiKy.Trim();
        var chucDanhChuan = string.IsNullOrWhiteSpace(chucDanhNguoiKy) ? "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT" : chucDanhNguoiKy.Trim();

        var bamAnhBase64 = Convert.ToBase64String(SHA256.HashData(duLieuAnhChuKyPng));
        var chuoiXacThuc = $"{phienBan.Id}|{phienBan.Name}|{tenChuan}|{thoiGianKy:O}|{bamAnhBase64}";
        var maBamHex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chuoiXacThuc))).ToLowerInvariant();

        phienBan.DigitalSignaturePath = $"/uploads/signatures/{tenTep}";
        phienBan.SignedByName = tenChuan;
        phienBan.SignedByTitle = chucDanhChuan;
        phienBan.SignedAt = thoiGianKy;
        phienBan.SignatureHash = maBamHex;
    }

    public async Task<KetQuaXuLy> TuChoiPhienBanAsync(int maPhienBan, int maNguoiPheDuyet, string lyDoTuChoi)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var nguoiPheDuyet = await csdl.Users.FindAsync(maNguoiPheDuyet);
        if (nguoiPheDuyet is null || nguoiPheDuyet.Role != UserRole.Admin)
            return KetQuaXuLy.Loi("Bạn không có quyền từ chối phương án.");

        var phienBan = await csdl.TimetableVersions.FindAsync(maPhienBan);
        if (phienBan is null) return KetQuaXuLy.Loi("Không tìm thấy phương án.");

        var trangThaiTruoc = phienBan.Status.ToLabel();
        phienBan.Status = TimetableStatus.Rejected;

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = phienBan.AcademicTermId,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "RejectVersion",
            OldValueJson = JsonSerializer.Serialize(new { TrangThai = trangThaiTruoc }),
            NewValueJson = JsonSerializer.Serialize(new { TrangThai = TimetableStatus.Rejected.ToLabel() }),
            Reason = string.IsNullOrWhiteSpace(lyDoTuChoi) ? "Yêu cầu chỉnh sửa lại" : lyDoTuChoi.Trim(),
            PerformedByUserId = nguoiPheDuyet.Id,
            PerformedByName = nguoiPheDuyet.FullName,
            ApprovedByUserId = nguoiPheDuyet.Id,
            ApprovedByName = nguoiPheDuyet.FullName,
            Timestamp = DateTime.UtcNow
        });

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã trả lại phương án và ghi nhận lý do.");
    }

    public async Task<List<ScheduleAuditLog>> LayNhatKyLuuVetAsync(int? maNamHoc = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var truyVan = csdl.ScheduleAuditLogs.AsQueryable();
        if (maNamHoc.HasValue)
            truyVan = truyVan.Where(log => log.AcademicTermId == maNamHoc.Value || log.AcademicTermId == null);

        return await truyVan.OrderByDescending(log => log.Timestamp).ThenByDescending(log=>log.Id).ToListAsync();
    }

    public async Task<List<SystemNotification>> LayThongBaoChoNguoiDungAsync(AppUser? nguoiDung)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var danhSachThongBao = await csdl.SystemNotifications
            .OrderByDescending(tb => tb.CreatedAt)
            .Take(50)
            .ToListAsync();

        if (nguoiDung is null || nguoiDung.Role == UserRole.Admin)
            return danhSachThongBao;

        return danhSachThongBao.Where(tb =>
            (tb.TargetUserId == null && tb.TargetRole == null && tb.TargetClassGroupId == null) ||
            tb.TargetUserId == nguoiDung.Id ||
            tb.TargetRole == nguoiDung.Role ||
            (nguoiDung.ClassGroupId.HasValue && tb.TargetClassGroupId == nguoiDung.ClassGroupId)
        ).ToList();
    }

    public async Task DanhDauDaDocThongBaoAsync(int maThongBao)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var thongBao = await csdl.SystemNotifications.FindAsync(maThongBao);
        if (thongBao is not null)
        {
            thongBao.IsRead = true;
            await csdl.SaveChangesAsync();
        }
    }

    // ==================== SAO LƯU & PHỤC HỒI SQL SERVER (.BAK) ====================

    public async Task<KetQuaXuLy> TaoBanSaoLuuSqlServerAsync()
    {
        try
        {
            var chuoiKetNoi = _cauHinhHeThong.GetConnectionString("DefaultConnection")
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=QuanLyThoiKhoaBieu;Trusted_Connection=True;TrustServerCertificate=True";
            var boPhanTichKetNoi = new SqlConnectionStringBuilder(chuoiKetNoi);
            var tenCoSoDuLieu = string.IsNullOrWhiteSpace(boPhanTichKetNoi.InitialCatalog) ? "QuanLyThoiKhoaBieu" : boPhanTichKetNoi.InitialCatalog;

            var thuMucSaoLuu = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "Backups"));
            Directory.CreateDirectory(thuMucSaoLuu);
            var tenTepBackup = $"{tenCoSoDuLieu}_backup_{DateTime.Now:yyyyMMdd_HHmmss}.bak";
            var duongDanDich = Path.Combine(thuMucSaoLuu, tenTepBackup);

            await using var ketNoiSql = new SqlConnection(chuoiKetNoi);
            await ketNoiSql.OpenAsync();
            await using var lenhSql = ketNoiSql.CreateCommand();
            lenhSql.CommandText = $"BACKUP DATABASE [{tenCoSoDuLieu}] TO DISK = @duongDan WITH INIT, FORMAT";
            lenhSql.Parameters.AddWithValue("@duongDan", duongDanDich);
            await lenhSql.ExecuteNonQueryAsync();

            return KetQuaXuLy.Ok($"Đã sao lưu cơ sở dữ liệu SQL Server thành công: {tenTepBackup}");
        }
        catch (Exception loi)
        {
            return KetQuaXuLy.Loi($"Lỗi sao lưu dữ liệu SQL Server: {loi.Message}");
        }
    }

    public List<(string TenTep, long KichThuocByte, DateTime ThoiGianTao)> LayDanhSachBanSaoLuu()
    {
        var thuMucSaoLuu = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "Backups"));
        if (!Directory.Exists(thuMucSaoLuu)) return new();

        return Directory.GetFiles(thuMucSaoLuu, "*.bak")
            .Select(duongDan => new FileInfo(duongDan))
            .OrderByDescending(tep => tep.CreationTime)
            .Select(tep => (tep.Name, tep.Length, tep.CreationTime))
            .ToList();
    }

    public async Task<KetQuaXuLy> PhucHoiTuBanSaoLuuAsync(string tenTepBackup)
    {
        try
        {
            var thuMucSaoLuu = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Database", "Backups"));
            var duongDanNguon = Path.Combine(thuMucSaoLuu, Path.GetFileName(tenTepBackup));
            if (!File.Exists(duongDanNguon)) return KetQuaXuLy.Loi("Không tìm thấy tệp sao lưu (.bak).");

            var chuoiKetNoi = _cauHinhHeThong.GetConnectionString("DefaultConnection")
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=QuanLyThoiKhoaBieu;Trusted_Connection=True;TrustServerCertificate=True";
            var boPhanTichKetNoi = new SqlConnectionStringBuilder(chuoiKetNoi);
            var tenCoSoDuLieu = string.IsNullOrWhiteSpace(boPhanTichKetNoi.InitialCatalog) ? "QuanLyThoiKhoaBieu" : boPhanTichKetNoi.InitialCatalog;
            boPhanTichKetNoi.InitialCatalog = "master";

            await using var ketNoiMaster = new SqlConnection(boPhanTichKetNoi.ConnectionString);
            await ketNoiMaster.OpenAsync();
            await using var lenhSql = ketNoiMaster.CreateCommand();
            lenhSql.CommandText = $@"
ALTER DATABASE [{tenCoSoDuLieu}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [{tenCoSoDuLieu}] FROM DISK = @duongDan WITH REPLACE;
ALTER DATABASE [{tenCoSoDuLieu}] SET MULTI_USER;";
            lenhSql.Parameters.AddWithValue("@duongDan", duongDanNguon);
            await lenhSql.ExecuteNonQueryAsync();

            return KetQuaXuLy.Ok($"Đã phục hồi SQL Server từ bản sao lưu '{tenTepBackup}'.");
        }
        catch (Exception loi)
        {
            return KetQuaXuLy.Loi($"Lỗi phục hồi dữ liệu: {loi.Message}");
        }
    }
}
