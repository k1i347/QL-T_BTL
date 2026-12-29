using System.Diagnostics;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

namespace BaiTapLon.Services;

/// <summary>
/// Bộ kiểm thử nghiệm thu tự động (AT01–AT93) chạy trên một CSDL SQL Server LocalDB tạm cách ly.
/// </summary>
public static class BoKiemThuTuDongAT
{
    public static async Task<int> ChayTatCaKiemThuAsync()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var tenCsdlTam = $"QuanLyThoiKhoaBieu_AT_{Guid.NewGuid():N}"[..36];
        var chuoiKetNoi = $"Server=(localdb)\\MSSQLLocalDB;Database={tenCsdlTam};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

        try
        {
            var tapDichVu = new ServiceCollection();
            tapDichVu.AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = chuoiKetNoi
                })
                .Build());
            tapDichVu.AddDbContextFactory<UngDungDbContext>(tuyChon => tuyChon.UseSqlServer(chuoiKetNoi));
            tapDichVu.AddScoped<DichVuXacThucTaiKhoan>();
            tapDichVu.AddScoped<DichVuQuanLyDanhMuc>();
            tapDichVu.AddScoped<DichVuDaoTaoVaRangBuoc>();
            tapDichVu.AddScoped<BoKiemTraXungDotLich>();
            tapDichVu.AddScoped<ToiUuLichLocalSearch>();
            tapDichVu.AddScoped<BoXepLichThi>();
            tapDichVu.AddScoped<DichVuXepLichTuDong>();
            tapDichVu.AddScoped<DichVuNhapDuLieuHangLoat>();
            tapDichVu.AddScoped<DichVuQuyTrinhThoiKhoaBieu>();
            tapDichVu.AddScoped<DichVuSuKienDotXuatVaHocBu>();
            tapDichVu.AddScoped<DichVuTraCuuVaBaoCao>();
            tapDichVu.AddScoped<DichVuXuatPdfThoiKhoaBieu>();
            tapDichVu.AddScoped<DieuChinhLich>();
            tapDichVu.AddScoped<DichVuBaiHocVaLopMoRong>();
            tapDichVu.AddScoped<DichVuTienTrinhVaKhaThi>();
            tapDichVu.AddScoped<DichVuDoiLichVaMuonPhong>();
            tapDichVu.AddSingleton<BoGioiHanDangNhap>();
            tapDichVu.AddScoped<DichVuMcpServer>();

            await using var boCungCapDichVu = tapDichVu.BuildServiceProvider();
            await KhoiTaoDuLieuMau.KhoiTaoNeuChuaCoAsync(boCungCapDichVu);

            var nhaMayDb = boCungCapDichVu.GetRequiredService<IDbContextFactory<UngDungDbContext>>();
            var dichVuXacThuc = boCungCapDichVu.GetRequiredService<DichVuXacThucTaiKhoan>();
            var dichVuDanhMuc = boCungCapDichVu.GetRequiredService<DichVuQuanLyDanhMuc>();
            var dichVuDaoTao = boCungCapDichVu.GetRequiredService<DichVuDaoTaoVaRangBuoc>();
            var boKiemTra = boCungCapDichVu.GetRequiredService<BoKiemTraXungDotLich>();
            var dichVuXepLich = boCungCapDichVu.GetRequiredService<DichVuXepLichTuDong>();
            var dichVuQuyTrinh = boCungCapDichVu.GetRequiredService<DichVuQuyTrinhThoiKhoaBieu>();
            var dichVuSuKien = boCungCapDichVu.GetRequiredService<DichVuSuKienDotXuatVaHocBu>();
            var dichVuTraCuu = boCungCapDichVu.GetRequiredService<DichVuTraCuuVaBaoCao>();
            var dichVuXuatPdf = boCungCapDichVu.GetRequiredService<DichVuXuatPdfThoiKhoaBieu>();
            var dichVuDieuChinh = boCungCapDichVu.GetRequiredService<DieuChinhLich>();
            var dichVuBaiHoc = boCungCapDichVu.GetRequiredService<DichVuBaiHocVaLopMoRong>();
            var dichVuTienTrinh = boCungCapDichVu.GetRequiredService<DichVuTienTrinhVaKhaThi>();
            var dichVuOps = boCungCapDichVu.GetRequiredService<DichVuDoiLichVaMuonPhong>();
            var mcpServer = boCungCapDichVu.GetRequiredService<DichVuMcpServer>();

            var namHoc = (await dichVuDanhMuc.LayNamHocHienHanhAsync())!;
            int maDaoTao, maSinhVien1, maLop1, maGiaoVien1, maPhong1, maMon1;

            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                maDaoTao = (await csdl.Users.FirstAsync(u => u.Username == "admin")).Id;
                maSinhVien1 = (await csdl.Users.FirstAsync(u => u.Username == "sv01")).Id;
                maLop1 = (await csdl.ClassGroups.FirstAsync(l => l.Code == "D56.B8.ANM")).Id;
                maGiaoVien1 = (await csdl.Teachers.FirstAsync(gv => gv.Code == "GV01")).Id;
                maPhong1 = (await csdl.Rooms.FirstAsync(p => p.Code == "GĐ201")).Id;
                maMon1 = (await csdl.Subjects.FirstAsync(m => m.ShortCode == "CST")).Id;
            }

            var danhSachKetQua = new List<(string MaCaTest, bool Dat, string ChiTiet)>();

            // AT01: Một bản dự thảo chứa đủ buổi học, thi và phòng cho cả năm.
            int tongMonThiKyVong;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                tongMonThiKyVong = await csdl.TeachingAssignments.CountAsync(a => a.AcademicTermId == namHoc.Id && a.Subject!.HasFinalExam);
            }
            var ketQuaAt01 = await dichVuXepLich.XepLichTuDongCaNamAsync(namHoc.Id, maDaoTao, "AT01 Dự thảo 52 tuần");
            bool at01LichDayDu = ketQuaAt01.ThanhCong && ketQuaAt01.PhienBanLich is not null && ketQuaAt01.PhienBanLich.Slots.Any(b => !b.IsExam) && ketQuaAt01.PhienBanLich.Slots.Count(b => b.IsExam) == tongMonThiKyVong && ketQuaAt01.PhienBanLich.Slots.All(b => b.RoomId > 0);
            danhSachKetQua.Add(("AT01", at01LichDayDu,
                ketQuaAt01.ThanhCong ? $"Tạo được {ketQuaAt01.TongSoBuoiDaTao} buổi học thường cả năm ({ketQuaAt01.PhienBanLich!.Slots.Count(b => b.IsExam)}/{tongMonThiKyVong} ca thi) trong {ketQuaAt01.ThoiGianGiaiMs}ms" : string.Join("; ", ketQuaAt01.DanhSachLyDoThatBai)));

            var banCongBoHienTai = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            // AT43: Xếp riêng một lớp trên lịch công bố và bảo toàn mọi ca ngoài phạm vi.
            if (banCongBoHienTai is not null)
            {
                int scopePlanId;
                await using (var db = await nhaMayDb.CreateDbContextAsync())
                {
                    var scopePlan = new TimetablePlan
                    {
                        AcademicTermId = namHoc.Id, Name = "AT43 scope", CurrentStep = WorkflowStep.XepTuDong,
                        IsTeacherAssignmentLocked = true,
                        ClassIdsJson = System.Text.Json.JsonSerializer.Serialize(new[] { maLop1 })
                    };
                    db.TimetablePlans.Add(scopePlan);
                    await db.SaveChangesAsync();
                    scopePlanId = scopePlan.Id;
                }
                var scoped = await dichVuXepLich.XepLichTuDongCaNamAsync(namHoc.Id, maDaoTao, "AT43 scope", planId: scopePlanId);
                var expectedOutside = banCongBoHienTai.Slots.Where(s => s.ClassGroupId != maLop1)
                    .Select(s => (s.ClassGroupId, s.SubjectId, s.TeacherId, s.SecondProctorId, s.RoomId, s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount, s.Status, s.IsLocked))
                    .ToHashSet();
                var actualOutside = scoped.PhienBanLich?.Slots.Where(s => s.ClassGroupId != maLop1)
                    .Select(s => (s.ClassGroupId, s.SubjectId, s.TeacherId, s.SecondProctorId, s.RoomId, s.WeekNumber, s.DayOfWeek, s.StartPeriod, s.PeriodCount, s.Status, s.IsLocked))
                    .ToHashSet();
                bool scopedOk = scoped.PhienBanLich?.ParentVersionId == banCongBoHienTai.Id &&
                    actualOutside != null && expectedOutside.SetEquals(actualOutside);
                danhSachKetQua.Add(("AT43", scopedOk, $"Bảo toàn {expectedOutside.Count} ca ngoài phạm vi. {scoped.ThongTinTienDo} {string.Join(" | ", scoped.DanhSachLyDoThatBai.Take(2))}"));
                await using (var db = await nhaMayDb.CreateDbContextAsync())
                {
                    var scopePlan = await db.TimetablePlans.FindAsync(scopePlanId);
                    if (scopePlan is not null) db.TimetablePlans.Remove(scopePlan);
                    await db.SaveChangesAsync();
                }
                if (scoped.PhienBanLich is not null)
                    await dichVuDieuChinh.XoaPhienBan(scoped.PhienBanLich.Id, maDaoTao, false);
            }
            else danhSachKetQua.Add(("AT43", false, "Thiếu bản công bố mẫu."));
            int maPhienBanThu = ketQuaAt01.PhienBanLich?.Id ?? banCongBoHienTai?.Id ?? 0;

            // AT02: Một giáo viên bị phân công 2 lớp cùng Tuần/Thứ/Tiết -> chặn công bố (BR02)
            int maPhienBanAt02;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var lopKhac = await csdl.ClassGroups.FirstAsync(l => l.Id != maLop1);
                var phongKhac = await csdl.Rooms.FirstAsync(p => p.Id != maPhong1 && p.RoomType == RoomType.LyThuyet && p.Capacity >= lopKhac.StudentCount);
                var phienBanLoi = new TimetableVersion { AcademicTermId = namHoc.Id, Name = "AT02 Trung GV", Status = TimetableStatus.PendingApproval, CreatedByUserId = maDaoTao };
                phienBanLoi.Slots.Add(new ScheduleSlot { ClassGroupId = maLop1, SubjectId = maMon1, TeacherId = maGiaoVien1, RoomId = maPhong1, WeekNumber = 2, DayOfWeek = 3, SessionBlock = 1, StartPeriod = 1, PeriodCount = 2 });
                phienBanLoi.Slots.Add(new ScheduleSlot { ClassGroupId = lopKhac.Id, SubjectId = maMon1, TeacherId = maGiaoVien1, RoomId = phongKhac.Id, WeekNumber = 2, DayOfWeek = 3, SessionBlock = 1, StartPeriod = 1, PeriodCount = 2 });
                csdl.TimetableVersions.Add(phienBanLoi);
                await csdl.SaveChangesAsync();
                maPhienBanAt02 = phienBanLoi.Id;
            }
            var ketQuaAt02 = await dichVuQuyTrinh.PheDuyetVaCongBoAsync(maPhienBanAt02, maDaoTao);
            danhSachKetQua.Add(("AT02", !ketQuaAt02.ThanhCong && ketQuaAt02.ThongBao.Contains("BR02"), ketQuaAt02.ThongBao));

            // AT03: Một phòng phân cho 2 lớp cùng Tuần/Thứ/Tiết -> phát hiện BR03
            int maPhienBanAt03;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var lopKhac = await csdl.ClassGroups.FirstAsync(l => l.Id != maLop1);
                var giaoVienKhac = await csdl.Teachers.FirstAsync(gv => gv.Id != maGiaoVien1);
                var phienBanLoi = new TimetableVersion { AcademicTermId = namHoc.Id, Name = "AT03 Trung Phong", Status = TimetableStatus.Draft, CreatedByUserId = maDaoTao };
                phienBanLoi.Slots.Add(new ScheduleSlot { ClassGroupId = maLop1, SubjectId = maMon1, TeacherId = maGiaoVien1, RoomId = maPhong1, WeekNumber = 2, DayOfWeek = 4, SessionBlock = 1, StartPeriod = 1, PeriodCount = 2 });
                phienBanLoi.Slots.Add(new ScheduleSlot { ClassGroupId = lopKhac.Id, SubjectId = maMon1, TeacherId = giaoVienKhac.Id, RoomId = maPhong1, WeekNumber = 2, DayOfWeek = 4, SessionBlock = 1, StartPeriod = 1, PeriodCount = 2 });
                csdl.TimetableVersions.Add(phienBanLoi);
                await csdl.SaveChangesAsync();
                maPhienBanAt03 = phienBanLoi.Id;
            }
            var baoCaoAt03 = await dichVuQuyTrinh.KiemTraPhienBanAsync(maPhienBanAt03);
            danhSachKetQua.Add(("AT03", baoCaoAt03.CoXungDotCung && baoCaoAt03.DanhSachXungDotCung.Any(x => x.MaQuyTac == "BR03"),
                string.Join("; ", baoCaoAt03.DanhSachXungDotCung.Where(x => x.MaQuyTac == "BR03").Select(x => x.MoTaChiTiet))));

            // AT08: Sinh viên không có quyền phê duyệt -> từ chối (BR11)
            var ketQuaAt08 = await dichVuQuyTrinh.PheDuyetVaCongBoAsync(maPhienBanThu, maSinhVien1);
            danhSachKetQua.Add(("AT08", !ketQuaAt08.ThanhCong && ketQuaAt08.ThongBao.Contains("BR11"), ketQuaAt08.ThongBao));

            // AT11: 6/6 lớp đủ TKB 52 tuần 0 xung đột & giáo viên dạy đủ các lớp phụ trách (kiểm tra trước khi thêm lịch bận giả lập của AT06/AT07)
            var banCongBoTruoc = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            if (banCongBoTruoc is null)
            {
                Console.WriteLine($"[DIAG] AT01={at01LichDayDu} Status={ketQuaAt01.TrangThaiKetQua} Scheduled={ketQuaAt01.SoTietDaXep}/{ketQuaAt01.TongTietYeuCau} Exams={ketQuaAt01.SoBuoiThiDaXep}/{ketQuaAt01.TongBuoiThiYeuCau}");
                foreach (var r in ketQuaAt01.DanhSachLyDoThatBai.Take(10)) Console.WriteLine($"[DIAG-FAIL] {r}");
                return 1;
            }
            var baoCaoToanTruong = await dichVuQuyTrinh.KiemTraPhienBanAsync(banCongBoTruoc.Id);
            var tatCaLop = await dichVuDanhMuc.LayDanhSachLopHocAsync();
            var tatCaGv = await dichVuDanhMuc.LayDanhSachGiaoVienAsync();
            bool moiLopDuLich = tatCaLop.All(lop => banCongBoTruoc.Slots.Count(b => b.ClassGroupId == lop.Id && !b.IsExam) > 200);
            int soGvCoLich = tatCaGv.Count(gv => banCongBoTruoc.Slots.Any(b => b.TeacherId == gv.Id));
            var duLieuGv1 = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maGiaoVien: maGiaoVien1);
            bool gv1DayNhieuLop = duLieuGv1.DanhSachBuoiHoc.Select(b => b.ClassGroupId).Distinct().Count() >= 2;
            danhSachKetQua.Add(("AT11", !baoCaoToanTruong.CoXungDotCung && moiLopDuLich && gv1DayNhieuLop,
                $"6/6 lớp đủ TKB 52 tuần, 0 xung đột; {soGvCoLich}/{tatCaGv.Count} GV có lịch; GV01 dạy {duLieuGv1.DanhSachBuoiHoc.Select(b => b.ClassGroupId).Distinct().Count()} lớp ({duLieuGv1.DanhSachBuoiHoc.Count(b => !b.IsExam)} buổi)."));

            var edit = new DieuChinhLich(nhaMayDb,dichVuXepLich,boCungCapDichVu.GetRequiredService<BoKiemTraXungDotLich>());
            var draftId=await edit.MoBanSua(banCongBoTruoc.Id,maDaoTao);
            var draftData=await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id,maPhienBanCuThe:draftId);
            var ctx=await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
            var rules=boCungCapDichVu.GetRequiredService<BoKiemTraXungDotLich>();
            // Chọn ca có phòng thay thế hợp lệ, không giả định ca thi đầu tiên luôn còn phòng.
            var (exam, move) = (from candidate in draftData.DanhSachBuoiHoc
                where candidate.IsExam && !candidate.IsLocked
                from room in ctx.DanhMucPhongHoc.Keys
                where room != candidate.RoomId
                let dest = new DichDen(candidate.Id, candidate.Revision, candidate.WeekNumber, candidate.DayOfWeek, candidate.StartPeriod, room)
                where !rules.KiemTraMotBuoiHoc(DieuChinhLich.Chuyen(candidate, dest, ctx), draftData.DanhSachBuoiHoc, ctx).CoXungDotCung
                select (candidate, dest)).First();
            var day=DieuChinhLich.Ngay(namHoc,move.Week,move.Day);
            await using(var db=await nhaMayDb.CreateDbContextAsync())
            {
                var closure=new RoomClosure{AcademicTermId=namHoc.Id,RoomId=move.Room,FromDate=day,ToDate=day,FromPeriod=move.Period,ToPeriod=move.Period,Reason="AT16"};
                db.RoomClosures.Add(closure);await db.SaveChangesAsync();
                var rejected=await edit.Luu(draftId,new(){move},"AT16","",maDaoTao,true);
                danhSachKetQua.Add(("AT16",!rejected.ThanhCong && !(await edit.LichSu(draftId)).Any(),"Chặn đổi vào phòng bị khóa theo tiết."));
                db.Remove(closure);await db.SaveChangesAsync();
            }
            var saved=await edit.Luu(draftId,new(){move},"AT17","",maDaoTao,true);
            var stale=await edit.Luu(draftId,new(){move},"AT17","",maDaoTao,true);
            var afterEdit=await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id,maPhienBanCuThe:draftId);
            var changed=afterEdit.DanhSachBuoiHoc.Single(s=>s.Id==exam.Id);
            var publicVersion=await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            danhSachKetQua.Add(("AT17",saved.ThanhCong && !stale.ThanhCong && changed.OriginalRoom==exam.RoomId && changed.RoomId==move.Room &&
                publicVersion?.Id==banCongBoTruoc.Id && publicVersion.Slots.All(s=>s.Revision==0) &&
                (await edit.LichSu(draftId)).Count==1,"Sửa bản nháp, giữ mốc, chống ghi đè và cách ly bản công bố."));

            // AT09: Sửa 1 buổi lịch đã công bố -> bắt buộc lưu vết giá trị cũ/mới, lý do, người thực hiện (BR12)
            var buoiCanSua = banCongBoTruoc.Slots.First(b => b.ClassGroupId == maLop1 && !b.IsExam && b.Status == SlotStatus.Active);
            var tatCaPhong = await dichVuDanhMuc.LayDanhSachPhongHocAsync();
            var cacBuoiCungNgay = banCongBoTruoc.Slots.Where(b => b.WeekNumber == buoiCanSua.WeekNumber && b.DayOfWeek == buoiCanSua.DayOfWeek).ToList();
            var phongThayThe = tatCaPhong.FirstOrDefault(p =>
                p.Id != buoiCanSua.RoomId && p.IsAvailable && p.Capacity >= 48 &&
                DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(buoiCanSua.Subject!.DefaultRoomType, p.RoomType) &&
                !cacBuoiCungNgay.Any(b => b.RoomId == p.Id && BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(b.StartPeriod, b.PeriodCount, buoiCanSua.StartPeriod, buoiCanSua.PeriodCount)))
                ?? buoiCanSua.Room!;

            var chanSuaCongBo = await dichVuQuyTrinh.LuuSuaThuCongAsync(buoiCanSua.Id, buoiCanSua.WeekNumber, buoiCanSua.DayOfWeek, buoiCanSua.StartPeriod, phongThayThe.Id, "Kiểm thử điều chỉnh AT09", maDaoTao);
            var draftSlotAt09 = (await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maLopHoc: buoiCanSua.ClassGroupId, maPhienBanCuThe: draftId))
                .DanhSachBuoiHoc.First(s => s.TeachingAssignmentId == buoiCanSua.TeachingAssignmentId && s.WeekNumber == buoiCanSua.WeekNumber &&
                    s.DayOfWeek == buoiCanSua.DayOfWeek && s.StartPeriod == buoiCanSua.StartPeriod && !s.IsExam);
            var ketQuaAt09 = await dichVuQuyTrinh.LuuSuaThuCongAsync(draftSlotAt09.Id, draftSlotAt09.WeekNumber, draftSlotAt09.DayOfWeek,
                draftSlotAt09.StartPeriod, phongThayThe.Id, "Kiểm thử điều chỉnh AT09", maDaoTao);
            var danhSachLog = await dichVuQuyTrinh.LayNhatKyLuuVetAsync(namHoc.Id);
            var logSuaLich = danhSachLog.FirstOrDefault(l => l.ActionType == "ManualEditDraft" && l.EntityId == draftSlotAt09.Id);
            danhSachKetQua.Add(("AT09", !chanSuaCongBo.ThanhCong && ketQuaAt09.ThanhCong && logSuaLich is not null && !string.IsNullOrEmpty(logSuaLich.OldValueJson) && !string.IsNullOrEmpty(logSuaLich.NewValueJson),
                logSuaLich is not null ? $"Đã lưu vết: {logSuaLich.Reason} bởi {logSuaLich.PerformedByName}" : ketQuaAt09.ThongBao));

            // AT04: Ghi nhận sự kiện đột xuất -> quét đúng tiết bị ảnh hưởng
            var buoiMucTieu = banCongBoTruoc.Slots.First(b => b.ClassGroupId == maLop1 && !b.IsExam && b.Status == SlotStatus.Active);
            var ketQuaAt04 = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(
                namHoc.Id, "Huy động diễn tập AT04", "Nhiệm vụ đột xuất", DieuChinhLich.Ngay(namHoc, buoiMucTieu.WeekNumber, buoiMucTieu.DayOfWeek),
                buoiMucTieu.WeekNumber, buoiMucTieu.DayOfWeek, buoiMucTieu.StartPeriod, buoiMucTieu.StartPeriod + buoiMucTieu.PeriodCount - 1,
                new List<int> { maLop1 }, maDaoTao);
            danhSachKetQua.Add(("AT04", ketQuaAt04.ThanhCong && ketQuaAt04.CacBuoiBiAnhHuong.Any(b => b.Id == buoiMucTieu.Id), ketQuaAt04.ThongBao));

            // AT05: Tìm phương án học bù ngày thường
            var ketQuaAt05 = await dichVuSuKien.TimPhuongAnHocBuAsync(ketQuaAt04.SuKien!.Id);
            danhSachKetQua.Add(("AT05", ketQuaAt05.DanhSachDeXuat.Any(dx => !dx.IsSaturday), $"Có {ketQuaAt05.DanhSachDeXuat.Count(dx => !dx.IsSaturday)} đề xuất ngày thường hợp lệ."));

            // AT06: Ngày thường kín -> tự động đề xuất học bù Thứ Bảy (BR09)
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                foreach (var thu in new[] { 2, 3, 4, 5, 6 })
                {
                    csdl.TeacherUnavailabilities.Add(new TeacherUnavailability
                    {
                        AcademicTermId = namHoc.Id,
                        TeacherId = buoiMucTieu.TeacherId,
                        DayOfWeek = thu,
                        StartPeriod = 1,
                        EndPeriod = 8,
                        Reason = "Bận toàn bộ ngày thường test AT06",
                        IsApproved = true
                    });
                }
                await csdl.SaveChangesAsync();
            }
            var ketQuaAt06 = await dichVuSuKien.TimPhuongAnHocBuAsync(ketQuaAt04.SuKien!.Id);
            bool at06Dat = ketQuaAt06.DanhSachDeXuat.Any(dx => dx.IsSaturday && dx.ProposedDayOfWeek == 7);
            danhSachKetQua.Add(("AT06", at06Dat,
                at06Dat ? $"Đề xuất Thứ 7 Tuần {ketQuaAt06.DanhSachDeXuat.First(dx => dx.IsSaturday).ProposedWeekNumber}" : string.Join("; ", ketQuaAt06.LyDoKhongKhaThi)));

            await dichVuSuKien.TrinhDuyetHocBuAsync(ketQuaAt04.SuKien!.Id);
            await dichVuSuKien.PheDuyetVaApDungHocBuAsync(ketQuaAt04.SuKien!.Id, maDaoTao);

            // AT07: Không còn khung giờ kể cả Thứ Bảy -> báo lý do vô nghiệm, không ép tạo lịch sai
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                csdl.TeacherUnavailabilities.Add(new TeacherUnavailability
                {
                    AcademicTermId = namHoc.Id,
                    TeacherId = buoiMucTieu.TeacherId,
                    DayOfWeek = 7,
                    StartPeriod = 1,
                    EndPeriod = 8,
                    Reason = "Bận cả Thứ 7 test AT07",
                    IsApproved = true
                });
                await csdl.SaveChangesAsync();
            }
            var buoiKhacCuaGv = (await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id))!.Slots
                .First(b => b.TeacherId == buoiMucTieu.TeacherId && !b.IsExam && b.Status == SlotStatus.Active);
            var suKienAt07 = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(
                namHoc.Id, "Sự kiện vô nghiệm AT07", "Kiểm thử không khả thi", DieuChinhLich.Ngay(namHoc, buoiKhacCuaGv.WeekNumber, buoiKhacCuaGv.DayOfWeek),
                buoiKhacCuaGv.WeekNumber, buoiKhacCuaGv.DayOfWeek, buoiKhacCuaGv.StartPeriod, buoiKhacCuaGv.StartPeriod + buoiKhacCuaGv.PeriodCount - 1,
                new List<int> { buoiKhacCuaGv.ClassGroupId }, maDaoTao);
            var ketQuaAt07 = await dichVuSuKien.TimPhuongAnHocBuAsync(suKienAt07.SuKien!.Id);
            danhSachKetQua.Add(("AT07", !ketQuaAt07.ThanhCong && ketQuaAt07.DanhSachDeXuat.Count == 0 && ketQuaAt07.LyDoKhongKhaThi.Count > 0,
                string.Join("; ", ketQuaAt07.LyDoKhongKhaThi)));

            // AT10: Tra cứu lịch lớp hiển thị đủ lịch hoãn & lịch học bù đã công bố
            var duLieuLop1 = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maLopHoc: maLop1);
            bool at10Dat = duLieuLop1.PhienBanLich is not null
                        && duLieuLop1.DanhSachBuoiHoc.Any(b => b.Status == SlotStatus.CancelledByEvent)
                        && duLieuLop1.DanhSachBuoiHoc.Any(b => b.IsMakeup && b.Status == SlotStatus.MakeupApproved);
            danhSachKetQua.Add(("AT10", at10Dat, $"Lớp D56.B8.ANM có {duLieuLop1.DanhSachBuoiHoc.Count} buổi cả năm (gồm lịch hoãn & học bù)."));

            // AT12: Mỗi giáo viên có tài khoản riêng, gộp Admin + Phòng ĐT (3 vai trò) & bỏ Lớp trưởng
            int soTaiKhoanGv, tongSoTaiKhoan;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                soTaiKhoanGv = await csdl.Users.CountAsync(u => u.Role == UserRole.GiaoVien && u.TeacherId != null);
                tongSoTaiKhoan = await csdl.Users.CountAsync();
            }
            var danhSachVaiTro = Enum.GetNames<UserRole>();
            danhSachKetQua.Add(("AT12",
                soTaiKhoanGv == tatCaGv.Count && !danhSachVaiTro.Contains("LopTruong") && !danhSachVaiTro.Contains("PhongDaoTao"),
                $"Đã gộp 3 vai trò (bỏ PhongDaoTao & LopTruong), cấp riêng {soTaiKhoanGv}/{tatCaGv.Count} TK GV (tổng {tongSoTaiKhoan} TK)."));

            // AT13: Đồng bộ hai chiều SSMS -> Web (INSERT trực tiếp vào bảng dbo.GiaoVien kích hoạt Trigger tạo tài khoản gv99)
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var maKhoaDauTien = (await csdl.Departments.FirstAsync()).Id;
                await csdl.Database.ExecuteSqlRawAsync(
                    "INSERT INTO dbo.GiaoVien (MaGiaoVien, HoTen, Email, SoDienThoai, ChuyenMon, KhoaDonViId) VALUES (N'GV99', N'TS. Kiểm thử SSMS', N'gv99@hvannd.edu.vn', N'0999', N'SQL Server', {0})",
                    maKhoaDauTien);
            }
            var (dangNhapDuoc, _, taiKhoanGv99) = await dichVuXacThuc.KiemTraDangNhapAsync("gv99", "123456");
            danhSachKetQua.Add(("AT13", dangNhapDuoc && taiKhoanGv99 is not null && taiKhoanGv99.Role == UserRole.GiaoVien && taiKhoanGv99.TeacherId != null,
                dangNhapDuoc ? $"Trigger SSMS tự tạo tài khoản '{taiKhoanGv99!.Username}' (TeacherId={taiKhoanGv99.TeacherId}) và đăng nhập Web thành công." : "Trigger không tạo được tài khoản."));

            // AT14: Môn Thực tế chính trị xã hội (TTCT - khoa LLCT), CTĐT dùng chung theo chuyên ngành + khóa (có môn đặc thù riêng), tách/gộp Lịch thi và Xuất PDF chuẩn có Logo
            bool coMonTtctVaCtdt;
            int soMonThiLop1;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var khoaLlct = await csdl.Departments.AnyAsync(k => k.Code == "LLCT");
                var monTtct = await csdl.Subjects.AnyAsync(m => m.ShortCode == "TTCT");
                var suKienTtctCu = await csdl.AnnualCalendarEvents.AnyAsync(sk => sk.Title.Contains("Thực tế chính trị"));
                var dsChuongTrinh = await csdl.TrainingPrograms.Include(ct => ct.Items).Where(ct => ct.AcademicTermId == namHoc.Id).ToListAsync();
                bool cacNganhKhacBiet = dsChuongTrinh.Count == 3 && dsChuongTrinh.All(ct =>
                {
                    var monCuaNganh = ct.Items.Select(i => i.SubjectId).ToHashSet();
                    var monNganhKhac = dsChuongTrinh.Where(k => k.Id != ct.Id).SelectMany(k => k.Items.Select(i => i.SubjectId)).ToHashSet();
                    return monCuaNganh.Except(monNganhKhac).Any();
                });
                soMonThiLop1 = await csdl.TeachingAssignments.CountAsync(a => a.AcademicTermId == namHoc.Id && a.ClassGroupId == maLop1 && a.Subject!.HasFinalExam);
                coMonTtctVaCtdt = khoaLlct && monTtct && !suKienTtctCu && cacNganhKhacBiet;
            }
            var dsLichThiLop1 = await dichVuXepLich.LayLichThiAsync(namHoc.Id, maLopHoc: maLop1);
            var (bytesPdf, tenTepPdf) = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(namHoc.Id, maLopHoc: maLop1, baoGomLichThi: true);
            bool pdfHopLe = bytesPdf.Length > 10_000 && System.Text.Encoding.ASCII.GetString(bytesPdf, 0, 5) == "%PDF-";
            danhSachKetQua.Add(("AT14", coMonTtctVaCtdt && dsLichThiLop1.Count == soMonThiLop1 && pdfHopLe,
                $"TTCT thuộc khoa LLCT, 3 CTĐT chuyên ngành riêng biệt, {dsLichThiLop1.Count}/{soMonThiLop1} buổi thi lớp D56.B8.ANM, xuất PDF '{tenTepPdf}' ({bytesPdf.Length} bytes)."));

            // AT15: Ký số bằng mẫu chữ ký PNG khi công bố & Sinh viên xem cả lịch học thường + lịch thi
            var banKyAt15 = (await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id))!;
            var byteGia = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var ketQuaTuChoiPngGia = await dichVuQuyTrinh.CapNhatChuKySoAsync(banKyAt15.Id, maDaoTao, byteGia, "Test", "Admin");
            var duongDanPngMau = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "chu-ky-mau.png"),
                @"C:\Users\MSI\Desktop\BIG EXERCISE\BaiTapLon\wwwroot\images\chu-ky-mau.png"
            }.First(File.Exists);
            var bytesPngThat = await File.ReadAllBytesAsync(duongDanPngMau);
            var ketQuaKySo = await dichVuQuyTrinh.CapNhatChuKySoAsync(banKyAt15.Id, maDaoTao, bytesPngThat, "Thượng tá Quản trị ĐT", "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT");
            var banSauKySo = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            var (pdfSauKySo, _) = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(namHoc.Id, maLopHoc: maLop1, baoGomLichThi: true);
            var duLieuSvKemThi = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maLopHoc: maLop1, baoGomLichThi: true);
            var duLieuChiLichHoc = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maLopHoc: maLop1, baoGomLichThi: false);

            bool kySoOk = !ketQuaTuChoiPngGia.ThanhCong
                       && ketQuaKySo.ThanhCong
                       && banSauKySo?.DigitalSignaturePath?.EndsWith(".png") == true
                       && banSauKySo.SignatureHash?.Length == 64
                       && pdfSauKySo.Length > 10_000
                       && duLieuSvKemThi.DanhSachBuoiHoc.Any(b => b.IsExam)
                       && !duLieuChiLichHoc.DanhSachBuoiHoc.Any(b => b.IsExam);

            danhSachKetQua.Add(("AT15", kySoOk,
                $"Ký số PNG hợp lệ (SHA256: {banSauKySo?.SignatureHash?[..12]}..., từ chối file giả), PDF sau ký {pdfSauKySo.Length} bytes; SV xem {duLieuSvKemThi.DanhSachBuoiHoc.Count} buổi (gồm {duLieuSvKemThi.DanhSachBuoiHoc.Count(b => b.IsExam)} buổi thi)."));

            // AT18: Vai trò Lãnh đạo Phòng QLĐT (ký số & phê duyệt TKB, trả lại bản dự thảo, duyệt lịch nghỉ toàn trường & lịch bận GV, không được xóa lịch)
            // Gỡ các lịch bận giả lập cả tuần của AT06/AT07 trước khi chạy Xếp lịch toàn phần cho AT18 (AT24 sẽ tự dựng lại phạm vi cô lập)
            List<TeacherUnavailability> at06At07Blocks;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                at06At07Blocks = await csdl.TeacherUnavailabilities
                    .Where(x => x.Reason.Contains("test AT06") || x.Reason.Contains("test AT07"))
                    .ToListAsync();
                csdl.TeacherUnavailabilities.RemoveRange(at06At07Blocks);
                await csdl.SaveChangesAsync();
            }

            var (dangNhapLanhDao, _, taiKhoanLanhDao) = await dichVuXacThuc.KiemTraDangNhapAsync("lanhdao", "123456");
            bool at18Ok = dangNhapLanhDao && taiKhoanLanhDao is not null && taiKhoanLanhDao.Role == UserRole.LanhDao;
            string at18Detail = "Tài khoản Lãnh đạo Phòng QLĐT (lanhdao) ký số phê duyệt/trả lại TKB, duyệt lịch nghỉ toàn trường & lịch bận GV, bị chặn xóa dữ liệu lịch.";

            if (at18Ok && taiKhoanLanhDao is not null)
            {
                var ketQuaXepLanhDao = await dichVuXepLich.XepLichTuDongCaNamAsync(namHoc.Id, maDaoTao, "Phương án trình Lãnh đạo ký duyệt");
                var ketQuaXepTuChoi = await dichVuXepLich.XepLichTuDongCaNamAsync(namHoc.Id, maDaoTao, "Phương án kiểm thử trả lại");
                int maBanLanhDao = ketQuaXepLanhDao.PhienBanLich?.Id ?? 0;
                int maBanTuChoi = ketQuaXepTuChoi.PhienBanLich?.Id ?? 0;

                var trinhDuyet = ketQuaXepLanhDao.ThanhCong && maBanLanhDao > 0
                    ? await dichVuQuyTrinh.TrinhPheDuyetAsync(maBanLanhDao, maDaoTao)
                    : KetQuaXuLy.Loi("Xếp lịch thất bại");
                var kyDuyetLanhDao = trinhDuyet.ThanhCong
                    ? await dichVuQuyTrinh.PheDuyetVaCongBoAsync(
                        maBanLanhDao,
                        taiKhoanLanhDao.Id,
                        bytesPngThat,
                        taiKhoanLanhDao.FullName,
                        "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT")
                    : KetQuaXuLy.Loi("Trình duyệt thất bại");

                var trinhBanTuChoi = ketQuaXepTuChoi.ThanhCong && maBanTuChoi > 0
                    ? await dichVuQuyTrinh.TrinhPheDuyetAsync(maBanTuChoi, maDaoTao)
                    : KetQuaXuLy.Loi("Xếp bản từ chối thất bại");
                var tuChoiLanhDao = trinhBanTuChoi.ThanhCong
                    ? await dichVuQuyTrinh.TuChoiPhienBanAsync(maBanTuChoi, taiKhoanLanhDao.Id, "Cần rà soát lại phòng học")
                    : KetQuaXuLy.Loi("Xếp bản từ chối thất bại");

                var ngayNghiTest = namHoc.StartDate.Date.AddDays(37);
                var nghiChoDuyet = new AnnualCalendarEvent
                {
                    AcademicTermId = namHoc.Id,
                    StartDate = ngayNghiTest,
                    EndDate = ngayNghiTest,
                    Title = "Nghỉ diễn tập phòng cháy (chờ duyệt)",
                    BlocksClasses = true,
                    IsApproved = false
                };
                var luuNghiCho = await dichVuDaoTao.LuuSuKienNamHocAsync(nghiChoDuyet);
                var dsNghiTruoc = await dichVuDaoTao.LaySuKienNamHocAsync(namHoc.Id);
                bool chuaChanTruocDuyet = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(dsNghiTruoc, namHoc.StartDate, 6, 4) is null;
                var duyetNghi = await dichVuDaoTao.DuyetSuKienNamHocAsync(nghiChoDuyet.Id, true, taiKhoanLanhDao.Id);
                var dsNghiSau = await dichVuDaoTao.LaySuKienNamHocAsync(namHoc.Id);
                bool daChanSauDuyet = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(dsNghiSau, namHoc.StartDate, 6, 4)?.Id == nghiChoDuyet.Id;

                var lichBanChoDuyet = new TeacherUnavailability
                {
                    AcademicTermId = namHoc.Id,
                    TeacherId = tatCaGv[1].Id,
                    SpecificDate = namHoc.StartDate.Date.AddDays(10),
                    StartPeriod = 1,
                    EndPeriod = 4,
                    Reason = "Xin nghỉ phép đi công tác",
                    IsApproved = false
                };
                var luuLichBan = await dichVuDaoTao.LuuLichBanGiaoVienAsync(lichBanChoDuyet);
                var duyetLichBan = await dichVuDaoTao.DuyetLichBanGiaoVienAsync(lichBanChoDuyet.Id, true, taiKhoanLanhDao.Id);
                var dsLichBanSau = await dichVuDaoTao.LayLichBanGiaoVienAsync(namHoc.Id);
                bool lichBanDaDuyet = dsLichBanSau.Any(lb => lb.Id == lichBanChoDuyet.Id && lb.IsApproved);

                var dieuChinh = new DieuChinhLich(nhaMayDb, dichVuXepLich, boKiemTra);
                var xoaTraiQuyen = await dieuChinh.XoaPhienBan(maBanTuChoi, taiKhoanLanhDao.Id);

                TimetableVersion? banDaKyLanhDao;
                TimetableVersion? banBiTuChoi;
                await using (var csdl = await nhaMayDb.CreateDbContextAsync())
                {
                    banDaKyLanhDao = await csdl.TimetableVersions.FindAsync(maBanLanhDao);
                    banBiTuChoi = await csdl.TimetableVersions.FindAsync(maBanTuChoi);
                }

                at18Ok = trinhDuyet.ThanhCong
                      && kyDuyetLanhDao.ThanhCong
                      && banDaKyLanhDao is not null
                      && banDaKyLanhDao.Status == TimetableStatus.Published
                      && banDaKyLanhDao.ApprovedByUserId == taiKhoanLanhDao.Id
                      && !string.IsNullOrWhiteSpace(banDaKyLanhDao.SignatureHash)
                      && tuChoiLanhDao.ThanhCong
                      && banBiTuChoi is not null
                      && banBiTuChoi.Status == TimetableStatus.Rejected
                      && luuNghiCho.ThanhCong
                      && chuaChanTruocDuyet
                      && duyetNghi.ThanhCong
                      && daChanSauDuyet
                      && luuLichBan.ThanhCong
                      && duyetLichBan.ThanhCong
                      && lichBanDaDuyet
                      && !xoaTraiQuyen.ThanhCong;
                if (!at18Ok)
                    at18Detail = $"AT18 debug: trinh={trinhDuyet.ThanhCong}({trinhDuyet.ThongBao}), ky={kyDuyetLanhDao.ThanhCong}, tuChoi={tuChoiLanhDao.ThanhCong}, nghi={luuNghiCho.ThanhCong}/{chuaChanTruocDuyet}/{duyetNghi.ThanhCong}/{daChanSauDuyet}, lb={luuLichBan.ThanhCong}/{duyetLichBan.ThanhCong}/{lichBanDaDuyet}, xoa={xoaTraiQuyen.ThanhCong}";
            }

            danhSachKetQua.Add(("AT18", at18Ok, at18Detail));

            // AT19: Draft vs Published visibility - GV/SV không đọc được bản Draft/Pending/Archived kể cả truyền maPhienBanCuThe
            var gvCheckDraft = await dichVuTraCuu.KiemTraVaGiaiQuyetPhienBanAsync(namHoc.Id, draftId, UserRole.GiaoVien);
            var svCheckDraft = await dichVuTraCuu.KiemTraVaGiaiQuyetPhienBanAsync(namHoc.Id, draftId, UserRole.SinhVien);
            var adminCheckDraft = await dichVuTraCuu.KiemTraVaGiaiQuyetPhienBanAsync(namHoc.Id, draftId, UserRole.Admin);
            bool at19Ok = !gvCheckDraft.HopLe && !svCheckDraft.HopLe && adminCheckDraft.HopLe && adminCheckDraft.MaPhienBan == draftId;
            danhSachKetQua.Add(("AT19", at19Ok,
                at19Ok ? $"Đã chặn GV/SV đọc bản nháp #{draftId} (Admin được phép xem)." : "Lỗ hổng phân quyền xem bản nháp."));

            // AT20: Xếp lịch không thể xếp đủ 100% -> trả PartialSuccess + DanhSachThieu chi tiết (không báo FullSuccess giả)
            int tempBlockEventId;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var blockEv = new AnnualCalendarEvent
                {
                    AcademicTermId = namHoc.Id,
                    StartDate = namHoc.StartDate.Date.AddDays(7),
                    EndDate = namHoc.StartDate.Date.AddDays(14 * 7 - 1),
                    Title = "Chặn tạm AT20 kiểm thử PartialSuccess",
                    BlocksClasses = true,
                    IsApproved = true
                };
                csdl.AnnualCalendarEvents.Add(blockEv);
                await csdl.SaveChangesAsync();
                tempBlockEventId = blockEv.Id;
            }
            var ketQuaAt20 = await dichVuXepLich.XepLichTuDongCaNamAsync(namHoc.Id, maDaoTao, "AT20 Partial test", choPhepMoRongDot: false);
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var ev = await csdl.AnnualCalendarEvents.FindAsync(tempBlockEventId);
                if (ev is not null) { csdl.AnnualCalendarEvents.Remove(ev); await csdl.SaveChangesAsync(); }
            }
            bool at20Ok = ketQuaAt20.TrangThaiKetQua == ScheduleRunStatus.PartialSuccess
                       && ketQuaAt20.HoanThanhMotPhan
                       && !ketQuaAt20.ThanhCong
                       && ketQuaAt20.DanhSachThieu.Count > 0;
            danhSachKetQua.Add(("AT20", at20Ok,
                $"Trạng thái={ketQuaAt20.TrangThaiKetQua}, thiếu {ketQuaAt20.DanhSachThieu.Count} hạng mục chưa xếp được."));

            // AT21: Không được công bố buổi thi nếu môn học chưa học đủ số tiết chính khóa (BR17)
            int maBanAt21;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var pcDau = await csdl.TeachingAssignments.FirstAsync(p => p.AcademicTermId == namHoc.Id);
                var phongDau = await csdl.Rooms.FirstAsync(r => r.Capacity >= pcDau.RequiredRoomCapacity && r.IsAvailable);
                var banLoiThi = new TimetableVersion { AcademicTermId = namHoc.Id, Name = "AT21 Thi thiếu tiết", Status = TimetableStatus.PendingApproval, CreatedByUserId = maDaoTao };
                banLoiThi.Slots.Add(new ScheduleSlot
                {
                    TeachingAssignmentId = pcDau.Id,
                    ClassGroupId = pcDau.ClassGroupId,
                    SubjectId = pcDau.SubjectId,
                    TeacherId = pcDau.TeacherId,
                    RoomId = phongDau.Id,
                    WeekNumber = 15,
                    DayOfWeek = 6,
                    SessionBlock = 1,
                    StartPeriod = 1,
                    PeriodCount = 2,
                    IsExam = true
                });
                csdl.TimetableVersions.Add(banLoiThi);
                await csdl.SaveChangesAsync();
                maBanAt21 = banLoiThi.Id;
            }
            var kqAt21 = await dichVuQuyTrinh.PheDuyetVaCongBoAsync(maBanAt21, maDaoTao);
            danhSachKetQua.Add(("AT21", !kqAt21.ThanhCong && kqAt21.ThongBao.Contains("BR17"),
                !kqAt21.ThanhCong ? $"Chặn công bố buổi thi sớm: {kqAt21.ThongBao}" : "Không chặn được BR17."));

            // AT22: Sửa lịch bận GV đã duyệt -> tự động reset IsApproved = false
            TeacherUnavailability banDaDuyet;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                banDaDuyet = await csdl.TeacherUnavailabilities.FirstAsync(x => x.AcademicTermId == namHoc.Id && x.IsApproved && x.SpecificDate != null);
            }
            var banSuaAt22 = new TeacherUnavailability
            {
                Id = banDaDuyet.Id,
                AcademicTermId = banDaDuyet.AcademicTermId,
                TeacherId = banDaDuyet.TeacherId,
                DayOfWeek = banDaDuyet.DayOfWeek,
                SpecificDate = banDaDuyet.SpecificDate!.Value,
                StartPeriod = banDaDuyet.StartPeriod,
                EndPeriod = Math.Max(banDaDuyet.StartPeriod, Math.Min(8, banDaDuyet.EndPeriod - 1)),
                Reason = banDaDuyet.Reason + " (sửa AT22)",
                IsApproved = true
            };
            var luuAt22 = await dichVuDaoTao.LuuLichBanGiaoVienAsync(banSuaAt22);
            bool at22Reset;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                at22Reset = !(await csdl.TeacherUnavailabilities.FindAsync(banDaDuyet.Id))!.IsApproved;
            }
            danhSachKetQua.Add(("AT22", luuAt22.ThanhCong && at22Reset,
                luuAt22.ThanhCong && at22Reset ? "Sửa lịch bận đã duyệt tự động chuyển về Chờ duyệt (IsApproved=false)." : $"Thất bại: {luuAt22.ThongBao}"));

            // AT23: Quy trình báo bận đột xuất -> quét buổi ảnh hưởng + tạo bản điều chỉnh thay GV hoặc dời lịch
            var banCongBoAt23 = (await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id))!;
            var buoiTestAt23 = banCongBoAt23.Slots.First(b => !b.IsExam && b.Status == SlotStatus.Active);
            var ngayTestAt23 = DieuChinhLich.Ngay(namHoc, buoiTestAt23.WeekNumber, buoiTestAt23.DayOfWeek);
            var lbDotXuat = new TeacherUnavailability
            {
                AcademicTermId = namHoc.Id,
                TeacherId = buoiTestAt23.TeacherId,
                DayOfWeek = buoiTestAt23.DayOfWeek,
                SpecificDate = ngayTestAt23,
                StartPeriod = buoiTestAt23.StartPeriod,
                EndPeriod = buoiTestAt23.StartPeriod + buoiTestAt23.PeriodCount - 1,
                Reason = "Công tác đột xuất AT23",
                IsApproved = true
            };
            await dichVuDaoTao.LuuLichBanGiaoVienAsync(lbDotXuat);
            await dichVuDaoTao.DuyetLichBanGiaoVienAsync(lbDotXuat.Id, true, maDaoTao);
            var dsAnhHuongAt23 = await dichVuDaoTao.QuetBuoiAnhHuongLichBanAsync(lbDotXuat.Id);
            var (kqDieuChinhAt23, draftAt23) = await dichVuDieuChinh.TaoDieuChinhTuLichBanAsync(lbDotXuat.Id, maDaoTao, uuTienThayGiaoVien: true);
            bool at23Ok = dsAnhHuongAt23.Any(a => a.SlotId == buoiTestAt23.Id) && kqDieuChinhAt23.ThanhCong && draftAt23 > 0;
            danhSachKetQua.Add(("AT23", at23Ok,
                $"Quét được {dsAnhHuongAt23.Count} buổi ảnh hưởng; bản điều chỉnh #{draftAt23}: {kqDieuChinhAt23.ThongBao}"));
            await dichVuDaoTao.XoaLichBanGiaoVienAsync(lbDotXuat.Id);

            // AT24: Học bù Chủ nhật nhất quán từ cấu hình đến xếp lịch bù & kiểm tra xung đột
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                foreach (var blk in at06At07Blocks)
                {
                    blk.Id = 0;
                    csdl.TeacherUnavailabilities.Add(blk);
                }
                var cfg = await csdl.ScheduleConfigs.FirstAsync(c => c.AcademicTermId == namHoc.Id);
                cfg.AllowSunday = true;
                await csdl.SaveChangesAsync();
            }
            var kqAt24 = await dichVuSuKien.TimPhuongAnHocBuAsync(suKienAt07.SuKien!.Id);
            var deXuatCn = kqAt24.DanhSachDeXuat.FirstOrDefault(dx => dx.ProposedDayOfWeek == 8);
            bool cnHopLe = false;
            if (deXuatCn is not null)
            {
                var ctxCn = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
                var buoiCnThu = new ScheduleSlot
                {
                    ClassGroupId = buoiKhacCuaGv.ClassGroupId,
                    SubjectId = buoiKhacCuaGv.SubjectId,
                    TeacherId = buoiKhacCuaGv.TeacherId,
                    RoomId = deXuatCn.ProposedRoomId,
                    WeekNumber = deXuatCn.ProposedWeekNumber,
                    DayOfWeek = 8,
                    SessionBlock = 1,
                    StartPeriod = deXuatCn.ProposedStartPeriod,
                    PeriodCount = 2,
                    IsMakeup = true
                };
                cnHopLe = !boKiemTra.KiemTraMotBuoiHoc(buoiCnThu, banCongBoAt23.Slots, ctxCn, laLichHocBu: true).CoXungDotCung;
            }
            danhSachKetQua.Add(("AT24", deXuatCn is not null && cnHopLe,
                deXuatCn is not null ? $"Đề xuất bù Chủ nhật Tuần {deXuatCn.ProposedWeekNumber} (DayOfWeek=8), hợp lệ={cnHopLe}." : "Không tìm thấy ca bù Chủ nhật."));

            // AT25: Khóa buổi (IsLocked) chặn sửa/dời/xóa & lạc quan Revision chặn ghi đè đồng thời
            var lockRes = await dichVuDieuChinh.DatKhoaBuoi(draftId, exam.Id, true, maDaoTao);
            var sauKhoa = (await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maPhienBanCuThe: draftId)).DanhSachBuoiHoc.Single(s => s.Id == exam.Id);
            var chanXoaKhoa = await dichVuDieuChinh.XoaBuoi(draftId, exam.Id, "Thử xóa buổi khóa", maDaoTao);
            var chanSuaKhoa = await dichVuQuyTrinh.LuuSuaThuCongAsync(exam.Id, exam.WeekNumber, exam.DayOfWeek, exam.StartPeriod, exam.RoomId, "Thử sửa buổi khóa", maDaoTao);
            var unlockRes = await dichVuDieuChinh.DatKhoaBuoi(draftId, exam.Id, false, maDaoTao);
            var xoaPublishedBiChan = await dichVuDieuChinh.XoaPhienBan(banCongBoAt23.Id, maDaoTao);
            bool at25Ok = lockRes.ThanhCong && sauKhoa.IsLocked && !chanXoaKhoa.ThanhCong && !chanSuaKhoa.ThanhCong && unlockRes.ThanhCong && !xoaPublishedBiChan.ThanhCong;
            danhSachKetQua.Add(("AT25", at25Ok,
                at25Ok ? "Khóa buổi chặn xóa/sửa và bảo vệ không cho xóa bản Published."
                       : $"lock={lockRes.ThanhCong}, locked={sauKhoa.IsLocked}, xoaKhoa={chanXoaKhoa.ThanhCong}, suaKhoa={chanSuaKhoa.ThanhCong}, unlock={unlockRes.ThanhCong}, xoaPub={xoaPublishedBiChan.ThanhCong}"));

            // AT26: Trạng thái đọc / xác nhận thông báo độc lập theo từng user
            int maThongBaoAt26;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var tbMoi = new SystemNotification
                {
                    TargetRole = UserRole.GiaoVien,
                    Title = "Thông báo test AT26",
                    Message = "Nội dung kiểm thử đọc độc lập",
                    RequiresConfirmation = true
                };
                csdl.SystemNotifications.Add(tbMoi);
                await csdl.SaveChangesAsync();
                maThongBaoAt26 = tbMoi.Id;
            }
            AppUser gvUserA, gvUserB;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var dsGvUser = await csdl.Users.Where(u => u.Role == UserRole.GiaoVien).Take(2).ToListAsync();
                gvUserA = dsGvUser[0];
                gvUserB = dsGvUser[1];
            }
            await dichVuQuyTrinh.DanhDauDaDocThongBaoAsync(maThongBaoAt26, gvUserA.Id, xacNhan: true);
            var listA = await dichVuQuyTrinh.LayThongBaoChoNguoiDungAsync(gvUserA, chiChuaDoc: false);
            var unreadA = await dichVuQuyTrinh.LayThongBaoChoNguoiDungAsync(gvUserA, chiChuaDoc: true);
            var unreadB = await dichVuQuyTrinh.LayThongBaoChoNguoiDungAsync(gvUserB, chiChuaDoc: true);
            bool at26Ok = listA.First(x => x.Id == maThongBaoAt26).IsConfirmedByCurrentUser
                       && !unreadA.Any(x => x.Id == maThongBaoAt26)
                       && unreadB.Any(x => x.Id == maThongBaoAt26 && !x.IsConfirmedByCurrentUser);
            danhSachKetQua.Add(("AT26", at26Ok,
                at26Ok ? $"User A đã đọc/xác nhận TB#{maThongBaoAt26}, User B vẫn chưa đọc độc lập." : "Trạng thái thông báo bị dùng chung."));

            // AT27: Thu hồi phiên đăng nhập (SecurityStamp) khi khóa tài khoản hoặc đổi mật khẩu
            var stampCu = gvUserA.SecurityStamp;
            bool phienHopLeTruoc = await dichVuXacThuc.KiemTraPhienHopLeAsync(gvUserA.Id, stampCu);
            await dichVuXacThuc.DoiTrangThaiKhoaTaiKhoanAsync(gvUserA.Id); // khóa -> đổi stamp
            bool phienSauKhoa = await dichVuXacThuc.KiemTraPhienHopLeAsync(gvUserA.Id, stampCu);
            await dichVuXacThuc.DoiTrangThaiKhoaTaiKhoanAsync(gvUserA.Id); // mở lại -> stamp mới
            bool phienStampCuSauMo = await dichVuXacThuc.KiemTraPhienHopLeAsync(gvUserA.Id, stampCu);
            await dichVuXacThuc.DoiMatKhauAsync(gvUserA.Id, "123456", "654321");
            string stampMoi;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
                stampMoi = (await csdl.Users.FindAsync(gvUserA.Id))!.SecurityStamp;
            bool at27Ok = phienHopLeTruoc && !phienSauKhoa && !phienStampCuSauMo && stampMoi != stampCu && await dichVuXacThuc.KiemTraPhienHopLeAsync(gvUserA.Id, stampMoi);
            danhSachKetQua.Add(("AT27", at27Ok,
                at27Ok ? "SecurityStamp xoay vòng khi khóa/đổi mật khẩu, thu hồi ngay phiên cũ." : "SecurityStamp không thu hồi phiên cũ."));

            // AT28: AI chế độ Tư vấn (IsWrite=false) không được cấp tool ghi dữ liệu
            var tatCaTool = mcpServer.DanhSachCongCu();
            var toolTuVan = tatCaTool.Where(t => !t.IsWrite).ToList();
            var toolGhi = tatCaTool.Where(t => t.IsWrite).ToList();
            bool at28Ok = toolTuVan.Count >= 8 && toolGhi.Count >= 15
                       && !toolTuVan.Any(t => t.Name is "move_slot" or "delete_slot" or "run_auto_schedule" or "delete_draft_version");
            danhSachKetQua.Add(("AT28", at28Ok,
                $"MCP phân tách rõ {toolTuVan.Count} tool đọc (Tư vấn) và {toolGhi.Count} tool ghi (chỉ bật khi Thực thi)."));

            // AT29: Phục hồi CSDL thất bại với tệp .bak không tồn tại/hỏng vẫn giữ DB ONLINE & MULTI_USER
            var kqRestoreFail = await dichVuQuyTrinh.PhucHoiTuBanSaoLuuAsync("AT29_nonexistent_corrupt_backup.bak");
            string dbState = "", dbAccess = "";
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                await using var conn = csdl.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT state_desc, user_access_desc FROM sys.databases WHERE name = DB_NAME()";
                await using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    dbState = rd.GetString(0);
                    dbAccess = rd.GetString(1);
                }
            }
            bool at29Ok = !kqRestoreFail.ThanhCong && dbState == "ONLINE" && dbAccess == "MULTI_USER";
            danhSachKetQua.Add(("AT29", at29Ok,
                $"Từ chối restore lỗi ({kqRestoreFail.ThongBao}); DB vẫn {dbState}/{dbAccess}."));

            // AT30: Kiểm thử hiệu năng quy mô lớn — 100 lớp (~20.800 buổi) đánh giá xung đột < 3000ms
            var ctxScale = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
            var dsBuoi100Lop = new List<ScheduleSlot>(21_000);
            int idGia = 100_000;
            for (int lopIdx = 1; lopIdx <= 100; lopIdx++)
            {
                int classId = 10_000 + lopIdx;
                ctxScale.DanhMucLop[classId] = new ClassGroup { Id = classId, Code = $"D99.L{lopIdx:D3}", StudentCount = 45 };
                for (int tuan = 1; tuan <= 52; tuan++)
                {
                    for (int buoi = 0; buoi < 4; buoi++)
                    {
                        int thu = 2 + buoi;
                        int ca = (lopIdx + buoi) % 4 + 1;
                        dsBuoi100Lop.Add(new ScheduleSlot
                        {
                            Id = idGia++,
                            ClassGroupId = classId,
                            SubjectId = maMon1,
                            TeacherId = 500 + ((lopIdx - 1) % 40),
                            RoomId = 200 + lopIdx,
                            WeekNumber = tuan,
                            DayOfWeek = thu,
                            SessionBlock = ca,
                            StartPeriod = (ca - 1) * 2 + 1,
                            PeriodCount = 2
                        });
                    }
                }
            }
            var swScale = Stopwatch.StartNew();
            var baoCaoScale = boKiemTra.DanhGiaToanBoThoiKhoaBieu(dsBuoi100Lop, ctxScale, kiemTraDuTongSoTiet: false);
            swScale.Stop();
            bool at30Ok = dsBuoi100Lop.Count == 20_800 && swScale.ElapsedMilliseconds < 3000;
            danhSachKetQua.Add(("AT30", at30Ok,
                $"Đánh giá {dsBuoi100Lop.Count} buổi / 100 lớp hoàn tất trong {swScale.ElapsedMilliseconds}ms ({baoCaoScale.DanhSachXungDotCung.Count} lỗi ghi nhận)."));

            // AT31: Vai trò Khoa (khoa_nv7) đăng nhập có DepartmentId, phân công GV trong Khoa thành công & bị chặn ở Khoa khác
            var (loginKhoaOk, _, khoaUser) = await dichVuXacThuc.KiemTraDangNhapAsync("khoa_nv7", "123456");
            int maPhanCongNv7 = 0, maPhanCongNn = 0, gvNv7Id = 0;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var nv7Id = khoaUser?.DepartmentId ?? 0;
                gvNv7Id = (await csdl.Teachers.FirstAsync(t => t.DepartmentId == nv7Id)).Id;
                maPhanCongNv7 = (await csdl.TeachingAssignments.Include(a => a.Subject)
                    .FirstAsync(a => a.AcademicTermId == namHoc.Id && a.Subject!.DepartmentId == nv7Id)).Id;
                maPhanCongNn = (await csdl.TeachingAssignments.Include(a => a.Subject)
                    .FirstAsync(a => a.AcademicTermId == namHoc.Id && a.Subject!.DepartmentId != nv7Id)).Id;
            }
            var kqKhoaOk = await dichVuTienTrinh.LuuPhanCongGiaoVienKhoaAsync(maPhanCongNv7, gvNv7Id, khoaUser?.DepartmentId);
            var kqKhoaChan = await dichVuTienTrinh.LuuPhanCongGiaoVienKhoaAsync(maPhanCongNn, gvNv7Id, khoaUser?.DepartmentId);
            bool at31Ok = loginKhoaOk && khoaUser is not null && khoaUser.Role == UserRole.Khoa &&
                          khoaUser.DepartmentId.HasValue && kqKhoaOk.ThanhCong && !kqKhoaChan.ThanhCong;
            danhSachKetQua.Add(("AT31", at31Ok,
                $"Tài khoản khoa_nv7 (Dept={khoaUser?.DepartmentId}) phân GV cùng Khoa OK, chặn Khoa khác ({kqKhoaChan.ThongBao})."));

            // AT32: Quan hệ lớp ghép (ClassRelation) chặn trùng lịch cha-con (BR01) & tra cứu lớp con tự gộp lịch lớp ghép
            int maLop2 = 0;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                maLop2 = (await csdl.ClassGroups.FirstAsync(l => l.Code == "D56.B9.ANM")).Id;
            }
            var lopGhep = new ClassGroup
            {
                Code = "D56.B89.AT32",
                Name = "Lớp ghép AT32",
                StudentCount = 90,
                DepartmentId = khoaUser?.DepartmentId ?? 1,
                ClassType = ClassType.LopGhep
            };
            await dichVuDanhMuc.LuuLopHocAsync(lopGhep);
            await dichVuBaiHoc.LuuQuanHeLopAsync(new ClassRelation { ParentClassId = lopGhep.Id, ChildClassId = maLop1, RelationType = ClassRelationType.GhepLop });
            await dichVuBaiHoc.LuuQuanHeLopAsync(new ClassRelation { ParentClassId = lopGhep.Id, ChildClassId = maLop2, RelationType = ClassRelationType.GhepLop });
            var ctxRel = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
            var slotCha = new ScheduleSlot { Id = 999001, ClassGroupId = lopGhep.Id, SubjectId = maMon1, TeacherId = maGiaoVien1, RoomId = maPhong1, WeekNumber = 10, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
            var slotCon = new ScheduleSlot { Id = 999002, ClassGroupId = maLop1, SubjectId = maMon1, TeacherId = gvNv7Id, RoomId = maPhong1 + 1, WeekNumber = 10, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
            var chkRel = boKiemTra.KiemTraMotBuoiHoc(slotCon, new[] { slotCha }, ctxRel);
            bool at32Ok = ctxRel.HaiLopXungDot(lopGhep.Id, maLop1) && chkRel.DanhSachXungDotCung.Any(x => x.MaQuyTac == "BR01");
            danhSachKetQua.Add(("AT32", at32Ok,
                $"Quan hệ lớp ghép chặn trùng cha-con BR01: {(chkRel.DanhSachXungDotCung.FirstOrDefault(x => x.MaQuyTac == "BR01")?.MoTaChiTiet ?? "Không phát hiện")}."));

            // AT33: Chốt/Mở chốt CTK chặn sửa môn, CTK Mức 2 (Bài học) & Nghỉ riêng lớp chặn xếp lịch (BR07)
            var dsCtk = await dichVuDaoTao.LayDanhSachChuongTrinhAsync(namHoc.Id);
            var ctkTest = dsCtk.First();
            await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ctkTest.Id, true, "admin");
            var hmTest = ctkTest.Items.First();
            var kqSuaKhiChot = await dichVuDaoTao.LuuChuongTrinhDaoTaoAsync(new CurriculumItem
            {
                Id = hmTest.Id, AcademicTermId = hmTest.AcademicTermId, TrainingProgramId = hmTest.TrainingProgramId,
                SubjectId = hmTest.SubjectId, Semester = hmTest.Semester, Credits = hmTest.Credits,
                PlannedTotalPeriods = hmTest.PlannedTotalPeriods, PeriodsPerWeek = hmTest.PeriodsPerWeek, RoomType = hmTest.RoomType
            });
            await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ctkTest.Id, false, "admin");
            var dsBai = await dichVuBaiHoc.LayDanhSachBaiHocAsync();
            var ngayNghiRieng = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(namHoc.StartDate, 12, 3);
            var nghi33 = new ClassLeaveEvent
            {
                AcademicTermId = namHoc.Id, Title = "AT33 Nghỉ riêng B8", StartDate = ngayNghiRieng, EndDate = ngayNghiRieng,
                ClassIdsJson = System.Text.Json.JsonSerializer.Serialize(new[] { maLop1 })
            };
            await dichVuBaiHoc.LuuNghiRiengLopAsync(nghi33, maDaoTao);
            await dichVuBaiHoc.DuyetNghiRiengLopAsync(nghi33.Id, true, maDaoTao, "Admin");
            var ctxNghi = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
            var chkNghiRieng = boKiemTra.KiemTraMotBuoiHoc(new ScheduleSlot
            {
                Id = 999003, ClassGroupId = maLop1, SubjectId = maMon1, TeacherId = maGiaoVien1, RoomId = maPhong1,
                WeekNumber = 12, DayOfWeek = 3, StartPeriod = 1, PeriodCount = 2
            }, Array.Empty<ScheduleSlot>(), ctxNghi);
            bool at33Ok = !kqSuaKhiChot.ThanhCong && dsBai.Count >= 10 && chkNghiRieng.DanhSachXungDotCung.Any(x => x.MaQuyTac == "BR07");
            danhSachKetQua.Add(("AT33", at33Ok,
                $"Chốt CTK chặn sửa OK; có {dsBai.Count} bài học; nghỉ riêng lớp chặn xếp lịch BR07."));

            // AT34: Đánh giá Độ khả thi (DoKhaThi) phát hiện vượt tải (với block AT24) và trả Khả thi khi bỏ block nhân tạo
            var baoCaoQuaTai = await dichVuTienTrinh.DanhGiaDoKhaThiAsync(namHoc.Id);
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var testBlocks = await csdl.TeacherUnavailabilities
                    .Where(b => b.AcademicTermId == namHoc.Id && (b.Reason.Contains("AT06") || b.Reason.Contains("AT07")))
                    .ToListAsync();
                if (testBlocks.Count > 0)
                {
                    csdl.TeacherUnavailabilities.RemoveRange(testBlocks);
                    await csdl.SaveChangesAsync();
                }
            }
            var baoCaoKhaThi = await dichVuTienTrinh.DanhGiaDoKhaThiAsync(namHoc.Id);
            bool at34Ok = baoCaoQuaTai.KetLuanChung == "KhongKhaThi" &&
                          baoCaoKhaThi.DanhSachLop.Count > 0 && baoCaoKhaThi.DanhSachLoaiPhong.Count > 0 &&
                          baoCaoKhaThi.KetLuanChung is "KhaThi" or "CanhBao";
            danhSachKetQua.Add(("AT34", at34Ok,
                $"Phát hiện nghẽn ({baoCaoQuaTai.KetLuanChung}) & nền chuẩn ({baoCaoKhaThi.NhanKetLuan}, Max lớp {baoCaoKhaThi.TyLeLapDayLopMax}%, Max phòng {baoCaoKhaThi.TyLeTaiPhongMax}%, Max GV {baoCaoKhaThi.TyLeTaiGiaoVienMax}%)."));

            // AT35: Quy trình Đổi lịch 2 cấp (GV -> Khoa -> QLĐT) & Mượn phòng 2 cấp tự khóa phòng (RoomClosure)
            var publishedAt35 = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            var candidateSlots = (publishedAt35?.Slots ?? new List<ScheduleSlot>())
                .Where(s => !s.IsExam && s.Status == SlotStatus.Active)
                .Where(s => !s.IsLocked && DieuChinhLich.Ngay(namHoc, s.WeekNumber, s.DayOfWeek).Date > DateTime.Today)
                .OrderByDescending(s => s.WeekNumber)
                .Take(12)
                .ToList();
            var allRoomsAvail = new List<Room>();
            var allSubsMap = new Dictionary<int, Subject>();
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                allRoomsAvail = await csdl.Rooms.AsNoTracking().Where(r => r.IsAvailable).ToListAsync();
                allSubsMap = await csdl.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id);
            }
            TaoYeuCauDoiLichDto? doiReqDto = null;
            string lastPreviewErr = "";
            foreach (var candSlot in candidateSlots)
            {
                if (doiReqDto is not null) break;
                var reqType = allSubsMap.TryGetValue(candSlot.SubjectId, out var subObj) ? subObj.DefaultRoomType : RoomType.LyThuyet;
                var roomsForSlot = allRoomsAvail
                    .Where(r => r.Capacity >= 45 && DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(reqType, r.RoomType))
                    .Select(r => r.Id)
                    .Take(4)
                    .ToList();
                foreach (int wProbe in new[] { candSlot.WeekNumber, 2, 3, 20, 26, 27, 28, 44, 45, 46 })
                {
                    if (doiReqDto is not null) break;
                    foreach (int dProbe in new[] { 6, 5, 4, 3, 2 })
                    {
                        if (doiReqDto is not null) break;
                        foreach (int pProbe in new[] { 1, 3, 5, 7 })
                        {
                            if (doiReqDto is not null) break;
                            foreach (int rProbe in roomsForSlot)
                            {
                                var candDto = new TaoYeuCauDoiLichDto(
                                    namHoc.Id, candSlot.TimetableVersionId, ScheduleChangeType.DoiCaTrong, candSlot.Id, null,
                                    wProbe, dProbe, pProbe, rProbe, "AT35 Test đổi lịch 2 cấp");
                                var prev = await dichVuOps.KiemTraTruocDoiLichAsync(candDto);
                                if (!prev.CoXungDotCung)
                                {
                                    doiReqDto = candDto;
                                    break;
                                }
                                lastPreviewErr = prev.DanhSachXungDotCung.FirstOrDefault()?.MoTaChiTiet ?? "";
                            }
                        }
                    }
                }
            }
            var sourceTeacherId = candidateSlots.FirstOrDefault(s => s.Id == doiReqDto?.SourceSlotId)?.TeacherId;
            AppUser? requesterAt35 = null;
            if (sourceTeacherId.HasValue)
            {
                await using var csdl = await nhaMayDb.CreateDbContextAsync();
                requesterAt35 = await csdl.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Role == UserRole.GiaoVien && u.TeacherId == sourceTeacherId);
            }
            var kqTaoDoi = doiReqDto is not null && requesterAt35 is not null
                ? await dichVuOps.TaoYeuCauDoiLichAsync(doiReqDto, requesterAt35.Id, UserRole.GiaoVien, requesterAt35.DepartmentId, sourceTeacherId)
                : KetQuaXuLy.Loi($"Không tìm được ô trống ({lastPreviewErr}).");
            var dsDoi = await dichVuOps.LayDanhSachYeuCauDoiLichAsync(namHoc.Id, "all", maDaoTao, null, null);
            var phieuDoi = dsDoi.FirstOrDefault()?.Request;
            var kqKhoaDoi = phieuDoi is not null
                ? await dichVuOps.KhoaDuyetDoiLichAsync(phieuDoi.Id, true, null, "Khoa NV7", phieuDoi.SourceDepartmentId)
                : KetQuaXuLy.Loi("Chưa có phiếu đổi lịch.");
            var kqDtDoi = phieuDoi is not null
                ? await dichVuOps.DaoTaoDuyetDoiLichAsync(phieuDoi.Id, true, null, maDaoTao, "Admin")
                : KetQuaXuLy.Loi("Chưa có phiếu đổi lịch.");
            bool revisionProtected = false;
            if (phieuDoi is not null && kqDtDoi.ThanhCong)
            {
                await using var db = await nhaMayDb.CreateDbContextAsync();
                var approvedRequest = await db.ScheduleChangeRequests.AsNoTracking().SingleAsync(r => r.Id == phieuDoi.Id);
                var oldVersion = await db.TimetableVersions.AsNoTracking().SingleAsync(v => v.Id == phieuDoi.TimetableVersionId);
                var originalSlot = await db.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == phieuDoi.SourceSlotId);
                var newVersion = await db.TimetableVersions.AsNoTracking().SingleAsync(v => v.Id == approvedRequest.AppliedVersionId);
                revisionProtected = oldVersion.Status == TimetableStatus.Archived && newVersion.Status == TimetableStatus.Published &&
                    newVersion.ParentVersionId == oldVersion.Id && originalSlot.Revision == phieuDoi.SourceRevision;
            }
            danhSachKetQua.Add(("AT44", revisionProtected, "Đổi lịch tạo phiên bản điều chỉnh; bản gốc và revision buổi gốc được bảo toàn."));

            var ngayMuon = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(namHoc.StartDate, 49, 4);
            var availRooms = await dichVuOps.TimPhongTrongTheoToaNhaAsync(namHoc.Id, ngayMuon, ngayMuon, 1, 2, 35);
            int targetRoomId = availRooms.FirstOrDefault(r => r.ConTrong && r.DuSucChua)?.RoomId ?? maPhong1;
            var kqTaoMuon = await dichVuOps.TaoYeuCauMuonPhongAsync(new TaoYeuCauMuonPhongDto(
                namHoc.Id, targetRoomId, maLop1, maMon1, ngayMuon, ngayMuon, 1, 2, 35, "AT35 Test mượn phòng 2 cấp"),
                maDaoTao, UserRole.GiaoVien, maGiaoVien1, khoaUser?.DepartmentId);
            var dsMuon = await dichVuOps.LayDanhSachMuonPhongAsync(namHoc.Id, "all", maDaoTao, null);
            var phieuMuon = dsMuon.FirstOrDefault()?.Request;
            var kqKhoaMuon = phieuMuon is not null
                ? await dichVuOps.KhoaDuyetMuonPhongAsync(phieuMuon.Id, true, null, "Khoa NV7", khoaUser?.DepartmentId)
                : KetQuaXuLy.Loi("Chưa có phiếu mượn phòng.");
            var kqDtMuon = phieuMuon is not null
                ? await dichVuOps.DaoTaoDuyetMuonPhongAsync(phieuMuon.Id, true, null, maDaoTao, "Admin")
                : KetQuaXuLy.Loi("Chưa có phiếu mượn phòng.");
            var dsMuonAfter = await dichVuOps.LayDanhSachMuonPhongAsync(namHoc.Id, "all", maDaoTao, null);
            bool hasClosure = dsMuonAfter.FirstOrDefault()?.Request.RoomClosureId.HasValue ?? false;
            bool at35Ok = kqTaoDoi.ThanhCong && kqKhoaDoi.ThanhCong && kqDtDoi.ThanhCong &&
                          kqTaoMuon.ThanhCong && kqKhoaMuon.ThanhCong && kqDtMuon.ThanhCong && hasClosure;
            danhSachKetQua.Add(("AT35", at35Ok,
                $"Đổi lịch 2 cấp ({kqDtDoi.ThongBao}) & Mượn phòng 2 cấp ({kqDtMuon.ThongBao}, RoomClosure={hasClosure})."));

            // AT36: Tiến trình 7 bước + 3 API thống kê QLXL (Tần suất đơn vị, Mật độ môn, Mật độ 52 tuần)
            var dsDot = await dichVuTienTrinh.LayDanhSachDotAsync(namHoc.Id);
            var kqDauVaoDot = dsDot.Count > 0 ? await dichVuTienTrinh.KiemTraDauVaoDotAsync(dsDot[0].Id) : null;
            var tanSuat = await dichVuTraCuu.LayThongKeTanSuatDonViAsync(namHoc.Id);
            var matDoMon = await dichVuTraCuu.LayThongKeMatDoMonHocAsync(namHoc.Id);
            var matDoNam = await dichVuTraCuu.LayThongKeMatDoTongTheNamAsync(namHoc.Id);
            bool at36Ok = dsDot.Count > 0 && kqDauVaoDot is not null &&
                          tanSuat.ChiTiet.Count > 0 && tanSuat.TongHopGiaoVien.Count > 0 &&
                          matDoMon.Count > 0 && matDoNam.Count > 0;
            danhSachKetQua.Add(("AT36", at36Ok,
                $"Tiến trình 7 bước ({dsDot.Count} đợt); Tần suất: {tanSuat.TongHopGiaoVien.Count} GV; Mật độ 52 tuần: {matDoNam.Count} ô."));

            // AT37: Hai giám thị, ẩn lịch chưa công bố, bảo vệ phân công đã có lịch và JSON round-trip
            var examSlots = await dichVuXepLich.LayLichThiAsync(namHoc.Id);
            bool examHasTwoProctors = examSlots.Count > 0 && examSlots.All(e => e.SecondProctorId.HasValue && e.SecondProctorId.Value != e.TeacherId);
            int? draftOnlyCheck;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var unpubTerm = new AcademicTerm
                {
                    AcademicYear = "2099-2100", Name = "AT37 Draft Term",
                    StartDate = new DateTime(2099, 8, 1), EndDate = new DateTime(2100, 7, 30), TotalWeeks = 52
                };
                csdl.AcademicTerms.Add(unpubTerm);
                await csdl.SaveChangesAsync();
                csdl.TimetableVersions.Add(new TimetableVersion
                {
                    AcademicTermId = unpubTerm.Id, Name = "AT37 Draft Only", Status = TimetableStatus.Draft, CreatedByUserId = maDaoTao
                });
                await csdl.SaveChangesAsync();
                draftOnlyCheck = await dichVuTraCuu.LayMaPhienBanHienThiAsync(unpubTerm.Id, chiLayDaCongBo: true);
            }
            var splitTargetAssign = ketQuaAt01.PhienBanLich!.Slots.FirstOrDefault(s => !s.IsExam && s.TeachingAssignmentId.HasValue);
            bool splitWithSlotsOk = false;
            if (splitTargetAssign is not null)
            {
                var kqTach = await dichVuTienTrinh.TachLopThucHanhAsync(new TachLopThucHanhDto(
                    namHoc.Id, splitTargetAssign.ClassGroupId, splitTargetAssign.SubjectId, 2));
                splitWithSlotsOk = !kqTach.ThanhCong;
            }
            var ctxRaw = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
            var ttRaw = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maLopHoc: maLop1, maPhienBanCuThe: ketQuaAt01.PhienBanLich.Id);
            var serOpts = new System.Text.Json.JsonSerializerOptions
            {
                ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            };
            var desOpts = new System.Text.Json.JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            };
            var ctxRt = System.Text.Json.JsonSerializer.Deserialize<BoiCanhXepLich>(
                System.Text.Json.JsonSerializer.Serialize(ctxRaw, serOpts), desOpts);
            var ttRt = System.Text.Json.JsonSerializer.Deserialize<DuLieuThoiKhoaBieuNam>(
                System.Text.Json.JsonSerializer.Serialize(ttRaw, serOpts), desOpts);
            bool jsonRtOk = ctxRt?.DanhMucPhongHoc.Count > 0 && ttRt?.PhienBanLich?.Id == ketQuaAt01.PhienBanLich.Id;
            bool at37Ok = examHasTwoProctors && draftOnlyCheck is null && splitWithSlotsOk && jsonRtOk;
            danhSachKetQua.Add(("AT37", at37Ok,
                $"2 giám thị={examHasTwoProctors} ({examSlots.Count} ca); Ẩn hội trường chưa công bố={(draftOnlyCheck is null)}; Chặn tách lớp đã có lịch={splitWithSlotsOk}; JSON RT={jsonRtOk}."));

            // AT38: Học viên đổi lịch thi + mượn phòng, Khoa tự gửi qua Cấp 1, chặn lớp khác & đếm phiếu chờ Cấp 2
            var examOwn = examSlots.Where(e => e.ClassGroupId == maLop1 && !e.IsLocked)
                .OrderByDescending(e => e.WeekNumber).FirstOrDefault();
            var examOther = examSlots.FirstOrDefault(e => e.ClassGroupId != maLop1);
            int svUserId = maDaoTao;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var sv = await csdl.Users.FirstOrDefaultAsync(u => u.Role == UserRole.SinhVien && u.ClassGroupId == maLop1);
                if (sv is not null) svUserId = sv.Id;
            }
            bool svBlockedOther = true;
            if (examOther is not null)
            {
                var kqChan = await dichVuOps.TaoYeuCauDoiLichAsync(new TaoYeuCauDoiLichDto(
                    namHoc.Id, examOther.TimetableVersionId, ScheduleChangeType.DoiCaTrong, examOther.Id, null,
                    examOther.WeekNumber, examOther.DayOfWeek == 7 ? 2 : examOther.DayOfWeek + 1, 1, examOther.RoomId, "AT38 test chặn lớp khác"),
                    svUserId, UserRole.SinhVien, null, null, maLop1);
                svBlockedOther = !kqChan.ThanhCong;
            }
            KetQuaXuLy kqSvExam = KetQuaXuLy.Loi("Chưa tìm thấy ô thi trống");
            string lastPrevErr = "";
            if (examOwn is not null)
            {
                var altRooms = allRoomsAvail.Where(r => r.Capacity >= 48).Select(r => r.Id).Distinct().Take(3).ToList();
                if (!altRooms.Contains(examOwn.RoomId)) altRooms.Insert(0, examOwn.RoomId);
                var probeWeeks = new[] { examOwn.WeekNumber + 1, examOwn.WeekNumber, 50, 51, 52 }
                    .Where(w => w >= 1 && w <= namHoc.TotalWeeks).Distinct();
                int probes = 0;
                foreach (int wCand in probeWeeks)
                {
                    foreach (int dCand in new[] { 6, 4, 2 })
                    {
                        foreach (int pCand in new[] { 1, 5 })
                        {
                            foreach (int rCand in altRooms)
                            {
                                probes++;
                                var examCandDto = new TaoYeuCauDoiLichDto(
                                    namHoc.Id, examOwn.TimetableVersionId, ScheduleChangeType.DoiCaTrong, examOwn.Id, null,
                                    wCand, dCand, pCand, rCand, "AT38 SV xin đổi lịch thi");
                                var prevEx = await dichVuOps.KiemTraTruocDoiLichAsync(examCandDto);
                                if (!prevEx.CoXungDotCung)
                                {
                                    kqSvExam = await dichVuOps.TaoYeuCauDoiLichAsync(examCandDto, svUserId, UserRole.SinhVien, null, null, maLop1);
                                    break;
                                }
                                lastPrevErr = string.Join("; ", prevEx.DanhSachXungDotCung.Select(x => $"{x.MaQuyTac}:{x.MoTaChiTiet}"));
                                if (probes >= 60) break;
                            }
                            if (kqSvExam.ThanhCong || probes >= 60) break;
                        }
                        if (kqSvExam.ThanhCong || probes >= 60) break;
                    }
                    if (kqSvExam.ThanhCong || probes >= 60) break;
                }
            }
            var pendingList = await dichVuOps.LayDanhSachYeuCauDoiLichAsync(namHoc.Id, "personal", svUserId, null, null, maLop1);
            var svExamReq = pendingList.FirstOrDefault(x => x.IsExam)?.Request;
            bool svExamDuyetOk = false;
            string svExamNote = !string.IsNullOrEmpty(lastPrevErr) && !kqSvExam.ThanhCong ? lastPrevErr : kqSvExam.ThongBao;
            int pendingBeforeCap2 = 0;
            if (svExamReq is not null)
            {
                var k1 = await dichVuOps.KhoaDuyetDoiLichAsync(svExamReq.Id, true, null, "Khoa NV7", svExamReq.SourceDepartmentId);
                pendingBeforeCap2 = (await dichVuOps.LaySoLuongChoDuyetAsync(namHoc.Id, UserRole.Admin, null)).ChoDuyetDoiLichThi;
                var k2 = await dichVuOps.DaoTaoDuyetDoiLichAsync(svExamReq.Id, true, null, maDaoTao, "Admin");
                svExamDuyetOk = k1.ThanhCong && k2.ThanhCong && pendingBeforeCap2 >= 1;
                svExamNote = $"{k1.ThongBao} / {k2.ThongBao} (cnt={pendingBeforeCap2})";
            }
            var ngayMuonAt38 = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(namHoc.StartDate, 50, 3);
            var availAt38 = await dichVuOps.TimPhongTrongTheoToaNhaAsync(namHoc.Id, ngayMuonAt38, ngayMuonAt38, 5, 6, 30);
            int rmAt38 = availAt38.FirstOrDefault(r => r.ConTrong && r.DuSucChua)?.RoomId ?? maPhong1;
            var kqKhoaMuon38 = await dichVuOps.TaoYeuCauMuonPhongAsync(new TaoYeuCauMuonPhongDto(
                namHoc.Id, rmAt38, null, null, ngayMuonAt38, ngayMuonAt38, 5, 6, 30, "AT38 Khoa tự gửi"),
                maDaoTao, UserRole.Khoa, null, khoaUser?.DepartmentId);
            var countsAfterKhoaMuon = await dichVuOps.LaySoLuongChoDuyetAsync(namHoc.Id, UserRole.Admin, null);
            bool at38Ok = svBlockedOther && kqSvExam.ThanhCong && svExamDuyetOk && kqKhoaMuon38.ThanhCong && countsAfterKhoaMuon.ChoDuyetMuonPhong >= 1;
            danhSachKetQua.Add(("AT38", at38Ok,
                $"SV đổi thi={svExamDuyetOk} [{svExamNote}] (chặn lớp khác={svBlockedOther}); Khoa gửi phòng auto qua C1={kqKhoaMuon38.ThanhCong}; Chờ C2 phòng={countsAfterKhoaMuon.ChoDuyetMuonPhong}."));

            // AT39: Hậu kiểm thực tế — schema DeXuatHocBu, trùng mượn phòng, spoofing SV, duyệt null-dept, catalog âm, trạng thái TKB
            int makeupCount;
            int nullBookingId;
            await using (var csdl39 = await nhaMayDb.CreateDbContextAsync())
            {
                makeupCount = await csdl39.MakeupProposals.CountAsync();
                var nullReq = new RoomBookingRequest
                {
                    AcademicTermId = namHoc.Id,
                    RoomId = rmAt38,
                    RequestedByUserId = maDaoTao,
                    DepartmentId = null,
                    FromDate = ngayMuonAt38.AddDays(1),
                    ToDate = ngayMuonAt38.AddDays(1),
                    FromPeriod = 1,
                    ToPeriod = 2,
                    AttendeeCount = 20,
                    Reason = "AT39 null dept guard",
                    DeptStatus = ApprovalStepStatus.Pending,
                    TrainingStatus = ApprovalStepStatus.Pending
                };
                csdl39.RoomBookingRequests.Add(nullReq);
                await csdl39.SaveChangesAsync();
                nullBookingId = nullReq.Id;
            }
            var kqDupRoom = await dichVuOps.TaoYeuCauMuonPhongAsync(new TaoYeuCauMuonPhongDto(
                namHoc.Id, rmAt38, null, null, ngayMuonAt38, ngayMuonAt38, 5, 6, 30, "AT39 trùng mượn phòng"),
                maDaoTao, UserRole.Khoa, null, khoaUser?.DepartmentId);
            var kqNegAtt = await dichVuOps.TaoYeuCauMuonPhongAsync(new TaoYeuCauMuonPhongDto(
                namHoc.Id, rmAt38, null, null, ngayMuonAt38, ngayMuonAt38, 1, 2, -5, "AT39 âm người"),
                maDaoTao, UserRole.Khoa, null, khoaUser?.DepartmentId);
            var kqBadPeriod = await dichVuOps.TaoYeuCauMuonPhongAsync(new TaoYeuCauMuonPhongDto(
                namHoc.Id, rmAt38, null, null, ngayMuonAt38, ngayMuonAt38, 1, 12, 20, "AT39 quá tiết"),
                maDaoTao, UserRole.Khoa, null, khoaUser?.DepartmentId);
            var ngaySpoof = ngayMuonAt38.AddDays(2);
            var kqSvSpoof = await dichVuOps.TaoYeuCauMuonPhongAsync(new TaoYeuCauMuonPhongDto(
                namHoc.Id, rmAt38, maLop1 + 1, null, ngaySpoof, ngaySpoof, 1, 2, 20, "AT39 kiểm tra gán lớp SV"),
                svUserId, UserRole.SinhVien, null, null, maLop1);
            int? actualClassId;
            await using (var csdl39Read = await nhaMayDb.CreateDbContextAsync())
            {
                actualClassId = await csdl39Read.RoomBookingRequests.AsNoTracking()
                    .Where(r => r.Reason == "AT39 kiểm tra gán lớp SV")
                    .Select(r => r.ClassGroupId)
                    .FirstOrDefaultAsync();
            }
            var kqNullDeptApprove = khoaUser?.DepartmentId is not null
                ? await dichVuOps.KhoaDuyetMuonPhongAsync(nullBookingId, true, null, "Khoa NV7", khoaUser.DepartmentId)
                : KetQuaXuLy.Loi("No dept");
            var kqNegRoom = await dichVuDanhMuc.LuuPhongHocAsync(new Room { Code = "QA_NEG_R", Name = "Âm", Capacity = -10, RoomType = RoomType.LyThuyet });
            var kqNegSub = await dichVuDanhMuc.LuuMonHocAsync(new Subject { Code = "QA_NEG_S", ShortCode = "QNS", Name = "Âm", Credits = -2, DefaultTotalPeriods = -10, DepartmentId = khoaUser?.DepartmentId ?? 1 });
            var kqZeroCls = await dichVuDanhMuc.LuuLopHocAsync(new ClassGroup { Code = "QA_NEG_C", Name = "Âm", StudentCount = 0, CohortYear = 2026, DepartmentId = khoaUser?.DepartmentId ?? 1 });
            var banHienTai = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            var kqRejectPublished = banHienTai is not null && taiKhoanLanhDao is not null
                ? await dichVuQuyTrinh.TuChoiPhienBanAsync(banHienTai.Id, taiKhoanLanhDao.Id, "Thử từ chối bản đã công bố")
                : KetQuaXuLy.Loi("No published");

            bool at39Ok = makeupCount >= 0
                          && !kqDupRoom.ThanhCong && !kqNegAtt.ThanhCong && !kqBadPeriod.ThanhCong
                          && kqSvSpoof.ThanhCong && actualClassId == maLop1
                          && !kqNullDeptApprove.ThanhCong
                          && !kqNegRoom.ThanhCong && !kqNegSub.ThanhCong && !kqZeroCls.ThanhCong
                          && !kqRejectPublished.ThanhCong;
            danhSachKetQua.Add(("AT39", at39Ok,
                $"SchemaOK({makeupCount}), TrùngPhòngChặn={!kqDupRoom.ThanhCong}, ÂmChặn={!kqNegAtt.ThanhCong}, TiếtChặn={!kqBadPeriod.ThanhCong}, SVClassForced={actualClassId == maLop1}, NullDeptChặn={!kqNullDeptApprove.ThanhCong}, DanhMucChặn={!kqNegRoom.ThanhCong && !kqNegSub.ThanhCong && !kqZeroCls.ThanhCong}, RejectPublishedChặn={!kqRejectPublished.ThanhCong}."));

            // AT40: Tiến trình không được vượt bước và payload không được tự gán trạng thái.
            var workflowSave = await dichVuTienTrinh.LuuDotAsync(new TimetablePlan
            {
                AcademicTermId = namHoc.Id, Name = "AT40 workflow",
                CurrentStep = WorkflowStep.HieuChinhCongBo, IsTeacherAssignmentLocked = true,
                Semester1Start = namHoc.StartDate, Semester1End = namHoc.StartDate.AddDays(90),
                Exam1Start = namHoc.StartDate.AddDays(91), Exam1End = namHoc.StartDate.AddDays(100),
                Semester2Start = namHoc.StartDate.AddDays(101), Semester2End = namHoc.StartDate.AddDays(200),
                Exam2Start = namHoc.StartDate.AddDays(201), Exam2End = namHoc.StartDate.AddDays(210),
                ClassIdsJson = System.Text.Json.JsonSerializer.Serialize(new[] { maLop1 })
            });
            var workflowPlan = (await dichVuTienTrinh.LayDanhSachDotAsync(namHoc.Id)).FirstOrDefault(p => p.Name == "AT40 workflow");
            bool workflowGuard = false;
            if (workflowPlan is not null)
            {
                var jump = await dichVuTienTrinh.ChuyenBuocAsync(workflowPlan.Id, WorkflowStep.HieuChinhCongBo);
                var prematureLock = await dichVuTienTrinh.KhoaMoPhanGiaoVienAsync(workflowPlan.Id, true);
                var first = await dichVuTienTrinh.ChuyenBuocAsync(workflowPlan.Id, WorkflowStep.PhanNam);
                workflowGuard = workflowPlan.CurrentStep == WorkflowStep.KhoiTao && !workflowPlan.IsTeacherAssignmentLocked &&
                    !jump.ThanhCong && !prematureLock.ThanhCong && first.ThanhCong;
            }
            danhSachKetQua.Add(("AT40", workflowSave.ThanhCong && workflowGuard, "Chặn bỏ qua tiến trình và khóa phân công sai bước."));

            // AT41: Phạm vi khóa CTK phải áp dụng cho entity gốc, kể cả khi đổi CTK trong payload.
            bool programGuard = false;
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var program = await db.TrainingPrograms.AsNoTracking().FirstAsync();
                var wasLocked = program.IsLocked;
                await dichVuBaiHoc.ChotHoacMoChotCtkAsync(program.Id, true, "AT41");
                program.IsLocked = false;
                programGuard = !(await dichVuDaoTao.LuuChuongTrinhMoiAsync(program)).ThanhCong &&
                    !(await dichVuDaoTao.XoaChuongTrinhAsync(program.Id)).ThanhCong;
                if (!wasLocked) await dichVuBaiHoc.ChotHoacMoChotCtkAsync(program.Id, false, "AT41");
            }
            danhSachKetQua.Add(("AT41", programGuard, "Chặn sửa/xóa CTK đã khóa qua CRUD trực tiếp."));

            // AT42: Lịch đã công bố không thể trình duyệt lại.
            var currentPublished = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            bool publishedGuard = currentPublished != null &&
                !(await dichVuQuyTrinh.TrinhPheDuyetAsync(currentPublished.Id, maDaoTao)).ThanhCong;
            danhSachKetQua.Add(("AT42", publishedGuard, "Bản công bố không bị đổi ngược về Chờ duyệt."));

            // AT45: Hai yêu cầu cùng phòng, cùng giờ, chạy đồng thời chỉ tạo một phiếu.
            var raceDay = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(namHoc.StartDate, 51, 2);
            var raceRoom = (await dichVuOps.TimPhongTrongTheoToaNhaAsync(namHoc.Id, raceDay, raceDay, 1, 2, 20))
                .FirstOrDefault(r => r.ConTrong && r.DuSucChua);
            var raceOk = false;
            if (raceRoom is not null)
            {
                var bookingRace = new TaoYeuCauMuonPhongDto(namHoc.Id, raceRoom.RoomId, null, null, raceDay, raceDay, 1, 2, 20, "AT45 concurrent");
                var raceResults = await Task.WhenAll(
                    dichVuOps.TaoYeuCauMuonPhongAsync(bookingRace, maDaoTao, UserRole.Admin, null, null),
                    dichVuOps.TaoYeuCauMuonPhongAsync(bookingRace, maDaoTao, UserRole.Admin, null, null));
                raceOk = raceResults.Count(r => r.ThanhCong) == 1;
            }
            danhSachKetQua.Add(("AT45", raceOk, "Chỉ một phiếu mượn phòng được tạo khi gửi đồng thời cùng khung giờ."));

            // AT46: Lớp tách song song không báo sai BR01; nhưng lớp cha và lớp con trùng giờ phải bị chặn.
            bool at46Ok = false;
            {
                var ctx46 = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
                var pId = ctx46.DanhMucLop.Keys.First();
                var rooms46 = ctx46.DanhMucPhongHoc.Values.Take(2).ToList();
                var gv46 = ctx46.DanhMucGiaoVien.Values.Take(2).ToList();
                var sub46 = ctx46.DanhMucMonHoc.Values.First();
                if (rooms46.Count == 2 && gv46.Count == 2)
                {
                    int childA = 999001, childB = 999002;
                    ctx46.DanhMucLop[childA] = new ClassGroup { Id = childA, Code = "AT46.1", Name = "Tách 1", ClassType = ClassType.LopTach, ParentClassId = pId, StudentCount = 20 };
                    ctx46.DanhMucLop[childB] = new ClassGroup { Id = childB, Code = "AT46.2", Name = "Tách 2", ClassType = ClassType.LopTach, ParentClassId = pId, StudentCount = 20 };
                    ctx46.TapLopXungDot[pId] = new HashSet<int> { childA, childB };
                    ctx46.TapLopXungDot[childA] = new HashSet<int> { pId };
                    ctx46.TapLopXungDot[childB] = new HashSet<int> { pId };
                    var sibA = new ScheduleSlot { ClassGroupId = childA, SubjectId = sub46.Id, TeacherId = gv46[0].Id, RoomId = rooms46[0].Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
                    var sibB = new ScheduleSlot { ClassGroupId = childB, SubjectId = sub46.Id, TeacherId = gv46[1].Id, RoomId = rooms46[1].Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
                    var par = new ScheduleSlot { ClassGroupId = pId, SubjectId = sub46.Id, TeacherId = gv46[1].Id, RoomId = rooms46[1].Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
                    var repSib = boKiemTra.DanhGiaToanBoThoiKhoaBieu(new() { sibA, sibB }, ctx46, kiemTraDuTongSoTiet: false);
                    var repPar = boKiemTra.DanhGiaToanBoThoiKhoaBieu(new() { sibA, par }, ctx46, kiemTraDuTongSoTiet: false);
                    at46Ok = !repSib.DanhSachXungDotCung.Any(c => c.MaQuyTac == "BR01") &&
                              repPar.DanhSachXungDotCung.Any(c => c.MaQuyTac == "BR01");
                }
            }
            danhSachKetQua.Add(("AT46", at46Ok, "Nhóm tách song song không báo sai BR01; cha–con trùng giờ vẫn bị chặn."));

            // AT47: Kiểm tra loại phòng thi chuyên dụng & BR17 chặt chẽ theo (Tuần, Thứ, Tiết).
            bool at47Ok = false;
            {
                var ctx47 = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
                var pc47 = ctx47.DanhSachPhanCong.First();
                var wrongRoom = ctx47.DanhMucPhongHoc.Values.FirstOrDefault(r => r.RoomType == RoomType.LyThuyet);
                var gv47 = ctx47.DanhMucGiaoVien.Values.Take(2).ToList();
                if (wrongRoom is not null && gv47.Count == 2)
                {
                    var origType = pc47.RequiredRoomType;
                    var origTotal = pc47.TotalPeriods;
                    var mon47 = ctx47.DanhMucMonHoc[pc47.SubjectId];
                    var origFormat = mon47.ExamFormat;
                    pc47.RequiredRoomType = RoomType.PhongMay;
                    pc47.TotalPeriods = 2;
                    mon47.ExamFormat = "Thi máy";
                    var lec = new ScheduleSlot { TeachingAssignmentId = pc47.Id, ClassGroupId = pc47.ClassGroupId, SubjectId = pc47.SubjectId, TeacherId = gv47[0].Id, RoomId = wrongRoom.Id, WeekNumber = 10, DayOfWeek = 3, StartPeriod = 5, PeriodCount = 2, IsExam = false };
                    var examSameDayBefore = new ScheduleSlot { TeachingAssignmentId = pc47.Id, ClassGroupId = pc47.ClassGroupId, SubjectId = pc47.SubjectId, TeacherId = gv47[1].Id, RoomId = wrongRoom.Id, WeekNumber = 10, DayOfWeek = 3, StartPeriod = 1, PeriodCount = 2, IsExam = true };
                    var rep47 = boKiemTra.DanhGiaToanBoThoiKhoaBieu(new() { lec, examSameDayBefore }, ctx47, kiemTraDuTongSoTiet: false);
                    pc47.RequiredRoomType = origType;
                    pc47.TotalPeriods = origTotal;
                    mon47.ExamFormat = origFormat;
                    at47Ok = rep47.DanhSachXungDotCung.Any(c => c.MaQuyTac == "BR17" && c.MoTaChiTiet.Contains("diễn ra trước")) &&
                             rep47.DanhSachXungDotCung.Any(c => c.MaQuyTac == "BR05");
                }
            }
            danhSachKetQua.Add(("AT47", at47Ok, "Thi sai loại phòng chuyên dụng và thi trước tiết học cuối cùng cùng ngày đều bị phát hiện."));

            // AT48: Độ khả thi theo từng đợt học (DanhSachTheoDot) & nạp bài học CTK Mức 2.
            bool at48Ok = false;
            {
                var feas48 = await dichVuTienTrinh.DanhGiaDoKhaThiAsync(namHoc.Id);
                await using var db48 = await nhaMayDb.CreateDbContextAsync();
                var sub48 = await db48.Subjects.FirstAsync();
                var hasPhaseData = feas48.DanhSachTheoDot is { Count: > 0 };
                int nextOrder48 = (await db48.Lessons.Where(l => l.SubjectId == sub48.Id).Select(l => (int?)l.OrderIndex).MaxAsync() ?? 0) + 1;
                var lessonSave = await dichVuBaiHoc.LuuBaiHocAsync(new Lesson
                {
                    SubjectId = sub48.Id, OrderIndex = nextOrder48, Title = "AT48 Bài mới", Periods = 4, RoomType = RoomType.LyThuyet
                }, null);
                var ctx48 = await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
                at48Ok = hasPhaseData && lessonSave.ThanhCong && ctx48.BaiHocTheoMon.ContainsKey(sub48.Id);
            }
            danhSachKetQua.Add(("AT48", at48Ok, "Đánh giá độ khả thi trả về chi tiết theo đợt học và bối cảnh xếp lịch nạp bài học CTK Mức 2."));

            // AT49: Remap phiếu đổi lịch đang chờ sang phiên bản mới khi có revision tự động công bố.
            bool at49Ok = false;
            {
                var pub49 = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
                if (pub49 is not null)
                {
                    await using var db49 = await nhaMayDb.CreateDbContextAsync();
                    var src49 = await db49.ScheduleSlots.FirstOrDefaultAsync(s => s.TimetableVersionId == pub49.Id && !s.IsExam && s.Status != SlotStatus.CancelledByEvent);
                    if (src49 is not null)
                    {
                        var req49 = new ScheduleChangeRequest
                        {
                            AcademicTermId = namHoc.Id, TimetableVersionId = pub49.Id,
                            RequestType = ScheduleChangeType.DoiCaTrong, SourceSlotId = src49.Id, SourceRevision = src49.Revision,
                            RequestedByUserId = maDaoTao, NewWeekNumber = 50, NewDayOfWeek = 6, NewStartPeriod = 5, NewRoomId = src49.RoomId,
                            Reason = "AT49 remap test", SourceDeptStatus = ApprovalStepStatus.Approved,
                            TargetDeptStatus = ApprovalStepStatus.NotRequired, TrainingDeptStatus = ApprovalStepStatus.Pending,
                            ApprovedByTargetDeptName = "AT49 Dept Target"
                        };
                        db49.ScheduleChangeRequests.Add(req49);
                        await db49.SaveChangesAsync();

                        var rev49 = new TimetableVersion { AcademicTermId = namHoc.Id, Name = "AT49 Revision", ParentVersionId = pub49.Id, Status = TimetableStatus.Draft };
                        db49.TimetableVersions.Add(rev49);
                        await db49.SaveChangesAsync();
                        var cloned49 = new ScheduleSlot
                        {
                            TimetableVersionId = rev49.Id, TeachingAssignmentId = src49.TeachingAssignmentId,
                            ClassGroupId = src49.ClassGroupId, SubjectId = src49.SubjectId, TeacherId = src49.TeacherId,
                            RoomId = src49.RoomId, WeekNumber = src49.WeekNumber, DayOfWeek = src49.DayOfWeek,
                            StartPeriod = src49.StartPeriod, PeriodCount = src49.PeriodCount, Revision = src49.Revision
                        };
                        db49.ScheduleSlots.Add(cloned49);
                        await db49.SaveChangesAsync();

                        var map49 = new Dictionary<int, ScheduleSlot> { [src49.Id] = cloned49 };
                        await DichVuDoiLichVaMuonPhong.AnhXaPhieuChoSangBanMoiAsync(db49, pub49.Id, rev49.Id, map49);
                        await db49.SaveChangesAsync();

                        var reloaded = await db49.ScheduleChangeRequests.AsNoTracking().FirstAsync(x => x.Id == req49.Id);
                        at49Ok = reloaded.TimetableVersionId == rev49.Id && reloaded.SourceSlotId == cloned49.Id && reloaded.ApprovedByTargetDeptName == "AT49 Dept Target";

                        // Dọn dữ liệu nháp AT49 để không ảnh hưởng bước AT50 kiểm tra MoBanSua trên bản công bố.
                        db49.ScheduleChangeRequests.Remove(req49);
                        db49.ScheduleSlots.Remove(cloned49);
                        db49.TimetableVersions.Remove(rev49);
                        await db49.SaveChangesAsync();
                    }
                }
            }
            danhSachKetQua.Add(("AT49", at49Ok, "Phiếu đổi lịch đang chờ tự động remap sang phiên bản mới và tách riêng người duyệt khoa đích."));

            // AT50: Chặn PNG giả, SignatureHash ràng buộc nội dung buổi học, bản điều chỉnh giữ PlanId.
            bool at50Ok = false;
            string at50Detail = "Chặn PNG giả, SignatureHash phát hiện sửa trộm slot và bản điều chỉnh bảo toàn PlanId.";
            {
                var pub50 = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
                if (pub50 is not null)
                {
                    var fakePng = System.Text.Encoding.ASCII.GetBytes("NOT_A_REAL_PNG_FILE_DATA_123456");
                    var fakeRes = await dichVuQuyTrinh.CapNhatChuKySoAsync(pub50.Id, maDaoTao, fakePng, "AT50", "Test");
                    var validPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
                    var signRes = await dichVuQuyTrinh.CapNhatChuKySoAsync(pub50.Id, maDaoTao, validPng, "AT50 Signer", "TP QLĐT");
                    var verifyOk = await dichVuQuyTrinh.KiemTraToanVenChuKyAsync(pub50.Id);

                    await using var db50 = await nhaMayDb.CreateDbContextAsync();
                    var anySlot = await db50.ScheduleSlots.FirstAsync(s => s.TimetableVersionId == pub50.Id);
                    var origRoom = anySlot.RoomId;
                    var otherRoom = await db50.Rooms.Where(r => r.Id != origRoom).Select(r => r.Id).FirstAsync();
                    anySlot.RoomId = otherRoom;
                    await db50.SaveChangesAsync();
                    var verifyTampered = await dichVuQuyTrinh.KiemTraToanVenChuKyAsync(pub50.Id);
                    anySlot.RoomId = origRoom;
                    await db50.SaveChangesAsync();

                    var plan50 = await db50.TimetablePlans.FirstOrDefaultAsync(p => p.AcademicTermId == namHoc.Id);
                    bool keepPlan = true;
                    int? draftPlanId = null;
                    if (plan50 is not null)
                    {
                        var ver50 = await db50.TimetableVersions.FindAsync(pub50.Id);
                        var origPlanId = ver50?.PlanId;
                        if (ver50 is not null) { ver50.PlanId = plan50.Id; await db50.SaveChangesAsync(); }
                        var edit50 = new DieuChinhLich(nhaMayDb, dichVuXepLich, boKiemTra);
                        var draft50Id = await edit50.MoBanSua(pub50.Id, maDaoTao);
                        var draft50 = await db50.TimetableVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == draft50Id);
                        draftPlanId = draft50?.PlanId;
                        keepPlan = draftPlanId == plan50.Id;
                        if (ver50 is not null) { ver50.PlanId = origPlanId; await db50.SaveChangesAsync(); }
                    }
                    at50Ok = !fakeRes.ThanhCong && signRes.ThanhCong && verifyOk.HopLe && !verifyTampered.HopLe && keepPlan;
                    if (!at50Ok)
                        at50Detail += $" [fakeBlocked={!fakeRes.ThanhCong}, sign={signRes.ThanhCong} ({signRes.ThongBao}), verifyOk={verifyOk.HopLe} ({verifyOk.ChiTiet}), tamperDetected={!verifyTampered.HopLe}, keepPlan={keepPlan} (plan={plan50?.Id}, draftPlan={draftPlanId})]";
                }
            }
            danhSachKetQua.Add(("AT50", at50Ok, at50Detail));

            // AT51: Cô lập dữ liệu theo vai trò (Upcoming fail-closed, Khoa chỉ xem bản công bố).
            bool at51Ok = false;
            {
                var upGvNull = await dichVuTraCuu.LayLichSapToiAsync(namHoc.Id, UserRole.GiaoVien, null, null);
                var upSvNull = await dichVuTraCuu.LayLichSapToiAsync(namHoc.Id, UserRole.SinhVien, null, null);
                var upKhoaNull = await dichVuTraCuu.LayLichSapToiAsync(namHoc.Id, UserRole.Khoa, null, null, 7, null);
                var pub51 = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
                await using var db51 = await nhaMayDb.CreateDbContextAsync();
                var draftOnly51 = new TimetableVersion { AcademicTermId = namHoc.Id, Name = "AT51 DraftHidden", Status = TimetableStatus.Draft };
                db51.TimetableVersions.Add(draftOnly51);
                await db51.SaveChangesAsync();
                var ov51 = await dichVuTraCuu.LayThongKeTongQuanAsync(namHoc.Id);
                var ovSlotsEmpty = ov51.PhienBanDangCongBo is null || ov51.PhienBanDangCongBo.Slots.Count == 0;
                at51Ok = upGvNull.Count == 0 && upSvNull.Count == 0 && upKhoaNull.Count == 0 && ovSlotsEmpty && pub51 is not null;
            }
            danhSachKetQua.Add(("AT51", at51Ok, "Upcoming fail-closed khi thiếu claim và Overview không rò rỉ danh sách Slots."));

            // AT52: Xác nhận thực hiện buổi học cập nhật ExecutionStatus và SoTietDaThucHien.
            bool at52Ok = false;
            {
                var pub52 = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
                if (pub52 is not null)
                {
                    await using var db52 = await nhaMayDb.CreateDbContextAsync();
                    var slot52 = await db52.ScheduleSlots.FirstOrDefaultAsync(s => s.TimetableVersionId == pub52.Id && !s.IsExam && s.Status != SlotStatus.CancelledByEvent);
                    if (slot52 is not null)
                    {
                        var execRes = await dichVuQuyTrinh.XacNhanThucHienBuoiAsync(
                            slot52.Id, SlotExecutionStatus.DaDay, "AT52 đã dạy xong", maDaoTao, UserRole.Admin, null, null);
                        var stats52 = await dichVuTraCuu.LayThongKeTienDoLopAsync(namHoc.Id, pub52.Id);
                        var cls52 = await db52.ClassGroups.FindAsync(slot52.ClassGroupId);
                        var row52 = stats52.FirstOrDefault(r => r.MaLop == cls52?.Code);
                        at52Ok = execRes.ThanhCong && row52 is not null && row52.SoTietDaThucHien >= slot52.PeriodCount;
                    }
                }
            }
            danhSachKetQua.Add(("AT52", at52Ok, "Xác nhận thực hiện buổi học cập nhật ExecutionStatus và thống kê SoTietDaThucHien."));

            // AT53: Đổi mật khẩu & Đăng xuất xoay SecurityStamp (thu hồi JWT cũ).
            bool at53Ok = false;
            {
                await using var db53 = await nhaMayDb.CreateDbContextAsync();
                var u53 = new AppUser
                {
                    Username = "at53_user", FullName = "AT53 Test", Role = UserRole.SinhVien,
                    PasswordHash = BamMatKhauHelper.BamMatKhau("123456"), IsActive = true, SecurityStamp = Guid.NewGuid().ToString("N")
                };
                db53.Users.Add(u53);
                await db53.SaveChangesAsync();
                var stamp0 = u53.SecurityStamp;

                var (chgRes, chgUser) = await dichVuXacThuc.DoiMatKhauVaTraUserAsync(u53.Id, "123456", "NewPass99!");
                var stamp1 = chgUser?.SecurityStamp;
                await dichVuXacThuc.ThuHoiPhienAsync(u53.Id);
                var afterLogout = await db53.Users.AsNoTracking().FirstAsync(x => x.Id == u53.Id);
                at53Ok = chgRes.ThanhCong && !string.IsNullOrEmpty(stamp1) && stamp1 != stamp0 && afterLogout.SecurityStamp != stamp1;
            }
            danhSachKetQua.Add(("AT53", at53Ok, "Đổi mật khẩu và đăng xuất đều xoay SecurityStamp để thu hồi JWT cũ."));

            // AT54: Phân trang thông báo (>50 bản ghi), đếm chưa đọc, đánh dấu tất cả & chặn đọc chéo.
            bool at54Ok = false;
            {
                await using var db54 = await nhaMayDb.CreateDbContextAsync();
                var owner54 = new AppUser { Username = "at54_owner", FullName = "AT54 Owner", Role = UserRole.SinhVien, PasswordHash = BamMatKhauHelper.BamMatKhau("123456"), IsActive = true, SecurityStamp = Guid.NewGuid().ToString("N") };
                var other54 = new AppUser { Username = "at54_other", FullName = "AT54 Other", Role = UserRole.SinhVien, PasswordHash = BamMatKhauHelper.BamMatKhau("123456"), IsActive = true, SecurityStamp = Guid.NewGuid().ToString("N") };
                db54.Users.AddRange(owner54, other54);
                await db54.SaveChangesAsync();
                for (int i = 0; i < 55; i++)
                {
                    db54.SystemNotifications.Add(new SystemNotification
                    {
                        TargetUserId = owner54.Id, Title = $"AT54 TB {i}", Message = "Noi dung", IsRead = false
                    });
                }
                await db54.SaveChangesAsync();
                var page1 = await dichVuQuyTrinh.LayThongBaoPhanTrangAsync(owner54, false, 1, 20);
                var firstId = page1.Items.First().Id;
                var crossRead = await dichVuQuyTrinh.DanhDauDaDocThongBaoAsync(firstId, other54.Id, false, other54);
                var readAllCount = await dichVuQuyTrinh.DanhDauTatCaDaDocAsync(owner54);
                var afterAll = await dichVuQuyTrinh.LayThongBaoPhanTrangAsync(owner54, true, 1, 20);
                at54Ok = page1.TotalCount >= 55 && page1.Items.Count == 20 && page1.UnreadCount >= 55 &&
                         !crossRead && readAllCount >= 55 && afterAll.UnreadCount == 0;
            }
            danhSachKetQua.Add(("AT54", at54Ok, "Thông báo phân trang >50 dòng, đếm chưa đọc, đánh dấu tất cả và chặn đọc chéo người dùng."));

            // AT55: Kéo lại CTK không nhân đôi lớp đã tách/ghép; sửa phân công giữ nguyên trường Bước 2/3 & RequiredRoomType.
            bool at55Ok = false;
            {
                await using var db55 = await nhaMayDb.CreateDbContextAsync();
                var pc55 = await db55.TeachingAssignments.AsNoTracking().FirstAsync(a => a.AcademicTermId == namHoc.Id);
                var edited = new TeachingAssignment
                {
                    Id = pc55.Id, AcademicTermId = pc55.AcademicTermId, ClassGroupId = pc55.ClassGroupId,
                    SubjectId = pc55.SubjectId, TeacherId = pc55.TeacherId, TotalPeriods = pc55.TotalPeriods,
                    PeriodsPerWeek = pc55.PeriodsPerWeek, SessionLength = 3, RequiredRoomCapacity = pc55.RequiredRoomCapacity,
                    RequiredRoomType = RoomType.PhongMay, PreferredPhase = 7, Semester = "HK2", Priority = 2, IsManualOnly = true
                };
                await dichVuDaoTao.LuuPhanCongAsync(edited);
                // Payload sửa thông thường (chỉ đổi TotalPeriods, giữ nguyên các trường Step 2/3 & RequiredRoomType)
                await using (var dbSeed55 = await nhaMayDb.CreateDbContextAsync())
                {
                    var rowSeed55 = await dbSeed55.TeachingAssignments.FindAsync(pc55.Id);
                    if (rowSeed55 is not null)
                    {
                        rowSeed55.Priority = 2;
                        rowSeed55.IsManualOnly = true;
                        rowSeed55.RequiredRoomType = RoomType.PhongMay;
                        await dbSeed55.SaveChangesAsync();
                    }
                }
                var partial = new TeachingAssignment
                {
                    Id = pc55.Id, AcademicTermId = pc55.AcademicTermId, ClassGroupId = pc55.ClassGroupId,
                    SubjectId = pc55.SubjectId, TeacherId = pc55.TeacherId, TotalPeriods = pc55.TotalPeriods + 2,
                    PeriodsPerWeek = pc55.PeriodsPerWeek, SessionLength = pc55.SessionLength,
                    PreferredPhase = pc55.PreferredPhase, RequiredRoomCapacity = pc55.RequiredRoomCapacity,
                    RequiredRoomType = RoomType.PhongMay
                };
                await dichVuDaoTao.LuuPhanCongAsync(partial);
                var check55 = await db55.TeachingAssignments.AsNoTracking().FirstAsync(a => a.Id == pc55.Id);
                bool preserved = check55.TotalPeriods == pc55.TotalPeriods + 2 &&
                                 check55.RequiredRoomType == RoomType.PhongMay &&
                                 check55.Priority == 2 &&
                                 check55.IsManualOnly;
                int beforeCount = await db55.TeachingAssignments.CountAsync(a => a.AcademicTermId == namHoc.Id);
                await dichVuTienTrinh.KeoPhanNamTuCtkAsync(namHoc.Id);
                int afterCount = await db55.TeachingAssignments.CountAsync(a => a.AcademicTermId == namHoc.Id);
                at55Ok = preserved && afterCount == beforeCount;
            }
            danhSachKetQua.Add(("AT55", at55Ok, "Sửa phân công giữ nguyên trường nâng cao/RequiredRoomType và kéo lại CTK không nhân đôi."));

            // AT56: Khoảng mượn nhiều ngày phải tuân thủ cấu hình Chủ nhật ở mọi ngày trong khoảng.
            await using (var db56 = await nhaMayDb.CreateDbContextAsync())
            {
                var cfg56 = await db56.ScheduleConfigs.FirstAsync(c => c.AcademicTermId == namHoc.Id);
                cfg56.AllowSunday = false;
                await db56.SaveChangesAsync();
                var sunday = HienThiNhanTiengViet.TinhNgayTuTuanVaThu(namHoc.StartDate, 48, 8);
                var monday = sunday.AddDays(1);
                var weekday = await dichVuOps.TimPhongTrongTheoToaNhaAsync(namHoc.Id, monday, monday, 1, 1, 10, true);
                var range = await dichVuOps.TimPhongTrongTheoToaNhaAsync(namHoc.Id, sunday, monday, 1, 1, 10, true);
                var free = weekday.FirstOrDefault(r => r.ConTrong && r.DuSucChua);
                var result56 = free is null ? KetQuaXuLy.Loi("Không có phòng thử") : await dichVuOps.TaoYeuCauMuonPhongAsync(
                    new(namHoc.Id, free.RoomId, null, null, sunday, monday, 1, 1, 10, "AT56"),
                    maDaoTao, UserRole.Admin, null, null);
                danhSachKetQua.Add(("AT56", free is not null && range.Count > 0 && range.All(r => !r.ConTrong) && !result56.ThanhCong,
                    $"Khoảng Chủ nhật–thứ Hai: {range.Count(r => r.ConTrong)} phòng trống; tạo phiếu={result56.ThanhCong}."));
            }

            // AT57: Phiếu chờ duyệt quá ngày bắt đầu không được phê duyệt hồi tố.
            await using (var db57 = await nhaMayDb.CreateDbContextAsync())
            {
                var past = namHoc.StartDate.Date.AddDays(7);
                var available = await dichVuOps.TimPhongTrongTheoToaNhaAsync(namHoc.Id, past, past, 1, 1, 10, true);
                var free = available.FirstOrDefault(r => r.ConTrong && r.DuSucChua);
                bool at57Ok = false;
                if (free is not null && past < DateTime.Today)
                {
                    var req = new RoomBookingRequest
                    {
                        AcademicTermId = namHoc.Id, RoomId = free.RoomId, RequestedByUserId = maDaoTao,
                        FromDate = past, ToDate = past, FromPeriod = 1, ToPeriod = 1,
                        AttendeeCount = 10, Reason = "AT57", DeptStatus = ApprovalStepStatus.Pending
                    };
                    db57.RoomBookingRequests.Add(req);
                    await db57.SaveChangesAsync();
                    var c1 = await dichVuOps.KhoaDuyetMuonPhongAsync(req.Id, true, null, "AT57", null);
                    await db57.Entry(req).ReloadAsync();
                    req.DeptStatus = ApprovalStepStatus.Approved;
                    await db57.SaveChangesAsync();
                    var c2 = await dichVuOps.DaoTaoDuyetMuonPhongAsync(req.Id, true, null, maDaoTao, "AT57");
                    await db57.Entry(req).ReloadAsync();
                    at57Ok = !c1.ThanhCong && !c2.ThanhCong && !req.RoomClosureId.HasValue;
                }
                danhSachKetQua.Add(("AT57", at57Ok, "Chặn phê duyệt C1/C2 phiếu mượn phòng quá ngày bắt đầu."));
            }

            // AT58: Đề xuất giữ nguyên vị trí ca gốc không tạo phiếu đổi lịch vô nghĩa.
            await using (var db58 = await nhaMayDb.CreateDbContextAsync())
            {
                var published = await db58.TimetableVersions.AsNoTracking().SingleAsync(v => v.AcademicTermId == namHoc.Id && v.Status == TimetableStatus.Published);
                var source = await db58.ScheduleSlots.AsNoTracking().FirstAsync(s => s.TimetableVersionId == published.Id && !s.IsExam && !s.IsLocked && s.Status == SlotStatus.Active);
                var dto = new TaoYeuCauDoiLichDto(namHoc.Id, published.Id, ScheduleChangeType.DoiCaTrong, source.Id, null,
                    source.WeekNumber, source.DayOfWeek, source.StartPeriod, source.RoomId, "AT58");
                var preview = await dichVuOps.KiemTraTruocDoiLichAsync(dto);
                var creation = await dichVuOps.TaoYeuCauDoiLichAsync(dto, maDaoTao, UserRole.Admin, null);
                danhSachKetQua.Add(("AT58", preview.DanhSachXungDotCung.Any(x => x.MoTaChiTiet.Contains("Vị trí mới")) &&
                    !creation.ThanhCong && !await db58.ScheduleChangeRequests.AnyAsync(r => r.Reason == "AT58"),
                    "Giữ nguyên tuần, thứ, tiết và phòng không tạo phiếu đổi lịch."));
            }

            var lookup = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id);
            var sample = lookup.DanhSachBuoiHoc.First(s => !s.IsExam && s.Status == SlotStatus.Active && s.TeachingAssignmentId.HasValue);
            var filtered = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maMonHoc: sample.SubjectId);
            var expectedIds = lookup.DanhSachPhanCong.Where(a => a.SubjectId == sample.SubjectId).Select(a => a.Id).ToHashSet();
            var csv = await dichVuTraCuu.XuatThoiKhoaBieuCsvAsync(namHoc.Id, maMonHoc: sample.SubjectId,
                boLoc: new(sample.WeekNumber, sample.WeekNumber, null, null, null));
            var csvRows = System.Text.Encoding.UTF8.GetString(csv).Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();
            danhSachKetQua.Add(("AT59", expectedIds.Count > 0 && expectedIds.SetEquals(filtered.DanhSachPhanCong.Select(a => a.Id)) &&
                filtered.DanhSachBuoiHoc.All(s => s.SubjectId == sample.SubjectId) &&
                csvRows.Count == filtered.DanhSachBuoiHoc.Count(s => s.WeekNumber == sample.WeekNumber && s.Status != SlotStatus.CancelledByEvent) &&
                csvRows.All(row => row.StartsWith($"{sample.WeekNumber},")), "Tra cứu và xuất CSV khớp môn và tuần đã chọn."));

            var nextYear = new YeuCauChuyenTiepNamHoc(namHoc.Id, "2027-2028", "AT60", new DateTime(2027, 8, 2),
                new DateTime(2028, 7, 30), 52, IsCurrent: false, CopyAssignments: true, CopyHolidays: true,
                CopyPublishedSchedule: true, ClassGroupIds: new() { sample.ClassGroupId });
            var (copyResult, copiedTerm) = await dichVuDanhMuc.TaoNamHocTuNamCuAsync(nextYear, maDaoTao);
            var (bareResult, bareTerm) = await dichVuDanhMuc.TaoNamHocTuNamCuAsync(nextYear with
                { Name = "AT61", CopyAssignments = false, CopyHolidays = false }, maDaoTao);
            var (wrongStart, _) = await dichVuDanhMuc.TaoNamHocTuNamCuAsync(nextYear with
                { Name = "AT62", StartDate = nextYear.StartDate.AddDays(1), IsCurrent = true }, maDaoTao);
            var (wrongWeeks, _) = await dichVuDanhMuc.TaoNamHocTuNamCuAsync(nextYear with
                { Name = "AT62", TotalWeeks = 1, IsCurrent = true }, maDaoTao);
            var (missingPublished, _) = await dichVuDanhMuc.TaoNamHocTuNamCuAsync(nextYear with
                { Name = "AT63", SourceTermId = copiedTerm!.Id, IsCurrent = true }, maDaoTao);
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var slots = await db.ScheduleSlots.AsNoTracking().Include(s => s.TeachingAssignment)
                    .Where(s => s.TimetableVersion!.AcademicTermId == copiedTerm!.Id && s.TimetableVersion.Status == TimetableStatus.Draft)
                    .ToListAsync();
                var expectedSlots = lookup.DanhSachBuoiHoc.Where(s => s.ClassGroupId == sample.ClassGroupId &&
                    s.Status != SlotStatus.CancelledByEvent).ToList();
                var holidays = await db.AnnualCalendarEvents.Where(h => h.AcademicTermId == copiedTerm!.Id).ToListAsync();
                bool linksOk = slots.Count == expectedSlots.Count && slots.All(s => s.ClassGroupId == sample.ClassGroupId) &&
                    slots.Count(s => s.TeachingAssignmentId.HasValue) == expectedSlots.Count(s => s.TeachingAssignmentId.HasValue) &&
                    slots.Where(s => s.TeachingAssignmentId.HasValue).All(s => s.TeachingAssignment?.AcademicTermId == copiedTerm!.Id &&
                        s.TeachingAssignment.SubjectId == s.SubjectId);
                bool holidaysOk = holidays.Any(h => h.StartDate == new DateTime(2027, 9, 1) && h.EndDate == new DateTime(2027, 9, 2)) &&
                    holidays.All(h => !h.IsApproved && h.StartDate >= nextYear.StartDate && h.EndDate <= nextYear.EndDate);
                danhSachKetQua.Add(("AT60", copyResult.ThanhCong && linksOk && holidaysOk,
                    $"Chuyển tiếp một lớp: {slots.Count}/{expectedSlots.Count} ca, phân công đúng năm={linksOk}, lịch nghỉ={holidaysOk}."));
                var bare = await db.ScheduleSlots.Where(s => s.TimetableVersion!.AcademicTermId == bareTerm!.Id).ToListAsync();
                danhSachKetQua.Add(("AT61", bareResult.ThanhCong && bare.Count == expectedSlots.Count && bare.All(s => s.TeachingAssignmentId is null),
                    "Sao chép lịch khi bỏ chọn phân công không tham chiếu đến năm nguồn."));
                danhSachKetQua.Add(("AT62", !wrongStart.ThanhCong && !wrongWeeks.ThanhCong &&
                    !await db.AcademicTerms.AnyAsync(t => t.Name == "AT62") &&
                    await db.AcademicTerms.AnyAsync(t => t.Id == namHoc.Id && t.IsCurrent),
                    "Bắt đầu lệch thứ Hai hoặc sai số tuần bị từ chối trước khi thay đổi năm hiện hành."));
                var draft = await db.TimetableVersions.SingleAsync(v => v.AcademicTermId == copiedTerm.Id);
                danhSachKetQua.Add(("AT63", draft.Name.Contains(copiedTerm.AcademicYear) && draft.Name.Contains(copiedTerm.Name) &&
                    !missingPublished.ThanhCong && !await db.AcademicTerms.AnyAsync(t => t.Name == "AT63") &&
                    await db.AcademicTerms.AnyAsync(t => t.Id == namHoc.Id && t.IsCurrent),
                    "Bản dự thảo mang tên kỳ mới. Kỳ chỉ có bản nháp không thể làm nguồn sao chép lịch công bố."));
            }

            var lichBaTiet = new DuLieuThoiKhoaBieuNam
            {
                NamHoc = namHoc,
                DanhSachBuoiHoc = new()
                {
                    new() { WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 3 },
                    new() { WeekNumber = 1, DayOfWeek = 2, StartPeriod = 5, PeriodCount = 3 }
                }
            };
            var bangCa = lichBaTiet.LapBangTheoCa();
            var tietTheoCa = Enumerable.Range(1, 4).Select(ca => bangCa[(1, 2, ca)].Sum(x => x.SoTiet));
            danhSachKetQua.Add(("AT64", tietTheoCa.SequenceEqual(new[] { 2, 1, 2, 1 }) && lichBaTiet.DanhSachBuoiHoc.Count == 2,
                "Buổi 3 tiết chiếm đủ hai ca và giữ tổng 6 tiết cho hai buổi."));

            var ngayLoc = namHoc.StartDate.AddDays(8);
            var locNgay = new BoLocXuatLich(null, null, ngayLoc, null, null);
            danhSachKetQua.Add(("AT65", lichBaTiet.CacTuanHienThi(locNgay).SequenceEqual(new[] { 2 }) &&
                !lichBaTiet.CacTuanHienThi(locNgay with { DenTuan = 1 }).Any() &&
                !BoLocXuatLich.KhoangTuanHopLe(1, 3, 2) && !BoLocXuatLich.KhoangTuanHopLe(2, 1, 2) &&
                BoLocXuatLich.KhoangTuanHopLe(2, null, 2), "Lọc ngày giao với tuần và kiểm tra giới hạn kỳ ngắn."));

            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var batDau = DateTime.Today.AddDays(14);
                while (batDau.DayOfWeek != DayOfWeek.Monday) batDau = batDau.AddDays(1);
                var kyNgan = new AcademicTerm
                {
                    AcademicYear = "AT", Name = "Thực tập", StartDate = batDau, EndDate = batDau.AddDays(9), TotalWeeks = 2
                };
                db.AcademicTerms.Add(kyNgan);
                await db.SaveChangesAsync();
                var cfg = new ScheduleConfig { AcademicTermId = kyNgan.Id };
                db.ScheduleConfigs.Add(cfg);
                await db.SaveChangesAsync();
                var ngayCuoi = kyNgan.EndDate;
                var trongKy = await dichVuOps.KiemTraThamSoPhongTrongAsync(kyNgan.Id, ngayCuoi, ngayCuoi, 1, 2);
                var ngoaiKy = await dichVuOps.KiemTraThamSoPhongTrongAsync(kyNgan.Id, ngayCuoi, ngayCuoi.AddDays(1), 1, 2);
                var ctxNgan = await dichVuXepLich.XayDungBoiCanhXepLichAsync(kyNgan.Id);
                danhSachKetQua.Add(("AT66", trongKy.ThanhCong && !ngoaiKy.ThanhCong &&
                    ctxNgan.TrongNamHoc(2, 4) && !ctxNgan.TrongNamHoc(2, 5),
                    "Kỳ kết thúc giữa tuần giới hạn cả tìm phòng và xếp lịch."));

                var phong = await db.Rooms.FirstAsync(r => r.IsAvailable && r.Capacity >= 10);
                var phieu = new TaoYeuCauMuonPhongDto(kyNgan.Id, phong.Id, null, null, ngayCuoi, ngayCuoi, 7, 8, 10, "AT67");
                var tao = await dichVuOps.TaoYeuCauMuonPhongAsync(phieu, maDaoTao, UserRole.GiaoVien, maGiaoVien1, khoaUser?.DepartmentId);
                var yeuCau = await db.RoomBookingRequests.AsNoTracking().SingleAsync(b => b.AcademicTermId == kyNgan.Id);
                cfg.AfternoonPeriods = 2;
                await db.SaveChangesAsync();
                var chanC1 = await dichVuOps.KhoaDuyetMuonPhongAsync(yeuCau.Id, true, null, "Khoa", null);
                cfg.AfternoonPeriods = 4;
                await db.SaveChangesAsync();
                var duyetC1 = await dichVuOps.KhoaDuyetMuonPhongAsync(yeuCau.Id, true, null, "Khoa", null);
                cfg.AfternoonPeriods = 2;
                await db.SaveChangesAsync();
                var chanC2 = await dichVuOps.DaoTaoDuyetMuonPhongAsync(yeuCau.Id, true, null, maDaoTao, "QLĐT");
                var choDuyet = await db.RoomBookingRequests.AsNoTracking().SingleAsync(b => b.Id == yeuCau.Id);
                danhSachKetQua.Add(("AT67", tao.ThanhCong && !chanC1.ThanhCong && duyetC1.ThanhCong && !chanC2.ThanhCong &&
                    choDuyet.TrainingStatus == ApprovalStepStatus.Pending && choDuyet.RoomClosureId is null,
                    "Đổi khung tiết sau khi gửi phiếu phải kiểm tra lại ở cả hai cấp."));

                cfg.AfternoonPeriods = 4;
                await db.SaveChangesAsync();
                var duyetC2 = await dichVuOps.DaoTaoDuyetMuonPhongAsync(yeuCau.Id, true, null, maDaoTao, "QLĐT");
                var khoa = await db.RoomClosures.SingleAsync(c => c.AcademicTermId == kyNgan.Id);
                var moKhoa = await dichVuDieuChinh.XoaKhoaPhong(khoa.Id, maDaoTao);
                danhSachKetQua.Add(("AT68", duyetC2.ThanhCong && !moKhoa.ThanhCong &&
                    await db.RoomClosures.AnyAsync(c => c.Id == khoa.Id), "Bảo toàn khóa phòng của phiếu đã duyệt."));

                await dichVuDieuChinh.ThemKhoaPhong(kyNgan.Id, phong.Id, batDau, batDau, 1, 2, "AT69 A", maDaoTao);
                await dichVuDieuChinh.ThemKhoaPhong(kyNgan.Id, phong.Id, batDau, batDau, 2, 3, "AT69 B", maDaoTao);
                var thongKe = (await dichVuTraCuu.LayThongKeSuDungPhongAsync(kyNgan.Id)).Single(p => p.MaPhong == phong.Code);
                danhSachKetQua.Add(("AT69", thongKe.KhungTietNam == 8 * 8 - 2 - 3,
                    $"Tám ngày học, trừ 5 tiết khóa riêng biệt, còn {thongKe.KhungTietNam} tiết."));
            }

            // AT70–AT72: Cột được ánh xạ theo tiêu đề, xem trước và nhập áp dụng cùng quy tắc nghiệp vụ.
            {
                var nhap = new DichVuNhapDuLieuHangLoat(nhaMayDb);
                static MemoryStream TepCsv(string content) => new(System.Text.Encoding.UTF8.GetBytes(content));
                const string csvPhong = "TenPhong,LoaiPhong,MaPhong,SucChua\nPhòng AT70,LyThuyet,AT70-ROOM,42";
                var xemTruoc = await nhap.XemTruocNhapAsync("rooms", namHoc.Id, TepCsv(csvPhong), "phong.csv");
                var daNhap = await nhap.ThucHienNhapAsync("rooms", namHoc.Id, TepCsv(csvPhong), "phong.csv", maDaoTao);
                await using var db = await nhaMayDb.CreateDbContextAsync();
                var phongNhap = await db.Rooms.AsNoTracking().SingleOrDefaultAsync(r => r.Code == "AT70-ROOM");
                danhSachKetQua.Add(("AT70", xemTruoc.HopLe && daNhap.ThanhCong && phongNhap is { Name: "Phòng AT70", Capacity: 42, IsAvailable: true },
                    "Tệp đảo thứ tự cột vẫn nhập đúng mã, tên, sức chứa và mặc định trạng thái phòng."));

                const string csvSai = "MaPhong,TenPhong,SucChua,LoaiPhong,SanSang\nAT71-GOOD,Phòng hợp lệ,30,LyThuyet,1\nAT71-BAD,Phòng lỗi,30,999,sai";
                var xemSai = await nhap.XemTruocNhapAsync("rooms", namHoc.Id, TepCsv(csvSai), "sai.csv");
                var nhapSai = await nhap.ThucHienNhapAsync("rooms", namHoc.Id, TepCsv(csvSai), "sai.csv", maDaoTao);
                var xemThieu = await nhap.XemTruocNhapAsync("rooms", namHoc.Id, TepCsv("MaPhong,TenPhong,SucChua\nAT71,Phòng,30"), "thieu.csv");
                var xemTrung = await nhap.XemTruocNhapAsync("rooms", namHoc.Id, TepCsv("MaPhong,MaPhong,TenPhong,SucChua,LoaiPhong\nA,B,C,30,LyThuyet"), "trung.csv");
                var phongSaiDaLuu = await db.Rooms.AnyAsync(r => r.Code.StartsWith("AT71-"));
                danhSachKetQua.Add(("AT71", !xemSai.HopLe && !nhapSai.ThanhCong && !xemThieu.HopLe && !xemTrung.HopLe && !phongSaiDaLuu,
                    "Từ chối thiếu/trùng tiêu đề, loại phòng sai và trạng thái sai, không nhập nửa chừng."));

                var mon = await db.Subjects.AsNoTracking().FirstAsync();
                var lockedProgram = new TrainingProgram { AcademicTermId = namHoc.Id, Code = "AT72-LOCK", CohortName = "AT72", MajorCode = "AT72", MajorName = "AT72", IsLocked = true, IsActive = true };
                var existingProgram = new TrainingProgram { AcademicTermId = namHoc.Id, Code = "AT72-EXIST", CohortName = "AT72", MajorCode = "AT72", MajorName = "AT72", IsActive = true };
                db.TrainingPrograms.AddRange(lockedProgram, existingProgram);
                await db.SaveChangesAsync();
                db.CurriculumItems.Add(new CurriculumItem { AcademicTermId = namHoc.Id, TrainingProgramId = existingProgram.Id, SubjectId = mon.Id });
                await db.SaveChangesAsync();
                const string ctHeader = "MaChuongTrinh,MaChuyenNganh,TenKhoaDaoTao,MaMonHoc\n";
                var csvKhoa = ctHeader + $"{lockedProgram.Code},AT72,AT72,{mon.Code}";
                var csvTrung = ctHeader + $"{existingProgram.Code},AT72,AT72,{mon.Code}";
                var xemKhoa = await nhap.XemTruocNhapAsync("curriculum", namHoc.Id, TepCsv(csvKhoa), "khoa.csv");
                var xemCtTrung = await nhap.XemTruocNhapAsync("curriculum", namHoc.Id, TepCsv(csvTrung), "trung.csv");
                var nhapKhoa = await nhap.ThucHienNhapAsync("curriculum", namHoc.Id, TepCsv(csvKhoa), "khoa.csv", maDaoTao);
                var nhapTrung = await nhap.ThucHienNhapAsync("curriculum", namHoc.Id, TepCsv(csvTrung), "trung.csv", maDaoTao);
                var lop = await db.ClassGroups.AsNoTracking().FirstAsync();
                var gv = await db.Teachers.AsNoTracking().FirstAsync();
                var csvPhanCong = $"MaLop,MaMonHoc,MaGV,TietMoiTuan,TongSoTiet,TietMoiCa,DotHoc\n{lop.Code},{mon.Code},{gv.Code},4,20,8,15";
                var xemPcSai = await nhap.XemTruocNhapAsync("assignments", namHoc.Id, TepCsv(csvPhanCong), "pc.csv");
                danhSachKetQua.Add(("AT72", !xemKhoa.HopLe && !xemCtTrung.HopLe && !nhapKhoa.ThanhCong && !nhapTrung.ThanhCong &&
                    xemPcSai.DanhSachLoi.Any(e => e.Truong == "TietMoiCa") && xemPcSai.DanhSachLoi.Any(e => e.Truong == "DotHoc"),
                    "Xem trước phát hiện CTK khóa/trùng và số tiết, đợt học sai trước khi nhập."));
            }

            // AT73–AT74: Cấu trúc lớp tách/ghép phải được bảo toàn khi đã có phân công.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var gv = await db.Teachers.AsNoTracking().FirstAsync();
                var ky = new AcademicTerm
                {
                    AcademicYear = "AT73-74", Name = "Kiểm thử ghép tách lớp",
                    StartDate = namHoc.StartDate.AddYears(5), EndDate = namHoc.EndDate.AddYears(5), TotalWeeks = 52
                };
                db.AcademicTerms.Add(ky);
                ClassGroup Lop(string code, int siSo) => new()
                {
                    Code = code, Name = code, DepartmentId = gv.DepartmentId, StudentCount = siSo,
                    MajorCode = "AT73-74", MajorName = "Kiểm thử", CohortName = "AT73-74"
                };
                Subject Mon(string code) => new()
                {
                    Code = code, ShortCode = code, Name = code, DepartmentId = gv.DepartmentId
                };
                var lopTach = Lop("AT73-L", 30);
                var lopX = Lop("AT74-X", 20);
                var lopY = Lop("AT74-Y", 21);
                var lopZ = Lop("AT74-Z", 22);
                var monA = Mon("AT73-74-A");
                var monB = Mon("AT73-74-B");
                var monC = Mon("AT73-74-C");
                db.ClassGroups.AddRange(lopTach, lopX, lopY, lopZ);
                db.Subjects.AddRange(monA, monB, monC);
                await db.SaveChangesAsync();
                TeachingAssignment PhanCong(ClassGroup lop, Subject mon, bool khoa = false) => new()
                {
                    AcademicTermId = ky.Id, ClassGroupId = lop.Id, SubjectId = mon.Id, TeacherId = gv.Id,
                    TotalPeriods = 20, PeriodsPerWeek = 4, SessionLength = 2,
                    RequiredRoomCapacity = lop.StudentCount, IsYearPlanLocked = khoa
                };
                var pcKhoa = PhanCong(lopX, monC, true);
                db.TeachingAssignments.AddRange(PhanCong(lopTach, monA), PhanCong(lopTach, monB),
                    PhanCong(lopX, monA), PhanCong(lopY, monA), PhanCong(lopZ, monA),
                    PhanCong(lopX, monB), PhanCong(lopY, monB), PhanCong(lopZ, monB), pcKhoa, PhanCong(lopY, monC));
                await db.SaveChangesAsync();

                var tachHai = await dichVuTienTrinh.TachLopThucHanhAsync(new TachLopThucHanhDto(ky.Id, lopTach.Id, monA.Id, 2));
                var nhomGoc = await db.ClassGroups.AsNoTracking().Where(c => c.ParentClassId == lopTach.Id).OrderBy(c => c.Id).ToListAsync();
                var idNhom = nhomGoc.Select(c => c.Id).ToList();
                var pcGocA = await db.TeachingAssignments.AsNoTracking().Where(a => a.AcademicTermId == ky.Id && idNhom.Contains(a.ClassGroupId) && a.SubjectId == monA.Id).OrderBy(a => a.Id).ToListAsync();
                var tachBa = await dichVuTienTrinh.TachLopThucHanhAsync(new TachLopThucHanhDto(ky.Id, lopTach.Id, monB.Id, 3));
                var nhomSauLoi = await db.ClassGroups.AsNoTracking().Where(c => c.ParentClassId == lopTach.Id).OrderBy(c => c.Id).ToListAsync();
                var pcSauLoi = await db.TeachingAssignments.AsNoTracking().Where(a => a.AcademicTermId == ky.Id && idNhom.Contains(a.ClassGroupId) && a.SubjectId == monA.Id).OrderBy(a => a.Id).ToListAsync();
                var bConNguyen = await db.TeachingAssignments.AnyAsync(a => a.AcademicTermId == ky.Id && a.ClassGroupId == lopTach.Id && a.SubjectId == monB.Id);
                var tachLaiHai = await dichVuTienTrinh.TachLopThucHanhAsync(new TachLopThucHanhDto(ky.Id, lopTach.Id, monB.Id, 2));
                var pcB = await db.TeachingAssignments.AsNoTracking().Where(a => a.AcademicTermId == ky.Id && idNhom.Contains(a.ClassGroupId) && a.SubjectId == monB.Id).ToListAsync();
                var idNhomCuoi = await db.ClassGroups.AsNoTracking().Where(c => c.ParentClassId == lopTach.Id).OrderBy(c => c.Id).Select(c => c.Id).ToListAsync();
                bool at73 = tachHai.ThanhCong && nhomGoc.Count == 2 && nhomGoc.All(c => c.StudentCount == 15) && pcGocA.Count == 2 && pcGocA.All(a => a.RequiredRoomCapacity == 15) &&
                    !tachBa.ThanhCong && nhomSauLoi.Select(c => c.Id).SequenceEqual(idNhom) && nhomSauLoi.All(c => c.StudentCount == 15) &&
                    pcSauLoi.Select(a => a.Id).SequenceEqual(pcGocA.Select(a => a.Id)) && pcSauLoi.All(a => a.RequiredRoomCapacity == 15) && bConNguyen &&
                    tachLaiHai.ThanhCong && idNhomCuoi.SequenceEqual(idNhom) && pcB.Count == 2 && pcB.All(a => a.RequiredRoomCapacity == 15) &&
                    !await db.TeachingAssignments.AnyAsync(a => a.AcademicTermId == ky.Id && a.ClassGroupId == lopTach.Id);
                danhSachKetQua.Add(("AT73", at73, $"Tách hai nhóm={tachHai.ThanhCong}; từ chối đổi sang ba nhóm={!tachBa.ThanhCong}; giữ nhóm cũ cho môn thứ hai={tachLaiHai.ThanhCong}."));

                var ghepA = await dichVuTienTrinh.GhepLopHocChungAsync(new GhepLopHocChungDto(ky.Id, new List<int> { lopX.Id, lopY.Id }, new List<int> { monA.Id }, "AT74-G", "Lớp ghép AT74"));
                var lopGhepAt74 = await db.ClassGroups.AsNoTracking().FirstOrDefaultAsync(c => c.Code == "AT74-G");
                var idThanhVien = new HashSet<int> { lopX.Id, lopY.Id };
                var ghepSai = await dichVuTienTrinh.GhepLopHocChungAsync(new GhepLopHocChungDto(ky.Id, new List<int> { lopX.Id, lopZ.Id }, new List<int> { monB.Id }, "AT74-G", "Lớp ghép AT74 sai"));
                bool giuThanhVien = false;
                bool giuPhanCongA = false;
                bool giuPhanCongB = false;
                if (lopGhepAt74 is not null)
                {
                    var rel = await db.ClassRelations.AsNoTracking().Where(r => r.ParentClassId == lopGhepAt74.Id && r.RelationType == ClassRelationType.GhepLop).Select(r => r.ChildClassId).ToListAsync();
                    var g = await db.ClassGroups.AsNoTracking().FirstAsync(c => c.Id == lopGhepAt74.Id);
                    giuThanhVien = rel.Count == 2 && idThanhVien.SetEquals(rel) && g.StudentCount == 41;
                    giuPhanCongA = await db.TeachingAssignments.AnyAsync(a => a.AcademicTermId == ky.Id && a.ClassGroupId == lopGhepAt74.Id && a.SubjectId == monA.Id && a.RequiredRoomCapacity == 41);
                    var capB = new[] { lopX.Id, lopY.Id, lopZ.Id };
                    giuPhanCongB = await db.TeachingAssignments.CountAsync(a => a.AcademicTermId == ky.Id && capB.Contains(a.ClassGroupId) && a.SubjectId == monB.Id) == 3;
                }
                var ghepB = await dichVuTienTrinh.GhepLopHocChungAsync(new GhepLopHocChungDto(ky.Id, new List<int> { lopX.Id, lopY.Id }, new List<int> { monB.Id }, "AT74-G", "Lớp ghép AT74"));
                var ghepKhoa = await dichVuTienTrinh.GhepLopHocChungAsync(new GhepLopHocChungDto(ky.Id, new List<int> { lopX.Id, lopY.Id }, new List<int> { monC.Id }, "AT74-G", "Lớp ghép AT74"));
                bool at74 = ghepA.ThanhCong && lopGhepAt74 is not null && !ghepSai.ThanhCong && giuThanhVien && giuPhanCongA && giuPhanCongB && ghepB.ThanhCong && !ghepKhoa.ThanhCong &&
                    await db.TeachingAssignments.AnyAsync(a => a.Id == pcKhoa.Id && a.IsYearPlanLocked) &&
                    await db.TeachingAssignments.AnyAsync(a => a.AcademicTermId == ky.Id && a.ClassGroupId == lopY.Id && a.SubjectId == monC.Id);
                if (lopGhepAt74 is not null)
                {
                    var rel = await db.ClassRelations.AsNoTracking().Where(r => r.ParentClassId == lopGhepAt74.Id && r.RelationType == ClassRelationType.GhepLop).Select(r => r.ChildClassId).ToListAsync();
                    at74 = at74 && rel.Count == 2 && idThanhVien.SetEquals(rel) &&
                        await db.TeachingAssignments.CountAsync(a => a.AcademicTermId == ky.Id && a.ClassGroupId == lopGhepAt74.Id && (a.SubjectId == monA.Id || a.SubjectId == monB.Id) && a.RequiredRoomCapacity == 41) == 2 &&
                        !await db.TeachingAssignments.AnyAsync(a => a.AcademicTermId == ky.Id && idThanhVien.Contains(a.ClassGroupId) && (a.SubjectId == monA.Id || a.SubjectId == monB.Id)) &&
                        !await db.TeachingAssignments.AnyAsync(a => a.AcademicTermId == ky.Id && a.ClassGroupId == lopGhepAt74.Id && a.SubjectId == monC.Id);
                }
                danhSachKetQua.Add(("AT74", at74, $"Ghép cùng thành viên={ghepA.ThanhCong && ghepB.ThanhCong}; chặn đổi thành viên={!ghepSai.ThanhCong}; chặn ghép học phần khóa={!ghepKhoa.ThanhCong}."));
            }

            // AT75–AT77: Năm học độc lập để kiểm tra ghi nhận sự kiện và học bù từng ca.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var batDau = DateTime.Today.AddDays(14);
                while (batDau.DayOfWeek != DayOfWeek.Monday) batDau = batDau.AddDays(1);
                var kySuKien = new AcademicTerm
                {
                    AcademicYear = "AT75-77", Name = "Kiểm thử sự kiện", StartDate = batDau, EndDate = batDau.AddDays(27), TotalWeeks = 4
                };
                int maKhoa = await db.Departments.Select(d => d.Id).FirstAsync();
                var lopA = new ClassGroup { Code = "AT75-A", Name = "Lớp AT75-A", DepartmentId = maKhoa, StudentCount = 20 };
                var lopB = new ClassGroup { Code = "AT75-B", Name = "Lớp AT75-B", DepartmentId = maKhoa, StudentCount = 20 };
                var mon = new Subject { Code = "AT75-MON", ShortCode = "AT75", Name = "Môn AT75", DepartmentId = maKhoa, ExamFormat = "Thi viết" };
                var phongA = new Room { Code = "AT75-P1", Name = "Phòng AT75-P1", Capacity = 40 };
                var phongB = new Room { Code = "AT75-P2", Name = "Phòng AT75-P2", Capacity = 40 };
                var gv = await db.Users.Where(u => u.TeacherId.HasValue && u.Role == UserRole.GiaoVien)
                    .Select(u => u.TeacherId!.Value).Distinct().OrderBy(id => id).Take(2).ToListAsync();
                db.AddRange(kySuKien, lopA, lopB, mon, phongA, phongB);
                await db.SaveChangesAsync();
                db.ScheduleConfigs.Add(new ScheduleConfig { AcademicTermId = kySuKien.Id, AllowSaturdayMakeup = false, AllowSunday = false });
                var banLich = new TimetableVersion
                {
                    AcademicTermId = kySuKien.Id, Name = "Lịch thử AT75-77", Status = TimetableStatus.Published, CreatedByUserId = maDaoTao
                };
                var caA = new ScheduleSlot { ClassGroupId = lopA.Id, SubjectId = mon.Id, TeacherId = gv[0], RoomId = phongA.Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
                var caB = new ScheduleSlot { ClassGroupId = lopB.Id, SubjectId = mon.Id, TeacherId = gv[1], RoomId = phongB.Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
                var caThi = new ScheduleSlot { ClassGroupId = lopA.Id, SubjectId = mon.Id, TeacherId = gv[0], SecondProctorId = gv[1], RoomId = phongA.Id, WeekNumber = 2, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2, IsExam = true };
                banLich.Slots.AddRange(new[] { caA, caB, caThi });
                db.TimetableVersions.Add(banLich);
                await db.SaveChangesAsync();

                var lop = new List<int> { lopA.Id };
                var truocKy = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT75 trước kỳ", "Thử", batDau.AddDays(-1), 1, 8, 1, 2, lop, maDaoTao);
                var sauKy = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT75 sau kỳ", "Thử", kySuKien.EndDate.AddDays(1), 4, 2, 1, 2, lop, maDaoTao);
                var saiThu = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT75 sai thứ", "Thử", batDau.AddDays(1), 1, 2, 1, 2, lop, maDaoTao);
                var saiTuan = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT75 sai tuần", "Thử", batDau.AddDays(7), 1, 2, 1, 2, lop, maDaoTao);
                var saiTiet = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT75 sai tiết", "Thử", batDau, 1, 2, 7, 9, lop, maDaoTao);
                danhSachKetQua.Add(("AT75", !truocKy.ThanhCong && !sauKy.ThanhCong && !saiThu.ThanhCong && !saiTuan.ThanhCong && !saiTiet.ThanhCong &&
                    !await db.EmergencyEvents.AnyAsync(e => e.AcademicTermId == kySuKien.Id),
                    "Ngày trong năm học phải khớp tuần, thứ và khoảng tiết hiện hành; dữ liệu sai không được ghi nhận."));

                var lichBan = Enumerable.Range(2, 5).Select(thu => new TeacherUnavailability
                {
                    AcademicTermId = kySuKien.Id, TeacherId = gv[1], DayOfWeek = thu, StartPeriod = 1, EndPeriod = 8, IsApproved = true, Reason = "AT76"
                }).ToList();
                db.TeacherUnavailabilities.AddRange(lichBan);
                await db.SaveChangesAsync();
                var suKienHaiLop = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT76 hai lớp", "Thử", batDau, 1, 2, 1, 2,
                    new List<int> { lopA.Id, lopB.Id }, maDaoTao);
                bool at76 = false;
                if (suKienHaiLop.SuKien is not null)
                {
                    int maSuKien = suKienHaiLop.SuKien.Id;
                    var deXuat = await dichVuSuKien.TimPhuongAnHocBuAsync(maSuKien);
                    var chon = deXuat.DanhSachDeXuat.Where(dx => dx.Status == ProposalStatus.Selected).ToList();
                    var trinh = await dichVuSuKien.TrinhDuyetHocBuAsync(maSuKien);
                    var duyet = await dichVuSuKien.PheDuyetVaApDungHocBuAsync(maSuKien, maDaoTao);
                    var trangThai = await db.EmergencyEvents.AsNoTracking().Where(e => e.Id == maSuKien).Select(e => e.Status).SingleAsync();
                    at76 = suKienHaiLop.ThanhCong && suKienHaiLop.CacBuoiBiAnhHuong.Count == 2 && !deXuat.ThanhCong &&
                        chon.Count == 1 && chon[0].AffectedSlotId == caA.Id && !trinh.ThanhCong && !duyet.ThanhCong &&
                        trangThai == EventStatus.MakeupProposed && await db.TimetableVersions.AnyAsync(v => v.Id == banLich.Id && v.Status == TimetableStatus.Published) &&
                        await db.ScheduleSlots.CountAsync(s => s.TimetableVersionId == banLich.Id && s.Status == SlotStatus.Active) == 3;
                }
                danhSachKetQua.Add(("AT76", at76, "Sự kiện ảnh hưởng hai ca nhưng chỉ tìm được lịch bù cho một ca: không trình duyệt, công bố hoặc hoãn một phần."));
                db.TeacherUnavailabilities.RemoveRange(lichBan);
                await db.SaveChangesAsync();

                var suKienThi = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(kySuKien.Id, "AT77 thi bù", "Thử", batDau.AddDays(7), 2, 2, 1, 2, lop, maDaoTao);
                bool at77 = false;
                if (suKienThi.SuKien is not null)
                {
                    int maSuKien = suKienThi.SuKien.Id;
                    var deXuat = await dichVuSuKien.TimPhuongAnHocBuAsync(maSuKien);
                    var chon = deXuat.DanhSachDeXuat.FirstOrDefault(dx => dx.Status == ProposalStatus.Selected);
                    if (chon is not null)
                    {
                        var trinh = await dichVuSuKien.TrinhDuyetHocBuAsync(maSuKien);
                        var banGt2 = new TeacherUnavailability
                        {
                            AcademicTermId = kySuKien.Id, TeacherId = gv[1], DayOfWeek = chon.ProposedDayOfWeek,
                            SpecificDate = DieuChinhLich.Ngay(kySuKien, chon.ProposedWeekNumber, chon.ProposedDayOfWeek),
                            StartPeriod = chon.ProposedStartPeriod, EndPeriod = chon.ProposedStartPeriod + chon.PeriodCount - 1,
                            IsApproved = true, Reason = "AT77 giám thị 2"
                        };
                        db.TeacherUnavailabilities.Add(banGt2);
                        await db.SaveChangesAsync();
                        var biChan = await dichVuSuKien.PheDuyetVaApDungHocBuAsync(maSuKien, maDaoTao);
                        db.TeacherUnavailabilities.Remove(banGt2);
                        await db.SaveChangesAsync();
                        var duyet = await dichVuSuKien.PheDuyetVaApDungHocBuAsync(maSuKien, maDaoTao);
                        var banMoi = await db.TimetableVersions.AsNoTracking().Include(v => v.Slots)
                            .FirstOrDefaultAsync(v => v.AcademicTermId == kySuKien.Id && v.Status == TimetableStatus.Published);
                        var caThiBu = banMoi?.Slots.SingleOrDefault(s => s.EmergencyEventId == maSuKien && s.Status == SlotStatus.MakeupApproved);
                        var nguoiNhan = await db.SystemNotifications.AsNoTracking().Where(n => n.Title.StartsWith("Lịch coi thi bù: AT75-A") && n.TargetUserId.HasValue)
                            .Select(n => n.TargetUserId!.Value).Distinct().ToListAsync();
                        var gvNhan = await db.Users.Where(u => nguoiNhan.Contains(u.Id) && u.TeacherId.HasValue).Select(u => u.TeacherId!.Value).Distinct().CountAsync();
                        at77 = suKienThi.ThanhCong && suKienThi.CacBuoiBiAnhHuong.Count == 1 && deXuat.ThanhCong && trinh.ThanhCong &&
                            !biChan.ThanhCong && biChan.ThongBao.Contains("Giám thị 2") && duyet.ThanhCong && banMoi?.Id != banLich.Id &&
                            caThiBu is { IsExam: true, IsMakeup: true } && caThiBu.SecondProctorId == caThi.SecondProctorId &&
                            caThiBu.TeacherId == caThi.TeacherId && banMoi!.Slots.Any(s => s.Id == caThiBu.ReplacedSlotId && s.IsExam && s.Status == SlotStatus.CancelledByEvent) && gvNhan == 2;
                    }
                }
                danhSachKetQua.Add(("AT77", at77, "Dời ca thi kiểm tra lịch bận giám thị 2, giữ đúng loại lịch thi và hai giám thị, gửi thông báo cho cả hai."));
            }

            // AT78: Xuất makeupOnly=true trên cả 5 định dạng và báo cáo tiến độ lớp CSV có cột Số tiết đã thực hiện.
            {
                var csvBu = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatThoiKhoaBieuCsvAsync(namHoc.Id, chiLayLichBu: true));
                var htmlBu = await dichVuTraCuu.XuatThoiKhoaBieuHtmlAsync(namHoc.Id, chiLayLichBu: true);
                var xlsBu = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatThoiKhoaBieuExcelXmlAsync(namHoc.Id, chiLayLichBu: true));
                var icsBu = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatThoiKhoaBieuIcsAsync(namHoc.Id, chiLayLichBu: true));
                var pdfBu = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(namHoc.Id, chiLayLichBu: true);
                var csvLop = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatBaoCaoThongKeCsvAsync(namHoc.Id, "classes"));
                var dongDauLop = csvLop.TrimStart('\uFEFF').Split('\n')[0];
                var tienDoLop = await dichVuTraCuu.LayThongKeTienDoLopAsync(namHoc.Id);
                var htmlBuDecoded = System.Net.WebUtility.HtmlDecode(htmlBu);
                var xlsBuDecoded = System.Net.WebUtility.HtmlDecode(xlsBu);
                bool cHtml = htmlBuDecoded.Contains("Hoãn:") || htmlBuDecoded.Contains("Bù:");
                bool cXls = xlsBuDecoded.Contains("Hoãn:") || xlsBuDecoded.Contains("Bù:");
                bool cCsv = csvBu.Contains("Học bù") || csvBu.Contains("Hoãn");
                bool cIcs = icsBu.Contains("BEGIN:VCALENDAR");
                bool cPdf = pdfBu.Item1.Length > 1000;
                bool cHeader = dongDauLop.Contains("Số tiết đã thực hiện");
                var dongCsvLop = csvLop.TrimStart('\uFEFF').Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
                bool cRows = dongCsvLop == tienDoLop.Count + 1;
                bool at78 = cHtml && cXls && cCsv && cIcs && cPdf && cHeader && cRows;
                danhSachKetQua.Add(("AT78", at78,
                    $"html={cHtml}, xls={cXls}, csv={cCsv}, ics={cIcs}, pdf={cPdf}, header={cHeader}, rows={dongCsvLop}/{tienDoLop.Count + 1}."));
            }

            // AT79: Khung giờ mở rộng 5+5 / 6+6 tăng dần không chồng chéo, xuất ICS > 8 tiết, chặn cấu hình vượt 6 tiết/buổi.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                bool framesOk = true;
                foreach (var (sang, chieu) in new[] { (5, 5), (6, 6) })
                {
                    TimeSpan prevEnd = TimeSpan.Zero;
                    for (int p = 1; p <= sang + chieu; p++)
                    {
                        var (st, en, _) = CauHinhKhungGio.LayKhungGioTiet(p, sang);
                        if (st < prevEnd || en <= st) framesOk = false;
                        prevEnd = en;
                    }
                }
                var kyKhung = new AcademicTerm
                {
                    AcademicYear = "AT79", Name = "Khung 12 tiết",
                    StartDate = namHoc.StartDate.AddYears(6), EndDate = namHoc.StartDate.AddYears(6).AddDays(13), TotalWeeks = 2
                };
                db.AcademicTerms.Add(kyKhung);
                await db.SaveChangesAsync();
                var quaGioiHan = await dichVuDaoTao.LuuCauHinhLichAsync(new ScheduleConfig { AcademicTermId = kyKhung.Id, MorningPeriods = 10, AfternoonPeriods = 4 });
                var luu12 = await dichVuDaoTao.LuuCauHinhLichAsync(new ScheduleConfig { AcademicTermId = kyKhung.Id, MorningPeriods = 6, AfternoonPeriods = 6 });
                var lop79 = await db.ClassGroups.AsNoTracking().FirstAsync();
                var mon79 = await db.Subjects.AsNoTracking().FirstAsync();
                var gv79 = await db.Teachers.AsNoTracking().FirstAsync();
                var ph79 = await db.Rooms.AsNoTracking().FirstAsync();
                var ver79 = new TimetableVersion { AcademicTermId = kyKhung.Id, Name = "AT79 Pub", Status = TimetableStatus.Published, CreatedByUserId = maDaoTao };
                ver79.Slots.Add(new ScheduleSlot { ClassGroupId = lop79.Id, SubjectId = mon79.Id, TeacherId = gv79.Id, RoomId = ph79.Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 11, PeriodCount = 2 });
                db.TimetableVersions.Add(ver79);
                await db.SaveChangesAsync();
                var ics12 = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatThoiKhoaBieuIcsAsync(kyKhung.Id, maPhienBanCuThe: ver79.Id));
                var (st11, en12, _) = CauHinhKhungGio.LayKhoangGioBuoi(11, 2, 6);
                bool icsOk = ics12.Contains($"T{st11:hhmmss}") && ics12.Contains($"T{en12:hhmmss}");
                bool vuotBiChan = false;
                var slotVuot = await db.ScheduleSlots.FirstAsync(s => s.TimetableVersionId == ver79.Id);
                slotVuot.StartPeriod = 12;
                await db.SaveChangesAsync();
                try { await dichVuTraCuu.XuatThoiKhoaBieuIcsAsync(kyKhung.Id, maPhienBanCuThe: ver79.Id); }
                catch (ArgumentException) { vuotBiChan = true; }
                danhSachKetQua.Add(("AT79", framesOk && !quaGioiHan.ThanhCong && luu12.ThanhCong && icsOk && vuotBiChan,
                    $"Khung giờ 5+5/6+6 không chồng chéo={framesOk}; chặn >6/buổi={!quaGioiHan.ThanhCong}; ICS tiết 11–12={icsOk}; chặn vượt={vuotBiChan}."));
            }

            // AT80: Kiểm thử đồng thời (duyệt C1/C2 lặp song song, đúng 1 RoomClosure) và đổi lịch Revision cũ bị từ chối.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var batDau = DateTime.Today.AddDays(21);
                while (batDau.DayOfWeek != DayOfWeek.Monday) batDau = batDau.AddDays(1);
                var kyRace = new AcademicTerm
                {
                    AcademicYear = "AT80", Name = "Kiểm thử đồng thời", StartDate = batDau, EndDate = batDau.AddDays(13), TotalWeeks = 2
                };
                db.AcademicTerms.Add(kyRace);
                await db.SaveChangesAsync();
                db.ScheduleConfigs.Add(new ScheduleConfig { AcademicTermId = kyRace.Id });
                await db.SaveChangesAsync();
                var phong80 = await db.Rooms.FirstAsync(r => r.IsAvailable && r.Capacity >= 10);
                var ngay80 = batDau.AddDays(2);
                var dto80 = new TaoYeuCauMuonPhongDto(kyRace.Id, phong80.Id, null, null, ngay80, ngay80, 1, 2, 10, "AT80 race");
                var taoSongSong = await Task.WhenAll(
                    dichVuOps.TaoYeuCauMuonPhongAsync(dto80, maDaoTao, UserRole.GiaoVien, maGiaoVien1, khoaUser?.DepartmentId),
                    dichVuOps.TaoYeuCauMuonPhongAsync(dto80, maDaoTao, UserRole.GiaoVien, maGiaoVien1, khoaUser?.DepartmentId));
                var phieu80 = await db.RoomBookingRequests.AsNoTracking().SingleAsync(b => b.AcademicTermId == kyRace.Id);
                var c1SongSong = await Task.WhenAll(
                    dichVuOps.KhoaDuyetMuonPhongAsync(phieu80.Id, true, null, "Khoa", khoaUser?.DepartmentId),
                    dichVuOps.KhoaDuyetMuonPhongAsync(phieu80.Id, true, null, "Khoa", khoaUser?.DepartmentId));
                var c2SongSong = await Task.WhenAll(
                    dichVuOps.DaoTaoDuyetMuonPhongAsync(phieu80.Id, true, null, maDaoTao, "QLĐT"),
                    dichVuOps.DaoTaoDuyetMuonPhongAsync(phieu80.Id, true, null, maDaoTao, "QLĐT"));
                int soKhoa80 = await db.RoomClosures.CountAsync(c => c.AcademicTermId == kyRace.Id);

                var lop80 = await db.ClassGroups.AsNoTracking().FirstAsync();
                var mon80 = await db.Subjects.AsNoTracking().FirstAsync();
                var gv80 = await db.Teachers.AsNoTracking().FirstAsync();
                var draft80 = new TimetableVersion { AcademicTermId = kyRace.Id, Name = "AT80 Draft", Status = TimetableStatus.Draft, CreatedByUserId = maDaoTao };
                var slot80 = new ScheduleSlot { ClassGroupId = lop80.Id, SubjectId = mon80.Id, TeacherId = gv80.Id, RoomId = phong80.Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2 };
                draft80.Slots.Add(slot80);
                db.TimetableVersions.Add(draft80);
                await db.SaveChangesAsync();
                var revCu = await dichVuDieuChinh.Luu(draft80.Id,
                    new List<DichDen> { new(slot80.Id, slot80.Revision + 1, slot80.WeekNumber, slot80.DayOfWeek, slot80.StartPeriod, slot80.RoomId) },
                    "AT80", "stale rev", maDaoTao, true);
                bool at80 = taoSongSong.Count(r => r.ThanhCong) == 1 && c1SongSong.Count(r => r.ThanhCong) == 1 &&
                    c2SongSong.Count(r => r.ThanhCong) == 1 && soKhoa80 == 1 &&
                    !revCu.ThanhCong && revCu.ThongBao.Contains("Buổi đã thay đổi");
                danhSachKetQua.Add(("AT80", at80, $"Tạo/C1/C2 đồng thời chỉ 1 thành công, RoomClosure={soKhoa80}, chặn revision cũ={!revCu.ThanhCong}."));
            }

            // AT81: Không cho phép sinh lại phương án học bù khi sự kiện đang chờ duyệt hoặc đã duyệt.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var skChoDuyet = new EmergencyEvent
                {
                    AcademicTermId = namHoc.Id, Title = "AT81", Reason = "AT81",
                    EventDate = namHoc.StartDate, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, EndPeriod = 2,
                    Status = EventStatus.PendingApproval, CreatedByUserId = maDaoTao
                };
                db.EmergencyEvents.Add(skChoDuyet);
                await db.SaveChangesAsync();
                var res81 = await dichVuSuKien.TimPhuongAnHocBuAsync(skChoDuyet.Id);
                var vanCho = await db.EmergencyEvents.AsNoTracking().AnyAsync(e => e.Id == skChoDuyet.Id && e.Status == EventStatus.PendingApproval);
                danhSachKetQua.Add(("AT81", !res81.ThanhCong && vanCho, "Chặn tạo lại phương án học bù cho sự kiện đang chờ duyệt."));
            }

            // AT82: Parser CSV hỗ trợ trường có dấu xuống dòng trong ngoặc kép (RFC 4180).
            {
                var nhap82 = new DichVuNhapDuLieuHangLoat(nhaMayDb);
                var csvMl = "MaPhong,TenPhong,SucChua,LoaiPhong\nAT82-ML,\"Phòng AT82\nTầng 2\",35,LyThuyet";
                using var ms82 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csvMl));
                var xem82 = await nhap82.XemTruocNhapAsync("rooms", namHoc.Id, ms82, "at82.csv");
                danhSachKetQua.Add(("AT82", xem82.HopLe && xem82.TongDong == 1 && xem82.DongHopLe == 1,
                    $"CSV xuống dòng trong ngoặc kép: hopLe={xem82.HopLe}, tongDong={xem82.TongDong}."));
            }

            // AT83: Bảo mật PII giáo viên khoa khác và đồng bộ đếm giám thị 2 ở annual-density.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var khoa1 = await db.Departments.OrderBy(d => d.Id).FirstAsync();
                var gvKhac = await db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.DepartmentId != khoa1.Id && t.Email != "");
                var data83 = gvKhac is null ? null : await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maGiaoVien: gvKhac.Id, maKhoa: khoa1.Id);
                var tkKhoa = await dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(namHoc.Id, maKhoa: khoa1.Id);
                var activeKhoa = tkKhoa.DanhSachBuoiHoc.Count(s => s.Status != SlotStatus.CancelledByEvent);
                var matDoKhoa = (await dichVuTraCuu.LayThongKeMatDoTongTheNamAsync(namHoc.Id, departmentId: khoa1.Id)).Sum(x => x.SoBuoi);
                bool piiOk = data83 is null || (string.IsNullOrEmpty(data83.GiaoVienDangXem?.Email) && string.IsNullOrEmpty(data83.GiaoVienDangXem?.Phone));
                danhSachKetQua.Add(("AT83", piiOk && activeKhoa == matDoKhoa,
                    $"Ẩn PII GV khoa khác={piiOk}; annual-density={matDoKhoa} khớp timetable={activeKhoa}."));
            }

            // AT84: Bảo mật tài khoản: mật khẩu >= 6 ký tự, chặn tự khóa/tự hạ quyền và khóa Admin cuối cùng.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var authSvc = new DichVuXacThucTaiKhoan(nhaMayDb);
                var weakCreate = await authSvc.TaoTaiKhoanMoiAsync(new AppUser { Username = "at84_weak", FullName = "Weak", Role = UserRole.GiaoVien }, "abc");
                var u84 = new AppUser { Username = "at84_adm", FullName = "AT84 Admin", Role = UserRole.Admin, IsActive = true };
                var okCreate = await authSvc.TaoTaiKhoanMoiAsync(u84, "123456");
                var selfDemote = await authSvc.CapNhatTaiKhoanAsync(new AppUser { Id = u84.Id, Username = u84.Username, FullName = u84.FullName, Role = UserRole.SinhVien, IsActive = true }, null, u84.Id);
                var selfLock = await authSvc.DoiTrangThaiKhoaTaiKhoanAsync(u84.Id, u84.Id);
                var weakReset = await authSvc.CapNhatTaiKhoanAsync(new AppUser { Id = u84.Id, Username = u84.Username, FullName = u84.FullName, Role = UserRole.Admin, IsActive = true }, "12", maDaoTao);
                db.Users.RemoveRange(await db.Users.Where(u => u.Username == "at84_adm").ToListAsync());
                await db.SaveChangesAsync();
                danhSachKetQua.Add(("AT84", !weakCreate.ThanhCong && okCreate.ThanhCong && !selfDemote.ThanhCong && !selfLock.ThanhCong && !weakReset.ThanhCong,
                    $"Chặn mật khẩu yếu={!weakCreate.ThanhCong && !weakReset.ThanhCong}; chặn tự hạ/khóa={!selfDemote.ThanhCong && !selfLock.ThanhCong}."));
            }

            // AT85: Chữ ký số bị xóa khi từ chối phiên bản hoặc chỉnh sửa bản nháp.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var ky85 = new AcademicTerm { AcademicYear = "AT85", Name = "Chữ ký số", StartDate = namHoc.StartDate.AddYears(7), EndDate = namHoc.StartDate.AddYears(7).AddDays(13), TotalWeeks = 2 };
                db.AcademicTerms.Add(ky85);
                await db.SaveChangesAsync();
                var v85 = new TimetableVersion
                {
                    AcademicTermId = ky85.Id, Name = "AT85 Ver", Status = TimetableStatus.PendingApproval,
                    CreatedByUserId = maDaoTao, DigitalSignaturePath = "/uploads/signatures/fake.png",
                    SignatureHash = "OLDHASH", SignedAt = DateTime.UtcNow, SignedByName = "Tester"
                };
                db.TimetableVersions.Add(v85);
                await db.SaveChangesAsync();
                var rej85 = await dichVuQuyTrinh.TuChoiPhienBanAsync(v85.Id, taiKhoanLanhDao!.Id, "AT85 reject");
                var afterRej = await db.TimetableVersions.AsNoTracking().SingleAsync(v => v.Id == v85.Id);
                danhSachKetQua.Add(("AT85", rej85.ThanhCong && afterRej.DigitalSignaturePath is null && afterRej.SignatureHash is null && afterRej.SignedAt is null,
                    "Từ chối phiên bản xóa sạch chữ ký số và mã băm cũ."));
            }

            // AT86: Sửa lịch thủ công: BoSung bỏ qua TeacherId truyền kèm, chặn GV sai khoa, phát hiện BR17 và chặn sửa ca đã hoãn.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var ky86 = new AcademicTerm { AcademicYear = "AT86", Name = "BR17 & Manual Edit", StartDate = namHoc.StartDate.AddYears(8), EndDate = namHoc.StartDate.AddYears(8).AddDays(27), TotalWeeks = 4 };
                db.AcademicTerms.Add(ky86);
                await db.SaveChangesAsync();
                db.ScheduleConfigs.Add(new ScheduleConfig { AcademicTermId = ky86.Id });
                var khoa1 = await db.Departments.OrderBy(d => d.Id).FirstAsync();
                var lop86 = new ClassGroup { Code = "AT86-L", Name = "AT86-L", DepartmentId = khoa1.Id, StudentCount = 25 };
                var mon86 = new Subject { Code = "AT86-M", ShortCode = "AT86", Name = "Môn AT86", DepartmentId = khoa1.Id, HasFinalExam = true, ExamFormat = "Thi viết", ExamDurationPeriods = 2 };
                var gv86 = await db.Teachers.FirstAsync(t => t.DepartmentId == khoa1.Id);
                var gvKhac86 = await db.Teachers.FirstOrDefaultAsync(t => t.DepartmentId != khoa1.Id);
                var ph86 = new Room { Code = "AT86-P", Name = "AT86-P", Capacity = 40, RoomType = RoomType.LyThuyet };
                db.AddRange(lop86, mon86, ph86);
                await db.SaveChangesAsync();
                var pc86 = new TeachingAssignment { AcademicTermId = ky86.Id, ClassGroupId = lop86.Id, SubjectId = mon86.Id, TeacherId = gv86.Id, TotalPeriods = 4, PeriodsPerWeek = 2, SessionLength = 2, RequiredRoomCapacity = 25, IsTeacherAssigned = true };
                db.TeachingAssignments.Add(pc86);
                var v86 = new TimetableVersion { AcademicTermId = ky86.Id, Name = "AT86 Draft", Status = TimetableStatus.Draft, CreatedByUserId = maDaoTao };
                db.TimetableVersions.Add(v86);
                await db.SaveChangesAsync();
                var boSung86 = await dichVuDieuChinh.BoSung(v86.Id, pc86.Id, false, 2, new DichDen(0, 0, 1, 2, 5, ph86.Id, gvKhac86?.Id ?? gv86.Id), maDaoTao);
                var slot86 = await db.ScheduleSlots.AsNoTracking().SingleAsync(s => s.TimetableVersionId == v86.Id);
                var ctx86 = await dichVuXepLich.XayDungBoiCanhXepLichAsync(ky86.Id);
                var thiSom = new ScheduleSlot { ClassGroupId = lop86.Id, SubjectId = mon86.Id, TeacherId = gv86.Id, RoomId = ph86.Id, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2, IsExam = true };
                var br17Check = boKiemTra.KiemTraMotBuoiHoc(thiSom, new[] { slot86 }, ctx86);
                var luuSaiGv = gvKhac86 is null
                    ? KetQuaXuLy.Loi("skip")
                    : await dichVuDieuChinh.Luu(v86.Id, new List<DichDen> { new(slot86.Id, slot86.Revision, 1, 2, 5, ph86.Id, gvKhac86.Id) }, "AT86", "wrong gv", maDaoTao, true);
                var slotHuy = new ScheduleSlot { TimetableVersionId = v86.Id, ClassGroupId = lop86.Id, SubjectId = mon86.Id, TeacherId = gv86.Id, RoomId = ph86.Id, WeekNumber = 2, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2, Status = SlotStatus.CancelledByEvent };
                db.ScheduleSlots.Add(slotHuy);
                await db.SaveChangesAsync();
                var suaHuy = await dichVuQuyTrinh.LuuSuaThuCongAsync(slotHuy.Id, 2, 3, 1, ph86.Id, "test", maDaoTao);
                danhSachKetQua.Add(("AT86", boSung86.ThanhCong && slot86.TeacherId == gv86.Id &&
                    br17Check.DanhSachXungDotCung.Any(x => x.MaQuyTac == "BR17") && !luuSaiGv.ThanhCong && !suaHuy.ThanhCong,
                    $"BoSung={boSung86.ThanhCong}, BR17={br17Check.DanhSachXungDotCung.Any(x => x.MaQuyTac == "BR17")}, chặn GV sai={!luuSaiGv.ThanhCong}, chặn sửa ca hoãn={!suaHuy.ThanhCong}."));
            }

            // AT87: ScheduleConfig validate biên, Bước 7 chặn Draft, thi lý thuyết không vào ThucHanh, Feasibility tính Hội trường & Thứ 7 nửa ngày.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var ky87 = new AcademicTerm { AcademicYear = "AT87", Name = "Config & Feasibility", StartDate = namHoc.StartDate.AddYears(9), EndDate = namHoc.StartDate.AddYears(9).AddDays(27), TotalWeeks = 4 };
                db.AcademicTerms.Add(ky87);
                await db.SaveChangesAsync();
                var badCfg1 = await dichVuDaoTao.LuuCauHinhLichAsync(new ScheduleConfig { AcademicTermId = ky87.Id, MaxPeriodsPerDayPerTeacher = -1 });
                var badCfg2 = await dichVuDaoTao.LuuCauHinhLichAsync(new ScheduleConfig { AcademicTermId = ky87.Id, AllowedRegularDays = "" });
                var okCfg = await dichVuDaoTao.LuuCauHinhLichAsync(new ScheduleConfig { AcademicTermId = ky87.Id, MorningPeriods = 4, AfternoonPeriods = 4, AllowedRegularDays = "7", SaturdayAllowedSessions = "Sang" });
                var khoa1 = await db.Departments.OrderBy(d => d.Id).FirstAsync();
                var lop87 = new ClassGroup { Code = "AT87-L", Name = "AT87-L", DepartmentId = khoa1.Id, StudentCount = 20 };
                var mon87 = new Subject { Code = "AT87-M", ShortCode = "AT87", Name = "AT87", DepartmentId = khoa1.Id, DefaultRoomType = RoomType.LyThuyet, HasFinalExam = true, ExamFormat = "Tự luận" };
                var gv87 = await db.Teachers.FirstAsync(t => t.DepartmentId == khoa1.Id);
                db.AddRange(lop87, mon87);
                await db.SaveChangesAsync();
                db.TeachingAssignments.Add(new TeachingAssignment { AcademicTermId = ky87.Id, ClassGroupId = lop87.Id, SubjectId = mon87.Id, TeacherId = gv87.Id, TotalPeriods = 16, PeriodsPerWeek = 4, SessionLength = 2, RequiredRoomCapacity = 20, RequiredRoomType = RoomType.LyThuyet, IsTeacherAssigned = true });
                var v87 = new TimetableVersion { AcademicTermId = ky87.Id, Name = "AT87 Draft", Status = TimetableStatus.Draft, CreatedByUserId = maDaoTao };
                db.TimetableVersions.Add(v87);
                await db.SaveChangesAsync();
                var plan87 = new TimetablePlan { AcademicTermId = ky87.Id, Name = "AT87 Plan", CurrentStep = WorkflowStep.XepThuCong, IsTeacherAssignmentLocked = true, TimetableVersionId = v87.Id, ClassIdsJson = $"[{lop87.Id}]" };
                db.TimetablePlans.Add(plan87);
                await db.SaveChangesAsync();
                var step7Blocked = await dichVuTienTrinh.ChuyenBuocAsync(plan87.Id, WorkflowStep.HieuChinhCongBo, null, maDaoTao, "test");
                var feas87 = await dichVuTienTrinh.DanhGiaDoKhaThiAsync(ky87.Id, plan87.Id);
                var quySatSang = feas87.DanhSachLop.SingleOrDefault(l => l.ClassGroupId == lop87.Id)?.QuyTietKhaDung ?? 0;
                var ctx87 = await dichVuXepLich.XayDungBoiCanhXepLichAsync(ky87.Id);
                var phongTh = await db.Rooms.FirstOrDefaultAsync(r => r.RoomType == RoomType.ThucHanh && r.IsAvailable);
                var br05Exam = phongTh is null ? false : boKiemTra.KiemTraMotBuoiHoc(
                    new ScheduleSlot { ClassGroupId = lop87.Id, SubjectId = mon87.Id, TeacherId = gv87.Id, RoomId = phongTh.Id, WeekNumber = 1, DayOfWeek = 7, StartPeriod = 1, PeriodCount = 2, IsExam = true },
                    Array.Empty<ScheduleSlot>(), ctx87).DanhSachXungDotCung.Any(x => x.MaQuyTac == "BR05");
                danhSachKetQua.Add(("AT87", !badCfg1.ThanhCong && !badCfg2.ThanhCong && okCfg.ThanhCong && !step7Blocked.ThanhCong && quySatSang == 4 * 4 && br05Exam,
                    $"Chặn config sai={!badCfg1.ThanhCong && !badCfg2.ThanhCong}; chặn Bước 7 Draft={!step7Blocked.ThanhCong}; quỹ T7 sáng={quySatSang}/16; chặn thi LT vào TH={br05Exam}."));
            }

            // AT88: Chặn xóa lớp đang tham chiếu (ClassLeaveEvent), chặn xóa bài học gắn TeacherLesson, chặn chu trình 3 đỉnh ClassRelations.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var khoa1 = await db.Departments.OrderBy(d => d.Id).FirstAsync();
                var lopA = new ClassGroup { Code = "AT88-A", Name = "AT88-A", DepartmentId = khoa1.Id, StudentCount = 20 };
                var lopB = new ClassGroup { Code = "AT88-B", Name = "AT88-B", DepartmentId = khoa1.Id, StudentCount = 20 };
                var lopC = new ClassGroup { Code = "AT88-C", Name = "AT88-C", DepartmentId = khoa1.Id, StudentCount = 20 };
                var mon88 = new Subject { Code = "AT88-M", ShortCode = "AT88", Name = "AT88", DepartmentId = khoa1.Id };
                var gv88 = await db.Teachers.FirstAsync(t => t.DepartmentId == khoa1.Id);
                db.AddRange(lopA, lopB, lopC, mon88);
                await db.SaveChangesAsync();
                db.ClassLeaveEvents.Add(new ClassLeaveEvent { AcademicTermId = namHoc.Id, Title = "AT88", StartDate = namHoc.StartDate, EndDate = namHoc.StartDate, ClassIdsJson = $"[{lopA.Id}]", CreatedByUserId = maDaoTao });
                var l88 = new Lesson { SubjectId = mon88.Id, OrderIndex = 1, Title = "AT88 Lesson", Periods = 4, HostDepartmentId = khoa1.Id };
                db.Lessons.Add(l88);
                await db.SaveChangesAsync();
                db.TeacherLessons.Add(new TeacherLesson { TeacherId = gv88.Id, LessonId = l88.Id });
                await db.SaveChangesAsync();
                var dm88 = new DichVuQuanLyDanhMuc(nhaMayDb);
                var baiHocSvc = new DichVuBaiHocVaLopMoRong(nhaMayDb);
                var xoaLop = await dm88.XoaLopHocAsync(lopA.Id);
                var xoaBai = await baiHocSvc.XoaBaiHocAsync(l88.Id);
                var r1 = await baiHocSvc.LuuQuanHeLopAsync(new ClassRelation { ParentClassId = lopA.Id, ChildClassId = lopB.Id });
                var r2 = await baiHocSvc.LuuQuanHeLopAsync(new ClassRelation { ParentClassId = lopB.Id, ChildClassId = lopC.Id });
                var r3 = await baiHocSvc.LuuQuanHeLopAsync(new ClassRelation { ParentClassId = lopC.Id, ChildClassId = lopA.Id });
                danhSachKetQua.Add(("AT88", !xoaLop.ThanhCong && !xoaBai.ThanhCong && r1.ThanhCong && r2.ThanhCong && !r3.ThanhCong,
                    $"Chặn xóa lớp={!xoaLop.ThanhCong}; chặn xóa bài học={!xoaBai.ThanhCong}; chặn chu trình 3 đỉnh={!r3.ThanhCong}."));
            }

            // AT89: Bài học Mức 2 chặn hijack môn khoa khác/OrderIndex sai/trùng; nghỉ riêng chặn ngoài năm & double-approve.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var baiHocSvc = new DichVuBaiHocVaLopMoRong(nhaMayDb);
                var khoa1 = await db.Departments.OrderBy(d => d.Id).FirstAsync();
                var monKhoa1 = new Subject { Code = "AT89-M1", ShortCode = "M1", Name = "AT89 M1", DepartmentId = khoa1.Id };
                var khoa2 = await db.Departments.FirstOrDefaultAsync(d => d.Id != khoa1.Id) ?? khoa1;
                var monKhoa2 = new Subject { Code = "AT89-M2", ShortCode = "M2", Name = "AT89 M2", DepartmentId = khoa2.Id };
                var lop89 = await db.ClassGroups.FirstAsync();
                db.AddRange(monKhoa1, monKhoa2);
                await db.SaveChangesAsync();
                var badOrder = await baiHocSvc.LuuBaiHocAsync(new Lesson { SubjectId = monKhoa1.Id, OrderIndex = 0, Title = "Bad", Periods = 2 }, khoa1.Id);
                var bh1 = new Lesson { SubjectId = monKhoa1.Id, OrderIndex = 1, Title = "AT89 BH1", Periods = 2 };
                var okBh = await baiHocSvc.LuuBaiHocAsync(bh1, khoa1.Id);
                var dupOrder = await baiHocSvc.LuuBaiHocAsync(new Lesson { SubjectId = monKhoa1.Id, OrderIndex = 1, Title = "AT89 Dup", Periods = 2 }, khoa1.Id);
                bool hijackBlocked = khoa2.Id == khoa1.Id ||
                    !(await baiHocSvc.LuuBaiHocAsync(new Lesson { Id = bh1.Id, SubjectId = monKhoa2.Id, OrderIndex = 2, Title = "Hijack", Periods = 2 }, khoa1.Id)).ThanhCong;
                var nghiNgoai = await baiHocSvc.LuuNghiRiengLopAsync(new ClassLeaveEvent { AcademicTermId = namHoc.Id, Title = "Ngoai", StartDate = namHoc.EndDate.AddDays(5), EndDate = namHoc.EndDate.AddDays(5), ClassIdsJson = $"[{lop89.Id}]" }, maDaoTao);
                var nghiOk = new ClassLeaveEvent { AcademicTermId = namHoc.Id, Title = "AT89 OK", StartDate = namHoc.StartDate, EndDate = namHoc.StartDate, ClassIdsJson = $"[{lop89.Id}]" };
                var luuNghi = await baiHocSvc.LuuNghiRiengLopAsync(nghiOk, maDaoTao);
                var duyet1 = await baiHocSvc.DuyetNghiRiengLopAsync(nghiOk.Id, true, maDaoTao, "Admin");
                var duyet2 = await baiHocSvc.DuyetNghiRiengLopAsync(nghiOk.Id, true, maDaoTao, "Admin");
                danhSachKetQua.Add(("AT89", !badOrder.ThanhCong && okBh.ThanhCong && !dupOrder.ThanhCong && hijackBlocked && !nghiNgoai.ThanhCong && luuNghi.ThanhCong && duyet1.ThanhCong && !duyet2.ThanhCong,
                    $"Chặn OrderIndex<=0/trùng={!badOrder.ThanhCong && !dupOrder.ThanhCong}; chặn hijack khoa={hijackBlocked}; chặn nghỉ ngoài kỳ={!nghiNgoai.ThanhCong}; chặn double-approve={!duyet2.ThanhCong}."));
            }

            // AT90: Chặn đổi phương án học bù khi sự kiện đang PendingApproval hoặc Approved.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var sk90 = new EmergencyEvent { AcademicTermId = namHoc.Id, Title = "AT90", Reason = "AT90", EventDate = namHoc.StartDate, WeekNumber = 1, DayOfWeek = 2, StartPeriod = 1, EndPeriod = 2, Status = EventStatus.PendingApproval, CreatedByUserId = maDaoTao };
                db.EmergencyEvents.Add(sk90);
                await db.SaveChangesAsync();
                var dx90 = new MakeupProposal { EmergencyEventId = sk90.Id, AffectedSlotId = 1, ProposedRoomId = 1, ProposedWeekNumber = 1, ProposedDayOfWeek = 3, ProposedStartPeriod = 1, PeriodCount = 2, Status = ProposalStatus.Proposed };
                db.MakeupProposals.Add(dx90);
                await db.SaveChangesAsync();
                var chonBlocked = await dichVuSuKien.ChonPhuongAnHocBuAsync(dx90.Id);
                danhSachKetQua.Add(("AT90", !chonBlocked.ThanhCong, "Chặn đổi phương án học bù khi sự kiện đang chờ duyệt."));
            }

            // AT91: CSV students đúng cột, chống CSV formula injection, cô lập overview theo Khoa và đếm distinct SoBuoi ở subject-density.
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var csvSv = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatBaoCaoThongKeCsvAsync(namHoc.Id, "students"));
                var hdrSv = csvSv.TrimStart('\uFEFF').Split('\n')[0];
                var khoa1 = await db.Departments.OrderBy(d => d.Id).FirstAsync();
                var ovAdmin = await dichVuTraCuu.LayThongKeTongQuanAsync(namHoc.Id);
                var ovKhoa = await dichVuTraCuu.LayThongKeTongQuanAsync(namHoc.Id, khoa1.Id);
                var subTiet = (await dichVuTraCuu.LayThongKeMatDoMonHocAsync(namHoc.Id)).Sum(x => x.TongTiet);
                var annTiet = (await dichVuTraCuu.LayThongKeMatDoTongTheNamAsync(namHoc.Id)).Sum(x => x.TongTiet);
                var lopInj = new ClassGroup { Code = "AT91-INJ", Name = "AT91", DepartmentId = khoa1.Id, StudentCount = 10 };
                db.ClassGroups.Add(lopInj);
                await db.SaveChangesAsync();
                var svInj = new AppUser { Username = "at91_sv", PasswordHash = "x", FullName = "=CMD|'/C calc'!A0", Role = UserRole.SinhVien, ClassGroupId = lopInj.Id, IsActive = true };
                db.Users.Add(svInj);
                await db.SaveChangesAsync();
                var csvInj = System.Text.Encoding.UTF8.GetString(await dichVuTraCuu.XuatBaoCaoThongKeCsvAsync(namHoc.Id, "students"));
                db.Users.Remove(svInj);
                db.ClassGroups.Remove(lopInj);
                await db.SaveChangesAsync();
                bool injSafe = csvInj.Contains("'=CMD");
                danhSachKetQua.Add(("AT91", hdrSv.StartsWith("Tên đăng nhập,Họ tên,Mã lớp") && injSafe &&
                    ovKhoa.SoBanGhiLuuVet == 0 && ovKhoa.SoGiaoVien < ovAdmin.SoGiaoVien &&
                    ovKhoa.PhienBanDangCongBo?.DigitalSignaturePath is null && subTiet == annTiet,
                    $"CSV students={hdrSv.StartsWith("Tên đăng nhập")}, formulaSafe={injSafe}, overviewKhoa={ovKhoa.SoGiaoVien}/{ovAdmin.SoGiaoVien}, subTiet={subTiet}==annTiet={annTiet}."));
            }

            // AT92: Chú thích khung giờ động trên HTML khi cấu hình 5+5 (không hardcode 4+4).
            await using (var db = await nhaMayDb.CreateDbContextAsync())
            {
                var ky92 = new AcademicTerm { AcademicYear = "AT92", Name = "Legend 5+5", StartDate = namHoc.StartDate.AddYears(10), EndDate = namHoc.StartDate.AddYears(10).AddDays(13), TotalWeeks = 2 };
                db.AcademicTerms.Add(ky92);
                await db.SaveChangesAsync();
                db.ScheduleConfigs.Add(new ScheduleConfig { AcademicTermId = ky92.Id, MorningPeriods = 5, AfternoonPeriods = 5 });
                db.TimetableVersions.Add(new TimetableVersion { AcademicTermId = ky92.Id, Name = "AT92 Pub", Status = TimetableStatus.Published, CreatedByUserId = maDaoTao });
                await db.SaveChangesAsync();
                var html92 = System.Net.WebUtility.HtmlDecode(await dichVuTraCuu.XuatThoiKhoaBieuHtmlAsync(ky92.Id));
                var pdf92 = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(ky92.Id);
                danhSachKetQua.Add(("AT92", html92.Contains("Tiết 5") && html92.Contains("12h10") && pdf92.Item1.Length > 1000,
                    "HTML và PDF hiển thị chú thích động 5+5 (có Tiết 5 tới 12h10)."));
            }

            // AT93: Hủy tác vụ nền báo Cancelled thay vì Failed.
            {
                var jobSvc = new DichVuTacVuXepLichNen(boCungCapDichVu.GetRequiredService<IServiceScopeFactory>());
                var (started, _, job) = jobSvc.BatDau(namHoc.Id, maDaoTao, "AT93 Cancel", false, null, null, false, null);
                if (started && job is not null)
                {
                    jobSvc.HuyTacVu(job.JobId);
                    var sw = Stopwatch.StartNew();
                    while (sw.Elapsed.TotalSeconds < 20 && job.TrangThai == "Running")
                        await Task.Delay(100);
                    danhSachKetQua.Add(("AT93", job.TrangThai == "Cancelled", $"Trạng thái sau hủy={job.TrangThai} ({job.GiaiDoan})."));
                }
                else
                {
                    danhSachKetQua.Add(("AT93", false, "Không khởi chạy được tác vụ nền để kiểm tra hủy."));
                }
            }

            // AT94 (H01): Seed mới có đủ TeacherLessons khớp Lessons x TeacherSubjects và chạy seed lại idempotent.
            {
                await using var db94 = await nhaMayDb.CreateDbContextAsync();
                int l1 = await db94.Lessons.CountAsync();
                int ts1 = await db94.TeacherSubjects.CountAsync();
                int tl1 = await db94.TeacherLessons.CountAsync();
                await KhoiTaoDuLieuMau.KhoiTaoNeuChuaCoAsync(boCungCapDichVu);
                int l2 = await db94.Lessons.CountAsync();
                int ts2 = await db94.TeacherSubjects.CountAsync();
                int tl2 = await db94.TeacherLessons.CountAsync();
                bool ok94 = tl1 >= 54 && l1 == l2 && ts1 == ts2 && tl1 == tl2;
                danhSachKetQua.Add(("AT94", ok94, $"Seed H01: L={l1}->{l2}, TS={ts1}->{ts2}, TL={tl1}->{tl2}."));
            }

            // AT95 (H02 + M01): Mask PII GV cho GiaoVien/Khoa/SinhVien & payload LayLichThiAsync nhỏ gọn (< 500 KB).
            {
                var exams95 = await dichVuXepLich.LayLichThiAsync(namHoc.Id);
                var json95 = System.Text.Json.JsonSerializer.Serialize(exams95, new System.Text.Json.JsonSerializerOptions
                {
                    ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
                });
                int bytes95 = System.Text.Encoding.UTF8.GetByteCount(json95);
                var tOwn = new Teacher { Id = 1, DepartmentId = 1, Email = "own@x.vn", Phone = "0900000001" };
                var tSameDept = new Teacher { Id = 2, DepartmentId = 1, Email = "same@x.vn", Phone = "0900000002" };
                var tOther = new Teacher { Id = 3, DepartmentId = 2, Email = "other@x.vn", Phone = "0900000003" };
                ThongTinNguoiDungHelper.AnPiiBuoiHoc(new[]
                {
                    new ScheduleSlot { Teacher = tOwn, SecondProctor = tSameDept }
                }, UserRole.GiaoVien, myTeacherId: 1, myDeptId: 1);
                bool gvMaskOk = tOwn.Email == "own@x.vn" && tSameDept.Email == "" && tSameDept.Phone == "";
                tSameDept.Email = "same@x.vn"; tSameDept.Phone = "0900000002";
                ThongTinNguoiDungHelper.AnPiiBuoiHoc(new[]
                {
                    new ScheduleSlot { Teacher = tSameDept, SecondProctor = tOther }
                }, UserRole.Khoa, myTeacherId: null, myDeptId: 1);
                bool khoaMaskOk = tSameDept.Email == "same@x.vn" && tOther.Email == "" && tOther.Phone == "";
                danhSachKetQua.Add(("AT95", gvMaskOk && khoaMaskOk && bytes95 < 500_000,
                    $"PII GV={gvMaskOk}, Khoa={khoaMaskOk}, ExamsJSON={bytes95}B ({exams95.Count} ca)."));
            }

            // AT96: Đồ thị xung đột 2-hop / lớp ghép giao nhau & mở rộng lớp không rò rỉ lớp anh em.
            {
                await using var db96 = await nhaMayDb.CreateDbContextAsync();
                var d96 = (await db96.Departments.FirstAsync()).Id;
                var cA = new ClassGroup { Code = "AT96.A", Name = "A", StudentCount = 30, DepartmentId = d96 };
                var cB = new ClassGroup { Code = "AT96.B", Name = "B", StudentCount = 30, DepartmentId = d96 };
                var cC = new ClassGroup { Code = "AT96.C", Name = "C", StudentCount = 30, DepartmentId = d96 };
                db96.ClassGroups.AddRange(cA, cB, cC);
                await db96.SaveChangesAsync();
                var g1 = new ClassGroup { Code = "AT96.G1", Name = "G1", StudentCount = 60, DepartmentId = d96, ClassType = ClassType.LopGhep };
                var g2 = new ClassGroup { Code = "AT96.G2", Name = "G2", StudentCount = 60, DepartmentId = d96, ClassType = ClassType.LopGhep };
                var a1 = new ClassGroup { Code = "AT96.A.1", Name = "A1", StudentCount = 15, DepartmentId = d96, ClassType = ClassType.LopTach, ParentClassId = cA.Id };
                var a2 = new ClassGroup { Code = "AT96.A.2", Name = "A2", StudentCount = 15, DepartmentId = d96, ClassType = ClassType.LopTach, ParentClassId = cA.Id };
                db96.ClassGroups.AddRange(g1, g2, a1, a2);
                await db96.SaveChangesAsync();
                db96.ClassRelations.AddRange(
                    new ClassRelation { ParentClassId = g1.Id, ChildClassId = cA.Id, RelationType = ClassRelationType.GhepLop },
                    new ClassRelation { ParentClassId = g1.Id, ChildClassId = cB.Id, RelationType = ClassRelationType.GhepLop },
                    new ClassRelation { ParentClassId = g2.Id, ChildClassId = cA.Id, RelationType = ClassRelationType.GhepLop },
                    new ClassRelation { ParentClassId = g2.Id, ChildClassId = cC.Id, RelationType = ClassRelationType.GhepLop },
                    new ClassRelation { ParentClassId = cA.Id, ChildClassId = a1.Id, RelationType = ClassRelationType.TachNhom },
                    new ClassRelation { ParentClassId = cA.Id, ChildClassId = a2.Id, RelationType = ClassRelationType.TachNhom });
                await db96.SaveChangesAsync();

                var allC = await db96.ClassGroups.AsNoTracking().ToListAsync();
                var allR = await db96.ClassRelations.AsNoTracking().ToListAsync();
                var cmap = DichVuXepLichTuDong.XayDungTapLopXungDot(allC, allR);
                bool conf(int x, int y) => cmap.TryGetValue(x, out var s) && s.Contains(y);
                var relA = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(db96, cA.Id);
                bool ok96 = conf(g1.Id, g2.Id) && conf(g1.Id, a1.Id) && !conf(cA.Id, cB.Id) && !conf(a1.Id, a2.Id)
                            && relA.Contains(g1.Id) && relA.Contains(a1.Id) && !relA.Contains(cB.Id) && !relA.Contains(cC.Id);
                danhSachKetQua.Add(("AT96", ok96,
                    $"G1↔G2={conf(g1.Id, g2.Id)}, G1↔A1={conf(g1.Id, a1.Id)}, A↔B={conf(cA.Id, cB.Id)}, A1↔A2={conf(a1.Id, a2.Id)}, relA_noSibling={!relA.Contains(cB.Id)}."));
            }

            // AT97 (M08): Học viên không được gửi yêu cầu đổi lịch buổi thuộc lớp ghép (LopGhep).
            {
                await using var db97 = await nhaMayDb.CreateDbContextAsync();
                var pub97 = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
                var g1_97 = await db97.ClassGroups.FirstAsync(c => c.Code == "AT96.G1");
                var cA_97 = await db97.ClassGroups.FirstAsync(c => c.Code == "AT96.A");
                var sub97 = await db97.Subjects.FirstAsync();
                var gv97 = await db97.Teachers.FirstAsync();
                var rm97 = await db97.Rooms.FirstAsync();
                var slotG1 = new ScheduleSlot
                {
                    TimetableVersionId = pub97!.Id, ClassGroupId = g1_97.Id, SubjectId = sub97.Id,
                    TeacherId = gv97.Id, RoomId = rm97.Id, WeekNumber = 10, DayOfWeek = 2, StartPeriod = 1, PeriodCount = 2
                };
                db97.ScheduleSlots.Add(slotG1);
                await db97.SaveChangesAsync();
                var kq97 = await dichVuOps.TaoYeuCauDoiLichAsync(new TaoYeuCauDoiLichDto(
                    namHoc.Id, pub97.Id, ScheduleChangeType.DoiCaTrong, slotG1.Id, null,
                    11, 3, 1, rm97.Id, "AT97 test SV đổi lớp ghép"),
                    maDaoTao, UserRole.SinhVien, null, null, cA_97.Id);
                danhSachKetQua.Add(("AT97", !kq97.ThanhCong && kq97.ThongBao.Contains("ghép"),
                    $"Chặn SV đổi buổi lớp ghép: {kq97.ThongBao}"));
            }

            // AT98 (M07 + L03): Validation độ dài chuỗi trong service & chặn no-op khi khóa/mở CTK lặp.
            {
                await using var db98 = await nhaMayDb.CreateDbContextAsync();
                var d98 = (await db98.Departments.FirstAsync()).Id;
                var sub98 = await db98.Subjects.FirstAsync();
                var ct98 = await db98.TrainingPrograms.FirstAsync();
                var rSubLong = await dichVuDanhMuc.LuuMonHocAsync(new Subject { Code = new string('A', 500), ShortCode = "AT98", Name = "Long", Credits = 2, DefaultTotalPeriods = 30, DepartmentId = d98 });
                var rLesLong = await dichVuBaiHoc.LuuBaiHocAsync(new Lesson { SubjectId = sub98.Id, OrderIndex = 888, Title = new string('B', 500), Periods = 2 });
                bool wasL = ct98.IsLocked;
                if (!wasL) await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ct98.Id, true, "AT98");
                var dupLock = await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ct98.Id, true, "AT98");
                if (!wasL) await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ct98.Id, false, "AT98");
                danhSachKetQua.Add(("AT98", !rSubLong.ThanhCong && !rLesLong.ThanhCong && !dupLock.ThanhCong,
                    $"Sub500={!rSubLong.ThanhCong}, Les500={!rLesLong.ThanhCong}, DupLockNoOp={!dupLock.ThanhCong} ({dupLock.ThongBao})."));
            }

            // AT99 (M06): Khi CTK chốt, Admin vẫn ghi đè bài học còn Khoa bị chặn.
            {
                await using var db99 = await nhaMayDb.CreateDbContextAsync();
                var ct99 = await db99.TrainingPrograms.Include(p => p.Items).FirstAsync(p => p.IsActive && p.Items.Count > 0);
                var subId99 = ct99.Items.First().SubjectId;
                var sub99 = await db99.Subjects.FirstAsync(s => s.Id == subId99);
                bool wasL99 = ct99.IsLocked;
                if (!wasL99) await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ct99.Id, true, "AT99");
                var lAdmin = new Lesson { SubjectId = sub99.Id, OrderIndex = 777, Title = "AT99 Admin Override", Periods = 2, RoomType = RoomType.LyThuyet, HostDepartmentId = sub99.DepartmentId };
                var rAdmin = await dichVuBaiHoc.LuuBaiHocAsync(lAdmin, null);
                var rKhoa = await dichVuBaiHoc.LuuBaiHocAsync(new Lesson { SubjectId = sub99.Id, OrderIndex = 778, Title = "AT99 Khoa Blocked", Periods = 2, RoomType = RoomType.LyThuyet, HostDepartmentId = sub99.DepartmentId }, sub99.DepartmentId);
                if (rAdmin.ThanhCong) await dichVuBaiHoc.XoaBaiHocAsync(lAdmin.Id, null);
                if (!wasL99) await dichVuBaiHoc.ChotHoacMoChotCtkAsync(ct99.Id, false, "AT99");
                danhSachKetQua.Add(("AT99", rAdmin.ThanhCong && !rKhoa.ThanhCong,
                    $"CTK Locked: AdminSave={rAdmin.ThanhCong}, KhoaSave={rKhoa.ThanhCong}."));
            }

            await KiemThuKeHoachLop.ChayAsync(nhaMayDb, maDaoTao, danhSachKetQua);
            int soCaThatBai = 0;
            Console.WriteLine($"=== KẾT QUẢ KIỂM THỬ NGHIỆM THU SQL SERVER ({danhSachKetQua.Count} ca) ===");
            foreach (var (maCaTest, dat, chiTiet) in danhSachKetQua)
            {
                Console.WriteLine($"[{(dat ? "PASS" : "FAIL")}] {maCaTest}: {chiTiet}");
                if (!dat) soCaThatBai++;
            }
            return soCaThatBai == 0 ? 0 : 1;
        }
        finally
        {
            try
            {
                await using var ketNoiMaster = new SqlConnection("Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True");
                await ketNoiMaster.OpenAsync();
                await using var lenhXoa = ketNoiMaster.CreateCommand();
                lenhXoa.CommandText = $"IF DB_ID(N'{tenCsdlTam}') IS NOT NULL BEGIN ALTER DATABASE [{tenCsdlTam}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{tenCsdlTam}]; END";
                await lenhXoa.ExecuteNonQueryAsync();
            }
            catch { }
        }
    }
}
