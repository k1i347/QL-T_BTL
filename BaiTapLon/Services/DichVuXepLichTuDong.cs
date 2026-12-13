using System.Diagnostics;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

/// <summary>
/// Kết quả trả về sau khi chạy thuật toán xếp thời khóa biểu tự động 52 tuần.
/// </summary>
public class KetQuaXepLichTuDong
{
    public bool ThanhCong { get; set; }
    public TimetableVersion? PhienBanLich { get; set; }
    public List<string> DanhSachLyDoThatBai { get; set; } = new();
    public double ThoiGianGiaiMs { get; set; }
    public int DiemPhatBanDau { get; set; }
    public int DiemPhatSauToiUu { get; set; }
    public int SoTietTrong { get; set; }
    public string ThongTinThi { get; set; } = "";
    public string ThongTinTienDo { get; set; } = "";
    public int TongSoBuoiDaTao { get; set; }
}

/// <summary>
/// Dịch vụ xếp thời khóa biểu tự động cả năm 52 tuần sử dụng thuật toán CSP Backtracking + MRV (Minimum Remaining Values).
/// </summary>
public class DichVuXepLichTuDong
{
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;
    private readonly DichVuDaoTaoVaRangBuoc _dichVuDaoTao;
    private readonly BoKiemTraXungDotLich _boKiemTraXungDot;

    public DichVuXepLichTuDong(
        IDbContextFactory<UngDungDbContext> nhaMayDb,
        DichVuDaoTaoVaRangBuoc dichVuDaoTao,
        BoKiemTraXungDotLich boKiemTraXungDot)
    {
        _nhaMayDb = nhaMayDb;
        _dichVuDaoTao = dichVuDaoTao;
        _boKiemTraXungDot = boKiemTraXungDot;
    }

    /// <summary>Một đơn vị buổi học trong tuần (1 buổi Sáng/Chiều 4 tiết hoặc 3 tiết VÕ) cần được gán vị trí.</summary>
    private sealed class DonViBuoiHocTuan
    {
        public required TeachingAssignment PhanCong { get; init; }
        public required int ChiSoBuoiTrongTuan { get; init; }
        public required int TuanBatDau { get; init; }
        public required int TuanKetThuc { get; init; }
        public required int SoTietMoiBuoi { get; init; }
    }

    /// <summary>Mẫu khung buổi học lặp lại hàng tuần trong 1 đợt: (Thứ, Sáng/Chiều, Mã Phòng).</summary>
    private sealed record MauKhungBuoiHoc(int ThuTrongTuan, bool LaBuoiSang, int MaPhong);

    /// <summary>
    /// Nạp toàn bộ danh mục, phân công, lịch bận và sự kiện năm học vào đối tượng BoiCanhXepLich trong RAM.
    /// </summary>
    public async Task<BoiCanhXepLich> XayDungBoiCanhXepLichAsync(int maNamHoc)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var namHoc = await csdl.AcademicTerms.FirstOrDefaultAsync(t => t.Id == maNamHoc)
                     ?? new AcademicTerm { Id = maNamHoc, TotalWeeks = 52 };
        var cauHinh = await csdl.ScheduleConfigs.FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
                      ?? new ScheduleConfig { AcademicTermId = maNamHoc };

        return new BoiCanhXepLich
        {
            NamHoc = namHoc,
            CauHinhLich = cauHinh,
            DanhMucLop = await csdl.ClassGroups.ToDictionaryAsync(lop => lop.Id),
            RoomClosures = await csdl.RoomClosures.Where(x => x.AcademicTermId == maNamHoc).ToListAsync(),
            DanhMucGiaoVien = await csdl.Teachers.ToDictionaryAsync(gv => gv.Id),
            DanhMucMonHoc = await csdl.Subjects.Include(mon => mon.Department).ToDictionaryAsync(mon => mon.Id),
            DanhMucPhongHoc = await csdl.Rooms.ToDictionaryAsync(phong => phong.Id),
            DanhSachLichBan = await csdl.TeacherUnavailabilities
                .Where(lb => lb.AcademicTermId == maNamHoc && lb.IsApproved)
                .ToListAsync(),
            DanhSachPhanCong = await csdl.TeachingAssignments
                .Where(pc => pc.AcademicTermId == maNamHoc)
                .ToListAsync(),
            DanhSachSuKienNam = await csdl.AnnualCalendarEvents
                .Where(sk => sk.AcademicTermId == maNamHoc)
                .ToListAsync()
        };
    }

    /// <summary>
    /// Quy đổi Đợt học (1..9) sang khoảng tuần học tương ứng trên khung năm học 52 tuần.
    /// </summary>
    public static (int TuanBatDau, int TuanKetThuc) LayKhoangTuanTheoDot(int dotHoc, int tongSoTuan)
    {
        int tuanToiDa = Math.Max(48, tongSoTuan);
        return dotHoc switch
        {
            1 => (1, Math.Min(15, tuanToiDa)),   // Xuyên suốt HK1: NN3, QP, CQĐB
            2 => (1, Math.Min(7, tuanToiDa)),    // HK1 đầu: CST
            3 => (8, Math.Min(15, tuanToiDa)),   // HK1 cuối: CSDL
            9 => (17, Math.Min(19, tuanToiDa)),  // Đợt Thực tế chính trị xã hội (TTCT)
            4 => (20, Math.Min(25, tuanToiDa)),  // Giữa năm: CTDL, PTHT
            5 => (29, Math.Min(33, tuanToiDa)),  // HK2 đầu: MMT, CSAT
            6 => (34, Math.Min(38, tuanToiDa)),  // HK2 giữa: QTM, QLNN1
            7 => (39, Math.Min(42, tuanToiDa)),  // Đợt VÕ tập trung
            8 => (43, Math.Min(47, tuanToiDa)),  // HK2 cuối: XLMĐ, VĐM
            _ => (1, Math.Min(47, tuanToiDa))
        };
    }

    /// <summary>
    /// Chạy thuật toán xếp lịch học chính khóa tự động cho cả năm 52 tuần (lịch thi được tách ra xếp riêng theo từng lớp).
    /// </summary>
    public async Task<KetQuaXepLichTuDong> XepLichTuDongCaNamAsync(
        int maNamHoc,
        int maNguoiThucHien,
        string? tenPhienBanTuyChon = null, bool kemThi = true)
    {
        var dongHoDoThoiGian = Stopwatch.StartNew();
        var ketQua = new KetQuaXepLichTuDong();

        // Bước 0: Kiểm tra hợp lệ dữ liệu đầu vào trước khi giải
        var loiDauVao = await _dichVuDaoTao.KiemTraDuLieuDauVaoXepLichAsync(maNamHoc);
        if (loiDauVao.Count > 0)
        {
            ketQua.DanhSachLyDoThatBai = loiDauVao;
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }

        var boiCanh = await XayDungBoiCanhXepLichAsync(maNamHoc);
        int tongSoTuan = Math.Max(52, boiCanh.NamHoc.TotalWeeks);
        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(boiCanh.CauHinhLich.AllowedRegularDays);

        // Ma trận đánh dấu bận toàn năm cho Lớp, Giáo viên và Phòng học theo bộ (Mã, Tuần, Thứ, Tiết)
        var lichBanLop = new HashSet<(int MaLop, int SoTuan, int Thu, int Tiet)>();
        var lichBanGiaoVien = new HashSet<(int MaGiaoVien, int SoTuan, int Thu, int Tiet)>();
        var lichBanPhong = new HashSet<(int MaPhong, int SoTuan, int Thu, int Tiet)>();

        bool KiemTraKhungGioTrong(int maLop, int maGiaoVien, int maPhong, int soTuan, int thu, int tietBatDau, int soTiet)
        {
            if (boiCanh.PhongBiKhoa(maPhong, soTuan, thu, tietBatDau, soTiet)) return false;
            if (BoKiemTraXungDotLich.KiemTraBiChanBoiLichNghi(soTuan, thu, tietBatDau, soTiet, boiCanh, out _))
                return false;

            if (boiCanh.DanhSachLichBan.Any(lb =>
                    lb.TeacherId == maGiaoVien && lb.IsApproved &&
                    BoKiemTraXungDotLich.KhopLichBan(lb, boiCanh.NamHoc, soTuan, thu, tietBatDau, soTiet)))
                return false;

            for (int tiet = tietBatDau; tiet < tietBatDau + soTiet; tiet++)
            {
                if (lichBanLop.Contains((maLop, soTuan, thu, tiet))) return false;
                if (lichBanGiaoVien.Contains((maGiaoVien, soTuan, thu, tiet))) return false;
                if (lichBanPhong.Contains((maPhong, soTuan, thu, tiet))) return false;
            }
            return true;
        }

        void DanhDauDaXep(int maLop, int maGiaoVien, int maPhong, int soTuan, int thu, int tietBatDau, int soTiet)
        {
            for (int tiet = tietBatDau; tiet < tietBatDau + soTiet; tiet++)
            {
                lichBanLop.Add((maLop, soTuan, thu, tiet));
                lichBanGiaoVien.Add((maGiaoVien, soTuan, thu, tiet));
                lichBanPhong.Add((maPhong, soTuan, thu, tiet));
            }
        }

        var danhSachBuoiDaXep = new List<ScheduleSlot>();
        var tuanHocCuoiTheoPhanCong = new Dictionary<int, int>();

        // Bước 1: Duyệt từng Đợt học (PreferredPhase 1..8) để xếp lịch chính khóa cả năm
        foreach (var nhomTheoDot in boiCanh.DanhSachPhanCong.GroupBy(pc => pc.PreferredPhase).OrderBy(g => g.Key))
        {
            var (tuanBatDau, tuanKetThuc) = LayKhoangTuanTheoDot(nhomTheoDot.Key, tongSoTuan);
            var phanCongTrongDot = nhomTheoDot
                .OrderByDescending(pc => pc.PeriodsPerWeek)
                .ThenBy(pc => pc.RequiredRoomType == RoomType.LyThuyet ? 1 : 0)
                .ToList();

            // Tạo danh sách các đơn vị buổi học cần xếp trong tuần
            var cacDonViBuoiHoc = new List<DonViBuoiHocTuan>();
            foreach (var phanCong in phanCongTrongDot)
            {
                int soTietMoiBuoi = phanCong.SessionLength == 3 ? 3 : Math.Min(4, boiCanh.CauHinhLich.MorningPeriods);
                int soBuoiMoiTuan = Math.Max(1, (int)Math.Ceiling(phanCong.PeriodsPerWeek / (double)soTietMoiBuoi));
                for (int chiSo = 0; chiSo < soBuoiMoiTuan; chiSo++)
                {
                    cacDonViBuoiHoc.Add(new DonViBuoiHocTuan
                    {
                        PhanCong = phanCong,
                        ChiSoBuoiTrongTuan = chiSo,
                        TuanBatDau = tuanBatDau,
                        TuanKetThuc = tuanKetThuc,
                        SoTietMoiBuoi = soTietMoiBuoi
                    });
                }
            }

            // Xây dựng miền giá trị (Domain) cho từng đơn vị buổi học
            var mauDaChon = new Dictionary<DonViBuoiHocTuan, MauKhungBuoiHoc>();
            var mienGiaTri = new Dictionary<DonViBuoiHocTuan, List<MauKhungBuoiHoc>>();

            foreach (var donVi in cacDonViBuoiHoc)
            {
                var phanCong = donVi.PhanCong;
                int sucChuaToiThieu = Math.Max(boiCanh.DanhMucLop[phanCong.ClassGroupId].StudentCount, phanCong.RequiredRoomCapacity);
                var phongPhuHop = boiCanh.DanhMucPhongHoc.Values
                    .Where(phong => phong.IsAvailable &&
                                    phong.Capacity >= sucChuaToiThieu &&
                                    DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(phanCong.RequiredRoomType, phong.RoomType))
                    .OrderBy(phong => phong.RoomType == phanCong.RequiredRoomType ? 0 : 1)
                    .ThenBy(phong => phong.Capacity - sucChuaToiThieu)
                    .ToList();

                var danhSachMau = new List<MauKhungBuoiHoc>();
                foreach (int thu in cacThuChinhKhoa)
                {
                    foreach (bool laBuoiSang in new[] { true, false })
                    {
                        int tietBatDau = laBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;
                        if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(tietBatDau, donVi.SoTietMoiBuoi, boiCanh.CauHinhLich.MorningPeriods, boiCanh.CauHinhLich.AfternoonPeriods))
                            continue;

                        bool giaoVienBan = boiCanh.DanhSachLichBan.Any(lb =>
                            lb.TeacherId == phanCong.TeacherId && lb.IsApproved && !lb.SpecificDate.HasValue &&
                            lb.DayOfWeek == thu &&
                            BoKiemTraXungDotLich.KiemTraTrungKhoangTiet(tietBatDau, donVi.SoTietMoiBuoi, lb.StartPeriod, lb.EndPeriod - lb.StartPeriod + 1));
                        if (giaoVienBan) continue;

                        foreach (var phong in phongPhuHop)
                            danhSachMau.Add(new MauKhungBuoiHoc(thu, laBuoiSang, phong.Id));
                    }
                }
                mienGiaTri[donVi] = danhSachMau;
            }

            // Chạy CSP Backtracking tìm mẫu lịch tuần đẹp (không trùng lặp giữa các phân công trong đợt)
            var tapChuaGan = new HashSet<DonViBuoiHocTuan>(cacDonViBuoiHoc);
            int nganSachQuayLui = 15_000;
            bool timDuocMauTuan = GiaiMauLichBangCsp(
                tapChuaGan, mauDaChon, mienGiaTri, tuanBatDau, tuanKetThuc, boiCanh, KiemTraKhungGioTrong, ref nganSachQuayLui);

            var mauTheoPhanCong = new Dictionary<int, List<MauKhungBuoiHoc>>();
            if (timDuocMauTuan)
            {
                foreach (var cap in mauDaChon)
                {
                    if (!mauTheoPhanCong.TryGetValue(cap.Key.PhanCong.Id, out var dsMau))
                    {
                        dsMau = new List<MauKhungBuoiHoc>();
                        mauTheoPhanCong[cap.Key.PhanCong.Id] = dsMau;
                    }
                    dsMau.Add(cap.Value);
                }
            }

            // Trải lịch từ tuần bắt đầu đến tuần kết thúc của đợt theo đúng tổng số tiết yêu cầu
            var soTietConLaiTheoPhanCong = phanCongTrongDot.ToDictionary(pc => pc.Id, pc => pc.TotalPeriods);
            var taiGvTheoNhom = new Dictionary<int, int>();

            for (int soTuan = tuanBatDau; soTuan <= tuanKetThuc; soTuan++)
            {
                foreach (var phanCong in phanCongTrongDot)
                {
                    if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) continue;
                    if (!mauTheoPhanCong.TryGetValue(phanCong.Id, out var dsMau)) continue;
                    var nhomGv = LayNhomGiaoVienCungKhoa(phanCong, boiCanh, taiGvTheoNhom);

                    foreach (var mau in dsMau)
                    {
                        if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                        int soTietToiDaBuoi = phanCong.SessionLength == 3 ? 3 : 4;
                        int soTietCanXep = Math.Min(soTietToiDaBuoi, soTietConLaiTheoPhanCong[phanCong.Id]);
                        int tietBatDau = mau.LaBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;

                        int gvChon = nhomGv.FirstOrDefault(gvId =>
                            KiemTraKhungGioTrong(phanCong.ClassGroupId, gvId, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep));
                        if (gvChon > 0)
                        {
                            ThemCacCaHocTrongBuoi(danhSachBuoiDaXep, phanCong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep, mau.MaPhong, boiCanh, gvChon);
                            DanhDauDaXep(phanCong.ClassGroupId, gvChon, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep);
                            taiGvTheoNhom[gvChon] = taiGvTheoNhom.GetValueOrDefault(gvChon) + soTietCanXep;
                            soTietConLaiTheoPhanCong[phanCong.Id] -= soTietCanXep;
                            tuanHocCuoiTheoPhanCong[phanCong.Id] = soTuan;
                        }
                    }
                }
            }

            // Xếp vét các tiết còn thiếu (do rơi vào ngày nghỉ lễ/Tết trong đợt) sang khung giờ trống gần nhất
            foreach (var phanCong in phanCongTrongDot)
            {
                if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) continue;
                var nhomGv = LayNhomGiaoVienCungKhoa(phanCong, boiCanh, taiGvTheoNhom);

                int sucChuaToiThieu = Math.Max(boiCanh.DanhMucLop[phanCong.ClassGroupId].StudentCount, phanCong.RequiredRoomCapacity);
                var phongPhuHop = boiCanh.DanhMucPhongHoc.Values
                    .Where(phong => phong.IsAvailable &&
                                    phong.Capacity >= sucChuaToiThieu &&
                                    DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(phanCong.RequiredRoomType, phong.RoomType))
                    .OrderBy(phong => phong.RoomType == phanCong.RequiredRoomType ? 0 : 1)
                    .ThenBy(phong => phong.Capacity - sucChuaToiThieu)
                    .ToList();

                var cacTuanUngVien = Enumerable.Range(tuanBatDau, Math.Max(1, tuanKetThuc - tuanBatDau + 1))
                    .Concat(Enumerable.Range(1, Math.Min(48, tongSoTuan)))
                    .Distinct();

                foreach (int soTuan in cacTuanUngVien)
                {
                    if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                    foreach (int thu in cacThuChinhKhoa)
                    {
                        if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                        foreach (bool laBuoiSang in new[] { true, false })
                        {
                            if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                            int tietDauBuoi = laBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;
                            int tongTietBuoi = laBuoiSang ? boiCanh.CauHinhLich.MorningPeriods : boiCanh.CauHinhLich.AfternoonPeriods;
                            int soTietMuonXep = Math.Min(phanCong.SessionLength == 3 ? 3 : 4, Math.Min(tongTietBuoi, soTietConLaiTheoPhanCong[phanCong.Id]));

                            bool daXepDuoc = false;
                            for (int soTiet = soTietMuonXep; soTiet >= 1 && !daXepDuoc; soTiet--)
                            {
                                for (int tietBatDau = tietDauBuoi; tietBatDau + soTiet - 1 <= tietDauBuoi + tongTietBuoi - 1 && !daXepDuoc; tietBatDau++)
                                {
                                    foreach (var phong in phongPhuHop)
                                    {
                                        int gvChon = nhomGv.FirstOrDefault(gvId =>
                                            KiemTraKhungGioTrong(phanCong.ClassGroupId, gvId, phong.Id, soTuan, thu, tietBatDau, soTiet));
                                        if (gvChon <= 0) continue;

                                        ThemCacCaHocTrongBuoi(danhSachBuoiDaXep, phanCong, soTuan, thu, tietBatDau, soTiet, phong.Id, boiCanh, gvChon);
                                        DanhDauDaXep(phanCong.ClassGroupId, gvChon, phong.Id, soTuan, thu, tietBatDau, soTiet);
                                        taiGvTheoNhom[gvChon] = taiGvTheoNhom.GetValueOrDefault(gvChon) + soTiet;
                                        soTietConLaiTheoPhanCong[phanCong.Id] -= soTiet;
                                        tuanHocCuoiTheoPhanCong[phanCong.Id] = Math.Max(tuanHocCuoiTheoPhanCong.GetValueOrDefault(phanCong.Id), soTuan);
                                        daXepDuoc = true;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }

                if (soTietConLaiTheoPhanCong[phanCong.Id] > 0)
                {
                    var maLop = boiCanh.DanhMucLop[phanCong.ClassGroupId].Code;
                    var tenMon = boiCanh.DanhMucMonHoc[phanCong.SubjectId].Name;
                    ketQua.DanhSachLyDoThatBai.Add(
                        $"Không đủ khung giờ trống trong năm học cho {maLop} - {tenMon}: còn thiếu {soTietConLaiTheoPhanCong[phanCong.Id]}/{phanCong.TotalPeriods} tiết."
                    );
                }
            }
        }

        if (!kemThi && ketQua.DanhSachLyDoThatBai.Count > 0)
        {
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }

        // Bước 2: Hậu kiểm toàn vẹn toàn bộ thời khóa biểu học chính khóa bằng BoKiemTraXungDotLich
        var baoCaoDanhGia = _boKiemTraXungDot.DanhGiaToanBoThoiKhoaBieu(danhSachBuoiDaXep, boiCanh, kiemTraDuTongSoTiet: !kemThi);
        if (baoCaoDanhGia.CoXungDotCung)
        {
            ketQua.DanhSachLyDoThatBai = baoCaoDanhGia.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}").ToList();
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }

        dongHoDoThoiGian.Stop();

        // Bước 3: Lưu phiên bản Dự thảo và Nhật ký lưu vết vào SQL Server
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var giaoDich = await csdl.Database.BeginTransactionAsync();
        var soPhienBanDaCo = await csdl.TimetableVersions.CountAsync(pb => pb.AcademicTermId == maNamHoc);
        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);

        var phienBanMoi = new TimetableVersion
        {
            AcademicTermId = maNamHoc,
            Name = string.IsNullOrWhiteSpace(tenPhienBanTuyChon)
                ? $"Lịch giảng dạy năm học #{soPhienBanDaCo + 1}"
                : tenPhienBanTuyChon.Trim(),
            Status = TimetableStatus.Draft,
            CreatedByUserId = maNguoiThucHien,
            CreatedAt = DateTime.UtcNow,
            SolverElapsedMs = Math.Round(dongHoDoThoiGian.Elapsed.TotalMilliseconds, 2),
            InitialSoftScore = baoCaoDanhGia.DiemPhatRangBuocMem,
            OptimizedSoftScore = baoCaoDanhGia.DiemPhatRangBuocMem,
            Notes = $"Xếp lịch học chính khóa 52 tuần cho {boiCanh.DanhMucLop.Count} lớp ({danhSachBuoiDaXep.Count} buổi học); {baoCaoDanhGia.SoTietTrong} tiết trống."
        };

        foreach (var buoiHoc in danhSachBuoiDaXep)
        {
            buoiHoc.OriginalWeek = buoiHoc.WeekNumber;
            buoiHoc.OriginalDay = buoiHoc.DayOfWeek;
            buoiHoc.OriginalPeriod = buoiHoc.StartPeriod;
            buoiHoc.OriginalRoom = buoiHoc.RoomId;
            phienBanMoi.Slots.Add(buoiHoc);
        }

        csdl.TimetableVersions.Add(phienBanMoi);
        await csdl.SaveChangesAsync();

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = maNamHoc,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBanMoi.Id,
            ActionType = "AutoGenerateAnnual",
            OldValueJson = "{}",
            NewValueJson = JsonSerializer.Serialize(new
            {
                phienBanMoi.Name,
                TongSoBuoi = phienBanMoi.Slots.Count,
                phienBanMoi.SolverElapsedMs,
                phienBanMoi.OptimizedSoftScore
            }),
            Reason = "Chạy thuật toán xếp thời khóa biểu tự động cả năm 52 tuần",
            PerformedByUserId = maNguoiThucHien,
            PerformedByName = nguoiThucHien?.FullName ?? "Hệ thống",
            Timestamp = DateTime.UtcNow
        });
        if (kemThi)
        {
            var thi = await XepThiVaoPhienBanAsync(csdl, phienBanMoi, null, maNguoiThucHien, boiCanh);
            ketQua.ThongTinThi = thi.ThongBao;
        }
        var needs = boiCanh.DanhSachPhanCong;
        int demand = needs.Sum(x=>x.TotalPeriods);
        int scheduled = danhSachBuoiDaXep.Sum(x=>x.PeriodCount);
        int exams = phienBanMoi.Slots.Count(x=>x.IsExam);
        int examDemand = needs.Count(x=>boiCanh.DanhMucMonHoc[x.SubjectId].HasFinalExam);
        ketQua.ThongTinTienDo = $"Đã xếp {scheduled}/{demand} tiết học và {exams}/{examDemand} buổi thi. Có phòng hợp lệ cho {phienBanMoi.Slots.Count}/{phienBanMoi.Slots.Count} buổi đã xếp.";
        if (kemThi)
        {
            var checks = _boKiemTraXungDot.DanhGiaToanBoThoiKhoaBieu(phienBanMoi.Slots, boiCanh, false);
            if (checks.CoXungDotCung)
            {
                ketQua.DanhSachLyDoThatBai.AddRange(checks.DanhSachXungDotCung.Select(x=>x.MoTaChiTiet));
                return ketQua;
            }
        }
        await csdl.SaveChangesAsync();
        await giaoDich.CommitAsync();

        ketQua.ThanhCong = true;
        ketQua.PhienBanLich = phienBanMoi;
        ketQua.ThoiGianGiaiMs = phienBanMoi.SolverElapsedMs;
        ketQua.DiemPhatBanDau = baoCaoDanhGia.DiemPhatRangBuocMem;
        ketQua.DiemPhatSauToiUu = baoCaoDanhGia.DiemPhatRangBuocMem;
        ketQua.SoTietTrong = baoCaoDanhGia.SoTietTrong;
        ketQua.TongSoBuoiDaTao = phienBanMoi.Slots.Count;
        return ketQua;
    }

    // ==================== DANH MỤC RIÊNG: XẾP & QUẢN LÝ LỊCH THI CHO TỪNG LỚP ====================

    public async Task<List<ScheduleSlot>> LayLichThiAsync(int maNamHoc, int? maLopHoc = null, int? maGiaoVien = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var banCongBo = await csdl.TimetableVersions
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);
        if (banCongBo is null) return new();

        var truyVan = csdl.ScheduleSlots
            .Include(b => b.ClassGroup)
            .Include(b => b.Subject)
            .Include(b => b.Teacher)
            .Include(b => b.Room)
            .Where(b => b.TimetableVersionId == banCongBo.Id && b.IsExam);

        if (maLopHoc.HasValue) truyVan = truyVan.Where(b => b.ClassGroupId == maLopHoc.Value);
        if (maGiaoVien.HasValue) truyVan = truyVan.Where(b => b.TeacherId == maGiaoVien.Value);

        return await truyVan
            .OrderBy(b => b.ClassGroup!.Code)
            .ThenBy(b => b.WeekNumber)
            .ThenBy(b => b.DayOfWeek)
            .ThenBy(b => b.StartPeriod)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> XepLichThiTuDongChoLopAsync(int maNamHoc, int? maLopHoc, int maNguoiThucHien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var banCongBo = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);
        if (banCongBo is null)
            return KetQuaXuLy.Loi("Chưa có phiên bản Thời khóa biểu chính thức được công bố để xếp lịch thi.");

        var boiCanh = await XayDungBoiCanhXepLichAsync(maNamHoc);
        return await XepThiVaoPhienBanAsync(csdl, banCongBo, maLopHoc, maNguoiThucHien, boiCanh);
    }

    private async Task<KetQuaXuLy> XepThiVaoPhienBanAsync(UngDungDbContext csdl, TimetableVersion banCongBo,
        int? maLopHoc, int maNguoiThucHien, BoiCanhXepLich boiCanh)
    {
        int maNamHoc = banCongBo.AcademicTermId;
        int tongSoTuan = Math.Max(52, boiCanh.NamHoc.TotalWeeks);
        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(boiCanh.CauHinhLich.AllowedRegularDays);

        // Xóa lịch thi cũ của lớp mục tiêu (hoặc toàn trường nếu maLopHoc == null)
        var lichThiCu = banCongBo.Slots
            .Where(b => b.IsExam && (!maLopHoc.HasValue || b.ClassGroupId == maLopHoc.Value))
            .ToList();
        if (lichThiCu.Count > 0)
        {
            csdl.ScheduleSlots.RemoveRange(lichThiCu);
            await csdl.SaveChangesAsync();
            foreach (var slotCu in lichThiCu) banCongBo.Slots.Remove(slotCu);
        }

        // Xây dựng ma trận bận từ toàn bộ buổi học & buổi thi đang có
        var lichBanLop = new HashSet<(int MaLop, int SoTuan, int Thu, int Tiet)>();
        var lichBanGiaoVien = new HashSet<(int MaGiaoVien, int SoTuan, int Thu, int Tiet)>();
        var lichBanPhong = new HashSet<(int MaPhong, int SoTuan, int Thu, int Tiet)>();

        foreach (var buoi in banCongBo.Slots.Where(b => b.Status != SlotStatus.CancelledByEvent))
        {
            for (int tiet = buoi.StartPeriod; tiet < buoi.StartPeriod + buoi.PeriodCount; tiet++)
            {
                lichBanLop.Add((buoi.ClassGroupId, buoi.WeekNumber, buoi.DayOfWeek, tiet));
                lichBanGiaoVien.Add((buoi.TeacherId, buoi.WeekNumber, buoi.DayOfWeek, tiet));
                lichBanPhong.Add((buoi.RoomId, buoi.WeekNumber, buoi.DayOfWeek, tiet));
            }
        }

        bool KhungGioThiTrong(int maLop, int maGiaoVien, int maPhong, int soTuan, int thu, int tietBatDau)
        {
            if (boiCanh.PhongBiKhoa(maPhong, soTuan, thu, tietBatDau, 2)) return false;
            if (BoKiemTraXungDotLich.KiemTraBiChanBoiLichNghi(soTuan, thu, tietBatDau, 2, boiCanh, out _))
                return false;
            if (boiCanh.DanhSachLichBan.Any(lb =>
                    lb.TeacherId == maGiaoVien && lb.IsApproved &&
                    BoKiemTraXungDotLich.KhopLichBan(lb, boiCanh.NamHoc, soTuan, thu, tietBatDau, 2)))
                return false;
            for (int tiet = tietBatDau; tiet < tietBatDau + 2; tiet++)
            {
                if (lichBanLop.Contains((maLop, soTuan, thu, tiet))) return false;
                if (lichBanGiaoVien.Contains((maGiaoVien, soTuan, thu, tiet))) return false;
                if (lichBanPhong.Contains((maPhong, soTuan, thu, tiet))) return false;
            }
            return true;
        }

        var tuanHocCuoiTheoPhanCong = banCongBo.Slots
            .Where(b => !b.IsExam && b.TeachingAssignmentId.HasValue)
            .GroupBy(b => b.TeachingAssignmentId!.Value)
            .ToDictionary(g => g.Key, g => g.Max(x => x.WeekNumber));

        var phanCongCanXepThi = boiCanh.DanhSachPhanCong
            .Where(pc => !maLopHoc.HasValue || pc.ClassGroupId == maLopHoc.Value)
            .OrderBy(pc => pc.PreferredPhase)
            .ThenBy(pc => pc.ClassGroupId)
            .ToList();

        int soBuoiThiDaXep = 0;
        var monKhongXepDuoc = new List<string>();

        foreach (var phanCong in phanCongCanXepThi)
        {
            var monHoc = boiCanh.DanhMucMonHoc[phanCong.SubjectId];
            if (!monHoc.HasFinalExam) continue;

            int sucChuaToiThieu = Math.Max(boiCanh.DanhMucLop[phanCong.ClassGroupId].StudentCount, phanCong.RequiredRoomCapacity);
            var phongThiPhuHop = boiCanh.DanhMucPhongHoc.Values
                .Where(phong => phong.IsAvailable && phong.Capacity >= sucChuaToiThieu)
                .OrderBy(phong => phong.RoomType == RoomType.LyThuyet ? 0 : 1)
                .ThenBy(phong => phong.Capacity)
                .ToList();

            int tuanMacDinh = LayKhoangTuanTheoDot(phanCong.PreferredPhase, tongSoTuan).TuanKetThuc;
            int tuanBatDauTimThi = tuanHocCuoiTheoPhanCong.GetValueOrDefault(phanCong.Id, tuanMacDinh) + 1;
            bool daXepDuocThi = false;
            var thuTuTuanTimThi = Enumerable.Range(tuanBatDauTimThi, Math.Max(0, tongSoTuan - tuanBatDauTimThi + 1));

            var nhomGvThi = LayNhomGiaoVienCungKhoa(phanCong, boiCanh);
            foreach (int soTuan in thuTuTuanTimThi)
            {
                if (daXepDuocThi) break;
                var cacThuThi = cacThuChinhKhoa;
                foreach (int thu in cacThuThi)
                {
                    if (daXepDuocThi) break;
                    int[] cacTietBatDauThi = thu == 7 ? new[] { 1, 3 } : new[] { 1, 3, 5, 7 };
                    foreach (int tietBatDau in cacTietBatDauThi)
                    {
                        if (daXepDuocThi) break;
                        if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(tietBatDau, 2, boiCanh.CauHinhLich.MorningPeriods, boiCanh.CauHinhLich.AfternoonPeriods))
                            continue;

                        foreach (var phongThi in phongThiPhuHop)
                        {
                            int gvThi = nhomGvThi.FirstOrDefault(gvId =>
                                KhungGioThiTrong(phanCong.ClassGroupId, gvId, phongThi.Id, soTuan, thu, tietBatDau));
                            if (gvThi <= 0) continue;

                            csdl.ScheduleSlots.Add(new ScheduleSlot
                            {
                                OriginalWeek=soTuan, OriginalDay=thu, OriginalPeriod=tietBatDau, OriginalRoom=phongThi.Id,
                                TimetableVersionId = banCongBo.Id,
                                TeachingAssignmentId = phanCong.Id,
                                ClassGroupId = phanCong.ClassGroupId,
                                SubjectId = phanCong.SubjectId,
                                TeacherId = gvThi,
                                RoomId = phongThi.Id,
                                WeekNumber = soTuan,
                                DayOfWeek = thu,
                                SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDau, boiCanh.CauHinhLich.MorningPeriods),
                                StartPeriod = tietBatDau,
                                PeriodCount = 2,
                                IsExam = true,
                                IsMakeup = false,
                                Status = SlotStatus.Active,
                                Notes = $"Thi {monHoc.ShortCode}"
                            });

                            for (int tiet = tietBatDau; tiet < tietBatDau + 2; tiet++)
                            {
                                lichBanLop.Add((phanCong.ClassGroupId, soTuan, thu, tiet));
                                lichBanGiaoVien.Add((gvThi, soTuan, thu, tiet));
                                lichBanPhong.Add((phongThi.Id, soTuan, thu, tiet));
                            }

                            soBuoiThiDaXep++;
                            daXepDuocThi = true;
                            break;
                        }
                    }
                }
            }

            if (!daXepDuocThi)
                monKhongXepDuoc.Add($"{boiCanh.DanhMucLop[phanCong.ClassGroupId].Code} - {monHoc.ShortCode}");
        }

        var nguoiThucHien = await csdl.Users.FindAsync(maNguoiThucHien);
        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = maNamHoc,
            EntityType = nameof(TimetableVersion),
            EntityId = banCongBo.Id,
            ActionType = "AutoScheduleExams",
            OldValueJson = JsonSerializer.Serialize(new { SoBuoiThiCu = lichThiCu.Count }),
            NewValueJson = JsonSerializer.Serialize(new { MaLop = maLopHoc, SoBuoiThiMoi = soBuoiThiDaXep }),
            Reason = maLopHoc.HasValue ? $"Xếp tự động lịch thi cho lớp #{maLopHoc}" : "Xếp tự động lịch thi cho toàn trường",
            PerformedByUserId = maNguoiThucHien,
            PerformedByName = nguoiThucHien?.FullName ?? "Phòng đào tạo",
            Timestamp = DateTime.UtcNow
        });
        await csdl.SaveChangesAsync();

        return monKhongXepDuoc.Count == 0
            ? KetQuaXuLy.Ok($"Đã xếp tự động {soBuoiThiDaXep} buổi thi hợp lệ (không xung đột).")
            : KetQuaXuLy.Ok($"Đã xếp {soBuoiThiDaXep} buổi thi. Còn {monKhongXepDuoc.Count} môn chưa tìm được phòng trống: {string.Join(", ", monKhongXepDuoc)}.");
    }

    public async Task<KetQuaXuLy> LuuLichThiThuCongAsync(int maNamHoc, ScheduleSlot thongTinLichThi, int maNguoiThucHien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var banCongBo = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Status == TimetableStatus.Published);
        if (banCongBo is null)
            return KetQuaXuLy.Loi("Chưa có phiên bản TKB công bố cho năm học này.");

        var boiCanh = await XayDungBoiCanhXepLichAsync(maNamHoc);
        thongTinLichThi.TimetableVersionId = banCongBo.Id;
        thongTinLichThi.IsExam = true;
        thongTinLichThi.IsMakeup = false;
        thongTinLichThi.Status = SlotStatus.Active;
        thongTinLichThi.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(thongTinLichThi.StartPeriod, boiCanh.CauHinhLich.MorningPeriods);

        var baoCao = _boKiemTraXungDot.KiemTraMotBuoiHoc(thongTinLichThi, banCongBo.Slots, boiCanh, laLichHocBu: false);
        if (baoCao.CoXungDotCung)
            return KetQuaXuLy.Loi("Không thể lưu lịch thi do xung đột: " + string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => x.MoTaChiTiet)));

        var monHoc = await csdl.Subjects.FindAsync(thongTinLichThi.SubjectId);
        if (string.IsNullOrWhiteSpace(thongTinLichThi.Notes) && monHoc is not null)
            thongTinLichThi.Notes = $"Thi {monHoc.ShortCode}";

        thongTinLichThi.ClassGroup = null;
        thongTinLichThi.Subject = null;
        thongTinLichThi.Teacher = null;
        thongTinLichThi.Room = null;
        thongTinLichThi.TimetableVersion = null;
        thongTinLichThi.TeachingAssignment = null;

        if (thongTinLichThi.Id == 0)
        {
            csdl.ScheduleSlots.Add(thongTinLichThi);
        }
        else
        {
            var banGhi = await csdl.ScheduleSlots.FindAsync(thongTinLichThi.Id);
            if (banGhi is null) return KetQuaXuLy.Loi("Không tìm thấy lịch thi cần sửa.");
            banGhi.ClassGroupId = thongTinLichThi.ClassGroupId;
            banGhi.SubjectId = thongTinLichThi.SubjectId;
            banGhi.TeacherId = thongTinLichThi.TeacherId;
            banGhi.RoomId = thongTinLichThi.RoomId;
            banGhi.WeekNumber = thongTinLichThi.WeekNumber;
            banGhi.DayOfWeek = thongTinLichThi.DayOfWeek;
            banGhi.SessionBlock = thongTinLichThi.SessionBlock;
            banGhi.StartPeriod = thongTinLichThi.StartPeriod;
            banGhi.PeriodCount = thongTinLichThi.PeriodCount;
            banGhi.Notes = thongTinLichThi.Notes;
        }

        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã lưu lịch thi thành công.");
    }

    public async Task<KetQuaXuLy> XoaLichThiAsync(int maBuoiThi)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var buoiThi = await csdl.ScheduleSlots.FirstOrDefaultAsync(b => b.Id == maBuoiThi && b.IsExam);
        if (buoiThi is null) return KetQuaXuLy.Loi("Không tìm thấy lịch thi.");

        csdl.ScheduleSlots.Remove(buoiThi);
        await csdl.SaveChangesAsync();
        return KetQuaXuLy.Ok("Đã xóa buổi thi khỏi danh mục.");
    }

    private static List<int> LayNhomGiaoVienCungKhoa(
        TeachingAssignment phanCong,
        BoiCanhXepLich boiCanh,
        Dictionary<int, int>? taiHienTai = null)
    {
        int khoaId = boiCanh.DanhMucMonHoc.TryGetValue(phanCong.SubjectId, out var mon)
            ? mon.DepartmentId
            : (boiCanh.DanhMucGiaoVien.TryGetValue(phanCong.TeacherId, out var gvChinh) ? gvChinh.DepartmentId : 0);

        var ketQua = new List<int>();
        if (phanCong.TeacherId > 0) ketQua.Add(phanCong.TeacherId);
        if (khoaId > 0)
        {
            ketQua.AddRange(boiCanh.DanhMucGiaoVien.Values
                .Where(g => g.DepartmentId == khoaId && g.Id != phanCong.TeacherId)
                .OrderBy(g => taiHienTai?.GetValueOrDefault(g.Id) ?? 0)
                .ThenBy(g => g.Id)
                .Select(g => g.Id));
        }
        return ketQua;
    }

    /// <summary>
    /// Chia một buổi học 4 tiết thành 2 ca (S1+S2 hoặc C1+C2, mỗi ca 2 tiết hoặc 1 tiết ở buổi cuối), hoặc giữ nguyên 3 tiết cho môn VÕ.
    /// </summary>
    private static void ThemCacCaHocTrongBuoi(
        List<ScheduleSlot> danhSachBuoiDaXep,
        TeachingAssignment phanCong,
        int soTuan,
        int thuTrongTuan,
        int tietBatDau,
        int tongSoTietTrongBuoi,
        int maPhong,
        BoiCanhXepLich boiCanh,
        int? maGiaoVienThucTe = null)
    {
        int gvId = maGiaoVienThucTe ?? phanCong.TeacherId;
        if (phanCong.SessionLength == 3)
        {
            danhSachBuoiDaXep.Add(new ScheduleSlot
            {
                TeachingAssignmentId = phanCong.Id,
                ClassGroupId = phanCong.ClassGroupId,
                SubjectId = phanCong.SubjectId,
                TeacherId = gvId,
                RoomId = maPhong,
                WeekNumber = soTuan,
                DayOfWeek = thuTrongTuan,
                SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietBatDau, boiCanh.CauHinhLich.MorningPeriods),
                StartPeriod = tietBatDau,
                PeriodCount = tongSoTietTrongBuoi,
                Status = SlotStatus.Active
            });
            return;
        }

        int soTietConLai = tongSoTietTrongBuoi;
        int tietHienTai = tietBatDau;
        while (soTietConLai > 0)
        {
            int soTietCa = Math.Min(2, soTietConLai);
            danhSachBuoiDaXep.Add(new ScheduleSlot
            {
                TeachingAssignmentId = phanCong.Id,
                ClassGroupId = phanCong.ClassGroupId,
                SubjectId = phanCong.SubjectId,
                TeacherId = gvId,
                RoomId = maPhong,
                WeekNumber = soTuan,
                DayOfWeek = thuTrongTuan,
                SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(tietHienTai, boiCanh.CauHinhLich.MorningPeriods),
                StartPeriod = tietHienTai,
                PeriodCount = soTietCa,
                Status = SlotStatus.Active
            });
            tietHienTai += soTietCa;
            soTietConLai -= soTietCa;
        }
    }

    /// <summary>
    /// Thuật toán quay lui CSP kết hợp chọn biến MRV (ưu tiên đơn vị còn ít lựa chọn hợp lệ nhất).
    /// </summary>
    private static bool GiaiMauLichBangCsp(
        HashSet<DonViBuoiHocTuan> tapChuaGan,
        Dictionary<DonViBuoiHocTuan, MauKhungBuoiHoc> mauDaChon,
        Dictionary<DonViBuoiHocTuan, List<MauKhungBuoiHoc>> mienGiaTri,
        int tuanBatDau,
        int tuanKetThuc,
        BoiCanhXepLich boiCanh,
        Func<int, int, int, int, int, int, int, bool> kiemTraKhungGioTrong,
        ref int nganSachQuayLui)
    {
        if (tapChuaGan.Count == 0) return true;
        if (nganSachQuayLui-- <= 0) return false;

        DonViBuoiHocTuan? donViItLuaChonNhat = null;
        List<MauKhungBuoiHoc>? ungVienTotNhat = null;

        foreach (var donVi in tapChuaGan)
        {
            var danhSachHopLe = LocMauKhungHopLe(donVi, mienGiaTri[donVi], mauDaChon, tuanBatDau, tuanKetThuc, boiCanh, kiemTraKhungGioTrong);
            if (danhSachHopLe.Count == 0) return false;
            if (donViItLuaChonNhat is null || danhSachHopLe.Count < ungVienTotNhat!.Count)
            {
                donViItLuaChonNhat = donVi;
                ungVienTotNhat = danhSachHopLe;
                if (danhSachHopLe.Count == 1) break;
            }
        }

        if (donViItLuaChonNhat is null || ungVienTotNhat is null) return false;

        var danhSachUuTien = SapXepUuTienMauKhung(donViItLuaChonNhat, ungVienTotNhat, mauDaChon);
        tapChuaGan.Remove(donViItLuaChonNhat);

        foreach (var mauUngVien in danhSachUuTien)
        {
            mauDaChon[donViItLuaChonNhat] = mauUngVien;
            if (GiaiMauLichBangCsp(tapChuaGan, mauDaChon, mienGiaTri, tuanBatDau, tuanKetThuc, boiCanh, kiemTraKhungGioTrong, ref nganSachQuayLui))
                return true;
            mauDaChon.Remove(donViItLuaChonNhat);
        }

        tapChuaGan.Add(donViItLuaChonNhat);
        return false;
    }

    private static List<MauKhungBuoiHoc> LocMauKhungHopLe(
        DonViBuoiHocTuan donVi,
        List<MauKhungBuoiHoc> tatCaMau,
        Dictionary<DonViBuoiHocTuan, MauKhungBuoiHoc> mauDaChon,
        int tuanBatDau,
        int tuanKetThuc,
        BoiCanhXepLich boiCanh,
        Func<int, int, int, int, int, int, int, bool> kiemTraKhungGioTrong)
    {
        var phanCong = donVi.PhanCong;
        var ketQuaHopLe = new List<MauKhungBuoiHoc>();

        foreach (var mau in tatCaMau)
        {
            bool biXungDot = false;
            foreach (var capDaChon in mauDaChon)
            {
                var mauKhac = capDaChon.Value;
                if (mauKhac.ThuTrongTuan != mau.ThuTrongTuan || mauKhac.LaBuoiSang != mau.LaBuoiSang) continue;
                var phanCongKhac = capDaChon.Key.PhanCong;
                if (phanCongKhac.ClassGroupId == phanCong.ClassGroupId ||
                    phanCongKhac.TeacherId == phanCong.TeacherId ||
                    mauKhac.MaPhong == mau.MaPhong)
                {
                    biXungDot = true;
                    break;
                }
            }
            if (biXungDot) continue;

            int tietBatDau = mau.LaBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;
            bool trongItNhatMotTuan = false;
            for (int soTuan = tuanBatDau; soTuan <= tuanKetThuc; soTuan++)
            {
                if (kiemTraKhungGioTrong(phanCong.ClassGroupId, phanCong.TeacherId, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, donVi.SoTietMoiBuoi))
                {
                    trongItNhatMotTuan = true;
                    break;
                }
            }

            if (trongItNhatMotTuan) ketQuaHopLe.Add(mau);
        }

        return ketQuaHopLe;
    }

    private static List<MauKhungBuoiHoc> SapXepUuTienMauKhung(
        DonViBuoiHocTuan donVi,
        List<MauKhungBuoiHoc> danhSachUngVien,
        Dictionary<DonViBuoiHocTuan, MauKhungBuoiHoc> mauDaChon)
    {
        int maLop = donVi.PhanCong.ClassGroupId;
        int maGiaoVien = donVi.PhanCong.TeacherId;
        int maMon = donVi.PhanCong.SubjectId;

        return danhSachUngVien.OrderBy(mau =>
        {
            bool trungMonTrongNgay = mauDaChon.Any(cap =>
                cap.Key.PhanCong.ClassGroupId == maLop &&
                cap.Key.PhanCong.SubjectId == maMon &&
                cap.Value.ThuTrongTuan == mau.ThuTrongTuan);

            int soBuoiLopTrongNgay = mauDaChon.Count(cap => cap.Key.PhanCong.ClassGroupId == maLop && cap.Value.ThuTrongTuan == mau.ThuTrongTuan);
            int soBuoiGvTrongNgay = mauDaChon.Count(cap => cap.Key.PhanCong.TeacherId == maGiaoVien && cap.Value.ThuTrongTuan == mau.ThuTrongTuan);

            return (trungMonTrongNgay ? 100 : 0) + soBuoiGvTrongNgay * 5 + soBuoiLopTrongNgay * 3 + (mau.LaBuoiSang ? 0 : 1);
        }).ToList();
    }
}
