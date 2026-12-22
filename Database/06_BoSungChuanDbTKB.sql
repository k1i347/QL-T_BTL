-- ============================================================================
-- 06_BoSungChuanDbTKB.sql
-- Bổ sung bảng, cột, khóa ngoại, dữ liệu chuẩn và view đối chiếu còn thiếu
-- theo mốc cấu trúc dbTKB.bak vào CSDL QuanLyThoiKhoaBieu (Idempotent).
-- Không dùng GO để nhúng EmbeddedResource & thực thi trực tiếp qua EF Core.
-- ============================================================================

-- ==================== 1. TẠO 15 BẢNG CHUẨN CÒN THIẾU ====================

IF OBJECT_ID('dbo.ToaNha', 'U') IS NULL
CREATE TABLE dbo.ToaNha (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TenToaNha nvarchar(100) NOT NULL,
    ThuTu int NOT NULL DEFAULT 0,
    GhiChu nvarchar(200) NOT NULL DEFAULT N'',
    TonTai bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_ToaNha_Ten UNIQUE (TenToaNha)
);

IF OBJECT_ID('dbo.KhoaHoc', 'U') IS NULL
CREATE TABLE dbo.KhoaHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TenKhoaHoc nvarchar(50) NOT NULL,
    NamBatDau smallint NULL,
    NamKetThuc smallint NULL,
    HeDaoTao nvarchar(100) NOT NULL DEFAULT N'Chính quy',
    NgayBatDau date NULL,
    NgayKetThuc date NULL,
    KhoaDonViQuanLyId int NULL,
    DaKetThuc bit NOT NULL DEFAULT 0,
    GhiChu nvarchar(500) NOT NULL DEFAULT N'',
    TonTai bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_KhoaHoc_Ten UNIQUE (TenKhoaHoc),
    CONSTRAINT FK_KhoaHoc_KhoaDonVi FOREIGN KEY (KhoaDonViQuanLyId) REFERENCES dbo.KhoaDonVi(Id) ON DELETE NO ACTION
);

IF OBJECT_ID('dbo.NhomMon', 'U') IS NULL
CREATE TABLE dbo.NhomMon (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaNhom nvarchar(50) NOT NULL,
    TenNhomMon nvarchar(250) NOT NULL,
    VietTat nvarchar(50) NOT NULL DEFAULT N'',
    XepThuCong bit NOT NULL DEFAULT 0,
    TonTai bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_NhomMon_Ma UNIQUE (MaNhom)
);

IF OBJECT_ID('dbo.LoaiKienThuc', 'U') IS NULL
CREATE TABLE dbo.LoaiKienThuc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaLoai nvarchar(50) NOT NULL,
    TenLoaiKienThuc nvarchar(200) NOT NULL,
    ThuTu int NOT NULL DEFAULT 0,
    GhiChu nvarchar(200) NOT NULL DEFAULT N'',
    TonTai bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_LoaiKienThuc_Ma UNIQUE (MaLoai)
);

IF OBJECT_ID('dbo.KieuXepTkb', 'U') IS NULL
CREATE TABLE dbo.KieuXepTkb (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaKieu nvarchar(50) NOT NULL,
    TenKieuXep nvarchar(100) NOT NULL,
    ThuTu int NOT NULL DEFAULT 0,
    GhiChu nvarchar(200) NOT NULL DEFAULT N'',
    TonTai bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_KieuXepTkb_Ma UNIQUE (MaKieu)
);

IF OBJECT_ID('dbo.HocVien', 'U') IS NULL
CREATE TABLE dbo.HocVien (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MaHocVien nvarchar(30) NOT NULL,
    HoDem nvarchar(100) NOT NULL DEFAULT N'',
    Ten nvarchar(50) NOT NULL DEFAULT N'',
    HoTen nvarchar(150) NOT NULL DEFAULT N'',
    SoBaoDanh int NULL,
    MaTheCKS nvarchar(50) NULL,
    SoCCCD nvarchar(50) NULL,
    LopHanhChinhId int NULL,
    TaiKhoanId int NULL,
    TonTai bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_HocVien_Ma UNIQUE (MaHocVien),
    CONSTRAINT FK_HocVien_LopHoc FOREIGN KEY (LopHanhChinhId) REFERENCES dbo.LopHoc(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_HocVien_TaiKhoan FOREIGN KEY (TaiKhoanId) REFERENCES dbo.TaiKhoan(Id) ON DELETE NO ACTION
);

IF OBJECT_ID('dbo.HocVienLopHoc', 'U') IS NULL
CREATE TABLE dbo.HocVienLopHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    LopHocId int NOT NULL,
    HocVienId int NOT NULL,
    ThuTu int NOT NULL DEFAULT 0,
    SoBaoDanh int NULL,
    CONSTRAINT UQ_HocVienLopHoc UNIQUE (LopHocId, HocVienId),
    CONSTRAINT FK_HocVienLopHoc_LopHoc FOREIGN KEY (LopHocId) REFERENCES dbo.LopHoc(Id) ON DELETE CASCADE,
    CONSTRAINT FK_HocVienLopHoc_HocVien FOREIGN KEY (HocVienId) REFERENCES dbo.HocVien(Id) ON DELETE CASCADE
);

IF OBJECT_ID('dbo.QuanHeMonHoc', 'U') IS NULL
CREATE TABLE dbo.QuanHeMonHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MonHoc1Id int NOT NULL,
    MonHoc2Id int NOT NULL,
    KieuQuanHe int NOT NULL DEFAULT 1,
    GhiChu nvarchar(200) NOT NULL DEFAULT N'',
    CONSTRAINT UQ_QuanHeMonHoc UNIQUE (MonHoc1Id, MonHoc2Id, KieuQuanHe),
    CONSTRAINT FK_QuanHeMonHoc_Mon1 FOREIGN KEY (MonHoc1Id) REFERENCES dbo.MonHoc(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_QuanHeMonHoc_Mon2 FOREIGN KEY (MonHoc2Id) REFERENCES dbo.MonHoc(Id) ON DELETE NO ACTION
);

IF OBJECT_ID('dbo.MonHocChung', 'U') IS NULL
CREATE TABLE dbo.MonHocChung (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MonHocId int NOT NULL,
    ChuongTrinhDaoTaoId int NOT NULL,
    CONSTRAINT UQ_MonHocChung UNIQUE (MonHocId, ChuongTrinhDaoTaoId),
    CONSTRAINT FK_MonHocChung_MonHoc FOREIGN KEY (MonHocId) REFERENCES dbo.MonHoc(Id) ON DELETE CASCADE,
    CONSTRAINT FK_MonHocChung_CTK FOREIGN KEY (ChuongTrinhDaoTaoId) REFERENCES dbo.ChuongTrinhDaoTao(Id) ON DELETE CASCADE
);

IF OBJECT_ID('dbo.SoLuongGiaoVienMonHoc', 'U') IS NULL
CREATE TABLE dbo.SoLuongGiaoVienMonHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MonHocId int NOT NULL,
    SoGiaoVien int NOT NULL DEFAULT 1,
    GhiChu nvarchar(200) NOT NULL DEFAULT N'',
    CONSTRAINT UQ_SoLuongGVMonHoc_Mon UNIQUE (MonHocId),
    CONSTRAINT FK_SoLuongGVMonHoc_MonHoc FOREIGN KEY (MonHocId) REFERENCES dbo.MonHoc(Id) ON DELETE CASCADE
);

IF OBJECT_ID('dbo.CanBoXepTkb', 'U') IS NULL
CREATE TABLE dbo.CanBoXepTkb (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    DotXepThoiKhoaBieuId int NOT NULL,
    GiaoVienId int NULL,
    TaiKhoanId int NULL,
    VaiTroXep nvarchar(100) NOT NULL DEFAULT N'',
    NgayPhanCong datetime2 NOT NULL DEFAULT GETUTCDATE(),
    CONSTRAINT FK_CanBoXepTkb_DotXep FOREIGN KEY (DotXepThoiKhoaBieuId) REFERENCES dbo.DotXepThoiKhoaBieu(Id) ON DELETE CASCADE,
    CONSTRAINT FK_CanBoXepTkb_GiaoVien FOREIGN KEY (GiaoVienId) REFERENCES dbo.GiaoVien(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_CanBoXepTkb_TaiKhoan FOREIGN KEY (TaiKhoanId) REFERENCES dbo.TaiKhoan(Id) ON DELETE NO ACTION
);

IF OBJECT_ID('dbo.DotDanVan', 'U') IS NULL
CREATE TABLE dbo.DotDanVan (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId int NOT NULL,
    TenDotDanVan nvarchar(200) NOT NULL,
    TuNgay date NULL,
    DenNgay date NULL,
    MonHocId int NULL,
    NgayThi date NULL,
    CaThi nvarchar(10) NULL,
    GhiChu nvarchar(500) NOT NULL DEFAULT N'',
    CONSTRAINT FK_DotDanVan_NamHoc FOREIGN KEY (NamHocId) REFERENCES dbo.NamHoc(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_DotDanVan_MonHoc FOREIGN KEY (MonHocId) REFERENCES dbo.MonHoc(Id) ON DELETE NO ACTION
);

IF OBJECT_ID('dbo.DotDanVanLopHoc', 'U') IS NULL
CREATE TABLE dbo.DotDanVanLopHoc (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    DotDanVanId int NOT NULL,
    LopHocId int NOT NULL,
    CONSTRAINT UQ_DotDanVanLopHoc UNIQUE (DotDanVanId, LopHocId),
    CONSTRAINT FK_DotDanVanLopHoc_Dot FOREIGN KEY (DotDanVanId) REFERENCES dbo.DotDanVan(Id) ON DELETE CASCADE,
    CONSTRAINT FK_DotDanVanLopHoc_Lop FOREIGN KEY (LopHocId) REFERENCES dbo.LopHoc(Id) ON DELETE NO ACTION
);

IF OBJECT_ID('dbo.PhongHocTheoNgay', 'U') IS NULL
CREATE TABLE dbo.PhongHocTheoNgay (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    PhongHocId int NOT NULL,
    Ngay date NOT NULL,
    KhaDung bit NOT NULL DEFAULT 1,
    GhiChu nvarchar(200) NOT NULL DEFAULT N'',
    CONSTRAINT UQ_PhongHocTheoNgay UNIQUE (PhongHocId, Ngay),
    CONSTRAINT FK_PhongHocTheoNgay_Phong FOREIGN KEY (PhongHocId) REFERENCES dbo.PhongHoc(Id) ON DELETE CASCADE
);

IF OBJECT_ID('dbo.PhanCongPhuTrach', 'U') IS NULL
CREATE TABLE dbo.PhanCongPhuTrach (
    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    NamHocId int NOT NULL,
    LopHocId int NOT NULL,
    MonHocId int NOT NULL,
    GiaoVienPhuTrachId int NULL,
    TinhTrang int NOT NULL DEFAULT 0,
    KieuTinhDiem int NOT NULL DEFAULT 1,
    TyLeChuyenCan float NULL,
    TyLeKiemTraThuongXuyen float NULL,
    TyLeGiuaPhan float NULL,
    TyLeCuoiPhan float NULL,
    HinhThucThi nvarchar(100) NULL,
    GhiChu nvarchar(500) NOT NULL DEFAULT N'',
    CONSTRAINT UQ_PhanCongPhuTrach UNIQUE (NamHocId, LopHocId, MonHocId),
    CONSTRAINT FK_PhanCongPhuTrach_NamHoc FOREIGN KEY (NamHocId) REFERENCES dbo.NamHoc(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_PhanCongPhuTrach_LopHoc FOREIGN KEY (LopHocId) REFERENCES dbo.LopHoc(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_PhanCongPhuTrach_MonHoc FOREIGN KEY (MonHocId) REFERENCES dbo.MonHoc(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_PhanCongPhuTrach_GiaoVien FOREIGN KEY (GiaoVienPhuTrachId) REFERENCES dbo.GiaoVien(Id) ON DELETE NO ACTION
);

-- ==================== 2. BỔ SUNG CỘT CÒN THIẾU TRÊN 8 BẢNG HIỆN CÓ ====================

-- dbo.KhoaDonVi
IF COL_LENGTH('dbo.KhoaDonVi', 'TenThuongGoi') IS NULL
    ALTER TABLE dbo.KhoaDonVi ADD TenThuongGoi nvarchar(100) NULL;
IF COL_LENGTH('dbo.KhoaDonVi', 'Khoi') IS NULL
    ALTER TABLE dbo.KhoaDonVi ADD Khoi nvarchar(200) NULL;
IF COL_LENGTH('dbo.KhoaDonVi', 'KhoaGiangDay') IS NULL
    ALTER TABLE dbo.KhoaDonVi ADD KhoaGiangDay bit NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.KhoaDonVi', 'ThuTu') IS NULL
    ALTER TABLE dbo.KhoaDonVi ADD ThuTu int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.KhoaDonVi', 'TonTai') IS NULL
    ALTER TABLE dbo.KhoaDonVi ADD TonTai bit NOT NULL DEFAULT 1;

-- dbo.GiaoVien
IF COL_LENGTH('dbo.GiaoVien', 'CapBac') IS NULL
    ALTER TABLE dbo.GiaoVien ADD CapBac nvarchar(100) NULL;
IF COL_LENGTH('dbo.GiaoVien', 'ChucVu') IS NULL
    ALTER TABLE dbo.GiaoVien ADD ChucVu nvarchar(100) NULL;
IF COL_LENGTH('dbo.GiaoVien', 'ChucDanh') IS NULL
    ALTER TABLE dbo.GiaoVien ADD ChucDanh nvarchar(100) NULL;
IF COL_LENGTH('dbo.GiaoVien', 'PhongLamViec') IS NULL
    ALTER TABLE dbo.GiaoVien ADD PhongLamViec nvarchar(100) NULL;
IF COL_LENGTH('dbo.GiaoVien', 'MaTheCKS') IS NULL
    ALTER TABLE dbo.GiaoVien ADD MaTheCKS nvarchar(50) NULL;
IF COL_LENGTH('dbo.GiaoVien', 'GhiChu') IS NULL
    ALTER TABLE dbo.GiaoVien ADD GhiChu nvarchar(500) NULL;
IF COL_LENGTH('dbo.GiaoVien', 'TonTai') IS NULL
    ALTER TABLE dbo.GiaoVien ADD TonTai bit NOT NULL DEFAULT 1;

-- dbo.LopHoc
IF COL_LENGTH('dbo.LopHoc', 'KhoaHocId') IS NULL
    ALTER TABLE dbo.LopHoc ADD KhoaHocId int NULL;
IF COL_LENGTH('dbo.LopHoc', 'ChuNhiemId') IS NULL
    ALTER TABLE dbo.LopHoc ADD ChuNhiemId int NULL;
IF COL_LENGTH('dbo.LopHoc', 'ChuongTrinhDaoTaoId') IS NULL
    ALTER TABLE dbo.LopHoc ADD ChuongTrinhDaoTaoId int NULL;
IF COL_LENGTH('dbo.LopHoc', 'Nganh') IS NULL
    ALTER TABLE dbo.LopHoc ADD Nganh nvarchar(100) NULL;
IF COL_LENGTH('dbo.LopHoc', 'LoaiHinhDaoTao') IS NULL
    ALTER TABLE dbo.LopHoc ADD LoaiHinhDaoTao nvarchar(200) NULL;
IF COL_LENGTH('dbo.LopHoc', 'HinhThucDaoTao') IS NULL
    ALTER TABLE dbo.LopHoc ADD HinhThucDaoTao nvarchar(200) NULL;
IF COL_LENGTH('dbo.LopHoc', 'NgayNhapHoc') IS NULL
    ALTER TABLE dbo.LopHoc ADD NgayNhapHoc date NULL;
IF COL_LENGTH('dbo.LopHoc', 'ThoiGianDaoTao') IS NULL
    ALTER TABLE dbo.LopHoc ADD ThoiGianDaoTao nvarchar(50) NULL;
IF COL_LENGTH('dbo.LopHoc', 'CanBoLamLich') IS NULL
    ALTER TABLE dbo.LopHoc ADD CanBoLamLich nvarchar(100) NULL;
IF COL_LENGTH('dbo.LopHoc', 'CanBoDaoTao') IS NULL
    ALTER TABLE dbo.LopHoc ADD CanBoDaoTao nvarchar(100) NULL;
IF COL_LENGTH('dbo.LopHoc', 'HocChungTA') IS NULL
    ALTER TABLE dbo.LopHoc ADD HocChungTA bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.LopHoc', 'TonTai') IS NULL
    ALTER TABLE dbo.LopHoc ADD TonTai bit NOT NULL DEFAULT 1;

IF OBJECT_ID('dbo.FK_LopHoc_KhoaHoc', 'F') IS NULL AND COL_LENGTH('dbo.LopHoc', 'KhoaHocId') IS NOT NULL
    ALTER TABLE dbo.LopHoc ADD CONSTRAINT FK_LopHoc_KhoaHoc FOREIGN KEY (KhoaHocId) REFERENCES dbo.KhoaHoc(Id) ON DELETE NO ACTION;
IF OBJECT_ID('dbo.FK_LopHoc_ChuNhiem', 'F') IS NULL AND COL_LENGTH('dbo.LopHoc', 'ChuNhiemId') IS NOT NULL
    ALTER TABLE dbo.LopHoc ADD CONSTRAINT FK_LopHoc_ChuNhiem FOREIGN KEY (ChuNhiemId) REFERENCES dbo.GiaoVien(Id) ON DELETE NO ACTION;
IF OBJECT_ID('dbo.FK_LopHoc_CTK', 'F') IS NULL AND COL_LENGTH('dbo.LopHoc', 'ChuongTrinhDaoTaoId') IS NOT NULL
    ALTER TABLE dbo.LopHoc ADD CONSTRAINT FK_LopHoc_CTK FOREIGN KEY (ChuongTrinhDaoTaoId) REFERENCES dbo.ChuongTrinhDaoTao(Id) ON DELETE NO ACTION;

-- dbo.ChuongTrinhDaoTao
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'SoQuyetDinh') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD SoQuyetDinh nvarchar(50) NULL;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'NgayKy') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD NgayKy date NULL;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'NguoiKy') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD NguoiKy nvarchar(100) NULL;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'DonViQuanLyId') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD DonViQuanLyId int NULL;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'GhiChu') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD GhiChu nvarchar(1000) NULL;
IF COL_LENGTH('dbo.ChuongTrinhDaoTao', 'TonTai') IS NULL
    ALTER TABLE dbo.ChuongTrinhDaoTao ADD TonTai bit NOT NULL DEFAULT 1;

-- dbo.MonHoc
IF COL_LENGTH('dbo.MonHoc', 'NhomMonId') IS NULL
    ALTER TABLE dbo.MonHoc ADD NhomMonId int NULL;
IF COL_LENGTH('dbo.MonHoc', 'LoaiKienThucId') IS NULL
    ALTER TABLE dbo.MonHoc ADD LoaiKienThucId int NULL;
IF COL_LENGTH('dbo.MonHoc', 'KieuXepTkbId') IS NULL
    ALTER TABLE dbo.MonHoc ADD KieuXepTkbId int NULL;
IF COL_LENGTH('dbo.MonHoc', 'SoTietLyThuyet') IS NULL
    ALTER TABLE dbo.MonHoc ADD SoTietLyThuyet int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.MonHoc', 'SoTietThucHanh') IS NULL
    ALTER TABLE dbo.MonHoc ADD SoTietThucHanh int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.MonHoc', 'SoTietXeminar') IS NULL
    ALTER TABLE dbo.MonHoc ADD SoTietXeminar int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.MonHoc', 'SoTietKiemTra') IS NULL
    ALTER TABLE dbo.MonHoc ADD SoTietKiemTra int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.MonHoc', 'SoTietTuHoc') IS NULL
    ALTER TABLE dbo.MonHoc ADD SoTietTuHoc int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.MonHoc', 'TyLeGiuaPhan') IS NULL
    ALTER TABLE dbo.MonHoc ADD TyLeGiuaPhan tinyint NULL;
IF COL_LENGTH('dbo.MonHoc', 'TyLeCuoiPhan') IS NULL
    ALTER TABLE dbo.MonHoc ADD TyLeCuoiPhan tinyint NULL;
IF COL_LENGTH('dbo.MonHoc', 'BatBuoc') IS NULL
    ALTER TABLE dbo.MonHoc ADD BatBuoc bit NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.MonHoc', 'LaMonDacBiet') IS NULL
    ALTER TABLE dbo.MonHoc ADD LaMonDacBiet bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.MonHoc', 'GhiChu') IS NULL
    ALTER TABLE dbo.MonHoc ADD GhiChu nvarchar(1000) NULL;
IF COL_LENGTH('dbo.MonHoc', 'TonTai') IS NULL
    ALTER TABLE dbo.MonHoc ADD TonTai bit NOT NULL DEFAULT 1;

IF OBJECT_ID('dbo.FK_MonHoc_NhomMon', 'F') IS NULL AND COL_LENGTH('dbo.MonHoc', 'NhomMonId') IS NOT NULL
    ALTER TABLE dbo.MonHoc ADD CONSTRAINT FK_MonHoc_NhomMon FOREIGN KEY (NhomMonId) REFERENCES dbo.NhomMon(Id) ON DELETE NO ACTION;
IF OBJECT_ID('dbo.FK_MonHoc_LoaiKienThuc', 'F') IS NULL AND COL_LENGTH('dbo.MonHoc', 'LoaiKienThucId') IS NOT NULL
    ALTER TABLE dbo.MonHoc ADD CONSTRAINT FK_MonHoc_LoaiKienThuc FOREIGN KEY (LoaiKienThucId) REFERENCES dbo.LoaiKienThuc(Id) ON DELETE NO ACTION;
IF OBJECT_ID('dbo.FK_MonHoc_KieuXepTkb', 'F') IS NULL AND COL_LENGTH('dbo.MonHoc', 'KieuXepTkbId') IS NOT NULL
    ALTER TABLE dbo.MonHoc ADD CONSTRAINT FK_MonHoc_KieuXepTkb FOREIGN KEY (KieuXepTkbId) REFERENCES dbo.KieuXepTkb(Id) ON DELETE NO ACTION;

-- dbo.NamHoc
IF COL_LENGTH('dbo.NamHoc', 'NamBatDau') IS NULL
    ALTER TABLE dbo.NamHoc ADD NamBatDau int NULL;
IF COL_LENGTH('dbo.NamHoc', 'NamKetThuc') IS NULL
    ALTER TABLE dbo.NamHoc ADD NamKetThuc int NULL;
IF COL_LENGTH('dbo.NamHoc', 'NgaySoKetHocKy1') IS NULL
    ALTER TABLE dbo.NamHoc ADD NgaySoKetHocKy1 date NULL;
IF COL_LENGTH('dbo.NamHoc', 'NgaySoKetHocKy2') IS NULL
    ALTER TABLE dbo.NamHoc ADD NgaySoKetHocKy2 date NULL;

-- dbo.PhongHoc
IF COL_LENGTH('dbo.PhongHoc', 'ToaNhaId') IS NULL
    ALTER TABLE dbo.PhongHoc ADD ToaNhaId int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'GhiChu') IS NULL
    ALTER TABLE dbo.PhongHoc ADD GhiChu nvarchar(300) NULL;
IF COL_LENGTH('dbo.PhongHoc', 'SoBan') IS NULL
    ALTER TABLE dbo.PhongHoc ADD SoBan int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'SoGhe') IS NULL
    ALTER TABLE dbo.PhongHoc ADD SoGhe int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'SoDieuHoa') IS NULL
    ALTER TABLE dbo.PhongHoc ADD SoDieuHoa int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'SoMayChieu') IS NULL
    ALTER TABLE dbo.PhongHoc ADD SoMayChieu int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'SoBangThongMinh') IS NULL
    ALTER TABLE dbo.PhongHoc ADD SoBangThongMinh int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'SoMayTinh') IS NULL
    ALTER TABLE dbo.PhongHoc ADD SoMayTinh int NULL;
IF COL_LENGTH('dbo.PhongHoc', 'MangInternet') IS NULL
    ALTER TABLE dbo.PhongHoc ADD MangInternet bit NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.PhongHoc', 'MangLAN') IS NULL
    ALTER TABLE dbo.PhongHoc ADD MangLAN bit NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.PhongHoc', 'TonTai') IS NULL
    ALTER TABLE dbo.PhongHoc ADD TonTai bit NOT NULL DEFAULT 1;

IF OBJECT_ID('dbo.FK_PhongHoc_ToaNha', 'F') IS NULL AND COL_LENGTH('dbo.PhongHoc', 'ToaNhaId') IS NOT NULL
    ALTER TABLE dbo.PhongHoc ADD CONSTRAINT FK_PhongHoc_ToaNha FOREIGN KEY (ToaNhaId) REFERENCES dbo.ToaNha(Id) ON DELETE NO ACTION;

-- dbo.PhanCongGiangDay
IF COL_LENGTH('dbo.PhanCongGiangDay', 'KieuXepTkbId') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD KieuXepTkbId int NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'HocGhep') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD HocGhep bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'TuChon') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD TuChon bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'DonViCoiThi1Id') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD DonViCoiThi1Id int NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'DonViCoiThi2Id') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD DonViCoiThi2Id int NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'HinhThucThi') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD HinhThucThi nvarchar(100) NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'NgayBatDau') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD NgayBatDau date NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'NgayKetThuc') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD NgayKetThuc date NULL;
IF COL_LENGTH('dbo.PhanCongGiangDay', 'SoTietDaXep') IS NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD SoTietDaXep int NOT NULL DEFAULT 0;

IF OBJECT_ID('dbo.FK_PhanCong_KieuXepTkb', 'F') IS NULL AND COL_LENGTH('dbo.PhanCongGiangDay', 'KieuXepTkbId') IS NOT NULL
    ALTER TABLE dbo.PhanCongGiangDay ADD CONSTRAINT FK_PhanCong_KieuXepTkb FOREIGN KEY (KieuXepTkbId) REFERENCES dbo.KieuXepTkb(Id) ON DELETE NO ACTION;

-- ==================== 3. BACKFILL & NẠP DỮ LIỆU CHUẨN (BỌC EXEC) ====================

EXEC(N'
-- 3.1 Danh mục LoaiKienThuc (4 khối chuẩn)
IF NOT EXISTS (SELECT 1 FROM dbo.LoaiKienThuc WHERE MaLoai = N''DAI_CUONG'')
    INSERT INTO dbo.LoaiKienThuc (MaLoai, TenLoaiKienThuc, ThuTu, GhiChu, TonTai) VALUES (N''DAI_CUONG'', N''Kiến thức giáo dục đại cương'', 1, N''Chuẩn dbTKB'', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.LoaiKienThuc WHERE MaLoai = N''CO_SO_NGANH'')
    INSERT INTO dbo.LoaiKienThuc (MaLoai, TenLoaiKienThuc, ThuTu, GhiChu, TonTai) VALUES (N''CO_SO_NGANH'', N''Kiến thức cơ sở ngành'', 2, N''Chuẩn dbTKB'', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.LoaiKienThuc WHERE MaLoai = N''CHUYEN_NGANH'')
    INSERT INTO dbo.LoaiKienThuc (MaLoai, TenLoaiKienThuc, ThuTu, GhiChu, TonTai) VALUES (N''CHUYEN_NGANH'', N''Kiến thức chuyên ngành'', 3, N''Chuẩn dbTKB'', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.LoaiKienThuc WHERE MaLoai = N''QP_VT_TT'')
    INSERT INTO dbo.LoaiKienThuc (MaLoai, TenLoaiKienThuc, ThuTu, GhiChu, TonTai) VALUES (N''QP_VT_TT'', N''Quốc phòng – Võ thuật – Thực tế CTXH'', 4, N''Chuẩn dbTKB'', 1);

-- 3.2 Danh mục KieuXepTkb (4 kiểu xếp chuẩn)
IF NOT EXISTS (SELECT 1 FROM dbo.KieuXepTkb WHERE MaKieu = N''TU_DONG'')
    INSERT INTO dbo.KieuXepTkb (MaKieu, TenKieuXep, ThuTu, GhiChu, TonTai) VALUES (N''TU_DONG'', N''Tự động chuẩn'', 1, N''Thuật toán xếp tự động theo tuần'', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.KieuXepTkb WHERE MaKieu = N''TAP_TRUNG'')
    INSERT INTO dbo.KieuXepTkb (MaKieu, TenKieuXep, ThuTu, GhiChu, TonTai) VALUES (N''TAP_TRUNG'', N''Tập trung theo đợt'', 2, N''Xếp dồn theo đợt GDQP/TTCTXH'', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.KieuXepTkb WHERE MaKieu = N''SONG_SONG'')
    INSERT INTO dbo.KieuXepTkb (MaKieu, TenKieuXep, ThuTu, GhiChu, TonTai) VALUES (N''SONG_SONG'', N''Song song nhiều nhóm'', 3, N''Tách nhóm thực hành/võ thuật/ngoại ngữ'', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.KieuXepTkb WHERE MaKieu = N''THU_CONG'')
    INSERT INTO dbo.KieuXepTkb (MaKieu, TenKieuXep, ThuTu, GhiChu, TonTai) VALUES (N''THU_CONG'', N''Thủ công cố định'', 4, N''Cán bộ QLĐT cố định vị trí'', 1);

-- 3.3 Đồng bộ ToaNha từ PhongHoc.ToaNha
INSERT INTO dbo.ToaNha (TenToaNha, ThuTu, GhiChu, TonTai)
SELECT d.ToaNha, ROW_NUMBER() OVER (ORDER BY d.ToaNha), N''Đồng bộ từ PhongHoc'', 1
FROM (SELECT DISTINCT LTRIM(RTRIM(ToaNha)) AS ToaNha FROM dbo.PhongHoc WHERE NULLIF(LTRIM(RTRIM(ToaNha)), N'''') IS NOT NULL) d
WHERE NOT EXISTS (SELECT 1 FROM dbo.ToaNha t WHERE t.TenToaNha = d.ToaNha);

UPDATE p SET p.ToaNhaId = t.Id
FROM dbo.PhongHoc p
JOIN dbo.ToaNha t ON t.TenToaNha = LTRIM(RTRIM(p.ToaNha))
WHERE p.ToaNhaId IS NULL;

-- 3.4 Đồng bộ KhoaHoc từ LopHoc.TenKhoaDaoTao & NamNhapHoc
INSERT INTO dbo.KhoaHoc (TenKhoaHoc, NamBatDau, NamKetThuc, HeDaoTao, TonTai)
SELECT k.TenKhoa, MIN(k.NamNhapHoc), MIN(k.NamNhapHoc) + 4, N''Chính quy'', 1
FROM (
    SELECT LTRIM(RTRIM(TenKhoaDaoTao)) AS TenKhoa, NamNhapHoc
    FROM dbo.LopHoc
    WHERE NULLIF(LTRIM(RTRIM(TenKhoaDaoTao)), N'''') IS NOT NULL
) k
WHERE NOT EXISTS (SELECT 1 FROM dbo.KhoaHoc kh WHERE kh.TenKhoaHoc = k.TenKhoa)
GROUP BY k.TenKhoa;

UPDATE l SET l.KhoaHocId = kh.Id
FROM dbo.LopHoc l
JOIN dbo.KhoaHoc kh ON kh.TenKhoaHoc = LTRIM(RTRIM(l.TenKhoaDaoTao))
WHERE l.KhoaHocId IS NULL;

-- 3.5 Đồng bộ KhoaDonVi metadata & NhomMon từ KhoaDonVi
UPDATE dbo.KhoaDonVi
SET TenThuongGoi = ISNULL(TenThuongGoi, TenKhoa),
    ThuTu = CASE WHEN ThuTu = 0 THEN Id ELSE ThuTu END;

INSERT INTO dbo.NhomMon (MaNhom, TenNhomMon, VietTat, XepThuCong, TonTai)
SELECT k.MaKhoa, k.TenKhoa, k.MaKhoa, 0, 1
FROM dbo.KhoaDonVi k
WHERE NOT EXISTS (SELECT 1 FROM dbo.NhomMon n WHERE n.MaNhom = k.MaKhoa);

UPDATE m SET m.NhomMonId = n.Id
FROM dbo.MonHoc m
JOIN dbo.KhoaDonVi k ON k.Id = m.KhoaDonViId
JOIN dbo.NhomMon n ON n.MaNhom = k.MaKhoa
WHERE m.NhomMonId IS NULL;

UPDATE dbo.MonHoc
SET SoTietLyThuyet = TongTietMacDinh
WHERE SoTietLyThuyet = 0 AND TongTietMacDinh > 0;

-- 3.6 Đồng bộ NamHoc.NamBatDau, NamKetThuc, NgaySoKetHocKy1/2
UPDATE dbo.NamHoc
SET NamBatDau = CASE
        WHEN NamBatDau IS NULL AND CHARINDEX(N''-'', NienKhoa) > 1 AND TRY_CAST(LEFT(NienKhoa, CHARINDEX(N''-'', NienKhoa) - 1) AS int) IS NOT NULL
            THEN TRY_CAST(LEFT(NienKhoa, CHARINDEX(N''-'', NienKhoa) - 1) AS int)
        ELSE ISNULL(NamBatDau, YEAR(NgayBatDau))
    END,
    NamKetThuc = CASE
        WHEN NamKetThuc IS NULL AND CHARINDEX(N''-'', NienKhoa) > 1 AND TRY_CAST(SUBSTRING(NienKhoa, CHARINDEX(N''-'', NienKhoa) + 1, 10) AS int) IS NOT NULL
            THEN TRY_CAST(SUBSTRING(NienKhoa, CHARINDEX(N''-'', NienKhoa) + 1, 10) AS int)
        ELSE ISNULL(NamKetThuc, YEAR(NgayKetThuc))
    END,
    NgaySoKetHocKy1 = ISNULL(NgaySoKetHocKy1, CAST(DATEADD(DAY, DATEDIFF(DAY, NgayBatDau, NgayKetThuc) / 2, NgayBatDau) AS date)),
    NgaySoKetHocKy2 = ISNULL(NgaySoKetHocKy2, CAST(NgayKetThuc AS date));

-- 3.7 Đồng bộ QuanHeMonHoc từ MonHoc.MonTienQuyetId
INSERT INTO dbo.QuanHeMonHoc (MonHoc1Id, MonHoc2Id, KieuQuanHe, GhiChu)
SELECT m.Id, m.MonTienQuyetId, 1, N''Tiên quyết (đồng bộ từ MonHoc.MonTienQuyetId)''
FROM dbo.MonHoc m
WHERE m.MonTienQuyetId IS NOT NULL
  AND NOT EXISTS (
      SELECT 1 FROM dbo.QuanHeMonHoc q
      WHERE q.MonHoc1Id = m.Id AND q.MonHoc2Id = m.MonTienQuyetId AND q.KieuQuanHe = 1
  );

-- 3.8 Đồng bộ HocVien & HocVienLopHoc từ tài khoản Sinh viên (VaiTro = 4)
INSERT INTO dbo.HocVien (MaHocVien, HoDem, Ten, HoTen, LopHanhChinhId, TaiKhoanId, TonTai)
SELECT u.TenDangNhap,
       CASE WHEN CHARINDEX(N'' '', REVERSE(LTRIM(RTRIM(u.HoTen)))) > 0
            THEN LEFT(LTRIM(RTRIM(u.HoTen)), LEN(LTRIM(RTRIM(u.HoTen))) - CHARINDEX(N'' '', REVERSE(LTRIM(RTRIM(u.HoTen)))))
            ELSE N'''' END,
       CASE WHEN CHARINDEX(N'' '', REVERSE(LTRIM(RTRIM(u.HoTen)))) > 0
            THEN RIGHT(LTRIM(RTRIM(u.HoTen)), CHARINDEX(N'' '', REVERSE(LTRIM(RTRIM(u.HoTen)))) - 1)
            ELSE LTRIM(RTRIM(u.HoTen)) END,
       u.HoTen,
       u.LopHocId,
       u.Id,
       u.DangHoatDong
FROM dbo.TaiKhoan u
WHERE u.VaiTro = 4
  AND NOT EXISTS (SELECT 1 FROM dbo.HocVien hv WHERE hv.MaHocVien = u.TenDangNhap);

INSERT INTO dbo.HocVienLopHoc (LopHocId, HocVienId, ThuTu)
SELECT hv.LopHanhChinhId, hv.Id, ROW_NUMBER() OVER (PARTITION BY hv.LopHanhChinhId ORDER BY hv.Id)
FROM dbo.HocVien hv
WHERE hv.LopHanhChinhId IS NOT NULL
  AND NOT EXISTS (
      SELECT 1 FROM dbo.HocVienLopHoc hl
      WHERE hl.LopHocId = hv.LopHanhChinhId AND hl.HocVienId = hv.Id
  );

-- 3.9 Đồng bộ SoLuongGiaoVienMonHoc từ GiaoVienMonHoc
INSERT INTO dbo.SoLuongGiaoVienMonHoc (MonHocId, SoGiaoVien, GhiChu)
SELECT g.MonHocId, COUNT(DISTINCT g.GiaoVienId), N''Đồng bộ từ GiaoVienMonHoc''
FROM dbo.GiaoVienMonHoc g
WHERE NOT EXISTS (SELECT 1 FROM dbo.SoLuongGiaoVienMonHoc s WHERE s.MonHocId = g.MonHocId)
GROUP BY g.MonHocId;
');

-- ==================== 4. TẠO 4 VIEW ĐỐI CHIẾU TƯƠNG THÍCH dbTKB ====================

EXEC(N'
CREATE OR ALTER VIEW dbo.vw_DbTKB_DanhSachLopHoc AS
SELECT
    l.Id AS IdLopHoc,
    l.MaLop,
    l.TenLop,
    l.SiSo,
    l.KhoaHocId AS IdKhoaHoc,
    kh.TenKhoaHoc AS KhoaHoc,
    l.NamNhapHoc,
    l.KhoaDonViId AS IdDonVi,
    k.MaKhoa,
    k.TenKhoa,
    l.ChuNhiemId AS IdChuNhiem,
    gv.HoTen AS GiaoVienChuNhiem,
    l.MaChuyenNganh,
    l.TenChuyenNganh,
    l.Nganh,
    l.KieuLop,
    l.LopChaId AS IdLopCha,
    l.LoaiHinhDaoTao,
    l.HinhThucDaoTao,
    l.CanBoLamLich,
    l.CanBoDaoTao,
    l.HocChungTA,
    l.TonTai
FROM dbo.LopHoc l
LEFT JOIN dbo.KhoaHoc kh ON kh.Id = l.KhoaHocId
LEFT JOIN dbo.KhoaDonVi k ON k.Id = l.KhoaDonViId
LEFT JOIN dbo.GiaoVien gv ON gv.Id = l.ChuNhiemId;
');

EXEC(N'
CREATE OR ALTER VIEW dbo.vw_DbTKB_DanhSachMonHoc AS
SELECT
    m.Id AS IdMonHoc,
    m.MaMonHoc AS MaHocPhan,
    m.VietTat,
    m.TenMonHoc,
    m.SoTinChi,
    m.TongTietMacDinh AS SoTiet,
    m.SoTietLyThuyet,
    m.SoTietThucHanh,
    m.SoTietXeminar,
    m.SoTietKiemTra,
    m.SoTietTuHoc,
    m.NhomMonId AS IdNhomMon,
    nm.TenNhomMon,
    m.LoaiKienThucId AS IdLoaiKienThuc,
    lkt.TenLoaiKienThuc,
    m.KieuXepTkbId AS IdKieuXepTKB,
    kx.TenKieuXep,
    m.KhoaDonViId AS IdKhoaChuTri,
    k.MaKhoa,
    k.TenKhoa AS TenKhoaChuTri,
    m.MonTienQuyetId,
    ISNULL(sl.SoGiaoVien, 1) AS SoGiaoVienToiThieu,
    m.BatBuoc,
    m.LaMonDacBiet,
    m.CoThiKetThuc,
    m.TonTai
FROM dbo.MonHoc m
LEFT JOIN dbo.NhomMon nm ON nm.Id = m.NhomMonId
LEFT JOIN dbo.LoaiKienThuc lkt ON lkt.Id = m.LoaiKienThucId
LEFT JOIN dbo.KieuXepTkb kx ON kx.Id = m.KieuXepTkbId
LEFT JOIN dbo.KhoaDonVi k ON k.Id = m.KhoaDonViId
LEFT JOIN dbo.SoLuongGiaoVienMonHoc sl ON sl.MonHocId = m.Id;
');

EXEC(N'
CREATE OR ALTER VIEW dbo.vw_DbTKB_DanhSachPhongHoc AS
SELECT
    p.Id AS IdPhongHoc,
    p.MaPhong,
    p.TenPhong,
    p.SucChua AS SoLuongSinhVien,
    p.LoaiPhong AS IdLoaiPhong,
    p.ToaNhaId AS IdToaNha,
    ISNULL(tn.TenToaNha, p.ToaNha) AS TenToaNha,
    p.SoBan,
    p.SoGhe,
    p.SoDieuHoa,
    p.SoMayChieu,
    p.SoBangThongMinh,
    p.SoMayTinh,
    p.MangInternet,
    p.MangLAN,
    p.DangHoatDong AS TrangThai,
    p.GhiChu,
    p.TonTai
FROM dbo.PhongHoc p
LEFT JOIN dbo.ToaNha tn ON tn.Id = p.ToaNhaId;
');

EXEC(N'
CREATE OR ALTER VIEW dbo.vw_DbTKB_PhanCongGiangDay AS
SELECT
    pc.Id AS IdPhanNam,
    pc.NamHocId AS IdNamHoc,
    nh.NienKhoa,
    pc.HocKy,
    pc.LopHocId AS IdLopHoc,
    l.MaLop,
    pc.MonHocId AS IdMonHoc,
    m.MaMonHoc,
    m.VietTat,
    m.TenMonHoc,
    pc.GiaoVienId AS IdGiaoVien,
    gv.MaGiaoVien,
    gv.HoTen AS TenGiaoVien,
    m.KhoaDonViId AS IdDonViGiangDay,
    pc.TongSoTiet AS SoTiet,
    pc.SoTietDaXep,
    pc.SoTietMoiCa AS SoTietTrenCa,
    pc.SoTietMoiTuan,
    pc.DoUuTien AS UuTien,
    pc.XepThuCong,
    pc.DaChotPhanNam,
    pc.DaPhanGiaoVien AS DaPhanGV,
    pc.HocGhep,
    pc.TuChon,
    pc.HinhThucThi,
    pc.NgayBatDau,
    pc.NgayKetThuc,
    pc.GhiChu
FROM dbo.PhanCongGiangDay pc
JOIN dbo.NamHoc nh ON nh.Id = pc.NamHocId
JOIN dbo.LopHoc l ON l.Id = pc.LopHocId
JOIN dbo.MonHoc m ON m.Id = pc.MonHocId
LEFT JOIN dbo.GiaoVien gv ON gv.Id = pc.GiaoVienId;
');
