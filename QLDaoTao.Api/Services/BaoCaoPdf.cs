using BaiTapLon.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BaiTapLon.Services;

public static class BaoCaoPdf
{
    private static string GhiChuPhong(Room r) => r.RoomType switch
    {
        RoomType.PhongMay => "MT",
        RoomType.ThucHanh => "TH",
        RoomType.HoiTruong => "HT",
        _ => ""
    };

    private static byte[]? LoadAsset(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;
        var rel = relativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var paths = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", rel),
            Path.Combine(AppContext.BaseDirectory, "wwwroot", rel)
        };
        var found = paths.FirstOrDefault(File.Exists);
        return found is not null ? File.ReadAllBytes(found) : null;
    }

    public static byte[] LichPhong(DuLieuThoiKhoaBieuNam data, List<Room> rooms, int week)
    {
        var entries = data.DanhSachBuoiHoc
            .Where(x => x.WeekNumber == week && x.Status != SlotStatus.CancelledByEvent)
            .ToLookup(x => (x.RoomId, x.DayOfWeek, x.SessionBlock <= 2 ? 1 : x.SessionBlock <= 4 ? 2 : 3));

        var mon = DieuChinhLich.Ngay(data.NamHoc ?? new AcademicTerm(), week, 2);
        var sun = mon.AddDays(6);
        var chuKyBytes = LoadAsset(data.PhienBanLich?.DigitalSignaturePath);

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.MarginHorizontal(14);
            page.MarginVertical(12);
            page.DefaultTextStyle(t => t.FontFamily("Times New Roman").FontSize(7.2f).FontColor("#000000"));

            page.Header().PaddingBottom(6).Row(row =>
            {
                row.RelativeItem(2).AlignLeft().AlignMiddle().Text($"TUẦN {week}").Bold().Italic().FontSize(9.5f);
                row.RelativeItem(6).AlignCenter().AlignMiddle().Text($"LỊCH HỘI TRƯỜNG NĂM HỌC {data.NamHoc?.AcademicYear}").Bold().FontSize(11);
                row.RelativeItem(2).AlignRight().AlignMiddle().Text($"{mon:dd/MM/yyyy} - {sun:dd/MM/yyyy}").Bold().FontSize(9);
            });

            page.Content().Column(col =>
            {
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(22);
                        c.ConstantColumn(44);
                        for (int i = 0; i < 21; i++) c.RelativeColumn();
                        c.ConstantColumn(30);
                    });

                    table.Header(h =>
                    {
                        h.Cell().Element(HeaderCell).Text("");
                        h.Cell().Element(HeaderCell).Text("");
                        for (int day = 2; day <= 8; day++)
                            h.Cell().ColumnSpan(3).Element(HeaderCell).Text(day == 8 ? "CN" : day.ToString()).Bold();
                        h.Cell().RowSpan(2).Element(HeaderCell).Text("GHI\nCHÚ").Bold().FontSize(6.8f);

                        h.Cell().Element(HeaderCell).Text("SL").Bold();
                        h.Cell().Element(HeaderCell).Text("HTrường").Bold().Italic();
                        for (int day = 2; day <= 8; day++)
                            foreach (var label in new[] { "S", "C", "T" })
                                h.Cell().Element(HeaderCell).Text(label);
                    });

                    foreach (var r in rooms.OrderBy(r => r.Code))
                    {
                        table.Cell().Element(Cell).Text(r.Capacity.ToString()).Bold();
                        table.Cell().Element(Cell).Text(r.Code).Bold().Italic();

                        for (int day = 2; day <= 8; day++)
                        {
                            for (int shift = 1; shift <= 3; shift++)
                            {
                                var items = entries[(r.Id, day, shift)]
                                    .OrderBy(s => s.StartPeriod)
                                    .GroupBy(s => (Code: s.ClassGroup?.Code ?? "", s.IsExam))
                                    .Select(g => g.First())
                                    .ToList();

                                table.Cell().Element(Cell).Text(txt =>
                                {
                                    txt.AlignCenter();
                                    for (int i = 0; i < items.Count; i++)
                                    {
                                        var s = items[i];
                                        if (i > 0) txt.Line("");
                                        var label = $"{s.ClassGroup?.Code}{(s.IsExam ? " Thi" : "")}";
                                        var span = txt.Span(label).FontSize(6.5f);
                                        if (s.IsExam) span.Bold();
                                    }
                                });
                            }
                        }

                        var note = GhiChuPhong(r);
                        table.Cell().Element(Cell).Text(note).Bold().FontSize(6.8f);
                    }
                });

                col.Item().PaddingTop(8).Row(foot =>
                {
                    foot.RelativeItem(7).Column(notes =>
                    {
                        notes.Spacing(1.5f);
                        notes.Item().Text("* Ghi chú:").Bold().Italic().FontSize(8.5f);
                        notes.Item().Text("1. Yêu cầu thực hiện điều phối hội trường theo đúng lịch hội trường đã ban hành.").Bold().FontSize(8);
                        notes.Item().Text("Các trường hợp thay đổi phải có đề xuất và được Lãnh đạo phòng QLĐT & BDNC phê duyệt").Bold().FontSize(8);
                        notes.Item().Text("2. Hàng Tuần, Tháng, tăng cường kiểm tra việc thực hiện lịch hội trường và thống kê báo cáo Ban Giám đốc Học viện").Bold().FontSize(8);
                        notes.Item().Text("3. Đề nghị phòng Hậu cần bố trí phòng học cho giảng viên dạy giỏi theo yêu cầu của giảng viên các Khoa").Bold().FontSize(8);
                    });
                    foot.RelativeItem(3).AlignCenter().Column(sign =>
                    {
                        var chucDanh = data.PhienBanLich?.SignedByTitle ?? "TRƯỞNG PHÒNG";
                        sign.Item().AlignCenter().Text(chucDanh).Bold().FontSize(9.5f);
                        if (chuKyBytes is not null)
                            sign.Item().PaddingVertical(3).AlignCenter().MaxHeight(36).Image(chuKyBytes);
                        else
                            sign.Item().Height(30);
                        if (!string.IsNullOrWhiteSpace(data.PhienBanLich?.SignedByName))
                            sign.Item().AlignCenter().Text(data.PhienBanLich.SignedByName).Bold().FontSize(9.5f);
                    });
                });
            });
        })).GeneratePdf();
    }

    private static IContainer HeaderCell(IContainer cell) =>
        cell.Border(0.5f).BorderColor("#1E293B").PaddingVertical(2).PaddingHorizontal(2).AlignCenter().AlignMiddle();

    private static IContainer Cell(IContainer cell) =>
        cell.Border(0.45f).BorderColor("#334155").PaddingVertical(2).PaddingHorizontal(2).AlignCenter().AlignMiddle();

    public static async Task<byte[]> TongKet(int term, DichVuTraCuuVaBaoCao reports, int? versionId = null)
    {
        var data = await reports.LayDuLieuThoiKhoaBieuNamAsync(term, maPhienBanCuThe: versionId);
        var classes = await reports.LayThongKeTienDoLopAsync(term, versionId);
        var teachers = await reports.LayThongKeTaiGiaoVienAsync(term, versionId);
        var rooms = await reports.LayThongKeSuDungPhongAsync(term, versionId);
        var changes = await reports.LayDanhSachDieuChinhPhienBanAsync(term, versionId);

        var logoBytes = LoadAsset("images/logo-hvannd.jpg");
        var chuKyBytes = LoadAsset(data.PhienBanLich?.DigitalSignaturePath);

        int tongKeHoach = classes.Sum(x => x.TongTietKeHoach);
        int tongChinhKhoa = classes.Sum(x => x.SoTietChinhKhoa);
        int tongBu = classes.Sum(x => x.SoTietHocBu);
        int tongHoan = classes.Sum(x => x.SoTietBiHoan);
        int tongThi = classes.Sum(x => x.SoBuoiThi);
        double tyLeHoanThanh = tongKeHoach > 0 ? Math.Round((tongChinhKhoa + tongBu) * 100.0 / tongKeHoach, 1) : 0;
        double tbSuDungPhong = rooms.Count > 0 ? Math.Round(rooms.Average(r => r.TyLeSuDungPhanTram), 1) : 0;

        static IContainer OHeader(IContainer c) =>
            c.Border(0.5f).BorderColor("#334155").Background("#E2E8F0").PaddingVertical(3).PaddingHorizontal(4).AlignCenter().AlignMiddle();
        static IContainer ODuLieu(IContainer c, bool chan = false) =>
            c.Border(0.45f).BorderColor("#64748B").Background(chan ? "#F8FAFC" : "#FFFFFF").PaddingVertical(2.5f).PaddingHorizontal(4).AlignMiddle();
        static IContainer OTong(IContainer c) =>
            c.Border(0.5f).BorderColor("#334155").Background("#EDF6FF").PaddingVertical(3).PaddingHorizontal(4).AlignMiddle();
        static IContainer OKpi(IContainer c) =>
            c.Border(0.5f).BorderColor("#94A3B8").Background("#F8FAFC").PaddingVertical(4).PaddingHorizontal(6).AlignCenter().AlignMiddle();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(24);
            page.MarginVertical(18);
            page.DefaultTextStyle(t => t.FontFamily("Times New Roman").FontSize(8.5f).FontColor("#0F172A"));

            page.Footer().AlignRight().Text(txt =>
            {
                txt.DefaultTextStyle(s => s.FontSize(7.5f).FontColor("#64748B"));
                txt.Span("Trang ");
                txt.CurrentPageNumber();
                txt.Span(" / ");
                txt.TotalPages();
            });

            page.Content().Column(col =>
            {
                col.Spacing(7);

                // Quốc hiệu + Tiêu đề đơn vị chuẩn Học viện ANND
                col.Item().Row(hdr =>
                {
                    hdr.RelativeItem(5).Row(left =>
                    {
                        left.Spacing(6);
                        if (logoBytes is not null)
                            left.AutoItem().Width(38).Height(38).AlignMiddle().Image(logoBytes).FitArea();
                        left.AutoItem().AlignMiddle().Column(c =>
                        {
                            c.Item().AlignCenter().Text("BỘ CÔNG AN").FontSize(8.5f).Bold();
                            c.Item().AlignCenter().Text("HỌC VIỆN AN NINH NHÂN DÂN").FontSize(8.5f).Bold();
                            c.Item().AlignCenter().Text("PHÒNG QUẢN LÝ ĐÀO TẠO").FontSize(7.5f).Italic();
                        });
                    });

                    hdr.RelativeItem(5).AlignMiddle().AlignRight().Column(right =>
                    {
                        right.Item().AlignCenter().Text("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM").FontSize(8.5f).Bold();
                        right.Item().AlignCenter().Text("Độc lập - Tự do - Hạnh phúc").FontSize(8.5f).Bold().Italic();
                        right.Item().PaddingTop(2).AlignCenter().Width(110).LineHorizontal(0.6f).LineColor("#334155");
                    });
                });

                col.Item().AlignCenter().Column(title =>
                {
                    title.Item().AlignCenter().Text("BÁO CÁO TỔNG KẾT CÔNG TÁC TỔ CHỨC ĐÀO TẠO").FontSize(13).Bold().FontColor("#102B4E");
                    title.Item().AlignCenter().Text($"NĂM HỌC {data.NamHoc?.AcademicYear ?? "2026-2027"} · {data.NamHoc?.Name}").FontSize(9.5f).Bold();
                    title.Item().AlignCenter().Text($"Phiên bản: {data.PhienBanLich?.Name ?? "Chưa xác định"} · Trạng thái: {data.PhienBanLich?.Status.ToLabel() ?? "-"}").FontSize(8).Italic().FontColor("#475569");
                });

                // I. Chỉ số tổng hợp
                col.Item().Column(sec =>
                {
                    sec.Spacing(3);
                    sec.Item().Text("I. CHỈ SỐ TỔNG HỢP TOÀN TRƯỜNG").FontSize(9.5f).Bold().FontColor("#102B4E");
                    sec.Item().Table(kpi =>
                    {
                        kpi.ColumnsDefinition(c => { for (int i = 0; i < 5; i++) c.RelativeColumn(); });
                        void KpiCell(string label, string val, string sub) => kpi.Cell().Element(OKpi).Column(x =>
                        {
                            x.Item().AlignCenter().Text(label).FontSize(7).FontColor("#475569");
                            x.Item().AlignCenter().Text(val).FontSize(10.5f).Bold().FontColor("#102B4E");
                            x.Item().AlignCenter().Text(sub).FontSize(7).FontColor("#475569");
                        });

                        KpiCell("Lớp / Tiết chính khóa", $"{classes.Count} lớp", $"{tongChinhKhoa}/{tongKeHoach} tiết ({tyLeHoanThanh:F1}%)");
                        KpiCell("Lịch thi kết thúc", $"{tongThi} buổi", $"Bù: {tongBu} t · Hoãn: {tongHoan} t");
                        KpiCell("Giảng viên", $"{teachers.Count} GV", $"{teachers.Sum(t => t.TongTietHieuLuc)} tiết giảng dạy");
                        KpiCell("Phòng / Hội trường", $"{rooms.Count} phòng", $"TB sử dụng: {tbSuDungPhong:F1}%");
                        KpiCell("Điều chỉnh / Đột xuất", $"{changes.Count} lượt", data.PhienBanLich?.SignedByName is not null ? "Đã ký xác thực" : "Chờ ký duyệt");
                    });
                });

                // II. Tiến độ đào tạo & Lịch thi theo lớp
                col.Item().Column(sec =>
                {
                    sec.Spacing(3);
                    sec.Item().Text("II. TIẾN ĐỘ ĐÀO TẠO & LỊCH THI THEO LỚP").FontSize(9.5f).Bold().FontColor("#102B4E");
                    sec.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(22);
                            c.ConstantColumn(68);
                            c.RelativeColumn(2.4f);
                            c.ConstantColumn(38);
                            c.ConstantColumn(42);
                            c.ConstantColumn(44);
                            c.ConstantColumn(32);
                            c.ConstantColumn(38);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Element(OHeader).Text("STT").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Mã lớp").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Tên lớp").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("KH (t)").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Đã xếp").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Hoãn/Bù").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Thi").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Tỷ lệ").Bold().FontSize(7.5f);
                        });
                        for (int i = 0; i < classes.Count; i++)
                        {
                            var x = classes[i];
                            bool chan = i % 2 == 1;
                            double pct = x.TongTietKeHoach > 0 ? Math.Round((x.SoTietChinhKhoa + x.SoTietHocBu) * 100.0 / x.TongTietKeHoach, 1) : 0;
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text((i + 1).ToString()).FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.MaLop).Bold().FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.TenLop).FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.TongTietKeHoach.ToString()).FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.SoTietChinhKhoa.ToString()).FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text($"{x.SoTietBiHoan}/{x.SoTietHocBu}").FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.SoBuoiThi.ToString()).FontSize(7.5f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text($"{pct:F1}%").Bold().FontSize(7.5f);
                        }
                        t.Cell().ColumnSpan(3).Element(OTong).AlignCenter().Text("TỔNG CỘNG").Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(tongKeHoach.ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(tongChinhKhoa.ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text($"{tongHoan}/{tongBu}").Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(tongThi.ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text($"{tyLeHoanThanh:F1}%").Bold().FontSize(7.5f);
                    });
                });

                // III. Tải giảng dạy của giảng viên
                col.Item().Column(sec =>
                {
                    sec.Spacing(3);
                    sec.Item().Text("III. TẢI GIẢNG DẠY CỦA GIẢNG VIÊN").FontSize(9.5f).Bold().FontColor("#102B4E");
                    sec.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(22);
                            c.ConstantColumn(42);
                            c.RelativeColumn(2.1f);
                            c.RelativeColumn(1.8f);
                            c.ConstantColumn(40);
                            c.ConstantColumn(34);
                            c.ConstantColumn(40);
                            c.ConstantColumn(86);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Element(OHeader).Text("STT").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Mã GV").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Họ và tên").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Khoa / Đơn vị").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Chính khóa").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Học bù").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Tổng tiết").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Quy mô").Bold().FontSize(7.5f);
                        });
                        for (int i = 0; i < teachers.Count; i++)
                        {
                            var x = teachers[i];
                            bool chan = i % 2 == 1;
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text((i + 1).ToString()).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.MaGiaoVien).Bold().FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.HoTen).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.TenKhoa).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.SoTietChinhKhoa.ToString()).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.SoTietHocBu.ToString()).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.TongTietHieuLuc.ToString()).Bold().FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.TomTatQuyMo).FontSize(7f);
                        }
                        t.Cell().ColumnSpan(4).Element(OTong).AlignCenter().Text($"TỔNG CỘNG ({teachers.Count} giảng viên)").Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(teachers.Sum(x => x.SoTietChinhKhoa).ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(teachers.Sum(x => x.SoTietHocBu).ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(teachers.Sum(x => x.TongTietHieuLuc).ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).Text("");
                    });
                });

                // IV. Hiệu suất sử dụng phòng học / Hội trường
                col.Item().Column(sec =>
                {
                    sec.Spacing(3);
                    sec.Item().Text("IV. HIỆU SUẤT SỬ DỤNG PHÒNG HỌC / HỘI TRƯỜNG").FontSize(9.5f).Bold().FontColor("#102B4E");
                    sec.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(22);
                            c.ConstantColumn(52);
                            c.RelativeColumn(2.4f);
                            c.ConstantColumn(74);
                            c.ConstantColumn(40);
                            c.ConstantColumn(44);
                            c.ConstantColumn(40);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Element(OHeader).Text("STT").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Mã phòng").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Tên phòng").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Loại phòng").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Sức chứa").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Tiết dùng").Bold().FontSize(7.5f);
                            h.Cell().Element(OHeader).Text("Tỷ lệ").Bold().FontSize(7.5f);
                        });
                        for (int i = 0; i < rooms.Count; i++)
                        {
                            var x = rooms[i];
                            bool chan = i % 2 == 1;
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text((i + 1).ToString()).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.MaPhong).Bold().FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).Text(x.TenPhong).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.LoaiPhong).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.SucChua.ToString()).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(x.SoTietSuDung.ToString()).FontSize(7.2f);
                            t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text($"{x.TyLeSuDungPhanTram:F1}%").Bold().FontSize(7.2f);
                        }
                        t.Cell().ColumnSpan(4).Element(OTong).AlignCenter().Text($"TỔNG / TRUNG BÌNH ({rooms.Count} phòng)").Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(rooms.Sum(x => x.SucChua).ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text(rooms.Sum(x => x.SoTietSuDung).ToString()).Bold().FontSize(7.5f);
                        t.Cell().Element(OTong).AlignCenter().Text($"{tbSuDungPhong:F1}%").Bold().FontSize(7.5f);
                    });
                });

                // V. Tổng hợp sự kiện đột xuất & Điều chỉnh lịch
                col.Item().Column(sec =>
                {
                    sec.Spacing(3);
                    sec.Item().Text("V. TỔNG HỢP SỰ KIỆN ĐỘT XUẤT & ĐIỀU CHỈNH LỊCH").FontSize(9.5f).Bold().FontColor("#102B4E");
                    if (changes.Count == 0)
                    {
                        sec.Item().Text("Không phát sinh sự kiện đột xuất hoặc điều chỉnh lịch trong phiên bản này.").Italic().FontSize(8).FontColor("#475569");
                    }
                    else
                    {
                        var hienThi = changes.Take(15).ToList();
                        sec.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(22);
                                c.ConstantColumn(52);
                                c.RelativeColumn(2f);
                                c.RelativeColumn(1.8f);
                                c.RelativeColumn(2.2f);
                            });
                            t.Header(h =>
                            {
                                h.Cell().Element(OHeader).Text("STT").Bold().FontSize(7.5f);
                                h.Cell().Element(OHeader).Text("Ngày").Bold().FontSize(7.5f);
                                h.Cell().Element(OHeader).Text("Nội dung / Sự kiện").Bold().FontSize(7.5f);
                                h.Cell().Element(OHeader).Text("Lớp · Môn học").Bold().FontSize(7.5f);
                                h.Cell().Element(OHeader).Text("Thay đổi (Trước → Sau)").Bold().FontSize(7.5f);
                            });
                            for (int i = 0; i < hienThi.Count; i++)
                            {
                                var ch = hienThi[i];
                                bool chan = i % 2 == 1;
                                t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text((i + 1).ToString()).FontSize(7.2f);
                                t.Cell().Element(c => ODuLieu(c, chan)).AlignCenter().Text(ch.EventDate.ToString("dd/MM/yyyy")).FontSize(7.2f);
                                t.Cell().Element(c => ODuLieu(c, chan)).Text(ch.Title).Bold().FontSize(7.2f);
                                t.Cell().Element(c => ODuLieu(c, chan)).Text($"{ch.ClassName} · {ch.SubjectName}").FontSize(7.2f);
                                t.Cell().Element(c => ODuLieu(c, chan)).Text($"{(string.IsNullOrEmpty(ch.Before) ? "(Bổ sung)" : ch.Before)} → {ch.After}").FontSize(7f);
                            }
                        });
                        if (changes.Count > 15)
                            sec.Item().Text($"(Hiển thị 15/{changes.Count} điều chỉnh gần nhất; xem chi tiết đầy đủ tại mục Nhật ký lưu vết.)").Italic().FontSize(7.5f).FontColor("#475569");
                    }
                });

                // Chân trang: Nơi nhận + Chữ ký số
                col.Item().ShowEntire().PaddingTop(8).Row(foot =>
                {
                    foot.RelativeItem(1.25f).Column(notes =>
                    {
                        notes.Spacing(2);
                        notes.Item().Text("Nơi nhận & Ghi chú:").Bold().Italic().FontSize(8);
                        notes.Item().Text("- Ban Giám đốc Học viện (để báo cáo);").FontSize(7.5f);
                        notes.Item().Text("- Các Khoa, đơn vị giảng dạy và các lớp;").FontSize(7.5f);
                        notes.Item().Text("- Lưu: Phòng Quản lý đào tạo.").FontSize(7.5f);
                    });
                    foot.RelativeItem(1).AlignCenter().Column(sign =>
                    {
                        sign.Item().AlignCenter().Text($"Hà Nội, ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}").Italic().FontSize(8);
                        sign.Item().AlignCenter().Text(data.PhienBanLich?.SignedByTitle ?? "TL. GIÁM ĐỐC / TRƯỞNG PHÒNG QLĐT").Bold().FontSize(8.5f);
                        if (chuKyBytes is not null)
                        {
                            sign.Item().PaddingVertical(3).AlignCenter().MaxHeight(38).Image(chuKyBytes).FitArea();
                            if (!string.IsNullOrWhiteSpace(data.PhienBanLich?.SignedByName))
                                sign.Item().AlignCenter().Text(data.PhienBanLich.SignedByName).Bold().FontSize(8.5f);
                            if (!string.IsNullOrWhiteSpace(data.PhienBanLich?.SignatureHash))
                                sign.Item().AlignCenter().Text($"✓ Đã ký số · {data.PhienBanLich.SignedAt?.ToLocalTime():dd/MM/yyyy HH:mm} · {data.PhienBanLich.SignatureHash[..Math.Min(12, data.PhienBanLich.SignatureHash.Length)]}")
                                    .FontSize(6.5f).FontColor("#166534");
                        }
                        else
                        {
                            sign.Item().Height(34);
                        }
                    });
                });
            });
        })).GeneratePdf();
    }
}
