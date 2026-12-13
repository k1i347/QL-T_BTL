using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

namespace BaiTapLon.Services;

/// <summary>
/// Bộ kiểm thử nghiệm thu tự động (AT01–AT14) chạy trên một CSDL SQL Server LocalDB tạm cách ly.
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
            tapDichVu.AddScoped<DichVuXepLichTuDong>();
            tapDichVu.AddScoped<DichVuQuyTrinhThoiKhoaBieu>();
            tapDichVu.AddScoped<DichVuSuKienDotXuatVaHocBu>();
            tapDichVu.AddScoped<DichVuTraCuuVaBaoCao>();
            tapDichVu.AddScoped<DichVuXuatPdfThoiKhoaBieu>();

            await using var boCungCapDichVu = tapDichVu.BuildServiceProvider();
            await KhoiTaoDuLieuMau.KhoiTaoNeuChuaCoAsync(boCungCapDichVu);

            var nhaMayDb = boCungCapDichVu.GetRequiredService<IDbContextFactory<UngDungDbContext>>();
            var dichVuXacThuc = boCungCapDichVu.GetRequiredService<DichVuXacThucTaiKhoan>();
            var dichVuDanhMuc = boCungCapDichVu.GetRequiredService<DichVuQuanLyDanhMuc>();
            var dichVuXepLich = boCungCapDichVu.GetRequiredService<DichVuXepLichTuDong>();
            var dichVuQuyTrinh = boCungCapDichVu.GetRequiredService<DichVuQuyTrinhThoiKhoaBieu>();
            var dichVuSuKien = boCungCapDichVu.GetRequiredService<DichVuSuKienDotXuatVaHocBu>();
            var dichVuTraCuu = boCungCapDichVu.GetRequiredService<DichVuTraCuuVaBaoCao>();
            var dichVuXuatPdf = boCungCapDichVu.GetRequiredService<DichVuXuatPdfThoiKhoaBieu>();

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
            var ketQuaAt01 = await dichVuXepLich.XepLichTuDongCaNamAsync(namHoc.Id, maDaoTao, "AT01 Dự thảo 52 tuần");
            bool at01LichDayDu = ketQuaAt01.ThanhCong && ketQuaAt01.PhienBanLich is not null && ketQuaAt01.PhienBanLich.Slots.Any(b => !b.IsExam) && ketQuaAt01.PhienBanLich.Slots.Count(b => b.IsExam)==84 && ketQuaAt01.PhienBanLich.Slots.All(b=>b.RoomId>0);
            danhSachKetQua.Add(("AT01", at01LichDayDu,
                ketQuaAt01.ThanhCong ? $"Tạo được {ketQuaAt01.TongSoBuoiDaTao} buổi học thường cả năm trong {ketQuaAt01.ThoiGianGiaiMs}ms" : string.Join("; ", ketQuaAt01.DanhSachLyDoThatBai)));

            var banCongBoHienTai = await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id);
            int maPhienBanThu = ketQuaAt01.PhienBanLich?.Id ?? banCongBoHienTai?.Id ?? 0;

            // AT02: Một giáo viên bị phân công 2 lớp cùng Tuần/Thứ/Tiết -> chặn công bố (BR02)
            int maPhienBanAt02;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var lopKhac = await csdl.ClassGroups.FirstAsync(l => l.Id != maLop1);
                var phongKhac = await csdl.Rooms.FirstAsync(p => p.Id != maPhong1 && p.RoomType == RoomType.LyThuyet && p.Capacity >= lopKhac.StudentCount);
                var phienBanLoi = new TimetableVersion { AcademicTermId = namHoc.Id, Name = "AT02 Trung GV", Status = TimetableStatus.Draft, CreatedByUserId = maDaoTao };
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
            var banCongBoTruoc = (await dichVuQuyTrinh.LayPhienBanDaCongBoAsync(namHoc.Id))!;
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
            var exam=draftData.DanhSachBuoiHoc.First(s=>s.IsExam);
            var ctx=await dichVuXepLich.XayDungBoiCanhXepLichAsync(namHoc.Id);
            var rules=boCungCapDichVu.GetRequiredService<BoKiemTraXungDotLich>();
            var move=ctx.DanhMucPhongHoc.Keys.Where(r=>r!=exam.RoomId)
                .Select(r=>new DichDen(exam.Id,exam.Revision,exam.WeekNumber,exam.DayOfWeek,exam.StartPeriod,r))
                .First(m=>!rules.KiemTraMotBuoiHoc(DieuChinhLich.Chuyen(exam,m,ctx),draftData.DanhSachBuoiHoc,ctx).CoXungDotCung);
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

            var ketQuaAt09 = await dichVuQuyTrinh.LuuSuaThuCongAsync(buoiCanSua.Id, buoiCanSua.WeekNumber, buoiCanSua.DayOfWeek, buoiCanSua.StartPeriod, phongThayThe.Id, "Kiểm thử điều chỉnh AT09", maDaoTao);
            var danhSachLog = await dichVuQuyTrinh.LayNhatKyLuuVetAsync(namHoc.Id);
            var logSuaLich = danhSachLog.FirstOrDefault(l => l.ActionType == "ManualEditPublished" && l.EntityId == buoiCanSua.Id);
            danhSachKetQua.Add(("AT09", ketQuaAt09.ThanhCong && logSuaLich is not null && !string.IsNullOrEmpty(logSuaLich.OldValueJson) && !string.IsNullOrEmpty(logSuaLich.NewValueJson),
                logSuaLich is not null ? $"Đã lưu vết: {logSuaLich.Reason} bởi {logSuaLich.PerformedByName}" : ketQuaAt09.ThongBao));

            // AT04: Ghi nhận sự kiện đột xuất -> quét đúng tiết bị ảnh hưởng
            var buoiMucTieu = banCongBoTruoc.Slots.First(b => b.ClassGroupId == maLop1 && !b.IsExam && b.Status == SlotStatus.Active);
            var ketQuaAt04 = await dichVuSuKien.GhiNhanSuKienDotXuatAsync(
                namHoc.Id, "Huy động diễn tập AT04", "Nhiệm vụ đột xuất", new DateTime(2026, 8, 17),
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
                namHoc.Id, "Sự kiện vô nghiệm AT07", "Kiểm thử không khả thi", new DateTime(2026, 8, 25),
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

            // AT14: Môn Thực tế chính trị xã hội (TTCT - khoa LLCT), CTĐT dùng chung theo chuyên ngành + khóa, tách/gộp Lịch thi và Xuất PDF chuẩn có Logo
            bool coMonTtctVaCtdt;
            await using (var csdl = await nhaMayDb.CreateDbContextAsync())
            {
                var khoaLlct = await csdl.Departments.AnyAsync(k => k.Code == "LLCT");
                var monTtct = await csdl.Subjects.AnyAsync(m => m.ShortCode == "TTCT");
                var suKienTtctCu = await csdl.AnnualCalendarEvents.AnyAsync(sk => sk.Title.Contains("Thực tế chính trị"));
                var soChuongTrinh = await csdl.TrainingPrograms.CountAsync(ct => ct.AcademicTermId == namHoc.Id);
                coMonTtctVaCtdt = khoaLlct && monTtct && !suKienTtctCu && soChuongTrinh == 3;
            }
            var dsLichThiLop1 = await dichVuXepLich.LayLichThiAsync(namHoc.Id, maLopHoc: maLop1);
            var (bytesPdf, tenTepPdf) = await dichVuXuatPdf.XuatThoiKhoaBieuPdfAsync(namHoc.Id, maLopHoc: maLop1, baoGomLichThi: true);
            bool pdfHopLe = bytesPdf.Length > 10_000 && System.Text.Encoding.ASCII.GetString(bytesPdf, 0, 5) == "%PDF-";
            danhSachKetQua.Add(("AT14", coMonTtctVaCtdt && dsLichThiLop1.Count == 14 && pdfHopLe,
                $"TTCT thuộc khoa LLCT, 3 CTĐT dùng chung, {dsLichThiLop1.Count}/14 buổi thi lớp D56.B8.ANM, xuất PDF '{tenTepPdf}' ({bytesPdf.Length} bytes)."));

            // AT15: Ký số bằng mẫu chữ ký PNG khi công bố & Sinh viên xem cả lịch học thường + lịch thi
            var byteGia = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var ketQuaTuChoiPngGia = await dichVuQuyTrinh.CapNhatChuKySoAsync(banCongBoTruoc.Id, maDaoTao, byteGia, "Test", "Admin");
            var duongDanPngMau = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "chu-ky-mau.png"),
                @"C:\Users\MSI\Desktop\BIG EXERCISE\BaiTapLon\wwwroot\images\chu-ky-mau.png"
            }.First(File.Exists);
            var bytesPngThat = await File.ReadAllBytesAsync(duongDanPngMau);
            var ketQuaKySo = await dichVuQuyTrinh.CapNhatChuKySoAsync(banCongBoTruoc.Id, maDaoTao, bytesPngThat, "Thượng tá Quản trị ĐT", "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT");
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

            int soCaThatBai = 0;
            Console.WriteLine("=== KẾT QUẢ KIỂM THỬ NGHIỆM THU SQL SERVER (AT01–AT17) ===");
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
