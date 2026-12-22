using System.Diagnostics;
using BaiTapLon.Models;

namespace BaiTapLon.Services;

/// <summary>
/// Tối ưu hóa hậu kỳ bằng Tìm kiếm cục bộ (Local Search) sau khi CSP tạo lịch khả thi:
/// giảm tiết trống giữa ngày và cân bằng tải giảng viên mà không vi phạm ràng buộc cứng.
/// </summary>
public class ToiUuLichLocalSearch
{
    public record KetQuaToiUu(int DiemBanDau, int DiemSauToiUu, int SoBuocCaiThien);

    public KetQuaToiUu ToiUuHoa(
        List<ScheduleSlot> slots,
        BoiCanhXepLich boiCanh,
        int mocTuan = 1,
        int maxIterations = 120,
        int maxMilliseconds = 600,
        CancellationToken ct = default)
    {
        var active = slots.Where(s => s.Status != SlotStatus.CancelledByEvent).ToList();
        var (_, _, initialScore) = BoKiemTraXungDotLich.TinhChiSoRangBuocMem(active, boiCanh.CauHinhLich);
        if (active.Count == 0)
            return new KetQuaToiUu(initialScore, initialScore, 0);

        var regularDays = DichVuDaoTaoVaRangBuoc.TachDanhSachThu(boiCanh.CauHinhLich.AllowedRegularDays);
        if (regularDays.Count == 0)
            return new KetQuaToiUu(initialScore, initialScore, 0);

        int morning = boiCanh.CauHinhLich.MorningPeriods;
        int afternoon = boiCanh.CauHinhLich.AfternoonPeriods;
        int totalDaily = morning + afternoon;

        // Chỉ mục O(1) để kiểm tra xung đột cực nhanh trong vòng lặp tìm kiếm cục bộ
        var occClass = new HashSet<(int ClassId, int Week, int Day, int Period)>();
        var occTeacher = new HashSet<(int TeacherId, int Week, int Day, int Period)>();
        var occRoom = new HashSet<(int RoomId, int Week, int Day, int Period)>();

        void Mark(ScheduleSlot s, bool add)
        {
            for (int p = s.StartPeriod; p < s.StartPeriod + s.PeriodCount; p++)
            {
                var kc = (s.ClassGroupId, s.WeekNumber, s.DayOfWeek, p);
                var kt = (s.TeacherId, s.WeekNumber, s.DayOfWeek, p);
                var kr = (s.RoomId, s.WeekNumber, s.DayOfWeek, p);
                if (add) { occClass.Add(kc); occTeacher.Add(kt); occRoom.Add(kr); }
                else { occClass.Remove(kc); occTeacher.Remove(kt); occRoom.Remove(kr); }
                if (s.SecondProctorId.HasValue)
                {
                    var second = (s.SecondProctorId.Value, s.WeekNumber, s.DayOfWeek, p);
                    if (add) occTeacher.Add(second);
                    else occTeacher.Remove(second);
                }
            }
        }

        foreach (var s in active) Mark(s, true);

        bool IsFree(ScheduleSlot s, int day, int startPeriod, int roomId)
        {
            if (!BoKiemTraXungDotLich.KiemTraCungBuoiHoc(startPeriod, s.PeriodCount, morning, afternoon))
                return false;
            if (!boiCanh.TrongNamHoc(s.WeekNumber, day) || boiCanh.PhongBiKhoa(roomId, s.WeekNumber, day, startPeriod, s.PeriodCount))
                return false;
            if (BoKiemTraXungDotLich.KiemTraBiChanBoiLichNghi(s.WeekNumber, day, startPeriod, s.PeriodCount, boiCanh, out _))
                return false;
            if (boiCanh.TimNghiRiengLop(s.ClassGroupId, s.WeekNumber, day) is not null)
                return false;
            if (boiCanh.DanhSachLichBan.Any(lb =>
                    lb.TeacherId == s.TeacherId && lb.IsApproved &&
                    BoKiemTraXungDotLich.KhopLichBan(lb, boiCanh.NamHoc, s.WeekNumber, day, startPeriod, s.PeriodCount)))
                return false;

            boiCanh.TapLopXungDot.TryGetValue(s.ClassGroupId, out var lopLienQuan);
            for (int p = startPeriod; p < startPeriod + s.PeriodCount; p++)
            {
                if (occClass.Contains((s.ClassGroupId, s.WeekNumber, day, p))) return false;
                if (lopLienQuan is not null)
                {
                    foreach (var relId in lopLienQuan)
                    {
                        if (occClass.Contains((relId, s.WeekNumber, day, p))) return false;
                    }
                }
                if (occTeacher.Contains((s.TeacherId, s.WeekNumber, day, p))) return false;
                if (occRoom.Contains((roomId, s.WeekNumber, day, p))) return false;
            }
            return true;
        }

        // Tính điểm phạt cục bộ cho (Week, ClassGroup) và (Week, Teacher) để đánh giá cải thiện nhanh
        int TinhDiemCucBo(int week, int classId, int teacherId)
        {
            int gaps = 0;
            foreach (var grp in active.Where(s => !s.IsExam && s.WeekNumber == week && s.ClassGroupId == classId).GroupBy(s => s.DayOfWeek))
            {
                int minP = int.MaxValue, maxP = int.MinValue, countP = 0;
                foreach (var sl in grp)
                {
                    minP = Math.Min(minP, sl.StartPeriod);
                    maxP = Math.Max(maxP, sl.StartPeriod + sl.PeriodCount - 1);
                    countP += sl.PeriodCount;
                }
                if (countP > 1) gaps += (maxP - minP + 1) - countP;
            }

            var loads = regularDays.Select(d =>
                active.Where(s => !s.IsExam && s.WeekNumber == week && s.TeacherId == teacherId && s.DayOfWeek == d)
                      .Sum(s => s.PeriodCount)).ToList();
            double avg = loads.Average();
            double variance = loads.Sum(x => (x - avg) * (x - avg)) / loads.Count;
            int overload = loads.Where(x => x > boiCanh.CauHinhLich.MaxPeriodsPerDayPerTeacher)
                                .Sum(x => (x - boiCanh.CauHinhLich.MaxPeriodsPerDayPerTeacher) * 10);

            return gaps * boiCanh.CauHinhLich.SoftWeightMinimizeGaps
                 + (int)Math.Round(variance * boiCanh.CauHinhLich.SoftWeightBalanceTeacherLoad)
                 + overload;
        }

        // Danh sách ứng viên có thể dời: không khóa, không thi, >= mocTuan, thuộc ngày chính khóa
        var candidates = active
            .Where(s => !s.IsLocked && !s.IsExam && !s.IsMakeup && s.WeekNumber >= mocTuan && regularDays.Contains(s.DayOfWeek))
            .ToList();

        // Tìm những tuần có tiết trống hoặc lệch tải GV trước
        var sw = Stopwatch.StartNew();
        int currentScore = initialScore;
        int improvements = 0;

        foreach (var slot in candidates)
        {
            if (improvements >= maxIterations || sw.ElapsedMilliseconds >= maxMilliseconds || ct.IsCancellationRequested)
                break;

            // Chỉ thử cải thiện nếu tuần/ngày của buổi này đang góp phần tạo tiết trống hoặc quá tải
            int localBefore = TinhDiemCucBo(slot.WeekNumber, slot.ClassGroupId, slot.TeacherId);
            if (localBefore == 0) continue;

            var pc = slot.TeachingAssignmentId.HasValue
                ? boiCanh.DanhSachPhanCong.FirstOrDefault(x => x.Id == slot.TeachingAssignmentId.Value)
                : null;
            int minCap = Math.Max(boiCanh.DanhMucLop.GetValueOrDefault(slot.ClassGroupId)?.StudentCount ?? 45, pc?.RequiredRoomCapacity ?? 0);
            var reqRoomType = pc?.RequiredRoomType ?? boiCanh.DanhMucMonHoc.GetValueOrDefault(slot.SubjectId)?.DefaultRoomType ?? RoomType.LyThuyet;

            var candidateRooms = boiCanh.DanhMucPhongHoc.Values
                .Where(r => r.IsAvailable && r.Capacity >= minCap && DichVuDaoTaoVaRangBuoc.KiemTraLoaiPhongPhuHop(reqRoomType, r.RoomType))
                .OrderBy(r => r.Id == slot.RoomId ? 0 : 1)
                .ThenBy(r => r.Capacity)
                .Take(4)
                .ToList();

            Mark(slot, false);
            int origDay = slot.DayOfWeek, origPeriod = slot.StartPeriod, origRoom = slot.RoomId, origSession = slot.SessionBlock;
            int bestDay = origDay, bestPeriod = origPeriod, bestRoom = origRoom, bestLocal = localBefore;

            foreach (var d in regularDays)
            {
                for (int p = 1; p + slot.PeriodCount - 1 <= totalDaily; p += Math.Max(1, Math.Min(2, slot.PeriodCount)))
                {
                    if (d == origDay && p == origPeriod) continue;
                    foreach (var r in candidateRooms)
                    {
                        if (!IsFree(slot, d, p, r.Id)) continue;
                        slot.DayOfWeek = d;
                        slot.StartPeriod = p;
                        slot.RoomId = r.Id;
                        int localAfter = TinhDiemCucBo(slot.WeekNumber, slot.ClassGroupId, slot.TeacherId);
                        if (localAfter < bestLocal)
                        {
                            bestLocal = localAfter;
                            bestDay = d;
                            bestPeriod = p;
                            bestRoom = r.Id;
                        }
                        break;
                    }
                }
            }

            if (bestLocal < localBefore)
            {
                slot.DayOfWeek = bestDay;
                slot.StartPeriod = bestPeriod;
                slot.RoomId = bestRoom;
                slot.SessionBlock = HienThiNhanTiengViet.QuyDoiTietSangCaHoc(bestPeriod, morning);
                slot.OriginalWeek = slot.WeekNumber;
                slot.OriginalDay = bestDay;
                slot.OriginalPeriod = bestPeriod;
                slot.OriginalRoom = bestRoom;
                Mark(slot, true);
                improvements++;
            }
            else
            {
                slot.DayOfWeek = origDay;
                slot.StartPeriod = origPeriod;
                slot.RoomId = origRoom;
                slot.SessionBlock = origSession;
                Mark(slot, true);
            }
        }

        var (_, _, finalScore) = BoKiemTraXungDotLich.TinhChiSoRangBuocMem(active, boiCanh.CauHinhLich);
        return new KetQuaToiUu(initialScore, Math.Min(initialScore, finalScore), improvements);
    }
}
