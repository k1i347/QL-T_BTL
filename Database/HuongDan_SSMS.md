# Hướng dẫn Quản trị Cơ sở dữ liệu bằng SSMS & Bản đồ Đồng bộ

## 1. Thông tin kết nối trong SQL Server Management Studio (SSMS)
- **Server name**: `(localdb)\MSSQLLocalDB`
- **Authentication**: `Windows Authentication`
- **Database**: `QuanLyThoiKhoaBieu`

> **Lưu ý**: Khi chạy ứng dụng web lần đầu (`dotnet run`), hệ thống tự động tạo database `QuanLyThoiKhoaBieu`, nạp dữ liệu mẫu 52 tuần và cài đặt toàn bộ **4 Views, 5 Stored Procedures và 2 Triggers** từ tệp `02_TaoView_ThuTuc_Trigger.sql`.

---

## 2. Thứ tự chạy các tệp SQL thủ công trong SSMS (nếu muốn khởi tạo lại từ đầu)
1. **`01_TaoBangCoSoDuLieu.sql`**: Tạo database `QuanLyThoiKhoaBieu`, toàn bộ 20 bảng tiếng Việt, khóa chính, khóa ngoại và các ràng buộc `CHECK` / `UNIQUE`.
2. **`02_TaoView_ThuTuc_Trigger.sql`**: Tạo 4 View tra cứu, 5 Stored Procedure nghiệp vụ và 2 Trigger đồng bộ tự động.
3. **`03_CauLenhMau_SSMS.sql`**: Tập hợp các câu lệnh mẫu để thêm/sửa/xóa/thống kê/tra cứu trực tiếp trong SSMS.
4. **`04_DieuChinhLich.sql`** & **`05_NangCapNghiepVuQLXL.sql`**: Tự động chạy khi khởi động ứng dụng, mở rộng thêm các bảng nghiệp vụ QLXL (`dbo.QuanHeLop`, `dbo.BaiHoc`, `dbo.GiaoVienBaiHoc`, `dbo.SuKienNghiRiengLop`, `dbo.DotXepThoiKhoaBieu`, `dbo.YeuCauDoiLich`, `dbo.YeuCauMuonPhong`).

---

## 3. Đồng bộ 2 chiều giữa Web và SSMS (20 bảng tiếng Việt)
Vì Web (EF Core qua `Models/ThucTheCoSoDuLieu.cs`) và SSMS dùng **chung 1 database SQL Server `QuanLyThoiKhoaBieu`** với tên bảng và tên cột Việt hóa 1-1:

| Nhóm | Bảng trong SSMS | Lớp thực thể trong VS |
|---|---|---|
| Danh mục | `dbo.KhoaDonVi`, `dbo.NamHoc`, `dbo.LopHoc`, `dbo.GiaoVien`, `dbo.MonHoc`, `dbo.PhongHoc` | `Department`, `AcademicTerm`, `ClassGroup`, `Teacher`, `Subject`, `Room` |
| Đào tạo & Ràng buộc | `dbo.ChuongTrinhDaoTao`, `dbo.ChiTietChuongTrinhDaoTao`, `dbo.PhanCongGiangDay`, `dbo.LichBanGiaoVien`, `dbo.SuKienNamHoc`, `dbo.CauHinhLich` | `TrainingProgram`, `CurriculumItem`, `TeachingAssignment`, `TeacherUnavailability`, `AnnualCalendarEvent`, `ScheduleConfig` |
| Thời khóa biểu | `dbo.PhienBanThoiKhoaBieu`, `dbo.BuoiHoc` | `TimetableVersion`, `ScheduleSlot` |
| Đột xuất & Học bù | `dbo.SuKienDotXuat`, `dbo.LopAnhHuongSuKien`, `dbo.DeXuatHocBu` | `EmergencyEvent`, `EmergencyEventClass`, `MakeupProposal` |
| Lưu vết, TB & TK | `dbo.NhatKyLuuVet`, `dbo.ThongBaoHeThong`, `dbo.TaiKhoan` | `ScheduleAuditLog`, `SystemNotification`, `AppUser` |

### Các đối tượng SQL Server sẵn dùng trong SSMS
- **Views**: `dbo.vw_ThoiKhoaBieuChiTiet`, `dbo.vw_PhanCongDayDu`, `dbo.vw_ThongKeTaiGiangDay`, `dbo.vw_ThongKeSuDungPhong`
- **Stored Procedures**: `dbo.sp_ThemGiaoVienKemTaiKhoan`, `dbo.sp_ThemLopHoc`, `dbo.sp_ThemPhongHoc`, `dbo.sp_TraCuuLichLop`, `dbo.sp_TraCuuLichGiaoVien`
- **Triggers**:
  - `dbo.trg_GiaoVien_SauKhiThem_TuTaoTaiKhoan` — Tự tạo tài khoản đăng nhập vào `dbo.TaiKhoan` mỗi khi `INSERT` vào `dbo.GiaoVien` trong SSMS.
  - `dbo.trg_BuoiHoc_SauKhiSua_GhiNhatKy` — Tự ghi nhật ký lưu vết vào `dbo.NhatKyLuuVet` mỗi khi `UPDATE` trực tiếp bảng `dbo.BuoiHoc` trong SSMS.
