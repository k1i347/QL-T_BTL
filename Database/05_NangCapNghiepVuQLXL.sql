-- ============================================================================
-- 05_NangCapNghiepVuQLXL.sql
-- Mở rộng CSDL QuanLyThoiKhoaBieu theo nghiệp vụ QLXL (C500) - Idempotent
-- Không dùng GO để nhúng EmbeddedResource & thực thi trực tiếp qua EF Core.
-- ============================================================================

-- 1. Mở rộng các bảng hiện có
IF COL_LENGTH('dbo.TaiKhoan', 'KhoaDonViId') IS NULL
    ALTER TABLE dbo.TaiKhoan ADD KhoaDonViId int NULL;

IF COL_LENGTH('dbo.LopHoc', 'KieuLop') IS NULL
    ALTER TABLE dbo.LopHoc ADD KieuLop int NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.LopHoc', 'LopChaId') IS NULL
    ALTER TABLE dbo.LopHoc ADD LopChaId int NULL;
IF COL_LENGTH('dbo.LopHoc', 'GhiChu') IS NULL
    ALTER TABLE dbo.LopHoc ADD GhiChu nvarchar(250) NOT NULL DEFAULT N'';

IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'DaChot') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD DaChot bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'NgayChot') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD NgayChot datetime2 NULL;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'NguoiChot') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD NguoiChot nvarchar(150) NULL;

IF COL_LENGTH('dbo.ChiTietChuongTrinhDaoTao', 'KhoaDonViId') IS NULL
    ALTER TABLE dbo.ChiTietChuongTrinhDaoTao ADD KhoaDonViId int NULL;

IF COL_LENGTH('dbo.PhanCongGiangDay', 'HocKy') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD HocKy nvarchar(20) NOT NULL DEFAULT N'HK1';
IF COL_LENGTH('dbo.PhanCongGiangDay', 'XepThuCong') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD XepThuCong bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'DoUuTien') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD DoUuTien int NOT NULL DEFAULT 2;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'DaChotPhanNam') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD DaChotPhanNam bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'DaPhanGiaoVien') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD DaPhanGiaoVien bit NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'BaiHocId') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD BaiHocId int NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'GhiChu') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD GhiChu nvarchar(250) NOT NULL DEFAULT N'';

IF COL_LENGTH('dbo.BuoiHoc', 'BaiHocId') IS NULL
    ALTER TABLE dbo.BuoiHoc ADD BaiHocId int NULL;
IF COL_LENGTH('dbo.BuoiHoc', 'GiamThi2Id') IS NULL
    ALTER TABLE dbo.BuoiHoc ADD GiamThi2Id int NULL;
IF OBJECT_ID('dbo.FK_BuoiHoc_GiamThi2', 'F') IS NULL AND COL_LENGTH('dbo.BuoiHoc', 'GiamThi2Id') IS NOT NULL
    ALTER TABLE dbo.BuoiHoc ADD CONSTRAINT FK_BuoiHoc_GiamThi2 FOREIGN KEY (GiamThi2Id) REFERENCES dbo.GiaoVien(Id) ON DELETE NO ACTION;

IF OBJECT_ID('dbo.DeXuatHocBu', 'U') IS NOT NULL
BEGIN
    IF COL_LENGTH('dbo.DeXuatHocBu', 'DaKhoa') IS NULL
        ALTER TABLE dbo.DeXuatHocBu ADD DaKhoa bit NOT NULL DEFAULT 0;
    IF COL_LENGTH('dbo.DeXuatHocBu', 'BaiHocId') IS NULL
        ALTER TABLE dbo.DeXuatHocBu ADD BaiHocId int NULL;
END

-- 2. Tạo 7 bảng nghiệp vụ QLXL mới
IF OBJECT_ID('dbo.QuanHeLop', 'U') IS NULL
CREATE TABLE dbo.QuanHeLop (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    LopChaId int NOT NULL,
    LopConId int NOT NULL,
    KieuQuanHe int NOT NULL DEFAULT 1,
    CONSTRAINT UQ_QuanHeLop UNIQUE (LopChaId, LopConId)
);

IF OBJECT_ID('dbo.BaiHoc', 'U') IS NULL
CREATE TABLE dbo.BaiHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MonHocId int NOT NULL,
    ThuTu int NOT NULL DEFAULT 1,
    TenBai nvarchar(200) NOT NULL,
    SoTiet int NOT NULL DEFAULT 5,
    LoaiPhong int NOT NULL DEFAULT 1,
    KhoaChuTriId int NULL,
    GhiChu nvarchar(250) NOT NULL DEFAULT N''
);

IF OBJECT_ID('dbo.GiaoVienBaiHoc', 'U') IS NULL
CREATE TABLE dbo.GiaoVienBaiHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    GiaoVienId int NOT NULL,
    BaiHocId int NOT NULL,
    LaChinh bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_GiaoVienBaiHoc UNIQUE (GiaoVienId, BaiHocId)
);

IF OBJECT_ID('dbo.SuKienNghiRiengLop', 'U') IS NULL
CREATE TABLE dbo.SuKienNghiRiengLop (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId int NOT NULL,
    TieuDe nvarchar(180) NOT NULL,
    LyDo nvarchar(400) NOT NULL DEFAULT N'',
    NgayBatDau datetime2 NOT NULL,
    NgayKetThuc datetime2 NOT NULL,
    DanhSachLopIdJson nvarchar(max) NOT NULL DEFAULT N'[]',
    DaDuyet bit NOT NULL DEFAULT 1,
    NguoiTaoId int NOT NULL DEFAULT 0,
    NgayTao datetime2 NOT NULL DEFAULT GETUTCDATE()
);

IF OBJECT_ID('dbo.DotXepThoiKhoaBieu', 'U') IS NULL
CREATE TABLE dbo.DotXepThoiKhoaBieu (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId int NOT NULL,
    TenDot nvarchar(180) NOT NULL,
    BuocHienTai int NOT NULL DEFAULT 1,
    Hk1TuNgay datetime2 NULL,
    Hk1DenNgay datetime2 NULL,
    ThiHk1TuNgay datetime2 NULL,
    ThiHk1DenNgay datetime2 NULL,
    Hk2TuNgay datetime2 NULL,
    Hk2DenNgay datetime2 NULL,
    ThiHk2TuNgay datetime2 NULL,
    ThiHk2DenNgay datetime2 NULL,
    CanBoPhuTrach nvarchar(200) NOT NULL DEFAULT N'',
    DanhSachLopIdJson nvarchar(max) NOT NULL DEFAULT N'[]',
    DaKhoaPhanGiaoVien bit NOT NULL DEFAULT 0,
    PhienBanThoiKhoaBieuId int NULL,
    GhiChu nvarchar(400) NOT NULL DEFAULT N'',
    NgayTao datetime2 NOT NULL DEFAULT GETUTCDATE(),
    NgayCapNhat datetime2 NOT NULL DEFAULT GETUTCDATE()
);

IF OBJECT_ID('dbo.YeuCauDoiLich', 'U') IS NULL
CREATE TABLE dbo.YeuCauDoiLich (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId int NOT NULL,
    PhienBanThoiKhoaBieuId int NOT NULL,
    LoaiYeuCau int NOT NULL DEFAULT 1,
    BuoiHocGocId int NOT NULL,
    BuoiHocBiDoiId int NULL,
    NguoiDeXuatId int NOT NULL,
    KhoaDeXuatId int NULL,
    KhoaBiDoiId int NULL,
    TuanMoi int NOT NULL,
    ThuMoi int NOT NULL,
    TietBatDauMoi int NOT NULL,
    PhongMoiId int NOT NULL,
    LyDo nvarchar(400) NOT NULL DEFAULT N'',
    TrangThaiKhoaNguon int NOT NULL DEFAULT 0,
    TrangThaiKhoaDich int NOT NULL DEFAULT 3,
    TrangThaiDaoTao int NOT NULL DEFAULT 0,
    LyDoTuChoi nvarchar(400) NOT NULL DEFAULT N'',
    NguoiDuyetKhoa nvarchar(150) NULL,
    NguoiDuyetDaoTao nvarchar(150) NULL,
    NgayTao datetime2 NOT NULL DEFAULT GETUTCDATE(),
    NgayCapNhat datetime2 NOT NULL DEFAULT GETUTCDATE()
);

IF OBJECT_ID('dbo.YeuCauMuonPhong', 'U') IS NULL
CREATE TABLE dbo.YeuCauMuonPhong (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId int NOT NULL,
    PhongHocId int NOT NULL,
    NguoiMuonId int NOT NULL,
    GiaoVienId int NULL,
    KhoaDonViId int NULL,
    LopHocId int NULL,
    MonHocId int NULL,
    TuNgay datetime2 NOT NULL,
    DenNgay datetime2 NOT NULL,
    TuTiet int NOT NULL DEFAULT 1,
    DenTiet int NOT NULL DEFAULT 4,
    SoLuongNguoi int NOT NULL DEFAULT 30,
    LyDo nvarchar(400) NOT NULL DEFAULT N'',
    TrangThaiKhoa int NOT NULL DEFAULT 0,
    TrangThaiDaoTao int NOT NULL DEFAULT 0,
    LyDoTuChoi nvarchar(400) NOT NULL DEFAULT N'',
    NguoiDuyetKhoa nvarchar(150) NULL,
    NguoiDuyetDaoTao nvarchar(150) NULL,
    RoomClosureId int NULL,
    NgayTao datetime2 NOT NULL DEFAULT GETUTCDATE(),
    NgayCapNhat datetime2 NOT NULL DEFAULT GETUTCDATE()
);

-- 3. Chỉ mục tăng tốc truy vấn
IF COL_LENGTH('dbo.PhienBanThoiKhoaBieu', 'DotXepId') IS NULL
    ALTER TABLE dbo.PhienBanThoiKhoaBieu ADD DotXepId int NULL;
IF COL_LENGTH('dbo.YeuCauDoiLich', 'RevisionBuoiGoc') IS NULL
    ALTER TABLE dbo.YeuCauDoiLich ADD RevisionBuoiGoc int NULL;
IF COL_LENGTH('dbo.YeuCauDoiLich', 'RevisionBuoiDich') IS NULL
    ALTER TABLE dbo.YeuCauDoiLich ADD RevisionBuoiDich int NULL;
IF COL_LENGTH('dbo.YeuCauDoiLich', 'PhienBanApDungId') IS NULL
    ALTER TABLE dbo.YeuCauDoiLich ADD PhienBanApDungId int NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BaiHoc_MonHoc' AND object_id = OBJECT_ID('dbo.BaiHoc'))
    CREATE INDEX IX_BaiHoc_MonHoc ON dbo.BaiHoc (MonHocId, ThuTu);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DotXepTKB_NamHoc' AND object_id = OBJECT_ID('dbo.DotXepThoiKhoaBieu'))
    CREATE INDEX IX_DotXepTKB_NamHoc ON dbo.DotXepThoiKhoaBieu (NamHocId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_YeuCauDoiLich_Nam_TT' AND object_id = OBJECT_ID('dbo.YeuCauDoiLich'))
    CREATE INDEX IX_YeuCauDoiLich_Nam_TT ON dbo.YeuCauDoiLich (NamHocId, TrangThaiDaoTao);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_YeuCauMuonPhong_Nam_TT' AND object_id = OBJECT_ID('dbo.YeuCauMuonPhong'))
    CREATE INDEX IX_YeuCauMuonPhong_Nam_TT ON dbo.YeuCauMuonPhong (NamHocId, TrangThaiDaoTao);

-- 4. Đợt 2: Sổ thực hiện giờ dạy (P1-11) & Lưu người duyệt Khoa đích
IF COL_LENGTH('dbo.BuoiHoc', 'TrangThaiThucHien') IS NULL
    ALTER TABLE dbo.BuoiHoc ADD TrangThaiThucHien int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.BuoiHoc', 'ThoiGianXacNhanDay') IS NULL
    ALTER TABLE dbo.BuoiHoc ADD ThoiGianXacNhanDay datetime2 NULL;
IF COL_LENGTH('dbo.BuoiHoc', 'GhiChuThucHien') IS NULL
    ALTER TABLE dbo.BuoiHoc ADD GhiChuThucHien nvarchar(250) NOT NULL DEFAULT N'';

IF COL_LENGTH('dbo.YeuCauDoiLich', 'NguoiDuyetKhoaDich') IS NULL
    ALTER TABLE dbo.YeuCauDoiLich ADD NguoiDuyetKhoaDich nvarchar(150) NULL;

-- Chương trình khung toàn khóa, lưu riêng với chương trình đã chốt theo năm.
IF OBJECT_ID(N'dbo.MonChuongTrinhKhung', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MonChuongTrinhKhung (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        MajorCode nvarchar(30) NOT NULL,
        CohortName nvarchar(30) NOT NULL,
        SemesterNumber int NOT NULL CHECK (SemesterNumber BETWEEN 1 AND 8),
        SubjectId int NOT NULL REFERENCES dbo.MonHoc(Id),
        TotalPeriods int NOT NULL CHECK (TotalPeriods > 0),
        PeriodsPerWeek int NOT NULL CHECK (PeriodsPerWeek BETWEEN 1 AND 48),
        RoomType int NOT NULL,
        CONSTRAINT UQ_MonChuongTrinhKhung UNIQUE (MajorCode, CohortName, SemesterNumber, SubjectId)
    );
END;

IF COL_LENGTH('dbo.PhanCongGiangDay', 'DaLuuTru') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD DaLuuTru bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.ChiTietChuongTrinhDaoTao', 'ThuTuTrongKy') IS NULL
    ALTER TABLE dbo.ChiTietChuongTrinhDaoTao ADD ThuTuTrongKy int NOT NULL DEFAULT 0;
