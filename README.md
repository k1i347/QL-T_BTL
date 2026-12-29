# Hệ thống Quản lý Đào tạo & Xếp Thời khóa biểu 52 tuần — Phiên bản Full-Stack REST API, Swagger UI & Web UI (.NET 8)

[Hướng dẫn lập chương trình toàn khóa, phân bổ môn theo năm và ghép, tách lớp](HUONG_DAN_KE_HOACH_LOP.md)

## Cập nhật quy trình điều hành lịch

- Mỗi năm học có một phiên bản lịch chính thức. Có thể chọn đợt đã hoàn thành đầu vào và khóa phân công tại màn hình Xếp lịch tự động. Xếp riêng đợt kế thừa lịch công bố, bảo toàn ca ngoài phạm vi và kiểm tra xung đột chung.
- Tại Quản lý thời khóa biểu hoặc Lịch thi, mở **Bản điều chỉnh** từ lịch chính thức, sửa dự thảo, kiểm tra xung đột và trình duyệt. Lãnh đạo công bố phiên bản đã trình. Bản lịch cũ chuyển sang lưu trữ để tra cứu. Đổi lịch hai cấp và học bù được phê duyệt sẽ tạo bản điều chỉnh chính thức, giữ lịch gốc.
- Thông tin đợt, chuyển bước và khóa/mở khóa phân công sử dụng các thao tác riêng; mở lại bước hoặc mở khóa cần lý do. Các phiếu đổi lịch lưu revision nguồn và phiên bản áp dụng. Phiếu cũ không có revision cần gửi lại khi phát sinh điều chỉnh.
- Chạy thử bằng `ChayRestApiSwagger.bat` như trước. Script `Database/05_NangCapNghiepVuQLXL.sql` bổ sung các trường theo đợt và revision theo cách có thể chạy lại khi API khởi động. Bộ nghiệm thu sử dụng LocalDB tạm, lệnh `dotnet run --project QLDaoTao.Api --no-build --no-launch-profile -- --run-acceptance-tests`.
- Môi trường Production yêu cầu chuỗi kết nối SQL Server xác định, `Jwt__Key` riêng (ít nhất 32 ký tự), `Cors__AllowedOrigins__0` và các origin được phép nếu cần. Với DB mới, thiết lập `Bootstrap__AdminPassword` (tối thiểu 12 ký tự); Production không tự nạp dữ liệu mẫu hoặc fallback LocalDB.

Chi tiết cải tiến và các hạng mục cần tiếp tục phát triển ở [kế hoạch triển khai](KE_HOACH_CAI_TIEN_QLDAOTAO_AI_AGENT.md).

Phiên bản tách lớp hoàn chỉnh của hệ thống Quản lý Đào tạo & Xếp Thời khóa biểu 52 tuần (Học viện An ninh nhân dân) chạy **100% qua REST API + Swagger UI**, gồm 2 project độc lập:

- **`QLDaoTao.Api`** (`http://localhost:5204`, Swagger UI tại `/swagger`): Backend REST API + OpenAPI/Swagger + EF Core SQL Server + QuestPDF + MCP Server + Trợ lý AI Agent.
- **`QLDaoTao.Web`** (`http://localhost:5105`): Giao diện Web Blazor Server giống 100% dự án `BaiTapLon`, **không phụ thuộc EF Core / SQL Server / QuestPDF**, mọi thao tác đều gọi HTTP REST API sang `QLDaoTao.Api` kèm `Authorization: Bearer <jwt>`.

Dùng chung CSDL SQL Server `QuanLyThoiKhoaBieu` với phiên bản trực tiếp `QL-T_BTL`.

> **Hai phiên bản tương đương:**
> - **`QL-T_BTL (API)` (thư mục này):** Phiên bản **tách lớp REST API + Swagger UI + Web UI**.
> - **`QL-T_BTL`:** Phiên bản **Blazor Server chạy trực tiếp Services** (`BaiTapLon` tại `:5104`).
> - **`BỘ CÀI PHẦN MỀM`:** Thư mục đóng gói sẵn file thực thi (`win-x64`) dành cho người dùng cuối tải về chạy thử ngay (không cần cài .NET SDK hay mở IDE). Nhóm dev chỉnh sửa mã nguồn trực tiếp trong `QL-T_BTL (API)` hoặc `QL-T_BTL`.

---

## 1. Kiến trúc kỹ thuật (Dành cho Developer)

### Công nghệ & Thư viện cốt lõi
- **.NET 8.0 (`net8.0`)**:
  - `QLDaoTao.Api`: ASP.NET Core Web API + `Swashbuckle.AspNetCore` `6.6.2` + `Microsoft.AspNetCore.Authentication.JwtBearer` `8.0.11` + `Microsoft.EntityFrameworkCore.SqlServer` `8.0.11` + `QuestPDF` `2024.10.3`.
  - `QLDaoTao.Web`: Blazor Web App (`InteractiveServerRenderMode`) giao tiếp qua `HttpClient` (`ApiClient`).
- **Xác thực kép (Dual Auth: JWT Bearer + Cookie):**
  - `QLDaoTao.Api` hỗ trợ đồng thời **JWT Bearer** (dùng cho Web UI, Swagger UI, Mobile/Third-party client) và **Cookie**; trả chuẩn `401 Unauthorized` / `403 Forbidden` dạng JSON thay vì redirect HTML.
  - Cấu hình JWT trong `QLDaoTao.Api/appsettings.json` (`Jwt:Key`, `Issuer`, `Audience`, `ExpireHours = 8`).
- **Trợ lý AI & MCP:** Tích hợp Ollama local/Colab (`ql-daotao-agent`), lưu lịch sử chat JSON (`ai-chat-history.json`), MCP Server (`/mcp/info`, `POST /mcp`), TTS (`/api/tts`).

### Cơ chế tự động kết nối SQL Server
Hàm `KhoiTaoDuLieuMau.ChonChuoiKetNoiKhaDung(...)` trong `QLDaoTao.Api/Data/KhoiTaoDuLieuMau.cs` tự động:
1. Thử kết nối `ConnectionStrings:DefaultConnection` trong `QLDaoTao.Api/appsettings.json` (mặc định `Server=localhost;Database=QuanLyThoiKhoaBieu;...`).
2. Nếu dịch vụ `MSSQLSERVER` chưa chạy hoặc không có trên máy, tự động fallback sang **`(localdb)\MSSQLLocalDB`**.
3. Lần chạy đầu tự động tạo bảng, chạy `Database/04_DieuChinhLich.sql` (`EmbeddedResource`), cài đặt **4 Views, 5 Stored Procedures, 2 Triggers** từ `Database/02_TaoView_ThuTuc_Trigger.sql` và nạp dữ liệu mẫu 52 tuần.

### Cấu trúc thư mục

```text
QL-T_BTL (API)/
├── QLDaoTao.Api.sln                    # Solution chứa cả QLDaoTao.Api và QLDaoTao.Web
├── ChayRestApiSwagger.bat              # Script 1-click build Release & chạy song song API (:5204) + Web (:5105)
├── README.md                           # Tài liệu tổng hợp (kỹ thuật, API, sử dụng, xử lý lỗi)
├── Database/                           # Script SQL Server (BẮT BUỘC giữ ngang hàng QLDaoTao.Api/)
│   ├── 01_TaoBangCoSoDuLieu.sql        # Tạo 20 bảng tiếng Việt, PK/FK/CHECK/UNIQUE
│   ├── 02_TaoView_ThuTuc_Trigger.sql   # 4 Views, 5 Stored Procedures, 2 Triggers
│   ├── 03_CauLenhMau_SSMS.sql          # Câu lệnh mẫu thao tác trực tiếp trên SSMS
│   ├── 04_DieuChinhLich.sql            # Script nâng cấp schema (nhúng EmbeddedResource)
│   ├── HuongDan_SSMS.md                # Bản đồ ánh xạ 20 bảng SSMS <-> EF Core
│   └── Backups/                        # File sao lưu .bak mẫu
├── QLDaoTao.Api/                       # Backend REST API + Swagger (:5204)
│   ├── Program.cs                      # Dual Auth (JWT+Cookie), Swagger, CORS, Export & MCP endpoints
│   ├── appsettings.json                # ConnectionStrings, Jwt, Ollama config
│   ├── Controllers/                    # 6 Controllers: Auth, Catalog, Training, Timetable, Events, ReportsAndAi
│   ├── Data/                           # UngDungDbContext, KhoiTaoDuLieuMau, NangCapLich
│   ├── Models/                         # 20 thực thể EF Core & DTO dùng chung
│   ├── Services/                       # Xếp lịch, xung đột, QuestPDF, AI, MCP, JwtTokenHelper, AT01-AT18
│   └── wwwroot/                        # Ảnh logo & chữ ký PNG phục vụ xuất PDF
└── QLDaoTao.Web/                       # Giao diện Web UI (:5105) gọi 100% qua REST API
    ├── Program.cs                      # HttpClient trỏ ApiBaseUrl, Cookie Auth cho Blazor UI
    ├── appsettings.json                # ApiBaseUrl (http://localhost:5204)
    ├── Components/                     # Toàn bộ trang & layout giống 100% BaiTapLon
    ├── Models/                         # DTO/Models thuần (không EF Core)
    ├── Services/                       # ApiClient + các lớp proxy HTTP REST
    └── wwwroot/                        # CSS, Bootstrap, voice.js, ảnh tĩnh
```

> **Lưu ý quan trọng cho Dev:** Không di chuyển `Database/` tách khỏi `QLDaoTao.Api/` vì `QLDaoTao.Api.csproj` nhúng trực tiếp `../Database/04_DieuChinhLich.sql` làm `EmbeddedResource`.

---

## 2. Nhóm Endpoint REST API chính & Chức năng Web

- **Health**: `GET /api/health`
- **Auth & Users (`/api/auth`)**: `login` (trả `accessToken` JWT + Cookie), `logout`, `me`, CRUD `users`, `toggle-lock`, `profile`, `change-password`, `notifications`, `notifications/{id}/read`
- **Catalog (`/api/catalog`)**: CRUD `departments`, `terms` (+ `terms/current`, `set-current`), `classes`, `teachers`, `subjects`, `rooms`
- **Training (`/api/training`)**: `programs`, `curriculum-items`, `assignments`, `teacher-unavailabilities` (+ `approve`), `holidays`, `room-closures`, `schedule-config`, `validate/{termId}`
- **Timetable & Workflow (`/api/timetable`)**: `context`, `auto-schedule`, CRUD `versions` (+ `open-edit`, `conflicts`, `changes`, `moves`, `slots/{id}/teacher`, `slots/add-missing`, `slots/{id}`, `preview-manual-edit`, `manual-edit`, `submit`, `reject`, `sign`, `approve-publish`, `sign-and-publish`), `exams`, `audit-logs`, `backups`
- **Events (`/api/events`)**: CRUD sự kiện đột xuất, `affected-slots`, `proposals`, `select`, `submit-makeup`, `approve-makeup`, `statistics`
- **Workflow & Feasibility (`/api/workflow`)**: Đợt xếp TKB 7 bước (`plans`, `input-check`, `step/{step}`, `toggle-teacher-lock`), Phân năm & Ghép/Tách lớp (`year-plan/*`), Khoa phân công GV (`department-progress`, `department-assignments`), Độ khả thi (`feasibility`)
- **Operations 2 cấp (`/api/operations`)**: Đổi lịch 2 cấp (`schedule-changes/*`), Mượn phòng 2 cấp (`room-bookings/*`, `availability`)
- **Curriculum Extended (`/api/curriculum-ext`)**: Chốt/Mở chốt CTK (`programs/{id}/lock|unlock`), CTK Mức 2 (`lessons`, `lesson-teachers`), Quan hệ lớp (`class-relations`), Nghỉ riêng theo lớp (`class-leaves`)
- **Reports & AI (`/api/reports`, `/api/ai`)**: `overview`, `timetable` (5 góc nhìn: Lớp/GV/Khoa/Tòa nhà/Học viên), `qlxl/department-frequency`, `qlxl/subject-density`, `qlxl/annual-density`, `class-progress`, `teacher-load`, `room-usage`, `makeup`, `changes`, `version-changes`, AI `status`/`config`/`chat`/`agent`/`coach`/`title`/`history`/`mcp`
- **Export & MCP**: `GET /api/export/timetable` (PDF/CSV/ICS/HTML), `GET /api/export/rooms` (PDF), `GET /api/export/summary` (PDF), `GET /api/export/report` (CSV), `GET /mcp/info`, `POST /mcp`, `GET /api/tts`

Các trang giao diện Web UI (`QLDaoTao.Web` tại `:5105`): `/`, `/login`, `/workflow`, `/year-plan`, `/department-assign`, `/feasibility`, `/timetable-manage`, `/scheduler`, `/room-manage`, `/schedule-changes`, `/room-bookings`, `/lessons`, `/analytics`, `/catalog`, `/training`, `/exams`, `/rooms`, `/emergency`, `/event-report`, `/lookup`, `/reports`, `/approvals`, `/users`, `/profile`, `/ai-history`.

---

## 3. Tài khoản mẫu & Phân quyền

Mật khẩu mặc định cho tất cả tài khoản mẫu: **`123456`**

| Vai trò (`UserRole`) | Tài khoản | Quyền hạn & Giới hạn nghiệp vụ |
|---|---|---|
| **Quản trị viên (`Admin`)** | `admin` | Toàn quyền dữ liệu danh mục, xếp lịch tự động, sửa lịch, quản lý người dùng, cấu hình AI/MCP, ký số & công bố. |
| **Lãnh đạo Phòng QLĐT (`LanhDao`)** | `lanhdao` | Ký số PNG, phê duyệt/công bố/trả lại TKB, duyệt lịch nghỉ toàn trường, lịch bận GV, đổi lịch/mượn phòng cấp 2, xem báo cáo. **Bị chặn** xóa dữ liệu lịch hoặc sửa cấu hình danh mục lõi. |
| **Khoa / Đơn vị giảng dạy (`Khoa`)** | `khoa_nv7`, `khoa_nn`, `khoa_qsvt`, `khoa_nv6`, `khoa_llct` | Phân công giảng viên thuộc Khoa, quản lý CTK Mức 2 (Bài học), xem TKB Khoa, duyệt cấp 1 cho đề xuất Đổi lịch & Mượn phòng. |
| **Giảng viên (`GiaoVien`)** | `gv01` .. `gv30` | Tra cứu lịch dạy 52 tuần, đăng ký lịch bận cá nhân, xem thông báo, xuất lịch cá nhân. |
| **Sinh viên (`SinhVien`)** | `sv01` .. `sv06` | Tra cứu TKB của lớp mình (tự động gộp lịch học thường và lịch thi), xuất PDF/ICS. |

---

## 4. Yêu cầu môi trường & Cài đặt

### Phần mềm bắt buộc
1. **.NET 8 SDK** (bản LTS `8.0.x`): `https://dotnet.microsoft.com/download/dotnet/8.0` (`dotnet --list-sdks` phải có `8.0.xxx`).
2. **SQL Server**: SQL Server 2022 Developer/Express (`MSSQLSERVER`), `.\SQLEXPRESS`, hoặc **LocalDB** (`(localdb)\MSSQLLocalDB`).
3. **Visual C++ Redistributable 2015-2022 (x64)** — bắt buộc cho `QuestPDF` khi xuất PDF trên Windows mới.
4. **Kết nối Internet ở lần `dotnet restore` / build đầu tiên** để tải NuGet (`Microsoft.EntityFrameworkCore.SqlServer` `8.0.11`, `QuestPDF` `2024.10.3`, `Microsoft.AspNetCore.Authentication.JwtBearer` `8.0.11`, `Swashbuckle.AspNetCore` `6.6.2`).

### Phần mềm khuyên dùng
- **Visual Studio 2022 (17.8+)** / **Visual Studio 2026**, **SQL Server Management Studio (SSMS)**.

---

## 5. Hướng dẫn chạy & Các trường hợp sử dụng đặc biệt

### Chạy ứng dụng thông thường
- **Cách 1 (1-click):** Nhấn đúp **`ChayRestApiSwagger.bat`** → tự build Release và mở song song:
  - **Swagger UI:** `http://localhost:5204/swagger`
  - **Web UI:** `http://localhost:5105`
- **Cách 2 (CLI 2 terminal từ thư mục gốc):**
  ```powershell
  # Terminal 1 — Backend REST API + Swagger UI (:5204)
  dotnet run --project QLDaoTao.Api --urls http://localhost:5204

  # Terminal 2 — Frontend Web UI (:5105)
  dotnet run --project QLDaoTao.Web --urls http://localhost:5105
  ```

### Dùng thử Swagger UI (Xác thực JWT Bearer)
1. Mở `http://localhost:5204/swagger`.
2. Gọi `POST /api/auth/login` với body:
   ```json
   { "username": "admin", "password": "123456" }
   ```
3. Copy chuỗi `accessToken` trong JSON trả về.
4. Nhấn **Authorize** (góc phải trên) → dán trực tiếp chuỗi `accessToken` (không cần gõ thêm `Bearer `) → **Authorize** → gọi các API có biểu tượng khóa.

### Các trường hợp đặc biệt cần lưu ý
1. **Máy chưa bật dịch vụ `MSSQLSERVER` hoặc chỉ có LocalDB:**
   - `QLDaoTao.Api` **tự động fallback sang `(localdb)\MSSQLLocalDB`** sau 2 giây nếu `Server=localhost` không phản hồi.
   - Nếu đổi cổng API (`5204`), nhớ cập nhật `"ApiBaseUrl"` trong `QLDaoTao.Web/appsettings.json`.
2. **Quy trình phê duyệt & Ký số ảnh PNG (`/leader-approval`):**
   - Bản TKB **Đã công bố** được cách ly; muốn chỉnh sửa phải mở bản **Nháp** (`open-edit`).
   - Ký số kiểm tra định dạng `.png` + mã băm `SHA-256`, từ chối tệp giả mạo.
3. **Xử lý Sự kiện đột xuất & Học bù (`/events`):**
   - Ưu tiên đề xuất ngày thường → Thứ Bảy → từ chối tự tạo nếu vi phạm ràng buộc cứng.
4. **Đồng bộ 2 chiều với SSMS:**
   - Xem `Database/HuongDan_SSMS.md` (20 bảng tiếng Việt, 4 Views, 5 Stored Procedures, 2 Triggers `trg_GiaoVien_SauKhiThem_TuTaoTaiKhoan` & `trg_BuoiHoc_SauKhiSua_GhiNhatKy`).
5. **Trợ lý AI Ollama (Tùy chọn):**
   - Không cài Ollama vẫn chạy 100% tính năng API/Web/PDF. Muốn dùng AI: bật Ollama tại `127.0.0.1:11434` (model `ql-daotao-agent`) hoặc trỏ URL Colab.

---

## 6. Xử lý lỗi thường gặp khi cài đặt & vận hành

### A. Lỗi .NET SDK / Build / NuGet
| Lỗi / Triệu chứng | Nguyên nhân | Cách khắc phục |
|---|---|---|
| `Chua cai .NET 8 SDK` / `'dotnet' is not recognized` | Chưa cài .NET 8 SDK hoặc chưa mở lại terminal | Cài **.NET 8 SDK**, đóng mở lại CMD/PowerShell, chạy `dotnet --version`. |
| `NETSDK1045` / `net8.0 was not found` | Chỉ cài Runtime hoặc chỉ có .NET 9/10 SDK | Cài đúng **.NET 8.0 SDK**. |
| `NU1301` / lỗi tải NuGet | Mất mạng hoặc proxy chặn | Kiểm tra mạng, chạy `dotnet restore --interactive` hoặc `dotnet nuget locals all --clear`. |
| `MSB3021` / file đang bị khóa | `QLDaoTao.Api.exe` hoặc `QLDaoTao.Web.exe` cũ đang chạy nền | Chạy `Stop-Process -Name QLDaoTao.Api,QLDaoTao.Web -Force` rồi build lại. |
| `EmbeddedResource '../Database/04_DieuChinhLich.sql' not found` | Di chuyển `Database/` tách khỏi `QLDaoTao.Api/` | Đặt lại `Database/` ngang hàng với `QLDaoTao.Api/`. |

### B. Lỗi SQL Server & Kết nối CSDL
| Lỗi / Triệu chứng | Nguyên nhân | Cách khắc phục |
|---|---|---|
| `A network-related or instance-specific error ... (error: 40)` | Dịch vụ `MSSQLSERVER` tắt và máy không có LocalDB | Bật `MSSQLSERVER` trong `services.msc`, hoặc cài SQL Express/LocalDB, sửa `ConnectionStrings:DefaultConnection` trong `QLDaoTao.Api/appsettings.json`. |
| `The certificate chain was issued by an authority that is not trusted` | Thiếu `TrustServerCertificate=True` | Thêm `;TrustServerCertificate=True` vào chuỗi kết nối. |
| `Login failed for user '...'` | Tài khoản Windows thiếu quyền tạo DB | Cấp quyền trong SSMS bằng Administrator hoặc dùng tài khoản `sa`. |
| `Cannot create file ... .mdf` | File DB cũ kẹt hoặc chưa đồng bộ | Chạy `Database\01_TaoBangCoSoDuLieu.sql` & `04_DieuChinhLich.sql` hoặc detach DB cũ trong SSMS. |

### C. Lỗi Web UI, REST API, Swagger, PDF & AI
| Lỗi / Triệu chứng | Nguyên nhân | Cách khắc phục |
|---|---|---|
| `Failed to bind to address ...:5204 / :5105: address already in use` | Cổng `5204` hoặc `5105` đang bị chiếm | Chạy `netstat -ano \| findstr :5204` → `taskkill /PID <pid> /F`, hoặc đổi cổng trong `.bat` + `ApiBaseUrl` ở `QLDaoTao.Web/appsettings.json`. |
| Web (`:5105`) báo lỗi `Connection refused` | Chưa chạy `QLDaoTao.Api` (`:5204`) hoặc sai `ApiBaseUrl` | Luôn chạy `QLDaoTao.Api` trước (hoặc dùng `ChayRestApiSwagger.bat`), kiểm tra `http://localhost:5204/api/health`. |
| Swagger báo **`401 Unauthorized`** | Chưa bấm **Authorize** hoặc hết hạn JWT (8 giờ) | Gọi lại `POST /api/auth/login`, copy `accessToken` mới dán vào **Authorize**. |
| Swagger báo **`403 Forbidden`** | Đúng token nhưng sai vai trò (ví dụ `gv01` gọi API của `Admin`) | Đăng nhập bằng tài khoản đúng quyền (`admin` hoặc `lanhdao`). |
| Ảnh chữ ký không hiển thị trên PDF / Web | Thiếu file trong `QLDaoTao.Api\wwwroot\uploads\signatures\` | Kiểm tra thư mục chữ ký hoặc tải lại ảnh `.png` tại trang ký số. |
| `DllNotFoundException` khi xuất PDF | Thiếu **Visual C++ Redistributable 2015-2022 (x64)** | Cài VC++ Redistributable x64 rồi khởi động lại API. |
| Tiếng Việt ô vuông trong PDF | Thiếu font Unicode tiếng Việt | Kiểm tra `C:\Windows\Fonts` (Arial/Times New Roman/Segoe UI). |
| Trợ lý AI không kết nối được Ollama | Chưa bật Ollama tại `127.0.0.1:11434` | Tùy chọn; cài Ollama + `ql-daotao-agent` hoặc trỏ URL Colab. |
