-- ============================================================================
-- 01_TaoBangCoSoDuLieu.sql
-- Script tạo CSDL QuanLyThoiKhoaBieu trên SQL Server (tương thích SSMS & EF Core 8)
-- Toàn bộ tên bảng và tên cột đã được Việt hóa đồng bộ 1-1 với dự án Visual Studio.
-- ============================================================================
IF DB_ID(N'QuanLyThoiKhoaBieu') IS NULL
BEGIN
    CREATE DATABASE [QuanLyThoiKhoaBieu];
END
GO

USE [QuanLyThoiKhoaBieu];
GO

-- ==================== D1: DANH MỤC NỀN ====================

IF OBJECT_ID(N'dbo.KhoaDonVi', N'U') IS NULL
CREATE TABLE dbo.KhoaDonVi (
    Id     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaKhoa NVARCHAR(20)  NOT NULL UNIQUE,
    TenKhoa NVARCHAR(150) NOT NULL,
    MoTa   NVARCHAR(300) NOT NULL DEFAULT N''
);
GO

IF OBJECT_ID(N'dbo.NamHoc', N'U') IS NULL
CREATE TABLE dbo.NamHoc (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NienKhoa    NVARCHAR(30) NOT NULL,
    TenNamHoc   NVARCHAR(80) NOT NULL,
    NgayBatDau  DATETIME2    NOT NULL DEFAULT '2026-08-03',
    NgayKetThuc DATETIME2    NOT NULL DEFAULT '2027-08-01',
    TongSoTuan  INT          NOT NULL DEFAULT 52,
    LaHienHanh  BIT          NOT NULL DEFAULT 0
);
GO

IF OBJECT_ID(N'dbo.LopHoc', N'U') IS NULL
CREATE TABLE dbo.LopHoc (
    Id            INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaLop         NVARCHAR(30)  NOT NULL UNIQUE,
    TenLop        NVARCHAR(150) NOT NULL,
    SiSo          INT           NOT NULL DEFAULT 45 CHECK (SiSo > 0),
    NamNhapHoc    INT           NOT NULL DEFAULT 2026,
    KhoaDonViId   INT           NOT NULL REFERENCES dbo.KhoaDonVi(Id),
    MaChuyenNganh NVARCHAR(30)  NOT NULL DEFAULT N'ANM',
    TenChuyenNganh NVARCHAR(150) NOT NULL DEFAULT N'An ninh mạng và phòng chống tội phạm',
    TenKhoaDaoTao NVARCHAR(30)  NOT NULL DEFAULT N'D56'
);
GO

IF OBJECT_ID(N'dbo.GiaoVien', N'U') IS NULL
CREATE TABLE dbo.GiaoVien (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaGiaoVien  NVARCHAR(30)  NOT NULL UNIQUE,
    HoTen       NVARCHAR(150) NOT NULL,
    Email       NVARCHAR(150) NOT NULL DEFAULT N'',
    SoDienThoai NVARCHAR(30)  NOT NULL DEFAULT N'',
    ChuyenMon   NVARCHAR(150) NOT NULL DEFAULT N'',
    KhoaDonViId INT           NOT NULL REFERENCES dbo.KhoaDonVi(Id)
);
GO

IF OBJECT_ID(N'dbo.MonHoc', N'U') IS NULL
CREATE TABLE dbo.MonHoc (
    Id               INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaMonHoc         NVARCHAR(30)  NOT NULL UNIQUE,
    VietTat          NVARCHAR(20)  NOT NULL,
    TenMonHoc        NVARCHAR(180) NOT NULL,
    SoTinChi         INT           NOT NULL DEFAULT 2,
    TongTietMacDinh  INT           NOT NULL DEFAULT 42,
    LoaiPhongMacDinh INT           NOT NULL DEFAULT 1, -- 1:Lý thuyết, 2:Thực hành, 3:Phòng máy, 4:Hội trường
    CoThiKetThuc     BIT           NOT NULL DEFAULT 1,
    KhoaDonViId      INT           NOT NULL REFERENCES dbo.KhoaDonVi(Id)
);
GO

IF OBJECT_ID(N'dbo.PhongHoc', N'U') IS NULL
CREATE TABLE dbo.PhongHoc (
    Id           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaPhong      NVARCHAR(30)  NOT NULL UNIQUE,
    TenPhong     NVARCHAR(120) NOT NULL,
    SucChua      INT           NOT NULL DEFAULT 50 CHECK (SucChua > 0),
    LoaiPhong    INT           NOT NULL DEFAULT 1,
    ToaNha       NVARCHAR(100) NOT NULL DEFAULT N'',
    DangHoatDong BIT           NOT NULL DEFAULT 1
);
GO

-- ==================== D2: DỮ LIỆU ĐÀO TẠO & RÀNG BUỘC ====================

IF OBJECT_ID(N'dbo.ChuongTrinhDaoTao', N'U') IS NULL
CREATE TABLE dbo.ChuongTrinhDaoTao (
    Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaChuongTrinh  NVARCHAR(80)  NOT NULL,
    MaChuyenNganh  NVARCHAR(30)  NOT NULL,
    TenChuyenNganh NVARCHAR(150) NOT NULL,
    TenKhoaDaoTao  NVARCHAR(30)  NOT NULL DEFAULT N'D56',
    TenPhienBan    NVARCHAR(120) NOT NULL DEFAULT N'Phiên bản 1 – Đang áp dụng',
    NamHocId       INT NOT NULL REFERENCES dbo.NamHoc(Id),
    DangApDung     BIT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.ChiTietChuongTrinhDaoTao', N'U') IS NULL
CREATE TABLE dbo.ChiTietChuongTrinhDaoTao (
    Id                 INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId           INT NOT NULL REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    ChuongTrinhDaoTaoId INT NULL REFERENCES dbo.ChuongTrinhDaoTao(Id) ON DELETE CASCADE,
    ThuTuTrongKy       INT           NOT NULL DEFAULT 0,
    LopHocId           INT NULL REFERENCES dbo.LopHoc(Id),
    MonHocId           INT NOT NULL REFERENCES dbo.MonHoc(Id),
    HocKy              NVARCHAR(20)  NOT NULL DEFAULT N'HK1',
    SoTinChi           INT           NOT NULL DEFAULT 2,
    TongTietKeHoach    INT           NOT NULL DEFAULT 42,
    SoTietMoiTuan      INT           NOT NULL DEFAULT 8,
    LoaiPhong          INT           NOT NULL DEFAULT 1,
    BatBuoc            BIT           NOT NULL DEFAULT 1,
    GhiChu             NVARCHAR(250) NOT NULL DEFAULT N''
);
GO

IF OBJECT_ID(N'dbo.PhanCongGiangDay', N'U') IS NULL
CREATE TABLE dbo.PhanCongGiangDay (
    DaLuuTru           BIT           NOT NULL DEFAULT 0,
    Id                 INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId           INT NOT NULL REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    LopHocId           INT NOT NULL REFERENCES dbo.LopHoc(Id),
    MonHocId           INT NOT NULL REFERENCES dbo.MonHoc(Id),
    GiaoVienId         INT NOT NULL REFERENCES dbo.GiaoVien(Id),
    SoTietMoiTuan      INT NOT NULL DEFAULT 8,
    TongSoTiet         INT NOT NULL DEFAULT 42,
    SoTietMoiCa        INT NOT NULL DEFAULT 2,
    LoaiPhongYeuCau    INT NOT NULL DEFAULT 1,
    SucChuaPhongYeuCau INT NOT NULL DEFAULT 45,
    DotHocUuTien       INT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.LichBanGiaoVien', N'U') IS NULL
CREATE TABLE dbo.LichBanGiaoVien (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId    INT NOT NULL REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    GiaoVienId  INT NOT NULL REFERENCES dbo.GiaoVien(Id),
    ThuTrongTuan INT NOT NULL DEFAULT 2 CHECK (ThuTrongTuan BETWEEN 2 AND 7),
    TietBatDau  INT NOT NULL DEFAULT 1,
    TietKetThuc INT NOT NULL DEFAULT 4,
    LyDo        NVARCHAR(250) NOT NULL DEFAULT N'',
    DaDuyet     BIT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.SuKienNamHoc', N'U') IS NULL
CREATE TABLE dbo.SuKienNamHoc (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId    INT NOT NULL REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    NgayBatDau  DATETIME2 NOT NULL DEFAULT '2026-08-03',
    NgayKetThuc DATETIME2 NOT NULL DEFAULT '2026-08-03',
    TieuDe      NVARCHAR(180) NOT NULL,
    ChanLichHoc BIT NOT NULL DEFAULT 1,
    DaDuyet     BIT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.CauHinhLich', N'U') IS NULL
CREATE TABLE dbo.CauHinhLich (
    Id                    INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId              INT NOT NULL UNIQUE REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    SoTietBuoiSang        INT NOT NULL DEFAULT 4,
    SoTietBuoiChieu       INT NOT NULL DEFAULT 4,
    CacThuHocChinh        NVARCHAR(30) NOT NULL DEFAULT N'2,3,4,5,6',
    ChoPhepHocBuThuBay    BIT NOT NULL DEFAULT 1,
    CaChoPhepThuBay       NVARCHAR(30) NOT NULL DEFAULT N'Sang',
    ChoPhepChuNhat        BIT NOT NULL DEFAULT 0,
    SoTietToiDaMoiNgayGV  INT NOT NULL DEFAULT 8,
    TrongSoGiamTietTrong  INT NOT NULL DEFAULT 10,
    TrongSoCanBangTaiGV   INT NOT NULL DEFAULT 8,
    TrongSoGiamXaoTron    INT NOT NULL DEFAULT 15
);
GO

-- ==================== D3: THỜI KHÓA BIỂU 52 TUẦN ====================

IF OBJECT_ID(N'dbo.PhienBanThoiKhoaBieu', N'U') IS NULL
CREATE TABLE dbo.PhienBanThoiKhoaBieu (
    Id              INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId        INT NOT NULL REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    TenPhienBan     NVARCHAR(150) NOT NULL,
    TrangThai       INT NOT NULL DEFAULT 1, -- 1:Dự thảo, 2:Chờ duyệt, 3:Đã công bố, 4:Từ chối, 5:Lưu trữ
    NguoiTaoId      INT NOT NULL DEFAULT 1,
    NgayTao         DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    NguoiDuyetId    INT NULL,
    NgayDuyet       DATETIME2 NULL,
    ThoiGianGiaiMs  FLOAT NOT NULL DEFAULT 0,
    DiemMemBanDau   INT NOT NULL DEFAULT 0,
    DiemMemToiUu    INT NOT NULL DEFAULT 0,
    GhiChu          NVARCHAR(300) NOT NULL DEFAULT N'',
    DuongDanChuKySo NVARCHAR(300) NULL,
    TenNguoiKy      NVARCHAR(150) NULL,
    ChucVuNguoiKy   NVARCHAR(150) NULL,
    ThoiGianKy      DATETIME2 NULL,
    MaBamChuKy      NVARCHAR(128) NULL
);
GO

IF OBJECT_ID(N'dbo.BuoiHoc', N'U') IS NULL
CREATE TABLE dbo.BuoiHoc (
    Id                     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    PhienBanThoiKhoaBieuId INT NOT NULL REFERENCES dbo.PhienBanThoiKhoaBieu(Id) ON DELETE CASCADE,
    PhanCongGiangDayId     INT NULL REFERENCES dbo.PhanCongGiangDay(Id) ON DELETE NO ACTION,
    LopHocId               INT NOT NULL REFERENCES dbo.LopHoc(Id),
    MonHocId               INT NOT NULL REFERENCES dbo.MonHoc(Id),
    GiaoVienId             INT NOT NULL REFERENCES dbo.GiaoVien(Id),
    PhongHocId             INT NOT NULL REFERENCES dbo.PhongHoc(Id),
    SoTuan                 INT NOT NULL DEFAULT 1,
    ThuTrongTuan           INT NOT NULL DEFAULT 2,
    CaHoc                  INT NOT NULL DEFAULT 1,
    TietBatDau             INT NOT NULL DEFAULT 1,
    SoTiet                 INT NOT NULL DEFAULT 2,
    LaLichThi              BIT NOT NULL DEFAULT 0,
    LaHocBu                BIT NOT NULL DEFAULT 0,
    BuoiHocBiThayTheId     INT NULL,
    SuKienDotXuatId        INT NULL,
    NgayCuThe              DATETIME2 NULL,
    TrangThai              INT NOT NULL DEFAULT 1, -- 1:Đang áp dụng, 2:Hoãn do sự kiện, 3:Học bù đã duyệt
    GhiChu                 NVARCHAR(300) NOT NULL DEFAULT N''
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BuoiHoc_PhienBan_Tuan_Thu_Tiet' AND object_id = OBJECT_ID(N'dbo.BuoiHoc'))
CREATE INDEX IX_BuoiHoc_PhienBan_Tuan_Thu_Tiet
ON dbo.BuoiHoc (PhienBanThoiKhoaBieuId, SoTuan, ThuTrongTuan, TietBatDau);
GO

-- ==================== D4: SỰ KIỆN ĐỘT XUẤT & HỌC BÙ ====================

IF OBJECT_ID(N'dbo.SuKienDotXuat', N'U') IS NULL
CREATE TABLE dbo.SuKienDotXuat (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId    INT NOT NULL REFERENCES dbo.NamHoc(Id) ON DELETE CASCADE,
    TieuDe      NVARCHAR(180) NOT NULL,
    LyDo        NVARCHAR(400) NOT NULL DEFAULT N'',
    NgaySuKien  DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    SoTuan      INT NOT NULL DEFAULT 1,
    ThuTrongTuan INT NOT NULL DEFAULT 2,
    TietBatDau  INT NOT NULL DEFAULT 1,
    TietKetThuc INT NOT NULL DEFAULT 4,
    TrangThai   INT NOT NULL DEFAULT 1,
    NguoiTaoId  INT NOT NULL DEFAULT 1,
    NgayTao     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

IF OBJECT_ID(N'dbo.LopAnhHuongSuKien', N'U') IS NULL
CREATE TABLE dbo.LopAnhHuongSuKien (
    Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    SuKienDotXuatId INT NOT NULL REFERENCES dbo.SuKienDotXuat(Id) ON DELETE CASCADE,
    LopHocId       INT NOT NULL REFERENCES dbo.LopHoc(Id)
);
GO

IF OBJECT_ID(N'dbo.DeXuatHocBu', N'U') IS NULL
CREATE TABLE dbo.DeXuatHocBu (
    Id                  INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    SuKienDotXuatId     INT NOT NULL REFERENCES dbo.SuKienDotXuat(Id) ON DELETE CASCADE,
    BuoiHocBiAnhHuongId INT NOT NULL REFERENCES dbo.BuoiHoc(Id) ON DELETE NO ACTION,
    TuanDeXuat          INT NOT NULL DEFAULT 1,
    ThuDeXuat           INT NOT NULL DEFAULT 2,
    CaHocDeXuat         INT NOT NULL DEFAULT 1,
    TietBatDauDeXuat    INT NOT NULL DEFAULT 1,
    SoTiet              INT NOT NULL DEFAULT 2,
    PhongHocDeXuatId    INT NOT NULL REFERENCES dbo.PhongHoc(Id),
    LaThuBay            BIT NOT NULL DEFAULT 0,
    DiemDanhGia         INT NOT NULL DEFAULT 0,
    TrangThai           INT NOT NULL DEFAULT 1,
    GhiChu              NVARCHAR(300) NOT NULL DEFAULT N''
);
GO

-- ==================== D5: LƯU VẾT & THÔNG BÁO ====================

IF OBJECT_ID(N'dbo.NhatKyLuuVet', N'U') IS NULL
CREATE TABLE dbo.NhatKyLuuVet (
    Id              INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId        INT NULL,
    LoaiDoiTuong    NVARCHAR(80)  NOT NULL,
    MaDoiTuong      INT           NOT NULL,
    LoaiHanhDong    NVARCHAR(80)  NOT NULL,
    GiaTriCuJson    NVARCHAR(MAX) NOT NULL DEFAULT N'{}',
    GiaTriMoiJson   NVARCHAR(MAX) NOT NULL DEFAULT N'{}',
    LyDo            NVARCHAR(400) NOT NULL DEFAULT N'',
    NguoiThucHienId INT           NOT NULL DEFAULT 0,
    TenNguoiThucHien NVARCHAR(150) NOT NULL DEFAULT N'',
    NguoiDuyetId    INT NULL,
    TenNguoiDuyet   NVARCHAR(150) NULL,
    ThoiGian        DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

IF OBJECT_ID(N'dbo.ThongBaoHeThong', N'U') IS NULL
CREATE TABLE dbo.ThongBaoHeThong (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TieuDe      NVARCHAR(180) NOT NULL,
    NoiDung     NVARCHAR(500) NOT NULL,
    VaiTroNhan  INT NULL,
    NguoiNhanId INT NULL,
    LopNhanId   INT NULL,
    DaDoc       BIT NOT NULL DEFAULT 0,
    NgayTao     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

-- ==================== D6: TÀI KHOẢN & PHÂN QUYỀN ====================

IF OBJECT_ID(N'dbo.TaiKhoan', N'U') IS NULL
CREATE TABLE dbo.TaiKhoan (
    Id               INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TenDangNhap      NVARCHAR(60)  NOT NULL UNIQUE,
    MatKhauBam       NVARCHAR(300) NOT NULL,
    HoTen            NVARCHAR(150) NOT NULL,
    Email            NVARCHAR(150) NOT NULL DEFAULT N'',
    SoDienThoai      NVARCHAR(30)  NOT NULL DEFAULT N'',
    VaiTro           INT           NOT NULL DEFAULT 4, -- 1:Admin, 2:LanhDao, 3:GiaoVien, 4:SinhVien
    DangHoatDong     BIT           NOT NULL DEFAULT 1,
    GiaoVienId       INT NULL REFERENCES dbo.GiaoVien(Id) ON DELETE SET NULL,
    LopHocId         INT NULL REFERENCES dbo.LopHoc(Id) ON DELETE SET NULL,
    NgayTao          DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    LanDangNhapCuoi  DATETIME2 NULL
);
GO
