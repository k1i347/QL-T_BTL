using BaiTapLon.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BaiTapLon.Services;

/// <summary>
/// Dịch vụ xuất trực tiếp tệp PDF chuẩn A4 ngang (kèm Logo Học viện ANND ở góc trên bên trái)
/// kết hợp Thời khóa biểu học chính khóa 52 tuần và Lịch thi kết thúc học phần của từng lớp / giảng viên.
/// </summary>
public class DichVuXuatPdfThoiKhoaBieu
{
    private readonly DichVuTraCuuVaBaoCao _dichVuTraCuu;

    public DichVuXuatPdfThoiKhoaBieu(DichVuTraCuuVaBaoCao dichVuTraCuu)
    {
        _dichVuTraCuu = dichVuTraCuu;
    }

    public async Task<(byte[] NoiDungPdf, string TenTep)> XuatThoiKhoaBieuPdfAsync(
        int maNamHoc,
        int? maLopHoc = null,
        int? maGiaoVien = null,
        int? maPhongHoc = null,
        int? maMonHoc = null,
        bool chiLayLichBu = false,
        bool baoGomLichThi = true,
        int? maPhienBanCuThe = null)
    {
        var duLieu = await _dichVuTraCuu.LayDuLieuThoiKhoaBieuNamAsync(
            maNamHoc, maLopHoc, maGiaoVien, maPhongHoc, maMonHoc, chiLayLichBu, maPhienBanCuThe: maPhienBanCuThe, baoGomLichThi: baoGomLichThi);

        duLieu.DanhSachBuoiHoc.RemoveAll(x => x.Status == SlotStatus.CancelledByEvent);
        bool cheDoGiaoVien = duLieu.GiaoVienDangXem is not null && duLieu.LopDangXem is null;
        var ngayBatDau = duLieu.NamHoc?.StartDate ?? new DateTime(2026, 8, 3);
        int tongSoTuan = Math.Max(52, duLieu.NamHoc?.TotalWeeks ?? 52);

        byte[]? duLieuLogo = null;
        var cacDuongDanLogo = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "logo-hvannd.jpg"),
            Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", "logo-hvannd.jpg"),
            @"C:\Users\MSI\Desktop\BIG EXERCISE\BaiTapLon\wwwroot\images\logo-hvannd.jpg"
        };
        var tepLogo = cacDuongDanLogo.FirstOrDefault(File.Exists);
        if (tepLogo is not null)
            duLieuLogo = await File.ReadAllBytesAsync(tepLogo);

        byte[]? duLieuAnhChuKy = null;
        if (!string.IsNullOrWhiteSpace(duLieu.PhienBanLich?.DigitalSignaturePath))
        {
            var duongDanTuongDoi = duLieu.PhienBanLich.DigitalSignaturePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var cacDuongDanChuKy = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", duongDanTuongDoi),
                Path.Combine(AppContext.BaseDirectory, "wwwroot", duongDanTuongDoi),
                Path.Combine(@"C:\Users\MSI\Desktop\BIG EXERCISE\BaiTapLon\wwwroot", duongDanTuongDoi)
            };
            var tepChuKy = cacDuongDanChuKy.FirstOrDefault(File.Exists);
            if (tepChuKy is not null)
                duLieuAnhChuKy = await File.ReadAllBytesAsync(tepChuKy);
        }

        var danhSachOCaHoc = new (int Thu, int Ca)[]
        {
            (2,1),(2,2),(2,3),(2,4), (3,1),(3,2),(3,3),(3,4), (4,1),(4,2),(4,3),(4,4),
            (5,1),(5,2),(5,3),(5,4), (6,1),(6,2),(6,3),(6,4), (7,1),(7,2),(7,3),(7,4)
        };

        var taiLieuPdf = Document.Create(boKhung =>
        {
            boKhung.Page(trang =>
            {
                trang.Size(PageSizes.A4.Landscape());
                trang.MarginHorizontal(14);
                trang.MarginVertical(12);
                trang.DefaultTextStyle(kieu => kieu.FontFamily("Times New Roman").FontSize(7.5f).FontColor("#0F172A"));

                trang.Content().Column(cotChinh =>
                {
                    cotChinh.Spacing(4);

                    // 1. Tiêu đề đầu trang kèm Logo Học viện ở góc trên bên trái
                    cotChinh.Item().Row(hangDau =>
                    {
                        hangDau.RelativeItem(3).Row(gocTrai =>
                        {
                            gocTrai.Spacing(6);
                            if (duLieuLogo is not null)
                            {
                                gocTrai.AutoItem().Width(38).Height(38).AlignMiddle().Image(duLieuLogo).FitArea();
                            }
                            gocTrai.AutoItem().AlignMiddle().Column(tieuDeTruong =>
                            {
                                tieuDeTruong.Item().AlignCenter().Text("BỘ CÔNG AN").FontSize(8.5f).Bold();
                                tieuDeTruong.Item().AlignCenter().Text("HỌC VIỆN AN NINH NHÂN DÂN").FontSize(8.5f).Bold();
                            });
                        });

                        hangDau.RelativeItem(5).AlignMiddle().Column(tieuDeGiua =>
                        {
                            tieuDeGiua.Item().AlignCenter()
                                .Text($"LỊCH GIẢNG DẠY NĂM HỌC {duLieu.NamHoc?.AcademicYear ?? "2026-2027"}")
                                .FontSize(13).Bold();
                            tieuDeGiua.Item().AlignCenter()
                                .Text(baoGomLichThi
                                    ? "(Tổng hợp Thời khóa biểu chính khóa 52 tuần & Lịch thi kết thúc học phần)"
                                    : "(Thời khóa biểu học chính khóa 52 tuần)")
                                .FontSize(8).Italic();
                        });

                        hangDau.RelativeItem(2).AlignMiddle().AlignRight().Column(gocPhai =>
                        {
                            if (cheDoGiaoVien)
                            {
                                gocPhai.Item().AlignRight().Text($"GIÁO VIÊN: {duLieu.GiaoVienDangXem!.FullName}").FontSize(8.5f).Bold();
                                gocPhai.Item().AlignRight().Text($"Mã GV: {duLieu.GiaoVienDangXem.Code}").FontSize(8);
                            }
                            else
                            {
                                gocPhai.Item().AlignRight().Text($"LỚP: {duLieu.LopDangXem?.Code ?? "TOÀN TRƯỜNG"}").FontSize(9.5f).Bold();
                                if (!string.IsNullOrWhiteSpace(duLieu.LopDangXem?.Name))
                                    gocPhai.Item().AlignRight().Text(duLieu.LopDangXem.Name).FontSize(7.5f);
                            }
                        });
                    });

                    // 2. Bảng tổng hợp môn học phía trên
                    if (cheDoGiaoVien)
                    {
                        cotChinh.Item().Table(bangMon =>
                        {
                            bangMon.ColumnsDefinition(cot =>
                            {
                                cot.ConstantColumn(22);
                                cot.ConstantColumn(45);
                                cot.RelativeColumn(3);
                                cot.RelativeColumn(1.4f);
                                cot.ConstantColumn(52);
                                cot.ConstantColumn(55);
                                cot.ConstantColumn(60);
                            });

                            static IContainer OHeader(IContainer c) => c.Border(0.5f).BorderColor("#334155").Background("#E2E8F0").Padding(2).AlignCenter().AlignMiddle();
                            static IContainer ODuLieu(IContainer c) => c.Border(0.5f).BorderColor("#475569").Padding(2).AlignMiddle();

                            bangMon.Header(h =>
                            {
                                h.Cell().Element(OHeader).Text("STT").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("VT").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Tên môn học").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Lớp phụ trách").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Số buổi").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Tổng tiết").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Phòng chính").Bold().FontSize(7);
                            });

                            int stt = 1;
                            foreach (var phanCong in duLieu.DanhSachPhanCong)
                            {
                                var cacBuoiDay = duLieu.DanhSachBuoiHoc.Where(b => b.TeachingAssignmentId == phanCong.Id && !b.IsExam && b.Status != SlotStatus.CancelledByEvent).ToList();
                                var phongChinh = cacBuoiDay.GroupBy(b => b.Room?.Code).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "-";

                                bangMon.Cell().Element(ODuLieu).AlignCenter().Text((stt++).ToString()).FontSize(7);
                                bangMon.Cell().Element(ODuLieu).AlignCenter().Text(phanCong.Subject?.ShortCode ?? "").Bold().FontSize(7);
                                bangMon.Cell().Element(ODuLieu).Text(phanCong.Subject?.Name ?? "").FontSize(7);
                                bangMon.Cell().Element(ODuLieu).AlignCenter().Text(phanCong.ClassGroup?.Code ?? "").Bold().FontSize(7);
                                bangMon.Cell().Element(ODuLieu).AlignCenter().Text(cacBuoiDay.Count.ToString()).FontSize(7);
                                bangMon.Cell().Element(ODuLieu).AlignCenter().Text($"{cacBuoiDay.Sum(b => b.PeriodCount)}/{phanCong.TotalPeriods}").FontSize(7);
                                bangMon.Cell().Element(ODuLieu).AlignCenter().Text(phongChinh).FontSize(7);
                            }
                        });
                    }
                    else
                    {
                        var danhSachMonKhongTrung = duLieu.DanhSachPhanCong.GroupBy(pc => pc.SubjectId).Select(g => g.First()).ToList();
                        int soDong = (int)Math.Ceiling(danhSachMonKhongTrung.Count / 3.0);
                        if (soDong > 0)
                        {
                            cotChinh.Item().Table(bangMon =>
                            {
                                bangMon.ColumnsDefinition(cot =>
                                {
                                    for (int nhom = 0; nhom < 3; nhom++)
                                    {
                                        cot.ConstantColumn(18);
                                        cot.ConstantColumn(30);
                                        cot.RelativeColumn(1);
                                        cot.ConstantColumn(32);
                                        cot.ConstantColumn(24);
                                    }
                                });

                                static IContainer OHeader(IContainer c) => c.Border(0.5f).BorderColor("#334155").Background("#E2E8F0").PaddingVertical(1.5f).PaddingHorizontal(2).AlignCenter().AlignMiddle();
                                static IContainer ODuLieu(IContainer c) => c.Border(0.5f).BorderColor("#475569").PaddingVertical(1.5f).PaddingHorizontal(2).AlignMiddle();

                                bangMon.Header(h =>
                                {
                                    for (int nhom = 0; nhom < 3; nhom++)
                                    {
                                        h.Cell().Element(OHeader).Text("STT").Bold().FontSize(6.5f);
                                        h.Cell().Element(OHeader).Text("VT").Bold().FontSize(6.5f);
                                        h.Cell().Element(OHeader).Text("Tên môn học").Bold().FontSize(6.5f);
                                        h.Cell().Element(OHeader).Text("STC/ST").Bold().FontSize(6.5f);
                                        h.Cell().Element(OHeader).Text("ĐV").Bold().FontSize(6.5f);
                                    }
                                });

                                for (int dong = 0; dong < soDong; dong++)
                                {
                                    for (int nhom = 0; nhom < 3; nhom++)
                                    {
                                        int chiSo = dong + nhom * soDong;
                                        if (chiSo < danhSachMonKhongTrung.Count)
                                        {
                                            var pc = danhSachMonKhongTrung[chiSo];
                                            bangMon.Cell().Element(ODuLieu).AlignCenter().Text((chiSo + 1).ToString()).FontSize(6.5f);
                                            bangMon.Cell().Element(ODuLieu).AlignCenter().Text(pc.Subject?.ShortCode ?? "").Bold().FontSize(6.5f);
                                            bangMon.Cell().Element(ODuLieu).Text(pc.Subject?.Name ?? "").FontSize(6.5f);
                                            bangMon.Cell().Element(ODuLieu).AlignCenter().Text($"{pc.Subject?.Credits}/{pc.TotalPeriods}").FontSize(6.5f);
                                            bangMon.Cell().Element(ODuLieu).AlignCenter().Text(pc.Subject?.Department?.Code ?? "").FontSize(6.5f);
                                        }
                                        else
                                        {
                                            bangMon.Cell().Element(ODuLieu).Text("");
                                            bangMon.Cell().Element(ODuLieu).Text("");
                                            bangMon.Cell().Element(ODuLieu).Text("");
                                            bangMon.Cell().Element(ODuLieu).Text("");
                                            bangMon.Cell().Element(ODuLieu).Text("");
                                        }
                                    }
                                }
                            });
                        }
                    }

                    // 3. Ma trận Thời khóa biểu 52 tuần (kết hợp cả lịch học và lịch thi nếu có)
                    cotChinh.Item().Table(bangLich =>
                    {
                        bangLich.ColumnsDefinition(cot =>
                        {
                            cot.ConstantColumn(20);
                            cot.ConstantColumn(50);
                            for (int o = 0; o < 24; o++)
                                cot.RelativeColumn(1);
                        });

                        static IContainer OHeader(IContainer c) => c.Border(0.5f).BorderColor("#334155").Background("#E2E8F0").Padding(1.5f).AlignCenter().AlignMiddle();

                        bangLich.Header(h =>
                        {
                            h.Cell().RowSpan(2).Element(OHeader).Text("Tuần").Bold().FontSize(6.5f);
                            h.Cell().RowSpan(2).Element(OHeader).Text("Từ - đến").Bold().FontSize(6.5f);
                            h.Cell().ColumnSpan(4).Element(OHeader).Text("Thứ 2").Bold().FontSize(6.5f);
                            h.Cell().ColumnSpan(4).Element(OHeader).Text("Thứ 3").Bold().FontSize(6.5f);
                            h.Cell().ColumnSpan(4).Element(OHeader).Text("Thứ 4").Bold().FontSize(6.5f);
                            h.Cell().ColumnSpan(4).Element(OHeader).Text("Thứ 5").Bold().FontSize(6.5f);
                            h.Cell().ColumnSpan(4).Element(OHeader).Text("Thứ 6").Bold().FontSize(6.5f);
                            h.Cell().ColumnSpan(4).Element(OHeader).Text("Thứ 7").Bold().FontSize(6.5f);

                            for (int thu = 2; thu <= 6; thu++)
                            {
                                h.Cell().Element(OHeader).Text("S1").Bold().FontSize(6f);
                                h.Cell().Element(OHeader).Text("S2").Bold().FontSize(6f);
                                h.Cell().Element(OHeader).Text("C1").Bold().FontSize(6f);
                                h.Cell().Element(OHeader).Text("C2").Bold().FontSize(6f);
                            }
                            h.Cell().Element(OHeader).Text("S1").Bold().FontSize(6f);
                            h.Cell().Element(OHeader).Text("S2").Bold().FontSize(6f);
                            h.Cell().Element(OHeader).Text("C1").Bold().FontSize(6f);
                            h.Cell().Element(OHeader).Text("C2").Bold().FontSize(6f);
                        });

                        for (int soTuan = 1; soTuan <= tongSoTuan; soTuan++)
                        {
                            bangLich.Cell().Border(0.5f).BorderColor("#475569").Padding(1.2f).AlignCenter().AlignMiddle()
                                .Text(soTuan.ToString()).Bold().FontSize(6f);
                            bangLich.Cell().Border(0.5f).BorderColor("#475569").Padding(1.2f).AlignCenter().AlignMiddle()
                                .Text(HienThiNhanTiengViet.DinhDangKhoangNgayTuan(ngayBatDau, soTuan)).FontSize(5.5f);

                            var nghiCaTuan = HienThiNhanTiengViet.TimSuKienNghiCaTuan(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan);

                            if (nghiCaTuan is not null)
                            {
                                bangLich.Cell().ColumnSpan(24).Border(0.5f).BorderColor("#475569").Background("#F1F5F9")
                                    .Padding(1.5f).AlignCenter().AlignMiddle()
                                    .Text(nghiCaTuan.Title).Italic().Bold().FontSize(6.5f);
                                continue;
                            }

                            var buoiTrongTuan = duLieu.DanhSachBuoiHoc.Where(b => b.WeekNumber == soTuan).ToList();
                            foreach (var (thu, ca) in danhSachOCaHoc)
                            {
                                var nghiTrongNgay = HienThiNhanTiengViet.TimSuKienNghiTheoNgay(duLieu.DanhSachSuKienNam, ngayBatDau, soTuan, thu);

                                if (nghiTrongNgay is not null)
                                {
                                    bangLich.Cell().Border(0.5f).BorderColor("#475569").Background("#F1F5F9")
                                        .Padding(1f).AlignCenter().AlignMiddle()
                                        .Text(nghiTrongNgay.Title).Italic().Bold().FontSize(5f);
                                    continue;
                                }

                                var buoiTrongO = buoiTrongTuan.Where(b => b.DayOfWeek == thu && b.SessionBlock == ca).ToList();
                                if (buoiTrongO.Count == 0)
                                {
                                    bangLich.Cell().Border(0.5f).BorderColor("#475569").Text("");
                                    continue;
                                }

                                var buoiChinh = buoiTrongO[0];
                                var noiDung = buoiChinh.IsExam
                                    ? $"Thi {buoiChinh.Subject?.ShortCode}"
                                    : $"{buoiChinh.Subject?.ShortCode} {buoiChinh.PeriodCount}t";

                                if (cheDoGiaoVien)
                                    noiDung += $"\n{buoiChinh.ClassGroup?.Code}";

                                if (buoiTrongO.Count > 1)
                                    noiDung += $" (+{buoiTrongO.Count - 1})";

                                var oCell = bangLich.Cell().Border(0.5f).BorderColor("#475569")
                                    .Padding(1f).AlignCenter().AlignMiddle();

                                var vanBan = oCell.Text(noiDung).FontSize(5.5f);
                                if (buoiChinh.IsExam) vanBan.Italic().Bold();
                                else vanBan.SemiBold();
                            }
                        }
                    });

                    // 4. Bảng tổng hợp chi tiết Lịch thi (khi xuất Báo cáo tổng kết có kèm lịch thi)
                    var danhSachBuoiThi = duLieu.DanhSachBuoiHoc
                        .Where(b => b.IsExam && b.Status != SlotStatus.CancelledByEvent)
                        .OrderBy(b => b.WeekNumber).ThenBy(b => b.DayOfWeek).ThenBy(b => b.StartPeriod)
                        .ToList();

                    if (baoGomLichThi && danhSachBuoiThi.Count > 0)
                    {
                        cotChinh.Item().PaddingTop(4).Text("TỔNG HỢP LỊCH THI KẾT THÚC HỌC PHẦN").FontSize(8.5f).Bold();
                        cotChinh.Item().Table(bangThi =>
                        {
                            bangThi.ColumnsDefinition(cot =>
                            {
                                cot.ConstantColumn(24);
                                cot.ConstantColumn(45);
                                cot.RelativeColumn(2.4f);
                                if (cheDoGiaoVien) cot.ConstantColumn(75);
                                cot.ConstantColumn(40);
                                cot.ConstantColumn(70);
                                cot.ConstantColumn(55);
                                cot.RelativeColumn(1.6f);
                            });

                            static IContainer OHeader(IContainer c) => c.Border(0.5f).BorderColor("#334155").Background("#FEF9C3").Padding(2).AlignCenter().AlignMiddle();
                            static IContainer ODuLieu(IContainer c) => c.Border(0.5f).BorderColor("#475569").Padding(2).AlignMiddle();

                            bangThi.Header(h =>
                            {
                                h.Cell().Element(OHeader).Text("STT").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("VT").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Môn thi").Bold().FontSize(7);
                                if (cheDoGiaoVien) h.Cell().Element(OHeader).Text("Lớp").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Tuần").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Thứ / Ca").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Phòng thi").Bold().FontSize(7);
                                h.Cell().Element(OHeader).Text("Giảng viên").Bold().FontSize(7);
                            });

                            int sttThi = 1;
                            foreach (var buoiThi in danhSachBuoiThi)
                            {
                                bangThi.Cell().Element(ODuLieu).AlignCenter().Text((sttThi++).ToString()).FontSize(7);
                                bangThi.Cell().Element(ODuLieu).AlignCenter().Text(buoiThi.Subject?.ShortCode ?? "").Bold().FontSize(7);
                                bangThi.Cell().Element(ODuLieu).Text(buoiThi.Subject?.Name ?? "").FontSize(7);
                                if (cheDoGiaoVien) bangThi.Cell().Element(ODuLieu).AlignCenter().Text(buoiThi.ClassGroup?.Code ?? "").Bold().FontSize(7);
                                bangThi.Cell().Element(ODuLieu).AlignCenter().Text($"Tuần {buoiThi.WeekNumber}").FontSize(7);
                                bangThi.Cell().Element(ODuLieu).AlignCenter().Text($"{HienThiNhanTiengViet.LayTenThu(buoiThi.DayOfWeek)} · {HienThiNhanTiengViet.LayNhanCaHoc(buoiThi.SessionBlock)}").FontSize(7);
                                bangThi.Cell().Element(ODuLieu).AlignCenter().Text(buoiThi.Room?.Code ?? "").Bold().FontSize(7);
                                bangThi.Cell().Element(ODuLieu).Text(buoiThi.Teacher?.FullName ?? "").FontSize(7);
                            }
                        });
                    }

                    // 5. Chân trang: Ghi chú + Thời gian biểu + Chữ ký
                    cotChinh.Item().PaddingTop(4).Row(chanTrang =>
                    {
                        chanTrang.RelativeItem(1).Column(ghiChu =>
                        {
                            ghiChu.Item().Text("Ghi chú:").Bold().Italic().FontSize(7.5f);
                            ghiChu.Item().Text("- Cán bộ quản lý đào tạo: Phòng QLĐT.").FontSize(7);
                            ghiChu.Item().Text("Lịch học và thi theo phiên bản đã công bố.").FontSize(7);
                        });

                        chanTrang.RelativeItem(1).Table(bangGio =>
                        {
                            bangGio.ColumnsDefinition(c => { c.ConstantColumn(45); c.RelativeColumn(); c.RelativeColumn(); });
                            static IContainer OCell(IContainer c) => c.Border(0.5f).BorderColor("#475569").Padding(1.5f).AlignCenter().AlignMiddle();
                            bangGio.Cell().ColumnSpan(3).Element(OCell).Text("Thời gian biểu").Bold().FontSize(7);
                            bangGio.Cell().Element(OCell).Text("").FontSize(6.5f);
                            bangGio.Cell().Element(OCell).Text("Sáng").Bold().FontSize(6.5f);
                            bangGio.Cell().Element(OCell).Text("Chiều").Bold().FontSize(6.5f);
                            bangGio.Cell().Element(OCell).Text("Tiết 1").Bold().FontSize(6.5f); bangGio.Cell().Element(OCell).Text("7h30–8h20").FontSize(6.5f); bangGio.Cell().Element(OCell).Text("13h00–13h50").FontSize(6.5f);
                            bangGio.Cell().Element(OCell).Text("Tiết 2").Bold().FontSize(6.5f); bangGio.Cell().Element(OCell).Text("8h30–9h20").FontSize(6.5f); bangGio.Cell().Element(OCell).Text("14h00–14h50").FontSize(6.5f);
                            bangGio.Cell().Element(OCell).Text("Tiết 3").Bold().FontSize(6.5f); bangGio.Cell().Element(OCell).Text("9h30–10h20").FontSize(6.5f); bangGio.Cell().Element(OCell).Text("15h00–15h50").FontSize(6.5f);
                            bangGio.Cell().Element(OCell).Text("Tiết 4").Bold().FontSize(6.5f); bangGio.Cell().Element(OCell).Text("10h30–11h20").FontSize(6.5f); bangGio.Cell().Element(OCell).Text("16h00–16h50").FontSize(6.5f);
                        });

                        chanTrang.RelativeItem(1).AlignCenter().Column(chuKy =>
                        {
                            chuKy.Item().AlignCenter().Text($"Hà Nội, ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}").Italic().FontSize(7.5f);
                            chuKy.Item().AlignCenter().Text(duLieu.PhienBanLich?.SignedByTitle ?? "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT").Bold().FontSize(7.5f);
                            if (duLieuAnhChuKy is not null)
                            {
                                chuKy.Item().PaddingVertical(2).AlignCenter().Height(32).Image(duLieuAnhChuKy).FitArea();
                                if (!string.IsNullOrWhiteSpace(duLieu.PhienBanLich?.SignedByName))
                                    chuKy.Item().AlignCenter().Text(duLieu.PhienBanLich.SignedByName).Bold().FontSize(7.5f);
                                if (!string.IsNullOrWhiteSpace(duLieu.PhienBanLich?.SignatureHash))
                                    chuKy.Item().AlignCenter().Text($"Đã ký số · {duLieu.PhienBanLich.SignedAt?.ToLocalTime():dd/MM/yyyy HH:mm} · {duLieu.PhienBanLich.SignatureHash[..Math.Min(12, duLieu.PhienBanLich.SignatureHash.Length)]}")
                                        .FontSize(6f).FontColor("#166534");
                            }
                        });
                    });
                });
            });
        });

        var noiDungPdf = taiLieuPdf.GeneratePdf();
        var maDinhDanh = cheDoGiaoVien
            ? duLieu.GiaoVienDangXem!.Code
            : (duLieu.LopDangXem?.Code ?? "ToanTruong");
        var namHocChuoi = duLieu.NamHoc?.AcademicYear ?? "2026-2027";
        var tenTepAnToan = $"ThoiKhoaBieu_{maDinhDanh}_{namHocChuoi}.pdf".Replace(" ", "_");
        return (noiDungPdf, tenTepAnToan);
    }
}
