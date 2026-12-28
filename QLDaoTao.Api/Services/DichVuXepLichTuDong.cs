using System.Diagnostics;
using System.Text.Json;
using BaiTapLon.Data;
using BaiTapLon.Models;
using Microsoft.EntityFrameworkCore;

namespace BaiTapLon.Services;

public record MucChuaXepDuoc(
    int AssignmentId,
    string MaLop,
    string MaMon,
    string TenMon,
    int SoTietThieu,
    bool ThieuThi,
    string NguyenNhan,
    string HuongXuLy);

public record TienDoXepLich(int PhanTram, string GiaiDoan, string ChiTiet);

/// <summary>
/// Kết quả trả về sau khi chạy thuật toán xếp thời khóa biểu tự động 52 tuần.
/// </summary>
public class KetQuaXepLichTuDong
{
    public bool ThanhCong { get; set; }
    public ScheduleRunStatus TrangThaiKetQua { get; set; } = ScheduleRunStatus.Failed;
    public bool HoanThanhMotPhan => TrangThaiKetQua == ScheduleRunStatus.PartialSuccess;
    public TimetableVersion? PhienBanLich { get; set; }
    public List<string> DanhSachLyDoThatBai { get; set; } = new();
    public List<string> DanhSachCanhBao { get; set; } = new();
    public List<MucChuaXepDuoc> DanhSachThieu { get; set; } = new();
    public double ThoiGianGiaiMs { get; set; }
    public int DiemPhatBanDau { get; set; }
    public int DiemPhatSauToiUu { get; set; }
    public int SoTietTrong { get; set; }
    public int SoTietDaXep { get; set; }
    public int TongTietYeuCau { get; set; }
    public int SoBuoiThiDaXep { get; set; }
    public int TongBuoiThiYeuCau { get; set; }
    public string ThongTinThi { get; set; } = "";
    public string ThongTinTienDo { get; set; } = "";
    public int TongSoBuoiDaTao { get; set; }
}

/// <summary>
/// Dịch vụ điều phối xếp thời khóa biểu tự động: CSP Backtracking + MRV, Local Search hậu kỳ và Xếp lịch thi.
/// </summary>
public class DichVuXepLichTuDong
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SemaphoreSlim> TermRunLocks = new();
    private readonly IDbContextFactory<UngDungDbContext> _nhaMayDb;
    private readonly DichVuDaoTaoVaRangBuoc _dichVuDaoTao;
    private readonly BoKiemTraXungDotLich _boKiemTraXungDot;
    private readonly ToiUuLichLocalSearch _localSearch;
    private readonly BoXepLichThi _boXepLichThi;

    public DichVuXepLichTuDong(
        IDbContextFactory<UngDungDbContext> nhaMayDb,
        DichVuDaoTaoVaRangBuoc dichVuDaoTao,
        BoKiemTraXungDotLich boKiemTraXungDot,
        ToiUuLichLocalSearch? localSearch = null,
        BoXepLichThi? boXepLichThi = null)
    {
        _nhaMayDb = nhaMayDb;
        _dichVuDaoTao = dichVuDaoTao;
        _boKiemTraXungDot = boKiemTraXungDot;
        _localSearch = localSearch ?? new ToiUuLichLocalSearch();
        _boXepLichThi = boXepLichThi ?? new BoXepLichThi(nhaMayDb, boKiemTraXungDot);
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
    public async Task<BoiCanhXepLich> XayDungBoiCanhXepLichAsync(int maNamHoc, int? planId = null)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var namHoc = await csdl.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == maNamHoc)
                     ?? new AcademicTerm { Id = maNamHoc, TotalWeeks = 52 };
        var cauHinh = await csdl.ScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.AcademicTermId == maNamHoc)
                      ?? new ScheduleConfig { AcademicTermId = maNamHoc };

        var teacherSubjects = await csdl.TeacherSubjects.AsNoTracking().ToListAsync();
        var chuyenMonMap = teacherSubjects
            .GroupBy(ts => ts.SubjectId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.TeacherId).ToHashSet());

        var lessons = await csdl.Lessons.AsNoTracking()
            .OrderBy(l => l.SubjectId)
            .ThenBy(l => l.OrderIndex)
            .ToListAsync();
        var baiHocTheoMon = lessons.GroupBy(l => l.SubjectId).ToDictionary(g => g.Key, g => g.ToList());

        var teacherLessons = await csdl.TeacherLessons.AsNoTracking().ToListAsync();
        var gvTheoBai = teacherLessons
            .GroupBy(tl => tl.LessonId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.IsPrimary).ThenBy(x => x.TeacherId).ToList());

        TimetablePlan? dotXep = planId.HasValue
            ? await csdl.TimetablePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId.Value && p.AcademicTermId == maNamHoc)
            : null;

        var danhSachDot = await csdl.StudyPhases.AsNoTracking()
            .Where(p => p.AcademicTermId == maNamHoc)
            .OrderBy(p => p.PhaseNumber)
            .ToListAsync();

        var danhSachLop = await csdl.ClassGroups.AsNoTracking().ToDictionaryAsync(lop => lop.Id);
        var quanHeLop = await csdl.ClassRelations.AsNoTracking().ToListAsync();
        var tapLopXungDot = XayDungTapLopXungDot(danhSachLop.Values, quanHeLop);
        var nghiRiengLop = await csdl.ClassLeaveEvents.AsNoTracking()
            .Where(sk => sk.AcademicTermId == maNamHoc && sk.IsApproved)
            .ToListAsync();

        return new BoiCanhXepLich
        {
            NamHoc = namHoc,
            CauHinhLich = cauHinh,
            DanhMucLop = danhSachLop,
            RoomClosures = await csdl.RoomClosures.AsNoTracking().Where(x => x.AcademicTermId == maNamHoc).ToListAsync(),
            DanhMucGiaoVien = await csdl.Teachers.AsNoTracking().ToDictionaryAsync(gv => gv.Id),
            DanhMucMonHoc = await csdl.Subjects.AsNoTracking().Include(mon => mon.Department).ToDictionaryAsync(mon => mon.Id),
            DanhMucPhongHoc = await csdl.Rooms.AsNoTracking().ToDictionaryAsync(phong => phong.Id),
            DanhSachLichBan = await csdl.TeacherUnavailabilities.AsNoTracking()
                .Where(lb => lb.AcademicTermId == maNamHoc && lb.IsApproved)
                .ToListAsync(),
            DanhSachPhanCong = await csdl.TeachingAssignments.AsNoTracking()
                .Where(pc => pc.AcademicTermId == maNamHoc)
                .ToListAsync(),
            DanhSachSuKienNam = await csdl.AnnualCalendarEvents.AsNoTracking()
                .Where(sk => sk.AcademicTermId == maNamHoc)
                .ToListAsync(),
            ChuyenMonGiaoVien = chuyenMonMap,
            DanhSachDotHoc = danhSachDot,
            TapLopXungDot = tapLopXungDot,
            DanhSachNghiRiengLop = nghiRiengLop,
            BaiHocTheoMon = baiHocTheoMon,
            GiaoVienTheoBaiHoc = gvTheoBai,
            DotXepHienTai = dotXep
        };
    }

    public static Dictionary<int, HashSet<int>> XayDungTapLopXungDot(
        IEnumerable<ClassGroup> danhSachLop,
        IEnumerable<ClassRelation> quanHeLop)
    {
        var childrenMap = new Dictionary<int, HashSet<int>>();
        var allNodes = new HashSet<int>();
        void AddChild(int parent, int child)
        {
            if (parent == child || parent <= 0 || child <= 0) return;
            allNodes.Add(parent);
            allNodes.Add(child);
            if (!childrenMap.TryGetValue(parent, out var set)) childrenMap[parent] = set = new HashSet<int>();
            set.Add(child);
        }
        foreach (var lop in danhSachLop)
        {
            if (lop.Id > 0) allNodes.Add(lop.Id);
            if (lop.ParentClassId.HasValue)
                AddChild(lop.ParentClassId.Value, lop.Id);
        }
        foreach (var qh in quanHeLop)
            AddChild(qh.ParentClassId, qh.ChildClassId);

        // Với mỗi lớp u: sub[u] = {u} ∪ toàn bộ lớp con/cháu (theo hướng cha -> con).
        var sub = new Dictionary<int, HashSet<int>>();
        foreach (var node in allNodes)
        {
            var visited = new HashSet<int> { node };
            var queue = new Queue<int>();
            queue.Enqueue(node);
            while (queue.TryDequeue(out var cur))
            {
                if (!childrenMap.TryGetValue(cur, out var kids)) continue;
                foreach (var k in kids)
                    if (visited.Add(k)) queue.Enqueue(k);
            }
            sub[node] = visited;
        }

        // Hai lớp xung đột khi tập sinh viên (chính nó + con/cháu) giao nhau:
        // bắt đủ cha-con, 2-hop (LopGhep <-> LopTach) và 2 lớp ghép có chung lớp con,
        // nhưng KHÔNG kéo các lớp anh em độc lập (B8 vs B9, B1.1 vs B1.2).
        var adj = new Dictionary<int, HashSet<int>>();
        void AddConflict(int a, int b)
        {
            if (!adj.TryGetValue(a, out var sa)) adj[a] = sa = new HashSet<int>();
            sa.Add(b);
            if (!adj.TryGetValue(b, out var sb)) adj[b] = sb = new HashSet<int>();
            sb.Add(a);
        }
        var nodeList = allNodes.ToList();
        for (int i = 0; i < nodeList.Count; i++)
        {
            int u = nodeList[i];
            var subU = sub[u];
            for (int j = i + 1; j < nodeList.Count; j++)
            {
                int v = nodeList[j];
                if (subU.Overlaps(sub[v]))
                    AddConflict(u, v);
            }
        }
        return adj;
    }

    /// <summary>
    /// Quy đổi Đợt học (1..9) sang khoảng tuần học tương ứng (ưu tiên đọc từ bảng DotHocNamHoc trong CSDL).
    /// </summary>
    public static (int TuanBatDau, int TuanKetThuc) LayKhoangTuanTheoDot(
        int dotHoc,
        int tongSoTuan,
        List<StudyPhase>? danhSachDotHoc = null)
    {
        int maxTuan = Math.Max(1, tongSoTuan);
        if (danhSachDotHoc is { Count: > 0 })
        {
            var dot = danhSachDotHoc.FirstOrDefault(d => d.PhaseNumber == dotHoc);
            if (dot is not null)
            {
                int b = Math.Clamp(dot.StartWeek, 1, maxTuan);
                int k = Math.Clamp(dot.EndWeek, b, maxTuan);
                return (b, k);
            }
        }

        int tuanToiDa = maxTuan;
        return dotHoc switch
        {
            1 => (1, Math.Min(15, tuanToiDa)),
            2 => (1, Math.Min(7, tuanToiDa)),
            3 => (Math.Min(8, tuanToiDa), Math.Min(15, tuanToiDa)),
            9 => (Math.Min(17, tuanToiDa), Math.Min(19, tuanToiDa)),
            4 => (Math.Min(20, tuanToiDa), Math.Min(25, tuanToiDa)),
            5 => (Math.Min(29, tuanToiDa), Math.Min(33, tuanToiDa)),
            6 => (Math.Min(34, tuanToiDa), Math.Min(38, tuanToiDa)),
            7 => (Math.Min(39, tuanToiDa), Math.Min(42, tuanToiDa)),
            8 => (Math.Min(43, tuanToiDa), Math.Min(47, tuanToiDa)),
            _ => (1, Math.Min(47, tuanToiDa))
        };
    }

    /// <summary>
    /// Chạy thuật toán xếp lịch học chính khóa tự động cho cả năm 52 tuần (lịch thi được tách ra xếp riêng theo từng lớp).
    /// </summary>
    public async Task<KetQuaXepLichTuDong> XepLichTuDongCaNamAsync(
        int maNamHoc,
        int maNguoiThucHien,
        string? tenPhienBanTuyChon = null,
        bool kemThi = true,
        int? maPhienBanGiuNguyen = null,
        int? tuTuan = null,
        bool choPhepMoRongDot = false,
        IProgress<TienDoXepLich>? progress = null,
        CancellationToken ct = default,
        int? planId = null)
    {
        var gate = TermRunLocks.GetOrAdd(maNamHoc, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, ct))
            return new KetQuaXepLichTuDong { DanhSachLyDoThatBai = ["Đang có tác vụ xếp lịch cho năm học này."] };
        try
        {
            return await XepLichNoiBoAsync(maNamHoc, maNguoiThucHien, tenPhienBanTuyChon, kemThi,
                maPhienBanGiuNguyen, tuTuan, choPhepMoRongDot, progress, ct, planId);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<KetQuaXepLichTuDong> XepLichNoiBoAsync(
        int maNamHoc, int maNguoiThucHien, string? tenPhienBanTuyChon, bool kemThi,
        int? maPhienBanGiuNguyen, int? tuTuan, bool choPhepMoRongDot,
        IProgress<TienDoXepLich>? progress, CancellationToken ct, int? planId)
    {
        var dongHoDoThoiGian = Stopwatch.StartNew();
        var ketQua = new KetQuaXepLichTuDong();

        progress?.Report(new TienDoXepLich(5, "Kiểm tra dữ liệu đầu vào", "Đang rà soát danh mục, phòng học và phân công..."));

        var boiCanh = await XayDungBoiCanhXepLichAsync(maNamHoc, planId);
        TimetablePlan? requestedPlan = null;
        HashSet<int>? scope = null;
        if (planId.HasValue)
        {
            await using var db = await _nhaMayDb.CreateDbContextAsync(ct);
            requestedPlan = await db.TimetablePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId.Value && p.AcademicTermId == maNamHoc, ct);
            if (requestedPlan is null || requestedPlan.CurrentStep != WorkflowStep.XepTuDong || !requestedPlan.IsTeacherAssignmentLocked)
            {
                ketQua.DanhSachLyDoThatBai.Add("Đợt chưa ở bước Xếp tự động hoặc chưa khóa phân công.");
                return ketQua;
            }
            scope = await DichVuTienTrinhVaKhaThi.LayPhamViLopAsync(db, requestedPlan);
            if (scope.Count == 0 || !boiCanh.DanhSachPhanCong.Any(a => scope.Contains(a.ClassGroupId)) ||
                boiCanh.DanhSachPhanCong.Any(a => scope.Contains(a.ClassGroupId) && !a.IsTeacherAssigned))
            {
                ketQua.DanhSachLyDoThatBai.Add("Đợt chưa có lớp, phân năm hoặc phân công giảng viên đầy đủ.");
                return ketQua;
            }
            var mergedRelations = await db.ClassRelations.AsNoTracking().Where(r => r.RelationType == ClassRelationType.GhepLop).ToListAsync(ct);
            if (mergedRelations.Any(r => scope.Contains(r.ParentClassId) && !scope.Contains(r.ChildClassId) &&
                boiCanh.DanhSachPhanCong.Any(a => a.ClassGroupId == r.ParentClassId)))
            {
                ketQua.DanhSachLyDoThatBai.Add("Đợt phải bao gồm đầy đủ các lớp thành viên của lớp ghép liên quan.");
                return ketQua;
            }
            if (boiCanh.DanhSachPhanCong.Any(a => !scope.Contains(a.ClassGroupId)))
            {
                var publishedId = await db.TimetableVersions.Where(v => v.AcademicTermId == maNamHoc && v.Status == TimetableStatus.Published)
                    .Select(v => (int?)v.Id).FirstOrDefaultAsync(ct);
                if (publishedId.HasValue && maPhienBanGiuNguyen.HasValue && maPhienBanGiuNguyen != publishedId)
                {
                    ketQua.DanhSachLyDoThatBai.Add("Xếp riêng đợt phải kế thừa từ lịch chính thức hiện hành.");
                    return ketQua;
                }
                maPhienBanGiuNguyen = publishedId ?? maPhienBanGiuNguyen;
            }
        }
        var assignmentsToSchedule = boiCanh.DanhSachPhanCong.Where(a => scope == null || scope.Contains(a.ClassGroupId)).ToList();
        if (assignmentsToSchedule.Count == 0)
        {
            ketQua.DanhSachLyDoThatBai.Add("Phạm vi đã chọn chưa có học phần cần xếp.");
            return ketQua;
        }
        var loiDauVao = await _dichVuDaoTao.KiemTraDuLieuDauVaoXepLichAsync(maNamHoc, scope);
        if (loiDauVao.Count > 0)
        {
            ketQua.DanhSachLyDoThatBai = loiDauVao;
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }
        int tongSoTuan = Math.Max(1, boiCanh.NamHoc.TotalWeeks);
        var cacThuChinhKhoa = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(boiCanh.CauHinhLich.AllowedRegularDays);

        bool cheDoGiuTuanTruoc = maPhienBanGiuNguyen is > 0 && tuTuan is >= 2;
        bool cheDoGiuBanNen = maPhienBanGiuNguyen is > 0;
        int mocTuan = cheDoGiuTuanTruoc ? Math.Clamp(tuTuan!.Value, 2, tongSoTuan) : 1;

        // Ma trận đánh dấu bận toàn năm cho Lớp, Giáo viên và Phòng học theo bộ (Mã, Tuần, Thứ, Tiết)
        var lichBanLop = new HashSet<(int MaLop, int SoTuan, int Thu, int Tiet)>();
        var lichBanGiaoVien = new HashSet<(int MaGiaoVien, int SoTuan, int Thu, int Tiet)>();
        var lichBanPhong = new HashSet<(int MaPhong, int SoTuan, int Thu, int Tiet)>();

        bool KiemTraKhungGioTrong(int maLop, int maGiaoVien, int maPhong, int soTuan, int thu, int tietBatDau, int soTiet)
        {
            if (!boiCanh.TrongNamHoc(soTuan, thu)) return false;
            if (boiCanh.PhongBiKhoa(maPhong, soTuan, thu, tietBatDau, soTiet)) return false;
            if (BoKiemTraXungDotLich.KiemTraBiChanBoiLichNghi(soTuan, thu, tietBatDau, soTiet, boiCanh, out _))
                return false;
            if (boiCanh.TimNghiRiengLop(maLop, soTuan, thu) is not null)
                return false;

            if (boiCanh.DanhSachLichBan.Any(lb =>
                    lb.TeacherId == maGiaoVien && lb.IsApproved &&
                    BoKiemTraXungDotLich.KhopLichBan(lb, boiCanh.NamHoc, soTuan, thu, tietBatDau, soTiet)))
                return false;

            for (int tiet = tietBatDau; tiet < tietBatDau + soTiet; tiet++)
            {
                if (lichBanLop.Contains((maLop, soTuan, thu, tiet))) return false;
                if (boiCanh.TapLopXungDot.TryGetValue(maLop, out var lopLq))
                {
                    foreach (var lqId in lopLq)
                        if (lichBanLop.Contains((lqId, soTuan, thu, tiet))) return false;
                }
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
        var soTietDaHocTheoPhanCong = new Dictionary<int, int>();
        var taiGvTheoNhomToanNam = new Dictionary<int, int>();
        var mauCuTheoPhanCong = new Dictionary<int, List<MauKhungBuoiHoc>>();
        TimetableVersion? phienBanNguon = null;
        var temporaryLocked = new List<ScheduleSlot>();

        if (cheDoGiuBanNen)
        {
            await using var csdlNguon = await _nhaMayDb.CreateDbContextAsync();
            phienBanNguon = await csdlNguon.TimetableVersions
                .AsNoTracking()
                .Include(pb => pb.Slots)
                .FirstOrDefaultAsync(pb => pb.Id == maPhienBanGiuNguyen!.Value && pb.AcademicTermId == maNamHoc);

            if (phienBanNguon is null)
            {
                ketQua.DanhSachLyDoThatBai.Add("Không tìm thấy phiên bản nguồn để giữ nguyên các buổi học/khóa.");
                ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
                return ketQua;
            }

            var buoiDongBang = phienBanNguon.Slots
                .Where(s => (scope != null && !scope.Contains(s.ClassGroupId)) ||
                            (s.Status != SlotStatus.CancelledByEvent &&
                            (cheDoGiuTuanTruoc ? (s.WeekNumber < mocTuan || s.IsLocked) : s.IsLocked)))
                .OrderBy(s => s.WeekNumber)
                .ThenBy(s => s.DayOfWeek)
                .ThenBy(s => s.StartPeriod)
                .ToList();

            foreach (var s in buoiDongBang)
            {
                var banSao = new ScheduleSlot
                {
                    TeachingAssignmentId = s.TeachingAssignmentId,
                    LessonId = s.LessonId,
                    ClassGroupId = s.ClassGroupId,
                    SubjectId = s.SubjectId,
                    TeacherId = s.TeacherId,
                    SecondProctorId = s.SecondProctorId,
                    RoomId = s.RoomId,
                    WeekNumber = s.WeekNumber,
                    DayOfWeek = s.DayOfWeek,
                    SessionBlock = s.SessionBlock,
                    StartPeriod = s.StartPeriod,
                    PeriodCount = s.PeriodCount,
                    IsExam = s.IsExam,
                    IsMakeup = s.IsMakeup,
                    ReplacedSlotId = s.ReplacedSlotId,
                    EmergencyEventId = s.EmergencyEventId,
                    Status = s.Status,
                    Notes = s.Notes,
                    SpecificDate = s.SpecificDate,
                    IsLocked = s.IsLocked,
                    OriginalWeek = s.OriginalWeek ?? s.WeekNumber,
                    OriginalDay = s.OriginalDay ?? s.DayOfWeek,
                    OriginalPeriod = s.OriginalPeriod ?? s.StartPeriod,
                    OriginalRoom = s.OriginalRoom ?? s.RoomId
                };
                if (scope != null && !scope.Contains(s.ClassGroupId) && !banSao.IsLocked)
                {
                    banSao.IsLocked = true;
                    temporaryLocked.Add(banSao);
                }
                danhSachBuoiDaXep.Add(banSao);
                if (banSao.Status == SlotStatus.CancelledByEvent) continue;
                DanhDauDaXep(banSao.ClassGroupId, banSao.TeacherId, banSao.RoomId, banSao.WeekNumber, banSao.DayOfWeek, banSao.StartPeriod, banSao.PeriodCount);
                if (banSao.SecondProctorId.HasValue)
                    for (int period = banSao.StartPeriod; period < banSao.StartPeriod + banSao.PeriodCount; period++)
                        lichBanGiaoVien.Add((banSao.SecondProctorId.Value, banSao.WeekNumber, banSao.DayOfWeek, period));
                taiGvTheoNhomToanNam[banSao.TeacherId] = taiGvTheoNhomToanNam.GetValueOrDefault(banSao.TeacherId) + banSao.PeriodCount;

                if (!banSao.IsExam && banSao.TeachingAssignmentId is int pcId)
                {
                    soTietDaHocTheoPhanCong[pcId] = soTietDaHocTheoPhanCong.GetValueOrDefault(pcId) + banSao.PeriodCount;
                    tuanHocCuoiTheoPhanCong[pcId] = Math.Max(tuanHocCuoiTheoPhanCong.GetValueOrDefault(pcId), banSao.WeekNumber);
                }
            }

            mauCuTheoPhanCong = buoiDongBang
                .Where(s => !s.IsExam && s.TeachingAssignmentId.HasValue)
                .GroupBy(s => s.TeachingAssignmentId!.Value)
                .ToDictionary(
                    g => g.Key,
                    g => g.GroupBy(s => new MauKhungBuoiHoc(
                            s.DayOfWeek,
                            s.StartPeriod <= boiCanh.CauHinhLich.MorningPeriods,
                            s.RoomId))
                        .OrderByDescending(x => x.Count())
                        .Select(x => x.Key)
                        .ToList());
        }

        progress?.Report(new TienDoXepLich(15, "Xếp lịch học chính khóa", "Đang chạy CSP Backtracking + MRV theo từng đợt học..."));

        // Bước 1: Duyệt từng Đợt học (PreferredPhase 1..9) để xếp phần tiết còn lại từ tuần bắt đầu (hoặc mốc giữ nguyên)
        var tatCaDot = assignmentsToSchedule.GroupBy(pc => pc.PreferredPhase).OrderBy(g => g.Key).ToList();
        int dotIndex = 0;
        foreach (var nhomTheoDot in tatCaDot)
        {
            if (ct.IsCancellationRequested)
            {
                ketQua.TrangThaiKetQua = ScheduleRunStatus.Failed;
                ketQua.DanhSachLyDoThatBai.Add("Tác vụ xếp lịch đã bị hủy theo yêu cầu.");
                ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
                return ketQua;
            }
            dotIndex++;
            progress?.Report(new TienDoXepLich(15 + (int)(35.0 * dotIndex / Math.Max(1, tatCaDot.Count)), "Xếp lịch học chính khóa", $"Đang xếp Đợt {nhomTheoDot.Key} ({dotIndex}/{tatCaDot.Count})..."));

            var (tuanBatDauGoc, tuanKetThucGoc) = LayKhoangTuanTheoDot(nhomTheoDot.Key, tongSoTuan, boiCanh.DanhSachDotHoc);
            var phanCongTrongDot = nhomTheoDot
                .OrderBy(pc => pc.Priority)
                .ThenByDescending(pc => pc.PeriodsPerWeek)
                .ThenBy(pc => pc.RequiredRoomType == RoomType.LyThuyet ? 1 : 0)
                .ToList();

            var soTietConLaiTheoPhanCong = phanCongTrongDot.ToDictionary(
                pc => pc.Id,
                pc => Math.Max(0, pc.TotalPeriods - soTietDaHocTheoPhanCong.GetValueOrDefault(pc.Id)));

            foreach (var pcThuCong in phanCongTrongDot.Where(pc => pc.IsManualOnly && soTietConLaiTheoPhanCong[pc.Id] > 0))
            {
                var maL = boiCanh.DanhMucLop.TryGetValue(pcThuCong.ClassGroupId, out var l) ? l.Code : $"Lớp#{pcThuCong.ClassGroupId}";
                var maM = boiCanh.DanhMucMonHoc.TryGetValue(pcThuCong.SubjectId, out var m) ? m.ShortCode : $"Môn#{pcThuCong.SubjectId}";
                ketQua.DanhSachCanhBao.Add($"Môn xếp thủ công {maL} - {maM} còn thiếu {soTietConLaiTheoPhanCong[pcThuCong.Id]} tiết chưa khóa ở bước 5.");
            }

            var phanCongCanXep = phanCongTrongDot
                .Where(pc => !pc.IsManualOnly && soTietConLaiTheoPhanCong[pc.Id] > 0)
                .ToList();
            if (phanCongCanXep.Count == 0) continue;

            int tuanBatDau = cheDoGiuTuanTruoc ? Math.Max(tuanBatDauGoc, mocTuan) : tuanBatDauGoc;
            int tuanKetThuc = tuanBatDau <= tuanKetThucGoc
                ? tuanKetThucGoc
                : Math.Min(tongSoTuan, tuanBatDau + Math.Max(2, tuanKetThucGoc - tuanBatDauGoc));

            // Đảm bảo môn có môn tiên quyết luôn xếp sau tuần kết thúc của môn tiên quyết
            int tuanToiThieuChoDot = tuanBatDau;
            foreach (var pc in phanCongCanXep)
            {
                if (boiCanh.DanhMucMonHoc.TryGetValue(pc.SubjectId, out var mon) && mon.PrerequisiteSubjectId is int preId)
                {
                    var prePc = boiCanh.DanhSachPhanCong.FirstOrDefault(x => x.ClassGroupId == pc.ClassGroupId && x.SubjectId == preId);
                    if (prePc is not null && tuanHocCuoiTheoPhanCong.TryGetValue(prePc.Id, out var preLast))
                        tuanToiThieuChoDot = Math.Max(tuanToiThieuChoDot, preLast + 1);
                }
            }
            if (tuanToiThieuChoDot > tuanBatDau && tuanToiThieuChoDot <= tuanKetThuc)
                tuanBatDau = tuanToiThieuChoDot;

            // Tạo danh sách các đơn vị buổi học cần xếp trong tuần
            var cacDonViBuoiHoc = new List<DonViBuoiHocTuan>();
            foreach (var phanCong in phanCongCanXep)
            {
                int soTietMoiBuoi = phanCong.SessionLength == 3 ? 3 : (phanCong.SessionLength == 1 ? 1 : Math.Min(4, boiCanh.CauHinhLich.MorningPeriods));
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

            // Chạy CSP Backtracking tìm mẫu lịch tuần đẹp (ưu tiên bám sát khung cũ nếu là môn học dở từ tuần trước)
            var tapChuaGan = new HashSet<DonViBuoiHocTuan>(cacDonViBuoiHoc);
            int nganSachQuayLui = 15_000;
            bool timDuocMauTuan = GiaiMauLichBangCsp(
                tapChuaGan, mauDaChon, mienGiaTri, tuanBatDau, tuanKetThuc, boiCanh, KiemTraKhungGioTrong, ref nganSachQuayLui, mauCuTheoPhanCong);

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
            else if (cheDoGiuTuanTruoc)
            {
                foreach (var pc in phanCongCanXep)
                {
                    if (mauCuTheoPhanCong.TryGetValue(pc.Id, out var dsCu) && dsCu.Count > 0)
                        mauTheoPhanCong[pc.Id] = dsCu;
                }
            }

            // Trải lịch từ tuần bắt đầu đến tuần kết thúc của đợt theo đúng số tiết còn thiếu
            var taiGvTheoNhom = new Dictionary<int, int>(taiGvTheoNhomToanNam);

            for (int soTuan = tuanBatDau; soTuan <= tuanKetThuc; soTuan++)
            {
                if (phanCongCanXep.All(pc => soTietConLaiTheoPhanCong[pc.Id] <= 0)) break;
                foreach (var phanCong in phanCongCanXep)
                {
                    if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) continue;
                    if (!mauTheoPhanCong.TryGetValue(phanCong.Id, out var dsMau)) continue;
                    var nhomGv = LayNhomGiaoVienDuChuyenMon(phanCong, boiCanh, taiGvTheoNhom);

                    foreach (var mau in dsMau)
                    {
                        if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                        int soTietToiDaBuoi = phanCong.SessionLength == 3 ? 3 : (phanCong.SessionLength == 1 ? 1 : Math.Min(4, boiCanh.CauHinhLich.MorningPeriods));
                        int soTietCanXep = Math.Min(soTietToiDaBuoi, soTietConLaiTheoPhanCong[phanCong.Id]);
                        int tietBatDau = mau.LaBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;

                        int gvChon = nhomGv.FirstOrDefault(gvId =>
                            KiemTraKhungGioTrong(phanCong.ClassGroupId, gvId, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep));
                        if (gvChon > 0)
                        {
                            ThemCacCaHocTrongBuoi(danhSachBuoiDaXep, phanCong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep, mau.MaPhong, boiCanh, gvChon);
                            DanhDauDaXep(phanCong.ClassGroupId, gvChon, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep);
                            taiGvTheoNhom[gvChon] = taiGvTheoNhom.GetValueOrDefault(gvChon) + soTietCanXep;
                            taiGvTheoNhomToanNam[gvChon] = taiGvTheoNhomToanNam.GetValueOrDefault(gvChon) + soTietCanXep;
                            soTietConLaiTheoPhanCong[phanCong.Id] -= soTietCanXep;
                            tuanHocCuoiTheoPhanCong[phanCong.Id] = Math.Max(tuanHocCuoiTheoPhanCong.GetValueOrDefault(phanCong.Id), soTuan);
                        }
                    }
                }
            }

            // Nếu giữ tuần trước mà vẫn còn tiết do sự kiện nghỉ nhiều ngày, nới tiếp theo mẫu cũ sang tối đa 3 tuần kế tiếp (giữ < 48 để dành tuần 48 thi cuối năm)
            if (cheDoGiuTuanTruoc && phanCongCanXep.Any(pc => soTietConLaiTheoPhanCong[pc.Id] > 0))
            {
                int tuanNoiToiDa = Math.Min(Math.Min(47, tongSoTuan), tuanKetThuc + 4);
                for (int soTuan = tuanKetThuc + 1; soTuan <= tuanNoiToiDa; soTuan++)
                {
                    if (phanCongCanXep.All(pc => soTietConLaiTheoPhanCong[pc.Id] <= 0)) break;
                    foreach (var phanCong in phanCongCanXep)
                    {
                        if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) continue;
                        if (!mauTheoPhanCong.TryGetValue(phanCong.Id, out var dsMau)) continue;
                        var nhomGv = LayNhomGiaoVienDuChuyenMon(phanCong, boiCanh, taiGvTheoNhom);

                        foreach (var mau in dsMau)
                        {
                            if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                            int soTietToiDaBuoi = phanCong.SessionLength == 3 ? 3 : (phanCong.SessionLength == 1 ? 1 : Math.Min(4, boiCanh.CauHinhLich.MorningPeriods));
                            int soTietCanXep = Math.Min(soTietToiDaBuoi, soTietConLaiTheoPhanCong[phanCong.Id]);
                            int tietBatDau = mau.LaBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;

                            int gvChon = nhomGv.FirstOrDefault(gvId =>
                                KiemTraKhungGioTrong(phanCong.ClassGroupId, gvId, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep));
                            if (gvChon > 0)
                            {
                                ThemCacCaHocTrongBuoi(danhSachBuoiDaXep, phanCong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep, mau.MaPhong, boiCanh, gvChon);
                                DanhDauDaXep(phanCong.ClassGroupId, gvChon, mau.MaPhong, soTuan, mau.ThuTrongTuan, tietBatDau, soTietCanXep);
                                taiGvTheoNhom[gvChon] = taiGvTheoNhom.GetValueOrDefault(gvChon) + soTietCanXep;
                                taiGvTheoNhomToanNam[gvChon] = taiGvTheoNhomToanNam.GetValueOrDefault(gvChon) + soTietCanXep;
                                soTietConLaiTheoPhanCong[phanCong.Id] -= soTietCanXep;
                                tuanHocCuoiTheoPhanCong[phanCong.Id] = Math.Max(tuanHocCuoiTheoPhanCong.GetValueOrDefault(phanCong.Id), soTuan);
                            }
                        }
                    }
                }
            }

            // Xếp vét các tiết còn thiếu (mặc định giữ trong phạm vi đợt học; chỉ mở rộng ngoài đợt khi choPhepMoRongDot = true)
            int tuanSanTuanVet = cheDoGiuTuanTruoc ? Math.Max(tuanBatDau, mocTuan) : tuanBatDau;
            var thuUngVienVet = boiCanh.CauHinhLich.AllowSaturdayMakeup && !cacThuChinhKhoa.Contains(7)
                ? cacThuChinhKhoa.Concat([7]).ToList()
                : cacThuChinhKhoa;
            if (boiCanh.CauHinhLich.AllowSunday && !thuUngVienVet.Contains(8))
                thuUngVienVet = thuUngVienVet.Concat([8]).ToList();

            foreach (var phanCong in phanCongCanXep)
            {
                if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) continue;
                var nhomGv = LayNhomGiaoVienDuChuyenMon(phanCong, boiCanh, taiGvTheoNhom);

                int sucChuaToiThieu = Math.Max(boiCanh.DanhMucLop[phanCong.ClassGroupId].StudentCount, phanCong.RequiredRoomCapacity);
                var phongPhuHop = boiCanh.DanhMucPhongHoc.Values
                    .Where(phong => phong.IsAvailable &&
                                    phong.Capacity >= sucChuaToiThieu &&
                                    DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(phanCong.RequiredRoomType, phong.RoomType))
                    .OrderBy(phong => phong.RoomType == phanCong.RequiredRoomType ? 0 : 1)
                    .ThenBy(phong => phong.Capacity - sucChuaToiThieu)
                    .ToList();

                var danhSachTuanTrongDot = Enumerable.Range(tuanBatDau, Math.Max(0, tuanKetThuc - tuanBatDau + 1))
                    .Where(w => w >= tuanSanTuanVet && w <= tongSoTuan)
                    .ToList();
                var cacTuanUngVien = choPhepMoRongDot
                    ? danhSachTuanTrongDot
                        .Concat(Enumerable.Range(tuanKetThuc + 1, Math.Max(0, Math.Min(47, tongSoTuan) - tuanKetThuc)))
                        .Concat(Enumerable.Range(cheDoGiuTuanTruoc ? mocTuan : 1, Math.Max(0, Math.Min(48, tongSoTuan) - (cheDoGiuTuanTruoc ? mocTuan : 1) + 1)))
                        .Where(w => w >= (cheDoGiuTuanTruoc ? mocTuan : 1) && w <= tongSoTuan)
                        .Distinct()
                        .ToList()
                    : danhSachTuanTrongDot;

                foreach (int soTuan in cacTuanUngVien)
                {
                    if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                    foreach (int thu in thuUngVienVet)
                    {
                        if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                        bool laThuBayBu = thu == 7 && !cacThuChinhKhoa.Contains(7);
                        bool laChuNhatBu = thu == 8 && !cacThuChinhKhoa.Contains(8);
                        foreach (bool laBuoiSang in new[] { true, false })
                        {
                            if (soTietConLaiTheoPhanCong[phanCong.Id] <= 0) break;
                            if (laThuBayBu)
                            {
                                var caChoPhep = boiCanh.CauHinhLich.SaturdayAllowedSessions;
                                if (laBuoiSang && !caChoPhep.Contains("Sang", StringComparison.OrdinalIgnoreCase)) continue;
                                if (!laBuoiSang && !caChoPhep.Contains("Chieu", StringComparison.OrdinalIgnoreCase)) continue;
                            }
                            int tietDauBuoi = laBuoiSang ? 1 : boiCanh.CauHinhLich.MorningPeriods + 1;
                            int tongTietBuoi = laBuoiSang ? boiCanh.CauHinhLich.MorningPeriods : boiCanh.CauHinhLich.AfternoonPeriods;
                            int soTietBuoiChuan = phanCong.SessionLength == 3 ? 3 : (phanCong.SessionLength == 1 ? 1 : Math.Min(4, tongTietBuoi));
                            int soTietMuonXep = Math.Min(soTietBuoiChuan, soTietConLaiTheoPhanCong[phanCong.Id]);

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

                                        int demTruoc = danhSachBuoiDaXep.Count;
                                        ThemCacCaHocTrongBuoi(danhSachBuoiDaXep, phanCong, soTuan, thu, tietBatDau, soTiet, phong.Id, boiCanh, gvChon);
                                        if (laThuBayBu || laChuNhatBu)
                                        {
                                            for (int idx = demTruoc; idx < danhSachBuoiDaXep.Count; idx++)
                                            {
                                                danhSachBuoiDaXep[idx].IsMakeup = true;
                                                danhSachBuoiDaXep[idx].Status = SlotStatus.MakeupApproved;
                                            }
                                        }
                                        if (soTuan < tuanBatDau || soTuan > tuanKetThuc)
                                        {
                                            var lopC = boiCanh.DanhMucLop[phanCong.ClassGroupId].Code;
                                            var monC = boiCanh.DanhMucMonHoc[phanCong.SubjectId].ShortCode;
                                            ketQua.DanhSachCanhBao.Add($"Mở rộng ngoài đợt học: {lopC} - {monC} xếp thêm vào tuần {soTuan} (đợt {tuanBatDau}–{tuanKetThuc}).");
                                        }
                                        if (gvChon != phanCong.TeacherId)
                                        {
                                            var lopC = boiCanh.DanhMucLop[phanCong.ClassGroupId].Code;
                                            var monC = boiCanh.DanhMucMonHoc[phanCong.SubjectId].ShortCode;
                                            var gvThay = boiCanh.DanhMucGiaoVien[gvChon].FullName;
                                            ketQua.DanhSachCanhBao.Add($"Dùng GV thay thế cùng chuyên môn: {lopC} - {monC} tuần {soTuan} giao cho {gvThay} (cần cán bộ xác nhận).");
                                        }
                                        DanhDauDaXep(phanCong.ClassGroupId, gvChon, phong.Id, soTuan, thu, tietBatDau, soTiet);
                                        taiGvTheoNhom[gvChon] = taiGvTheoNhom.GetValueOrDefault(gvChon) + soTiet;
                                        taiGvTheoNhomToanNam[gvChon] = taiGvTheoNhomToanNam.GetValueOrDefault(gvChon) + soTiet;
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
                    var monHoc = boiCanh.DanhMucMonHoc[phanCong.SubjectId];
                    int tietThieu = soTietConLaiTheoPhanCong[phanCong.Id];
                    string nguyenNhan = phongPhuHop.Count == 0
                        ? $"Thiếu phòng {phanCong.RequiredRoomType.ToLabel()} (sức chứa >= {sucChuaToiThieu})"
                        : (choPhepMoRongDot ? "Giáo viên bận hoặc kín khung giờ cả năm" : $"Kín khung giờ trong đợt (tuần {tuanBatDau}–{tuanKetThuc})");
                    string huongXuLy = choPhepMoRongDot ? "Sửa lịch / đổi GV" : "Cho phép mở rộng đợt hoặc sửa lịch";

                    ketQua.DanhSachThieu.Add(new MucChuaXepDuoc(
                        phanCong.Id, maLop, monHoc.ShortCode, monHoc.Name, tietThieu, false, nguyenNhan, huongXuLy));
                    ketQua.DanhSachLyDoThatBai.Add(
                        $"Không đủ khung giờ trống cho {maLop} - {monHoc.Name}: còn thiếu {tietThieu}/{phanCong.TotalPeriods} tiết ({nguyenNhan})."
                    );
                }
            }
        }

        // Bước 1.5: Tối ưu hậu kỳ bằng Local Search (giảm tiết trống và cân bằng tải giảng viên)
        progress?.Report(new TienDoXepLich(60, "Tối ưu lịch (Local Search)", "Đang giảm tiết trống giữa buổi và cân bằng tải giảng viên..."));
        var ketQuaLocalSearch = _localSearch.ToiUuHoa(danhSachBuoiDaXep, boiCanh, mocTuan, ct: ct);

        // Bước 2: Hậu kiểm xung đột cứng (BR01–BR03, BR05–BR07, BR16) — cho phép giữ dự thảo hoàn thành một phần nếu chỉ thiếu tiết
        progress?.Report(new TienDoXepLich(75, "Kiểm tra ràng buộc cứng", "Đang kiểm tra toàn bộ xung đột lớp, giảng viên và phòng..."));
        BaoCaoXungDot baoCaoDanhGia;
        if (cheDoGiuTuanTruoc)
        {
            baoCaoDanhGia = new BaoCaoXungDot();
            var cacBuoiHieuLuc = danhSachBuoiDaXep.Where(b => b.Status != SlotStatus.CancelledByEvent).ToList();
            var nhomTheoNgay = cacBuoiHieuLuc.GroupBy(b => (b.WeekNumber, b.DayOfWeek)).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var b in cacBuoiHieuLuc.Where(x => x.WeekNumber >= mocTuan))
            {
                var kqBuoi = _boKiemTraXungDot.KiemTraMotBuoiHoc(b, nhomTheoNgay[(b.WeekNumber, b.DayOfWeek)], boiCanh, b.IsMakeup);
                foreach (var err in kqBuoi.DanhSachXungDotCung)
                {
                    if (!baoCaoDanhGia.DanhSachXungDotCung.Any(x => x.MaQuyTac == err.MaQuyTac && x.MoTaChiTiet == err.MoTaChiTiet))
                        baoCaoDanhGia.DanhSachXungDotCung.Add(err);
                }
            }
            var (st, ps, dp) = BoKiemTraXungDotLich.TinhChiSoRangBuocMem(cacBuoiHieuLuc, boiCanh.CauHinhLich);
            baoCaoDanhGia.SoTietTrong = st;
            baoCaoDanhGia.PhuongSaiTaiGiaoVien = ps;
            baoCaoDanhGia.DiemPhatRangBuocMem = dp;
        }
        else
        {
            baoCaoDanhGia = _boKiemTraXungDot.DanhGiaToanBoThoiKhoaBieu(danhSachBuoiDaXep, boiCanh, kiemTraDuTongSoTiet: false);
        }

        if (baoCaoDanhGia.CoXungDotCung)
        {
            ketQua.TrangThaiKetQua = ScheduleRunStatus.Failed;
            ketQua.DanhSachLyDoThatBai = baoCaoDanhGia.DanhSachXungDotCung.Select(x => $"[{x.MaQuyTac}] {x.MoTaChiTiet}").ToList();
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }

        if (danhSachBuoiDaXep.Count == 0)
        {
            ketQua.TrangThaiKetQua = ScheduleRunStatus.Failed;
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }

        // Bước 3: Lưu phiên bản Dự thảo (kể cả hoàn thành một phần để cán bộ xử lý tiếp) và xếp lịch thi nếu được bật
        progress?.Report(new TienDoXepLich(85, "Xếp lịch thi & lưu dữ liệu", "Đang xếp lịch thi và lưu phiên bản dự thảo..."));
        await using var csdl = await _nhaMayDb.CreateDbContextAsync(ct);
        await using var giaoDich = await csdl.Database.BeginTransactionAsync(ct);
        TimetablePlan? activePlan = null;
        if (requestedPlan is not null)
        {
            await DichVuTienTrinhVaKhaThi.KhoaDotAsync(csdl, requestedPlan.Id);
            activePlan = await csdl.TimetablePlans.FindAsync([requestedPlan.Id], ct);
            if (activePlan is null || activePlan.UpdatedAt != requestedPlan.UpdatedAt || activePlan.CurrentStep != WorkflowStep.XepTuDong)
            {
                ketQua.DanhSachLyDoThatBai.Add("Thông tin đợt đã thay đổi. Vui lòng chạy lại.");
                return ketQua;
            }
            if (phienBanNguon?.Status == TimetableStatus.Published)
            {
                await DieuChinhLich.KhoaPhienBan(csdl, phienBanNguon.Id);
                var stillPublished = await csdl.TimetableVersions.AnyAsync(v => v.Id == phienBanNguon.Id && v.Status == TimetableStatus.Published, ct);
                var currentSlots = await csdl.ScheduleSlots.AsNoTracking().Where(s => s.TimetableVersionId == phienBanNguon.Id).Select(s => new { s.Id, s.Revision }).ToListAsync(ct);
                var previousRevisions = phienBanNguon.Slots.ToDictionary(s => s.Id, s => s.Revision);
                if (!stillPublished || currentSlots.Count != previousRevisions.Count || currentSlots.Any(s => !previousRevisions.TryGetValue(s.Id, out var rev) || rev != s.Revision))
                {
                    ketQua.DanhSachLyDoThatBai.Add("Lịch công bố đã đổi trong khi xếp. Vui lòng chạy lại.");
                    return ketQua;
                }
            }
        }
        var soPhienBanDaCo = await csdl.TimetableVersions.CountAsync(pb => pb.AcademicTermId == maNamHoc, ct);
        var nguoiThucHien = await csdl.Users.FindAsync([maNguoiThucHien], ct);

        var phienBanMoi = new TimetableVersion
        {
            AcademicTermId = maNamHoc,
            ParentVersionId = requestedPlan != null && phienBanNguon?.Status == TimetableStatus.Published ? phienBanNguon.Id : null,
            PlanId = requestedPlan?.Id,
            Name = string.IsNullOrWhiteSpace(tenPhienBanTuyChon)
                ? (cheDoGiuTuanTruoc
                    ? $"Xếp lại từ tuần {mocTuan} (giữ tuần 1–{mocTuan - 1}) #{soPhienBanDaCo + 1}"
                    : $"Lịch giảng dạy năm học #{soPhienBanDaCo + 1}")
                : tenPhienBanTuyChon.Trim(),
            Status = TimetableStatus.Draft,
            CreatedByUserId = maNguoiThucHien,
            CreatedAt = DateTime.UtcNow,
            SolverElapsedMs = Math.Round(dongHoDoThoiGian.Elapsed.TotalMilliseconds, 2),
            InitialSoftScore = ketQuaLocalSearch.DiemBanDau,
            OptimizedSoftScore = ketQuaLocalSearch.DiemSauToiUu,
            Notes = cheDoGiuTuanTruoc
                ? $"Giữ nguyên tuần 1–{mocTuan - 1} từ bản #{phienBanNguon!.Id} ({phienBanNguon.Name}); xếp lại từ tuần {mocTuan} ({danhSachBuoiDaXep.Count} buổi; {baoCaoDanhGia.SoTietTrong} tiết trống)."
                : $"Xếp lịch học chính khóa cho {boiCanh.DanhMucLop.Count} lớp ({danhSachBuoiDaXep.Count} buổi học); điểm mềm {ketQuaLocalSearch.DiemBanDau} → {ketQuaLocalSearch.DiemSauToiUu} ({baoCaoDanhGia.SoTietTrong} tiết trống)."
        };

        foreach (var buoiHoc in danhSachBuoiDaXep)
        {
            buoiHoc.OriginalWeek ??= buoiHoc.WeekNumber;
            buoiHoc.OriginalDay ??= buoiHoc.DayOfWeek;
            buoiHoc.OriginalPeriod ??= buoiHoc.StartPeriod;
            buoiHoc.OriginalRoom ??= buoiHoc.RoomId;
            phienBanMoi.Slots.Add(buoiHoc);
        }

        csdl.TimetableVersions.Add(phienBanMoi);
        await csdl.SaveChangesAsync(ct);

        csdl.ScheduleAuditLogs.Add(new ScheduleAuditLog
        {
            AcademicTermId = maNamHoc,
            EntityType = nameof(TimetableVersion),
            EntityId = phienBanMoi.Id,
            ActionType = cheDoGiuTuanTruoc ? "AutoRescheduleFromWeek" : "AutoGenerateAnnual",
            OldValueJson = cheDoGiuTuanTruoc
                ? JsonSerializer.Serialize(new { NguonId = phienBanNguon!.Id, TuTuan = mocTuan })
                : "{}",
            NewValueJson = JsonSerializer.Serialize(new
            {
                phienBanMoi.Name,
                TongSoBuoi = phienBanMoi.Slots.Count,
                phienBanMoi.SolverElapsedMs,
                phienBanMoi.InitialSoftScore,
                phienBanMoi.OptimizedSoftScore
            }),
            Reason = cheDoGiuTuanTruoc
                ? $"Xếp lại tự động từ tuần {mocTuan} (giữ nguyên tuần 1–{mocTuan - 1} từ bản #{phienBanNguon!.Id})"
                : "Chạy thuật toán xếp thời khóa biểu tự động (CSP + Local Search)",
            PerformedByUserId = maNguoiThucHien,
            PerformedByName = nguoiThucHien?.FullName ?? "Hệ thống",
            Timestamp = DateTime.UtcNow
        });

        if (kemThi)
        {
            var thi = await _boXepLichThi.XepThiVaoPhienBanAsync(csdl, phienBanMoi, null, maNguoiThucHien, boiCanh, cheDoGiuTuanTruoc ? mocTuan : null, ct, scope);
            ketQua.ThongTinThi = thi.ThongBao;
            ketQua.DanhSachThieu.AddRange(thi.DanhSachThieuThi);
            foreach (var m in thi.MonKhongXepDuoc)
                ketQua.DanhSachLyDoThatBai.Add($"Chưa xếp được buổi thi: {m}");
        }

        foreach (var frozen in temporaryLocked) frozen.IsLocked = false;
        var needs = assignmentsToSchedule;
        int demand = needs.Sum(x => x.TotalPeriods);
        int scheduled = phienBanMoi.Slots.Where(x => !x.IsExam && x.Status != SlotStatus.CancelledByEvent && (scope == null || scope.Contains(x.ClassGroupId))).Sum(x => x.PeriodCount);
        int exams = phienBanMoi.Slots.Count(x => x.IsExam && x.Status != SlotStatus.CancelledByEvent && (scope == null || scope.Contains(x.ClassGroupId)));
        int examDemand = needs.Count(x => boiCanh.DanhMucMonHoc[x.SubjectId].HasFinalExam);

        ketQua.SoTietDaXep = scheduled;
        ketQua.TongTietYeuCau = demand;
        ketQua.SoBuoiThiDaXep = exams;
        ketQua.TongBuoiThiYeuCau = examDemand;

        // Hậu kiểm lại toàn bộ xung đột cứng (không tắt kiểm tra đủ tiết một cách mù quáng)
        var checks = _boKiemTraXungDot.DanhGiaToanBoThoiKhoaBieu(phienBanMoi.Slots, boiCanh, kiemTraDuTongSoTiet: false);
        if (checks.CoXungDotCung)
        {
            await giaoDich.RollbackAsync(ct);
            ketQua.TrangThaiKetQua = ScheduleRunStatus.Failed;
            ketQua.DanhSachLyDoThatBai.AddRange(checks.DanhSachXungDotCung.Select(x => x.MoTaChiTiet));
            ketQua.ThoiGianGiaiMs = dongHoDoThoiGian.Elapsed.TotalMilliseconds;
            return ketQua;
        }

        // Ánh xạ CTK Mức 2 (LessonId & TeacherLesson) cho các buổi học đã xếp theo đúng thứ tự tuần/thứ/tiết
        GanBaiHocCtkMuc2ChoCacBuoi(phienBanMoi.Slots, boiCanh);

        ct.ThrowIfCancellationRequested();
        if (activePlan is not null)
        {
            activePlan.TimetableVersionId = phienBanMoi.Id;
            activePlan.UpdatedAt = DateTime.UtcNow;
        }
        await csdl.SaveChangesAsync(ct);
        await giaoDich.CommitAsync(ct);

        dongHoDoThoiGian.Stop();
        phienBanMoi.SolverElapsedMs = Math.Round(dongHoDoThoiGian.Elapsed.TotalMilliseconds, 2);

        bool duTiet = scheduled >= demand;
        bool duThi = !kemThi || exams >= examDemand;
        bool hoanChinh = duTiet && duThi && ketQua.DanhSachThieu.Count == 0;

        ketQua.TrangThaiKetQua = hoanChinh ? ScheduleRunStatus.FullSuccess : ScheduleRunStatus.PartialSuccess;
        ketQua.ThanhCong = hoanChinh;
        ketQua.PhienBanLich = phienBanMoi;
        ketQua.ThoiGianGiaiMs = phienBanMoi.SolverElapsedMs;
        ketQua.DiemPhatBanDau = ketQuaLocalSearch.DiemBanDau;
        ketQua.DiemPhatSauToiUu = ketQuaLocalSearch.DiemSauToiUu;
        ketQua.SoTietTrong = baoCaoDanhGia.SoTietTrong;
        ketQua.TongSoBuoiDaTao = phienBanMoi.Slots.Count;
        ketQua.ThongTinTienDo = hoanChinh
            ? $"Thành công hoàn toàn: đã xếp {scheduled}/{demand} tiết học và {exams}/{examDemand} buổi thi."
            : $"Hoàn thành một phần (chưa đủ điều kiện công bố): mới xếp {scheduled}/{demand} tiết học và {exams}/{examDemand} buổi thi.";

        progress?.Report(new TienDoXepLich(100, "Hoàn tất", ketQua.ThongTinTienDo));
        return ketQua;
    }

    public async Task<List<MucChuaXepDuoc>> PhanTichThieuChoPhienBanAsync(int maPhienBan)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var pb = await csdl.TimetableVersions.AsNoTracking()
            .Include(v => v.Slots)
            .FirstOrDefaultAsync(v => v.Id == maPhienBan);
        if (pb is null) return new();

        var boiCanh = await XayDungBoiCanhXepLichAsync(pb.AcademicTermId);
        var active = pb.Slots.Where(s => s.Status != SlotStatus.CancelledByEvent).ToList();
        var tietTheoPc = active.Where(s => !s.IsExam && s.TeachingAssignmentId.HasValue)
            .GroupBy(s => s.TeachingAssignmentId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.PeriodCount));
        var thiTheoPc = active.Where(s => s.IsExam && s.TeachingAssignmentId.HasValue)
            .Select(s => s.TeachingAssignmentId!.Value)
            .ToHashSet();

        var list = new List<MucChuaXepDuoc>();
        foreach (var pc in boiCanh.DanhSachPhanCong)
        {
            var lop = boiCanh.DanhMucLop[pc.ClassGroupId].Code;
            var mon = boiCanh.DanhMucMonHoc[pc.SubjectId];
            int daXep = tietTheoPc.GetValueOrDefault(pc.Id, 0);
            if (daXep < pc.TotalPeriods)
            {
                list.Add(new MucChuaXepDuoc(pc.Id, lop, mon.ShortCode, mon.Name,
                    pc.TotalPeriods - daXep, false, "Chưa đủ tổng số tiết cả năm", "Bổ sung hoặc xếp bù"));
            }
            if (mon.HasFinalExam && !thiTheoPc.Contains(pc.Id))
            {
                list.Add(new MucChuaXepDuoc(pc.Id, lop, mon.ShortCode, mon.Name,
                    0, true, daXep < pc.TotalPeriods ? "Môn chưa học đủ tiết" : "Chưa có buổi thi", "Xếp lịch thi"));
            }
        }
        return list;
    }

    // ==================== DANH MỤC RIÊNG: XẾP & QUẢN LÝ LỊCH THI CHO TỪNG LỚP ====================

    public async Task<List<ScheduleSlot>> LayLichThiAsync(int maNamHoc, int? maLopHoc = null, int? maGiaoVien = null, int? versionId = null, int? departmentId = null, bool expandRelatedClasses = false)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var banCongBoId = await csdl.TimetableVersions
            .AsNoTracking()
            .Where(pb => pb.AcademicTermId == maNamHoc && (versionId.HasValue ? pb.Id == versionId : pb.Status == TimetableStatus.Published))
            .OrderByDescending(pb => pb.ApprovedAt ?? pb.SignedAt ?? pb.CreatedAt)
            .ThenByDescending(pb => pb.Id)
            .Select(pb => (int?)pb.Id)
            .FirstOrDefaultAsync();
        if (!banCongBoId.HasValue) return new();

        var truyVan = csdl.ScheduleSlots
            .AsNoTracking()
            .Include(b => b.ClassGroup)
            .Include(b => b.Subject)
            .Include(b => b.Teacher)
            .Include(b => b.SecondProctor)
            .Include(b => b.Room)
            .Where(b => b.TimetableVersionId == banCongBoId.Value && b.IsExam && b.Status != SlotStatus.CancelledByEvent);

        if (maLopHoc.HasValue)
        {
            if (expandRelatedClasses)
            {
                var relatedIds = await DichVuTienTrinhVaKhaThi.MoRongTapLopLienQuanBacCauAsync(csdl, maLopHoc.Value);
                truyVan = truyVan.Where(b => relatedIds.Contains(b.ClassGroupId));
            }
            else
            {
                truyVan = truyVan.Where(b => b.ClassGroupId == maLopHoc.Value);
            }
        }
        if (maGiaoVien.HasValue)
            truyVan = truyVan.Where(b => b.TeacherId == maGiaoVien.Value || b.SecondProctorId == maGiaoVien.Value);
        if (departmentId.HasValue)
            truyVan = truyVan.Where(b =>
                (b.Subject != null && b.Subject.DepartmentId == departmentId.Value) ||
                (b.Teacher != null && b.Teacher.DepartmentId == departmentId.Value) ||
                (b.SecondProctor != null && b.SecondProctor.DepartmentId == departmentId.Value));

        return await truyVan
            .OrderBy(b => b.ClassGroup!.Code)
            .ThenBy(b => b.WeekNumber)
            .ThenBy(b => b.DayOfWeek)
            .ThenBy(b => b.StartPeriod)
            .ToListAsync();
    }

    public async Task<KetQuaXuLy> XepLichThiTuDongChoLopAsync(int maNamHoc, int? maLopHoc, int maNguoiThucHien)
    {
        var edits = new DieuChinhLich(_nhaMayDb, this, _boKiemTraXungDot);
        var (result, _) = await XepLichThiAnToanVaoBanDuThaoAsync(maNamHoc, maLopHoc, maNguoiThucHien, edits);
        return result;
    }

    public async Task<(KetQuaXuLy KetQua, int DraftVersionId)> XepLichThiAnToanVaoBanDuThaoAsync(
        int maNamHoc,
        int? maLopHoc,
        int maNguoiThucHien,
        DieuChinhLich edits)
        => await _boXepLichThi.XepLichThiVaoBanDuThaoAsync(maNamHoc, maLopHoc, maNguoiThucHien, edits, this);

    private async Task<KetQuaXuLy> XepThiVaoPhienBanAsync(UngDungDbContext csdl, TimetableVersion banCongBo,
        int? maLopHoc, int maNguoiThucHien, BoiCanhXepLich boiCanh, int? tuTuan = null)
    {
        var kq = await _boXepLichThi.XepThiVaoPhienBanAsync(csdl, banCongBo, maLopHoc, maNguoiThucHien, boiCanh, tuTuan);
        return KetQuaXuLy.Ok(kq.ThongBao);
    }

    public async Task<KetQuaXuLy> LuuLichThiThuCongAsync(int maNamHoc, ScheduleSlot thongTinLichThi, int maNguoiThucHien)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        await using var tx = await csdl.Database.BeginTransactionAsync();
        await DieuChinhLich.KhoaPhienBan(csdl, thongTinLichThi.TimetableVersionId);
        var banCongBo = await csdl.TimetableVersions
            .Include(pb => pb.Slots)
            .FirstOrDefaultAsync(pb => pb.AcademicTermId == maNamHoc && pb.Id == thongTinLichThi.TimetableVersionId &&
                (pb.Status == TimetableStatus.Draft || pb.Status == TimetableStatus.Rejected));
        if (banCongBo is null)
            return KetQuaXuLy.Loi("Hãy mở bản điều chỉnh lịch thi trước khi sửa.");
        var assignment = await csdl.TeachingAssignments.AsNoTracking().FirstOrDefaultAsync(a =>
            a.AcademicTermId == maNamHoc && a.ClassGroupId == thongTinLichThi.ClassGroupId && a.SubjectId == thongTinLichThi.SubjectId);
        if (assignment is null) return KetQuaXuLy.Loi("Ca thi phải thuộc học phần đã phân công.");
        thongTinLichThi.TeachingAssignmentId = assignment.Id;

        var boiCanh = await XayDungBoiCanhXepLichAsync(maNamHoc, banCongBo.PlanId);
        thongTinLichThi.TimetableVersionId = banCongBo.Id;
        thongTinLichThi.IsExam = true;
        thongTinLichThi.IsMakeup = false;
        thongTinLichThi.Status = SlotStatus.Active;
        thongTinLichThi.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(thongTinLichThi.StartPeriod, boiCanh.CauHinhLich.MorningPeriods);

        if (thongTinLichThi.SecondProctorId == 0) thongTinLichThi.SecondProctorId = null;
        if (thongTinLichThi.SecondProctorId.HasValue && thongTinLichThi.SecondProctorId.Value == thongTinLichThi.TeacherId)
            return KetQuaXuLy.Loi("Giám thị 2 không được trùng với Giám thị 1.");

        var baoCao = _boKiemTraXungDot.KiemTraMotBuoiHoc(thongTinLichThi, banCongBo.Slots, boiCanh, laLichHocBu: false);
        if (baoCao.CoXungDotCung)
            return KetQuaXuLy.Loi("Không thể lưu lịch thi do xung đột: " + string.Join(" | ", baoCao.DanhSachXungDotCung.Select(x => x.MoTaChiTiet)));

        var monHoc = await csdl.Subjects.FindAsync(thongTinLichThi.SubjectId);
        if (string.IsNullOrWhiteSpace(thongTinLichThi.Notes) && monHoc is not null)
            thongTinLichThi.Notes = $"Thi {monHoc.ShortCode}";

        thongTinLichThi.ClassGroup = null;
        thongTinLichThi.Subject = null;
        thongTinLichThi.Teacher = null;
        thongTinLichThi.SecondProctor = null;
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
            if (banGhi is null || banGhi.TimetableVersionId != banCongBo.Id || !banGhi.IsExam || banGhi.IsLocked)
                return KetQuaXuLy.Loi("Ca thi không thuộc bản điều chỉnh hoặc đang bị khóa.");
            if (banGhi.Revision != thongTinLichThi.Revision) return KetQuaXuLy.Loi("Ca thi đã thay đổi. Hãy tải lại.");
            banGhi.ClassGroupId = thongTinLichThi.ClassGroupId;
            banGhi.SubjectId = thongTinLichThi.SubjectId;
            banGhi.TeachingAssignmentId = thongTinLichThi.TeachingAssignmentId;
            banGhi.TeacherId = thongTinLichThi.TeacherId;
            banGhi.SecondProctorId = thongTinLichThi.SecondProctorId;
            banGhi.RoomId = thongTinLichThi.RoomId;
            banGhi.WeekNumber = thongTinLichThi.WeekNumber;
            banGhi.DayOfWeek = thongTinLichThi.DayOfWeek;
            banGhi.SessionBlock = thongTinLichThi.SessionBlock;
            banGhi.StartPeriod = thongTinLichThi.StartPeriod;
            banGhi.PeriodCount = thongTinLichThi.PeriodCount;
            banGhi.Notes = thongTinLichThi.Notes;
            banGhi.Revision++;
        }

        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã lưu lịch thi thành công.");
    }

    public async Task<KetQuaXuLy> XoaLichThiAsync(int maBuoiThi)
    {
        await using var csdl = await _nhaMayDb.CreateDbContextAsync();
        var versionId = await csdl.ScheduleSlots.AsNoTracking().Where(b => b.Id == maBuoiThi && b.IsExam).Select(b => (int?)b.TimetableVersionId).FirstOrDefaultAsync();
        if (!versionId.HasValue) return KetQuaXuLy.Loi("Không tìm thấy lịch thi.");
        await using var tx = await csdl.Database.BeginTransactionAsync();
        await DieuChinhLich.KhoaPhienBan(csdl, versionId.Value);
        var buoiThi = await csdl.ScheduleSlots.FirstOrDefaultAsync(b => b.Id == maBuoiThi && b.IsExam);
        if (buoiThi is null) return KetQuaXuLy.Loi("Không tìm thấy lịch thi.");
        if (buoiThi.IsLocked || !await csdl.TimetableVersions.AnyAsync(v => v.Id == buoiThi.TimetableVersionId &&
            (v.Status == TimetableStatus.Draft || v.Status == TimetableStatus.Rejected)))
            return KetQuaXuLy.Loi("Hãy mở bản điều chỉnh, ca thi không được khóa.");

        csdl.ScheduleSlots.Remove(buoiThi);
        await csdl.SaveChangesAsync();
        await tx.CommitAsync();
        return KetQuaXuLy.Ok("Đã xóa buổi thi khỏi danh mục.");
    }

    private static List<int> LayNhomGiaoVienDuChuyenMon(
        TeachingAssignment phanCong,
        BoiCanhXepLich boiCanh,
        Dictionary<int, int>? taiHienTai = null)
    {
        var ketQua = new List<int>();
        if (phanCong.TeacherId > 0) ketQua.Add(phanCong.TeacherId);

        if (boiCanh.ChuyenMonGiaoVien.TryGetValue(phanCong.SubjectId, out var dsChuyenMon) && dsChuyenMon.Count > 0)
        {
            ketQua.AddRange(dsChuyenMon
                .Where(gvId => gvId != phanCong.TeacherId && boiCanh.DanhMucGiaoVien.ContainsKey(gvId))
                .OrderBy(gvId => taiHienTai?.GetValueOrDefault(gvId) ?? 0)
                .ThenBy(gvId => gvId));
        }
        else if (boiCanh.ChuyenMonGiaoVien.Count == 0)
        {
            int khoaId = boiCanh.DanhMucMonHoc.TryGetValue(phanCong.SubjectId, out var mon)
                ? mon.DepartmentId
                : (boiCanh.DanhMucGiaoVien.TryGetValue(phanCong.TeacherId, out var gvChinh) ? gvChinh.DepartmentId : 0);
            if (khoaId > 0)
            {
                ketQua.AddRange(boiCanh.DanhMucGiaoVien.Values
                    .Where(g => g.DepartmentId == khoaId && g.Id != phanCong.TeacherId)
                    .OrderBy(g => taiHienTai?.GetValueOrDefault(g.Id) ?? 0)
                    .ThenBy(g => g.Id)
                    .Select(g => g.Id));
            }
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
        ref int nganSachQuayLui,
        Dictionary<int, List<MauKhungBuoiHoc>>? mauCuTheoPhanCong = null)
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

        var danhSachUuTien = SapXepUuTienMauKhung(donViItLuaChonNhat, ungVienTotNhat, mauDaChon, mauCuTheoPhanCong);
        tapChuaGan.Remove(donViItLuaChonNhat);

        foreach (var mauUngVien in danhSachUuTien)
        {
            mauDaChon[donViItLuaChonNhat] = mauUngVien;
            if (GiaiMauLichBangCsp(tapChuaGan, mauDaChon, mienGiaTri, tuanBatDau, tuanKetThuc, boiCanh, kiemTraKhungGioTrong, ref nganSachQuayLui, mauCuTheoPhanCong))
                return true;
            mauDaChon.Remove(donViItLuaChonNhat);
        }

        tapChuaGan.Add(donViItLuaChonNhat);
        return false;
    }

    private static void GanBaiHocCtkMuc2ChoCacBuoi(List<ScheduleSlot> slots, BoiCanhXepLich boiCanh)
    {
        if (boiCanh.BaiHocTheoMon.Count == 0) return;

        var nhomPhanCong = slots
            .Where(s => !s.IsExam && s.Status != SlotStatus.CancelledByEvent && s.TeachingAssignmentId.HasValue)
            .GroupBy(s => s.TeachingAssignmentId!.Value);

        foreach (var group in nhomPhanCong)
        {
            var pc = boiCanh.DanhSachPhanCong.FirstOrDefault(x => x.Id == group.Key);
            if (pc is null) continue;
            if (!boiCanh.BaiHocTheoMon.TryGetValue(pc.SubjectId, out var dsBai) || dsBai.Count == 0) continue;

            int cumTiet = 0;
            var mocBai = new List<(Lesson Bai, int StartP, int EndP)>();
            foreach (var bai in dsBai.OrderBy(b => b.OrderIndex))
            {
                int dur = Math.Max(1, bai.Periods);
                mocBai.Add((bai, cumTiet, cumTiet + dur - 1));
                cumTiet += dur;
            }

            int daDiQua = 0;
            foreach (var slot in group.OrderBy(s => s.WeekNumber).ThenBy(s => s.DayOfWeek).ThenBy(s => s.StartPeriod))
            {
                if (slot.LessonId.HasValue)
                {
                    daDiQua += slot.PeriodCount;
                    continue;
                }
                int midpoint = daDiQua;
                var chon = mocBai.FirstOrDefault(m => midpoint >= m.StartP && midpoint <= m.EndP);
                var baiChon = chon.Bai ?? mocBai[^1].Bai;
                slot.LessonId = baiChon.Id;
                daDiQua += slot.PeriodCount;
            }
        }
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
                if (boiCanh.HaiLopXungDot(phanCongKhac.ClassGroupId, phanCong.ClassGroupId) ||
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
        Dictionary<DonViBuoiHocTuan, MauKhungBuoiHoc> mauDaChon,
        Dictionary<int, List<MauKhungBuoiHoc>>? mauCuTheoPhanCong = null)
    {
        int maLop = donVi.PhanCong.ClassGroupId;
        int maGiaoVien = donVi.PhanCong.TeacherId;
        int maMon = donVi.PhanCong.SubjectId;
        List<MauKhungBuoiHoc>? mauCu = null;
        mauCuTheoPhanCong?.TryGetValue(donVi.PhanCong.Id, out mauCu);

        return danhSachUngVien.OrderBy(mau =>
        {
            bool trungMonTrongNgay = mauDaChon.Any(cap =>
                cap.Key.PhanCong.ClassGroupId == maLop &&
                cap.Key.PhanCong.SubjectId == maMon &&
                cap.Value.ThuTrongTuan == mau.ThuTrongTuan);

            int soBuoiLopTrongNgay = mauDaChon.Count(cap => cap.Key.PhanCong.ClassGroupId == maLop && cap.Value.ThuTrongTuan == mau.ThuTrongTuan);
            int soBuoiGvTrongNgay = mauDaChon.Count(cap => cap.Key.PhanCong.TeacherId == maGiaoVien && cap.Value.ThuTrongTuan == mau.ThuTrongTuan);

            int uuTienGiuMauCu = 0;
            if (mauCu is { Count: > 0 })
            {
                if (mauCu.Any(c => c.ThuTrongTuan == mau.ThuTrongTuan && c.LaBuoiSang == mau.LaBuoiSang && c.MaPhong == mau.MaPhong))
                    uuTienGiuMauCu = -1000;
                else if (mauCu.Any(c => c.ThuTrongTuan == mau.ThuTrongTuan && c.LaBuoiSang == mau.LaBuoiSang))
                    uuTienGiuMauCu = -400;
            }

            return uuTienGiuMauCu + (trungMonTrongNgay ? 100 : 0) + soBuoiGvTrongNgay * 5 + soBuoiLopTrongNgay * 3 + (mau.LaBuoiSang ? 0 : 1);
        }).ToList();
    }
}
