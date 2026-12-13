# Hệ thống Quản lý Đào tạo & Xếp Thời khóa biểu 52 tuần — Học viện An ninh nhân dân

Ứng dụng web quản lý đào tạo, xếp thời khóa biểu tự động 52 tuần toàn trường, quản lý lịch thi, ký số chữ ký ảnh PNG khi công bố và đồng bộ dữ liệu hai chiều với SQL Server Management Studio (SSMS).

## Công nghệ sử dụng

- **.NET 8** — Blazor Web App (`InteractiveServerRenderMode`)
- **Entity Framework Core** & **SQL Server** (`(localdb)\MSSQLLocalDB` / SSMS)
- **QuestPDF** — Xuất báo cáo tổng kết thời khóa biểu & lịch thi dạng PDF trực tiếp

## Cấu trúc thư mục

- `BaiTapLon.slnx` — File solution Visual Studio / .NET
- `BaiTapLon/` — Mã nguồn ứng dụng web Blazor (Models, Data, Services, Components, wwwroot)
- `Database/` — Script SQL Server cho SSMS (`01_TaoBangCoSoDuLieu.sql`, `02_TaoView_ThuTuc_Trigger.sql`, `03_CauLenhMau_SSMS.sql`) và tài liệu [Database/HuongDan_SSMS.md](Database/HuongDan_SSMS.md)

## Chức năng chính

- **Quản lý danh mục & Quản lý đào tạo**: Quản lý lớp học, giảng viên, môn học, phòng học (theo sức chứa), khoa/đơn vị, chương trình đào tạo theo Chuyên ngành / Khóa / Phiên bản / Năm học (chỉnh sửa trực tiếp từng trường thông tin), lịch nghỉ theo khoảng ngày và lịch bận giảng viên.
- **Xếp lịch tự động 52 tuần & Lịch thi**: Thuật toán xếp lịch tự động toàn trường không trùng chéo lớp/giảng viên/phòng học; quản lý **Lịch thi các lớp** tách biệt (`/exams`).
- **Quy trình duyệt & Ký số PNG**: Trình duyệt, phê duyệt và ký số bằng tệp ảnh chữ ký `.png` khi công bố phiên bản thời khóa biểu.
- **Tra cứu TKB 52 tuần (`/lookup`)**: Lọc 2 chiều Giáo viên ↔ Môn học; phân quyền 3 vai trò (`Admin`, `GiaoVien`, `SinhVien` — tài khoản sinh viên xem gộp lịch học bình thường và lịch thi).
- **Báo cáo tổng kết (`/reports`)**: Xuất trực tiếp tệp PDF chuẩn (kết hợp lịch học và lịch thi) kèm logo Học viện An ninh nhân dân và chữ ký số PNG.
- **Đồng bộ 2 chiều với SSMS**: Tích hợp Views, Stored Procedures và Triggers SQL Server trong thư mục `Database/`.

## Hướng dẫn chạy nhanh

Chạy các lệnh sau từ thư mục `BaiTapLon/`:

```powershell
# Biên dịch dự án
dotnet build

# Khởi chạy ứng dụng web (tự tạo DB QuanLyThoiKhoaBieu nếu chưa có)
dotnet run

# Chạy bộ kiểm thử tự động AT01–AT15
dotnet run -- --run-acceptance-tests
```

Xem chi tiết kết nối SSMS và danh sách Views/Procedures/Triggers tại [Database/HuongDan_SSMS.md](Database/HuongDan_SSMS.md).

## Tài khoản mẫu mặc định

Mật khẩu mặc định cho tất cả tài khoản demo: `123456`

- **Quản trị viên (Admin gộp Phòng Đào tạo)**: `admin`
- **Giảng viên**: `gv01` .. `gv30`
- **Sinh viên**: `sv01` .. `sv06`
