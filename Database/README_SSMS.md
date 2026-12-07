# Hướng dẫn Quản trị Cơ sở dữ liệu bằng SSMS & Bản đồ Mã nguồn

## 1. Thông tin kết nối trong SQL Server Management Studio (SSMS)
- **Server name**: `(localdb)\MSSQLLocalDB`
- **Authentication**: `Windows Authentication`
- **Database**: `QuanLyThoiKhoaBieu`

> **Lưu ý**: Khi chạy ứng dụng web lần đầu (`dotnet run`), hệ thống tự động tạo database `QuanLyThoiKhoaBieu`, nạp dữ liệu mẫu 52 tuần (6 lớp, 27 giáo viên, 21 phòng học, 14 môn học, 84 phân công) và cài đặt toàn bộ **4 Views, 5 Stored Procedures và 2 Triggers** từ file `02_Views_Procedures_Triggers.sql`.

---

## 2. Thứ tự chạy các tệp SQL thủ công trong SSMS (nếu muốn khởi tạo lại từ đầu)
1. **`01_CreateSchema.sql`**: Tạo database `QuanLyThoiKhoaBieu`, toàn bộ 18 bảng dữ liệu, khóa chính, khóa ngoại và các ràng buộc `CHECK` / `UNIQUE`.
2. **`02_Views_Procedures_Triggers.sql`**: Tạo 4 View tra cứu, 5 Stored Procedure nghiệp vụ và 2 Trigger đồng bộ tự động.
3. **`03_Sample_SSMS_Queries.sql`**: Tập hợp các câu lệnh mẫu để thêm/sửa/xóa/thống kê/backup/restore trực tiếp trong SSMS.

---

## 3. Đồng bộ 2 chiều giữa Web và SSMS
Vì Web (EF Core) và SSMS dùng **chung 1 database SQL Server `QuanLyThoiKhoaBieu`**, mọi thao tác từ bên này sẽ xuất hiện ngay lập tức ở bên kia:

| Tác vụ làm trong SSMS | Kết quả tự động trên Web |
|---|---|
| `INSERT INTO dbo.Teachers ...` (thêm giáo viên mới) | Trigger `trg_Teachers_AfterInsert_AutoUser` **tự động tạo luôn tài khoản đăng nhập** cho giáo viên (username = mã GV viết thường, mật khẩu mặc định `123456`) và hiển thị ngay trên trang Danh mục + Người dùng. |
| `UPDATE dbo.ScheduleSlots ...` (đổi phòng/tuần/thứ trực tiếp trong SQL) | Trigger `trg_ScheduleSlots_AfterUpdate_Audit` **tự động ghi nhật ký vào `ScheduleAuditLogs`** với người thực hiện `SSMS Direct SQL` và cập nhật ngay lên bảng TKB 52 tuần trên Web. |
| Thêm lớp học / phòng học / môn học / phân công trong SSMS | F5 trên Web thấy dữ liệu ngay, có thể chạy Xếp lịch tự động ngay. |
| Thêm / sửa / xếp lịch / duyệt học bù trên Web | `SELECT * FROM dbo.vw_ThoiKhoaBieuChiTiet` trong SSMS thấy dữ liệu mới ngay lập tức. |

### Các đối tượng SQL Server sẵn dùng trong SSMS
- **Views**:
  - `dbo.vw_ThoiKhoaBieuChiTiet` — Bảng TKB chi tiết đã join sẵn Lớp, Môn, Giáo viên, Phòng, Phiên bản.
  - `dbo.vw_PhanCongDayDu` — Danh sách phân công giảng dạy đầy đủ (kèm sĩ số lớp & sức chứa phòng yêu cầu).
  - `dbo.vw_ThongKeTaiGiangDay` — Tổng hợp số lớp, số buổi dạy, tổng tiết của từng giáo viên.
  - `dbo.vw_ThongKeSuDungPhong` — Thống kê số ca và tổng tiết sử dụng theo từng phòng học.
- **Stored Procedures**:
  - `dbo.sp_ThemGiaoVienKemTaiKhoan` — Thêm giáo viên mới kèm tự động tạo tài khoản đăng nhập.
  - `dbo.sp_ThemLopHoc` — Thêm lớp học mới theo mã khoa.
  - `dbo.sp_ThemPhongHoc` — Thêm phòng học mới (kèm sức chứa & loại phòng).
  - `dbo.sp_TraCuuLichLop` — Tra cứu lịch 52 tuần của một lớp đang công bố.
  - `dbo.sp_TraCuuLichGiaoVien` — Tra cứu lịch giảng dạy 52 tuần của một giáo viên.
- **Triggers**:
  - `dbo.trg_Teachers_AfterInsert_AutoUser` — Tự tạo tài khoản đăng nhập mỗi khi `INSERT` giáo viên trong SSMS.
  - `dbo.trg_ScheduleSlots_AfterUpdate_Audit` — Tự ghi nhật ký lưu vết mỗi khi `UPDATE` lịch học trực tiếp trong SSMS.

---

## 4. Bản đồ Mã nguồn (Đã đổi tên tiếng Việt dễ đọc, dễ học)

### Thư mục `Models/` (Dữ liệu & Trạng thái)
- `ThucTheCoSoDuLieu.cs`: Định nghĩa 18 bảng dữ liệu (giữ tên bảng/cột khớp 1-1 với SQL Server để dễ viết SQL trong SSMS).
- `CacTrangThaiEnum.cs`: Các kiểu liệt kê (`UserRole`, `RoomType`, `TimetableStatus`, `SlotStatus`, `EventStatus`, `ProposalStatus`).
- `HienThiNhanTiengViet.cs`: Chuyển đổi mã trạng thái, thứ, ca học (S1/S2/C1/C2) và khoảng ngày 52 tuần sang tiếng Việt.

### Thư mục `Data/` (Kết nối SQL Server & Khởi tạo dữ liệu)
- `UngDungDbContext.cs`: Cầu nối Entity Framework Core tới SQL Server `QuanLyThoiKhoaBieu`.
- `KhoiTaoDuLieuMau.cs`: Tự tạo database, chạy script SQL bằng ADO.NET an toàn và sinh dữ liệu mẫu 52 tuần + tài khoản.

### Thư mục `Services/` (Nghiệp vụ & Thuật toán)
- `DichVuXacThucTaiKhoan.cs`: Đăng nhập, phân quyền 3 vai trò (`Admin` gộp Phòng đào tạo, `GiaoVien`, `SinhVien`), đổi mật khẩu, quản lý tài khoản.
- `DichVuQuanLyDanhMuc.cs`: Thêm/sửa/xóa Lớp học, Giáo viên, Môn học, Phòng học, Khoa/Đơn vị, Năm học.
- `DichVuDaoTaoVaRangBuoc.cs`: Cấu hình lịch, phân công giảng dạy, lịch nghỉ lễ/sự kiện năm học và ràng buộc bận.
- `BoKiemTraXungDotLich.cs`: Bộ kiểm tra 6 ràng buộc cứng (trùng lớp, trùng GV, trùng phòng, sức chứa phòng, lịch bận, lịch nghỉ) và chấm điểm ràng buộc mềm.
- `DichVuXepLichTuDong.cs`: Thuật toán xếp lịch tự động toàn trường cho cả năm 52 tuần không trùng chéo giữa các lớp.
- `DichVuQuyTrinhThoiKhoaBieu.cs`: Sửa thủ công, trình duyệt, phê duyệt/công bố, nhật ký lưu vết, thông báo, sao lưu/phục hồi `.bak`.
- `DichVuSuKienDotXuatVaHocBu.cs`: Ghi nhận sự kiện đột xuất, quét tiết bị ảnh hưởng, đề xuất học bù ngày thường / Thứ Bảy và phê duyệt.
- `DichVuTraCuuVaBaoCao.cs`: Tra cứu TKB 52 tuần, thống kê 7.1–7.5 và xuất Excel (`.xls`), CSV, biểu mẫu in A4 ngang HTML/PDF.
- `BoKiemThuTuDongAT.cs`: Bộ kiểm thử tự động `AT01`–`AT13` (chạy bằng `dotnet run -- --run-acceptance-tests`).

### Thư mục `Components/Pages/` (Giao diện Web)
- `TrangChuTongQuan.razor` (`/`): Bảng điều khiển tổng quan.
- `DangNhap.razor` (`/login`): Màn hình đăng nhập.
- `QuanLyDanhMuc.razor` (`/catalog`): Quản lý danh mục 1.1–1.6.
- `DaoTaoVaRangBuoc.razor` (`/training`): Quản lý đào tạo (Chương trình đào tạo, phân công, cấu hình, ngày nghỉ & lịch bận).
- `XepLichTuDong.razor` (`/scheduler`): Chạy xếp lịch tự động cả năm 52 tuần.
- `QuanLyVaPheDuyetLich.razor` (`/timetable-manage`): Duyệt phiên bản, sửa thủ công, nhật ký & sao lưu SQL Server.
- `SuKienDotXuatVaHocBu.razor` (`/emergency`): Xử lý sự kiện đột xuất & học bù 4.1–4.8.
- `TraCuuThoiKhoaBieu.razor` (`/lookup`): Tra cứu TKB 52 tuần (cô lập dữ liệu cá nhân theo vai trò).
- `BaoCaoThongKe.razor` (`/reports`): Thống kê & xuất Excel/PDF/CSV 7.1–7.6.
- `QuanLyNguoiDung.razor` (`/users`): Quản lý tài khoản & phân quyền 6.1–6.4.
- `HoSoVaThongBao.razor` (`/profile`): Hồ sơ cá nhân, đổi mật khẩu & thông báo.
