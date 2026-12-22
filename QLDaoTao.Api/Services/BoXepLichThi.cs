using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Module nghiệp vụ chuyên trách xếp lịch thi kết thúc học phần:
/// hỗ trợ thời lượng thi theo môn, hình thức thi, khoảng cách giữa hai môn thi,
/// số môn thi tối đa mỗi ngày, điều kiện học đủ tiết trước khi thi và khóa ca thi.
/// </summary>
public class BoXepLichThi(
    IDbContextFactory<UngDungDbContext> nhaMayDb,
    BoKiemTraXungDotLich boKiemTra)
{
    public record KetQuaXepThi(
        int SoBuoiThiDaXep,
        int TongBuoiThiYeuCau,
        List<string> MonKhongXepDuoc,
        List<MucChuaXepDuoc> DanhSachThieuThi,
        string ThongBao);

    public async Task<KetQuaXepThi> XepThiVaoPhienBanAsync(
        UngDungDbContext csdl,
        TimetableVersion phienBan,
        int? maLopHoc,
        int maNguoiThucHien,
        BoiCanhXepLich boiCanh,
        int? tuTuan = null,
        CancellationToken ct = default,
        HashSet<int>? scope = null)
    {
        int maNamHoc = phienBan.AcademicTermId;
        int tongSoTuan = Math.Max(1, boiCanh.NamHoc.TotalWeeks);
        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(boiCanh.CauHinhLich.AllowedRegularDays);
        int khoangCachNgayThi = Math.Max(0, boiCanh.CauHinhLich.MinDaysBetweenExams);
        int soMonThiToiDaNgay = Math.Max(1, boiCanh.CauHinhLich.MaxExamsPerDay);

        // Xóa lịch thi cũ không bị khóa từ tuần tuTuan trở đi
        var lichThiCu = phienBan.Slots
            .Where(b => b.IsExam && !b.IsLocked && (!maLopHoc.HasValue || b.ClassGroupId == maLopHoc.Value)
                && (!tuTuan.HasValue || b.WeekNumber >= tuTuan.Value))
            .ToList();
        if (lichThiCu.Count > 0)
        {
            csdl.ScheduleSlots.RemoveRange(lichThiCu);
            await csdl.SaveChangesAsync(ct);
            foreach (var slotCu in lichThiCu) phienBan.Slots.Remove(slotCu);
        }

        var phanCongDaCoThiGiuNguyen = phienBan.Slots
            .Where(b => b.IsExam && b.TeachingAssignmentId.HasValue && b.Status != SlotStatus.CancelledByEvent)
            .Select(b => b.TeachingAssignmentId!.Value)
            .ToHashSet();

        var lichBanLop = new HashSet<(int MaLop, int SoTuan, int Thu, int Tiet)>();
        var lichBanGiaoVien = new HashSet<(int MaGiaoVien, int SoTuan, int Thu, int Tiet)>();
        var lichBanPhong = new HashSet<(int MaPhong, int SoTuan, int Thu, int Tiet)>();
        var ngayThiTheoLop = new Dictionary<int, List<DateTime>>();

        foreach (var buoi in phienBan.Slots.Where(b => b.Status != SlotStatus.CancelledByEvent))
        {
            for (int tiet = buoi.StartPeriod; tiet < buoi.StartPeriod + buoi.PeriodCount; tiet++)
            {
                lichBanLop.Add((buoi.ClassGroupId, buoi.WeekNumber, buoi.DayOfWeek, tiet));
                lichBanGiaoVien.Add((buoi.TeacherId, buoi.WeekNumber, buoi.DayOfWeek, tiet));
                if (buoi.SecondProctorId.HasValue)
                    lichBanGiaoVien.Add((buoi.SecondProctorId.Value, buoi.WeekNumber, buoi.DayOfWeek, tiet));
                lichBanPhong.Add((buoi.RoomId, buoi.WeekNumber, buoi.DayOfWeek, tiet));
            }
            if (buoi.IsExam)
            {
                var ngayThi = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(boiCanh.NamHoc.StartDate, buoi.WeekNumber, buoi.DayOfWeek);
                if (!ngayThiTheoLop.TryGetValue(buoi.ClassGroupId, out var dsNgay))
                    ngayThiTheoLop[buoi.ClassGroupId] = dsNgay = new List<DateTime>();
                dsNgay.Add(ngayThi);
            }
        }

        bool KhungGioThiTrong(int maLop, int maGiaoVien, int maPhong, int soTuan, int thu, int tietBatDau, int soTietThi, bool kiemTraGianCach)
        {
            if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(tietBatDau, soTietThi, boiCanh.CauHinhLich.MorningPeriods, boiCanh.CauHinhLich.AfternoonPeriods))
                return false;
            if (!boiCanh.TrongNamHoc(soTuan, thu)) return false;
            if (boiCanh.PhongBiKhoa(maPhong, soTuan, thu, tietBatDau, soTietThi)) return false;
            if (BoKiemTraXungDotLich.KiemTraBiChanBoiLichNghi(soTuan, thu, tietBatDau, soTietThi, boiCanh, out _))
                return false;
            if (boiCanh.TimNghiRiengLop(maLop, soTuan, thu) is not null)
                return false;
            if (thu == 7 && boiCanh.CauHinhLich.SaturdayAllowedSessions is { Length: > 0 } satSess)
            {
                bool laSang = tietBatDau <= boiCanh.CauHinhLich.MorningPeriods;
                if (laSang && !satSess.Contains("Sang", StringComparison.OrdinalIgnoreCase)) return false;
                if (!laSang && !satSess.Contains("Chieu", StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (boiCanh.DanhSachLichBan.Any(lb =>
                    lb.TeacherId == maGiaoVien && lb.IsApproved &&
                    BoKiemTraXungDotLich.KhopLichBan(lb, boiCanh.NamHoc, soTuan, thu, tietBatDau, soTietThi)))
                return false;

            if (kiemTraGianCach)
            {
                var ngayUngVien = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(boiCanh.NamHoc.StartDate, soTuan, thu);
                var dsNgayLienQuan = new List<DateTime>();
                if (ngayThiTheoLop.TryGetValue(maLop, out var dsGoc)) dsNgayLienQuan.AddRange(dsGoc);
                if (boiCanh.TapLopXungDot.TryGetValue(maLop, out var lopXungDot))
                {
                    foreach (var relId in lopXungDot)
                        if (ngayThiTheoLop.TryGetValue(relId, out var dsRel)) dsNgayLienQuan.AddRange(dsRel);
                }
                int soMonTrongNgay = dsNgayLienQuan.Count(d => d == ngayUngVien);
                if (soMonTrongNgay >= soMonThiToiDaNgay) return false;
                if (khoangCachNgayThi > 0 && dsNgayLienQuan.Any(d => d != ngayUngVien && Math.Abs((ngayUngVien - d).TotalDays) < khoangCachNgayThi))
                    return false;
            }

            boiCanh.TapLopXungDot.TryGetValue(maLop, out var lopLienQuan);
            for (int tiet = tietBatDau; tiet < tietBatDau + soTietThi; tiet++)
            {
                if (lichBanLop.Contains((maLop, soTuan, thu, tiet))) return false;
                if (lopLienQuan is not null)
                {
                    foreach (var relId in lopLienQuan)
                    {
                        if (lichBanLop.Contains((relId, soTuan, thu, tiet))) return false;
                    }
                }
                if (lichBanGiaoVien.Contains((maGiaoVien, soTuan, thu, tiet))) return false;
                if (lichBanPhong.Contains((maPhong, soTuan, thu, tiet))) return false;
            }
            return true;
        }

        var mocCuoiHocTheoPhanCong = phienBan.Slots
            .Where(b => !b.IsExam && b.Status != SlotStatus.CancelledByEvent && b.TeachingAssignmentId.HasValue)
            .GroupBy(b => b.TeachingAssignmentId!.Value)
            .ToDictionary(g => g.Key, g =>
            {
                var m = g.OrderByDescending(x => x.WeekNumber)
                    .ThenByDescending(x => x.DayOfWeek)
                    .ThenByDescending(x => x.StartPeriod + x.PeriodCount - 1)
                    .First();
                return (m.WeekNumber, m.DayOfWeek, EndPeriod: m.StartPeriod + m.PeriodCount - 1);
            });

        var tongTietDaHocTheoPhanCong = phienBan.Slots
            .Where(b => !b.IsExam && b.Status != SlotStatus.CancelledByEvent && b.TeachingAssignmentId.HasValue)
            .GroupBy(b => b.TeachingAssignmentId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.PeriodCount));

        var phanCongCanXepThi = boiCanh.DanhSachPhanCong
            .Where(pc => !maLopHoc.HasValue || pc.ClassGroupId == maLopHoc.Value)
            .Where(pc => scope == null || scope.Contains(pc.ClassGroupId))
            .OrderBy(pc => pc.PreferredPhase)
            .ThenBy(pc => pc.ClassGroupId)
            .ToList();

        int soBuoiThiDaXep = phanCongDaCoThiGiuNguyen.Count(id => phanCongCanXepThi.Any(pc => pc.Id == id));
        int tongYeuCau = phanCongCanXepThi.Count(pc => boiCanh.DanhMucMonHoc[pc.SubjectId].HasFinalExam);
        var monKhongXepDuoc = new List<string>();
        var danhSachThieu = new List<MucChuaXepDuoc>();

        foreach (var phanCong in phanCongCanXepThi)
        {
            ct.ThrowIfCancellationRequested();
            var monHoc = boiCanh.DanhMucMonHoc[phanCong.SubjectId];
            if (!monHoc.HasFinalExam || phanCongDaCoThiGiuNguyen.Contains(phanCong.Id)) continue;

            var maLop = boiCanh.DanhMucLop[phanCong.ClassGroupId].Code;
            int soTietDaHoc = tongTietDaHocTheoPhanCong.GetValueOrDefault(phanCong.Id, 0);
            if (soTietDaHoc < phanCong.TotalPeriods)
            {
                var lyDoChuaDu = $"{maLop} - {monHoc.ShortCode} (mới học {soTietDaHoc}/{phanCong.TotalPeriods} tiết)";
                monKhongXepDuoc.Add(lyDoChuaDu);
                danhSachThieu.Add(new MucChuaXepDuoc(
                    phanCong.Id, maLop, monHoc.ShortCode, monHoc.Name, 0, true,
                    $"Chưa học đủ số tiết ({soTietDaHoc}/{phanCong.TotalPeriods} tiết)",
                    "Hoàn tất lịch học trước khi xếp thi"));
                continue;
            }

            int soTietThi = Math.Clamp(monHoc.ExamDurationPeriods, 1, 4);
            RoomType loaiPhongThiUuTien = monHoc.ExamFormat switch
            {
                var f when f.Contains("máy", StringComparison.OrdinalIgnoreCase) => RoomType.PhongMay,
                var f when f.Contains("thực hành", StringComparison.OrdinalIgnoreCase) => RoomType.ThucHanh,
                _ => RoomType.LyThuyet
            };

            int sucChuaToiThieu = Math.Max(boiCanh.DanhMucLop[phanCong.ClassGroupId].StudentCount, phanCong.RequiredRoomCapacity);
            var phongThiPhuHop = boiCanh.DanhMucPhongHoc.Values
                .Where(phong => phong.IsAvailable && phong.Capacity >= sucChuaToiThieu &&
                    DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(loaiPhongThiUuTien, phong.RoomType))
                .OrderBy(phong => phong.RoomType == loaiPhongThiUuTien ? 0 : (phong.RoomType == RoomType.LyThuyet ? 1 : 2))
                .ThenBy(phong => phong.Capacity)
                .ToList();

            // Giữ strict theo loại phòng chuyên dụng (PhongMay/ThucHanh), không âm thầm fallback sang phòng lý thuyết.
            int tuanMacDinh = DichVuXepLichTuDong.LayKhoangTuanTheoDot(phanCong.PreferredPhase, tongSoTuan, boiCanh.DanhSachDotHoc).TuanKetThuc;
            var coMocCuoi = mocCuoiHocTheoPhanCong.TryGetValue(phanCong.Id, out var mocCuoi);
            int tuanCuoiHoc = coMocCuoi ? mocCuoi.WeekNumber : tuanMacDinh;
            int minTuanAllowed = Math.Max(1, tuTuan ?? 1);
            int tuanBatDauTimThi = Math.Max(tuanCuoiHoc + 1, minTuanAllowed);

            // Ưu tiên khung ngày thi trong TimetablePlan nếu được cấu hình
            var tuanKhungThi = new List<int>();
            if (boiCanh.DotXepHienTai is { } dot)
            {
                bool laHk2 = string.Equals(phanCong.Semester, "HK2", StringComparison.OrdinalIgnoreCase);
                var startD = laHk2 ? dot.Exam2Start : dot.Exam1Start;
                var endD = laHk2 ? dot.Exam2End : dot.Exam1End;
                if (startD.HasValue && endD.HasValue)
                {
                    int w1 = Math.Clamp((int)Math.Floor((startD.Value.Date - boiCanh.NamHoc.StartDate.Date).TotalDays / 7.0) + 1, 1, tongSoTuan);
                    int w2 = Math.Clamp((int)Math.Floor((endD.Value.Date - boiCanh.NamHoc.StartDate.Date).TotalDays / 7.0) + 1, 1, tongSoTuan);
                    for (int w = w1; w <= w2; w++)
                        if (w >= tuanBatDauTimThi) tuanKhungThi.Add(w);
                }
            }

            var thuTuTuanTimThi = tuanKhungThi
                .Concat(Enumerable.Range(tuanBatDauTimThi, Math.Max(0, tongSoTuan - tuanBatDauTimThi + 1)))
                .Append(tuanCuoiHoc)
                .Where(w => w >= minTuanAllowed && w <= tongSoTuan)
                .Distinct()
                .ToList();

            var nhomGvCoiThi = LayNhomGiamThi(phanCong, boiCanh);
            bool daXepDuocThi = false;

            int sang = Math.Max(1, boiCanh.CauHinhLich.MorningPeriods);
            int chieu = Math.Max(0, boiCanh.CauHinhLich.AfternoonPeriods);
            List<int> LayTietBatDauThi(int thu)
            {
                var ds = new List<int>();
                bool choSang = thu != 7 || boiCanh.CauHinhLich.SaturdayAllowedSessions.Contains("Sang", StringComparison.OrdinalIgnoreCase);
                bool choChieu = thu != 7 || boiCanh.CauHinhLich.SaturdayAllowedSessions.Contains("Chieu", StringComparison.OrdinalIgnoreCase);
                if (choSang)
                    for (int p = 1; p + soTietThi - 1 <= sang; p += Math.Max(1, soTietThi)) ds.Add(p);
                if (choChieu && chieu > 0)
                    for (int p = sang + 1; p + soTietThi - 1 <= sang + chieu; p += Math.Max(1, soTietThi)) ds.Add(p);
                return ds;
            }

            // Vòng 1 tôn trọng giãn cách ngày thi; nếu hết ô mới nới lỏng giãn cách (vòng 2) nhưng vẫn không trùng cứng
            foreach (bool apDungGianCach in new[] { true, false })
            {
                if (daXepDuocThi) break;
                foreach (int soTuan in thuTuTuanTimThi)
                {
                    if (daXepDuocThi) break;
                    foreach (int thu in cacThuChinhKhoa)
                    {
                        if (daXepDuocThi) break;
                        foreach (int tietBatDau in LayTietBatDauThi(thu))
                        {
                            if (daXepDuocThi) break;
                            // Bắt buộc sau thời điểm kết thúc buổi học cuối cùng của học phần (kể cả trong cùng tuần)
                            if (coMocCuoi && (soTuan, thu, tietBatDau).CompareTo((mocCuoi.WeekNumber, mocCuoi.DayOfWeek, mocCuoi.EndPeriod)) <= 0)
                                continue;
                            foreach (var phongThi in phongThiPhuHop)
                            {
                                int gvThi1 = nhomGvCoiThi.FirstOrDefault(gvId =>
                                    KhungGioThiTrong(phanCong.ClassGroupId, gvId, phongThi.Id, soTuan, thu, tietBatDau, soTietThi, apDungGianCach));
                                if (gvThi1 <= 0) continue;

                                int gvThi2 = nhomGvCoiThi.FirstOrDefault(gvId =>
                                    gvId != gvThi1 &&
                                    KhungGioThiTrong(phanCong.ClassGroupId, gvId, phongThi.Id, soTuan, thu, tietBatDau, soTietThi, false));

                                var buoiThiMoi = new ScheduleSlot
                                {
                                    OriginalWeek = soTuan,
                                    OriginalDay = thu,
                                    OriginalPeriod = tietBatDau,
                                    OriginalRoom = phongThi.Id,
                                    TimetableVersionId = phienBan.Id,
                                    TeachingAssignmentId = phanCong.Id,
                                    ClassGroupId = phanCong.ClassGroupId,
                                    SubjectId = phanCong.SubjectId,
                                    TeacherId = gvThi1,
                                    SecondProctorId = gvThi2 > 0 ? gvThi2 : null,
                                    RoomId = phongThi.Id,
                                    WeekNumber = soTuan,
                                    DayOfWeek = thu,
                                    SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDau, boiCanh.CauHinhLich.MorningPeriods),
                                    StartPeriod = tietBatDau,
                                    PeriodCount = soTietThi,
                                    IsExam = true,
                                    IsMakeup = false,
                                    Status = SlotStatus.Active,
                                    Notes = $"Thi {monHoc.ShortCode} ({monHoc.ExamFormat})"
                                };
                                csdl.ScheduleSlots.Add(buoiThiMoi);
                                if (!phienBan.Slots.Contains(buoiThiMoi))
                                    phienBan.Slots.Add(buoiThiMoi);

                                for (int tiet = tietBatDau; tiet < tietBatDau + soTietThi; tiet++)
                                {
                                    lichBanLop.Add((phanCong.ClassGroupId, soTuan, thu, tiet));
                                    lichBanGiaoVien.Add((gvThi1, soTuan, thu, tiet));
                                    if (gvThi2 > 0)
                                        lichBanGiaoVien.Add((gvThi2, soTuan, thu, tiet));
                                    lichBanPhong.Add((phongThi.Id, soTuan, thu, tiet));
                                }

                                var ngayThi = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(boiCanh.NamHoc.StartDate, soTuan, thu);
                                if (!ngayThiTheoLop.TryGetValue(phanCong.ClassGroupId, out var dsNgay))
                                    ngayThiTheoLop[phanCong.ClassGroupId] = dsNgay = new List<DateTime>();
                                dsNgay.Add(ngayThi);

                                soBuoiThiDaXep++;
                                daXepDuocThi = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (!daXepDuocThi)
            {
                monKhongXepDuoc.Add($"{maLop} - {monHoc.ShortCode}");
                string nguyenNhan = phongThiPhuHop.Count == 0
                    ? $"Thiếu phòng {monHoc.ExamFormat} đủ sức chứa ({sucChuaToiThieu})"
                    : "Kín lịch lớp/phòng/giám thị sau tuần kết thúc môn";
                danhSachThieu.Add(new MucChuaXepDuoc(
                    phanCong.Id, maLop, monHoc.ShortCode, monHoc.Name, 0, true,
                    nguyenNhan, "Tìm phòng hoặc xếp thủ công"));
            }
        }

        var nguoiThucHien = await csdl.Users.FindAsync([maNguoiThucHien], ct);
        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = maNamHoc,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBan.Id,
            ActionType = "AutoScheduleExams",
            OldValueJson = JsonSerializer.Serialize(new { SoBuoiThiCu = lichThiCu.Count }),
            NewValueJson = JsonSerializer.Serialize(new { MaLop = maLopHoc, SoBuoiThiMoi = soBuoiThiDaXep }),
            Reason = maLopHoc.HasValue ? $"Xếp tự động lịch thi cho lớp #{maLopHoc}" : "Xếp tự động lịch thi cho toàn trường",
            PerformedByUserId = maNguoiThucHien,
            PerformedByName = nguoiThucHien?.FullName ?? "Phòng đào tạo",
            Timestamp = DateTime.UtcNow
        });
        await csdl.SaveChangesAsync(ct);

        var msg = monKhongXepDuoc.Count == 0
            ? $"Đã xếp tự động {soBuoiThiDaXep}/{tongYeuCau} buổi thi hợp lệ (không xung đột)."
            : $"Đã xếp {soBuoiThiDaXep}/{tongYeuCau} buổi thi. Còn {monKhongXepDuoc.Count} môn chưa xếp được: {string.Join(", ", monKhongXepDuoc)}.";

        return new KetQuaXepThi(soBuoiThiDaXep, tongYeuCau, monKhongXepDuoc, danhSachThieu, msg);
    }

    /// <summary>
    /// Xếp lại lịch thi cho lớp hoặc toàn trường vào một bản Dự thảo mới/đang mở (không sửa đè trực tiếp lên bản đã công bố).
    /// </summary>
    public async Task<(KetQuaXuLy KetQua, int DraftVersionId)> XepLichThiVaoBanDuThaoAsync(
        int maNamHoc,
        int? maLopHoc,
        int maNguoiThucHien,
        DieuChinhLich edits,
        DichVuXepLichTuDong scheduler)
    {
        await using var csdl = await nhaMayDb.CreateDbContextAsync();
        var banCongBo = await csdl.TimetableVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);
        if (banCongBo is null)
            return (KetQuaXuLy.Loi("Chưa có phiên bản Thời khóa biểu chính thức được công bố để xếp lịch thi."), 0);

        int draftId = await edits.MoBanSua(banCongBo.Id, maNguoiThucHien);
        await using var tx = await csdl.Database.BeginTransactionAsync();
        await DieuChinhLich.KhoaPhienBan(csdl, draftId);
        var draftVersion = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstAsync(pb => pb.Id == draftId);
        if (draftVersion.Status is not (TimetableStatus.Draft or TimetableStatus.Rejected))
            return (KetQuaXuLy.Loi("Bản điều chỉnh đang chờ duyệt, không thể xếp lại lịch thi."), draftId);

        var boiCanh = await scheduler.XayDungBoiCanhXepLichAsync(maNamHoc, draftVersion.PlanId);
        var kqThi = await XepThiVaoPhienBanAsync(csdl, draftVersion, maLopHoc, maNguoiThucHien, boiCanh);

        var kiemTra = boKiemTra.DanhGiaToanBoThoiKhoaBieu(draftVersion.Slots, boiCanh, kiemTraDuTongSoTiet: false);
        if (kiemTra.CoXungDotCung)
        {
            await tx.RollbackAsync();
            return (KetQuaXuLy.Loi("Không thể lưu lịch thi dự thảo do xung đột: " + string.Join(" | ", kiemTra.DanhSachXungDotCung.Select(x => x.MoTaChiTiet))), draftId);
        }

        await tx.CommitAsync();
        return (KetQuaXuLy.Ok($"{kqThi.ThongBao} (Đã lưu an toàn vào bản dự thảo #{draftId} — vào Phê duyệt để công bố)."), draftId);
    }

    private static List<int> LayNhomGiamThi(TeachingAssignment phanCong, BoiCanhXepLich boiCanh)
    {
        var ketQua = new List<int>();
        if (phanCong.TeacherId > 0) ketQua.Add(phanCong.TeacherId);
        int khoaId = boiCanh.DanhMucMonHoc.TryGetValue(phanCong.SubjectId, out var mon)
            ? mon.DepartmentId
            : (boiCanh.DanhMucGiaoVien.TryGetValue(phanCong.TeacherId, out var gvChinh) ? gvChinh.DepartmentId : 0);

        if (khoaId > 0)
        {
            ketQua.AddRange(boiCanh.DanhMucGiaoVien.Values
                .Where(g => g.DepartmentId == khoaId && g.Id != phanCong.TeacherId)
                .OrderBy(g => g.Id)
                .Select(g => g.Id));
        }

        ketQua.AddRange(boiCanh.DanhMucGiaoVien.Values
            .Where(g => g.Id != phanCong.TeacherId && g.DepartmentId != khoaId)
            .OrderBy(g => g.Id)
            .Select(g => g.Id));

        return ketQua.Distinct().ToList();
    }
}
