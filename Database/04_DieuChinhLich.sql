IF COL_LENGTH('dbo.PhienBanThoiKhoaBieu','ParentVersionId') IS NULL ALTER TABLE dbo.PhienBanThoiKhoaBieu ADD ParentVersionId int NULL;
IF COL_LENGTH('dbo.BuoiHoc','OriginalWeek') IS NULL ALTER TABLE dbo.BuoiHoc ADD OriginalWeek int NULL;
IF COL_LENGTH('dbo.BuoiHoc','OriginalDay') IS NULL ALTER TABLE dbo.BuoiHoc ADD OriginalDay int NULL;
IF COL_LENGTH('dbo.BuoiHoc','OriginalPeriod') IS NULL ALTER TABLE dbo.BuoiHoc ADD OriginalPeriod int NULL;
IF COL_LENGTH('dbo.BuoiHoc','OriginalRoom') IS NULL ALTER TABLE dbo.BuoiHoc ADD OriginalRoom int NULL;
IF COL_LENGTH('dbo.BuoiHoc','Revision') IS NULL ALTER TABLE dbo.BuoiHoc ADD Revision int NOT NULL DEFAULT 0;
IF OBJECT_ID('dbo.RoomClosures','U') IS NULL CREATE TABLE dbo.RoomClosures (
 Id int IDENTITY PRIMARY KEY, AcademicTermId int NOT NULL, RoomId int NOT NULL, FromDate datetime2 NOT NULL, ToDate datetime2 NOT NULL,
 FromPeriod int NOT NULL, ToPeriod int NOT NULL, Reason nvarchar(max) NOT NULL);
IF OBJECT_ID('dbo.ScheduleChanges','U') IS NULL CREATE TABLE dbo.ScheduleChanges (
 Id int IDENTITY PRIMARY KEY, VersionId int NOT NULL, SlotId int NOT NULL, EventId int NULL, ClassName nvarchar(max) NOT NULL,
 SubjectName nvarchar(max) NOT NULL, TeacherName nvarchar(max) NOT NULL, EventDate datetime2 NOT NULL, Title nvarchar(max) NOT NULL,
 Details nvarchar(max) NOT NULL, [Before] nvarchar(max) NOT NULL, [After] nvarchar(max) NOT NULL, Operator nvarchar(max) NOT NULL,
 RoomOnly bit NOT NULL, CreatedAt datetime2 NOT NULL);

-- Lấy vị trí đầu tiên còn truy vết được; dùng lịch hiện có làm mốc cho dữ liệu cũ.
EXEC(N'UPDATE b SET OriginalWeek=COALESCE(h.W,b.SoTuan), OriginalDay=COALESCE(h.D,b.ThuTrongTuan),
 OriginalPeriod=COALESCE(h.P,b.TietBatDau), OriginalRoom=COALESCE(h.R,b.PhongHocId)
 FROM dbo.BuoiHoc b OUTER APPLY (
 SELECT TOP(1)
 TRY_CONVERT(int,COALESCE(JSON_VALUE(j.V,''$.WeekNumber''),JSON_VALUE(j.V,''$.Tuan''))) W,
 TRY_CONVERT(int,COALESCE(JSON_VALUE(j.V,''$.DayOfWeek''),JSON_VALUE(j.V,''$.Thu''))) D,
 TRY_CONVERT(int,COALESCE(JSON_VALUE(j.V,''$.StartPeriod''),JSON_VALUE(j.V,''$.TietBatDau''))) P,
 TRY_CONVERT(int,COALESCE(JSON_VALUE(j.V,''$.RoomId''),JSON_VALUE(j.V,''$.PhongHocId''))) R
 FROM dbo.NhatKyLuuVet l CROSS APPLY (VALUES(CASE WHEN ISJSON(l.GiaTriCuJson)=1 THEN l.GiaTriCuJson ELSE N''{}'' END)) j(V)
 WHERE l.MaDoiTuong=b.Id AND l.LoaiDoiTuong IN (N''BuoiHoc'',N''ScheduleSlot'')
 AND COALESCE(JSON_VALUE(j.V,''$.WeekNumber''),JSON_VALUE(j.V,''$.Tuan'')) IS NOT NULL
 ORDER BY l.ThoiGian,l.Id) h WHERE b.OriginalWeek IS NULL;');
IF COL_LENGTH('dbo.LichBanGiaoVien','NgayBan') IS NULL ALTER TABLE dbo.LichBanGiaoVien ADD NgayBan datetime2 NULL;
IF COL_LENGTH('dbo.SuKienNamHoc','DaDuyet') IS NULL ALTER TABLE dbo.SuKienNamHoc ADD DaDuyet bit NOT NULL DEFAULT 1;

IF COL_LENGTH('dbo.MonHoc','MonTienQuyetId') IS NULL ALTER TABLE dbo.MonHoc ADD MonTienQuyetId int NULL;
IF COL_LENGTH('dbo.MonHoc','SoTietThi') IS NULL ALTER TABLE dbo.MonHoc ADD SoTietThi int NOT NULL DEFAULT 2;
IF COL_LENGTH('dbo.MonHoc','HinhThucThi') IS NULL ALTER TABLE dbo.MonHoc ADD HinhThucThi nvarchar(40) NOT NULL DEFAULT N'Thi viết';

IF COL_LENGTH('dbo.CauHinhLich','KhoangCachNgayThi') IS NULL ALTER TABLE dbo.CauHinhLich ADD KhoangCachNgayThi int NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.CauHinhLich','SoMonThiToiDaNgay') IS NULL ALTER TABLE dbo.CauHinhLich ADD SoMonThiToiDaNgay int NOT NULL DEFAULT 1;

IF COL_LENGTH('dbo.BuoiHoc','DaKhoa') IS NULL ALTER TABLE dbo.BuoiHoc ADD DaKhoa bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.ThongBaoHeThong','CanXacNhan') IS NULL ALTER TABLE dbo.ThongBaoHeThong ADD CanXacNhan bit NOT NULL DEFAULT 0;

IF COL_LENGTH('dbo.TaiKhoan','BatBuocDoiMatKhau') IS NULL ALTER TABLE dbo.TaiKhoan ADD BatBuocDoiMatKhau bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.TaiKhoan','MaBaoMatPhien') IS NULL ALTER TABLE dbo.TaiKhoan ADD MaBaoMatPhien nvarchar(64) NOT NULL DEFAULT N'';
IF COL_LENGTH('dbo.TaiKhoan','SoLanDangNhapSai') IS NULL ALTER TABLE dbo.TaiKhoan ADD SoLanDangNhapSai int NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.TaiKhoan','KhoaDangNhapDenUtc') IS NULL ALTER TABLE dbo.TaiKhoan ADD KhoaDangNhapDenUtc datetime2 NULL;

IF OBJECT_ID('dbo.GiaoVienMonHoc','U') IS NULL
CREATE TABLE dbo.GiaoVienMonHoc (
    Id int IDENTITY PRIMARY KEY,
    GiaoVienId int NOT NULL,
    MonHocId int NOT NULL,
    LaChinh bit NOT NULL DEFAULT 1,
    CONSTRAINT UQ_GiaoVienMonHoc UNIQUE (GiaoVienId, MonHocId)
);

IF OBJECT_ID('dbo.TrangThaiDocThongBao','U') IS NULL
CREATE TABLE dbo.TrangThaiDocThongBao (
    Id int IDENTITY PRIMARY KEY,
    ThongBaoId int NOT NULL,
    NguoiDungId int NOT NULL,
    ThoiGianDoc datetime2 NOT NULL DEFAULT GETUTCDATE(),
    DaXacNhan bit NOT NULL DEFAULT 0,
    ThoiGianXacNhan datetime2 NULL,
    CONSTRAINT UQ_TrangThaiDocThongBao UNIQUE (ThongBaoId, NguoiDungId)
);

IF OBJECT_ID('dbo.DotHocNamHoc','U') IS NULL
CREATE TABLE dbo.DotHocNamHoc (
    Id int IDENTITY PRIMARY KEY,
    NamHocId int NOT NULL,
    SoDot int NOT NULL,
    TenDot nvarchar(120) NOT NULL,
    TuanBatDau int NOT NULL,
    TuanKetThuc int NOT NULL,
    PhamViApDung nvarchar(150) NOT NULL DEFAULT N'Toàn trường',
    CONSTRAINT UQ_DotHocNamHoc UNIQUE (NamHocId, SoDot)
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BuoiHoc_Lop' AND object_id = OBJECT_ID('dbo.BuoiHoc'))
    CREATE INDEX IX_BuoiHoc_Lop ON dbo.BuoiHoc (PhienBanThoiKhoaBieuId, LopHocId, SoTuan);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BuoiHoc_GiaoVien' AND object_id = OBJECT_ID('dbo.BuoiHoc'))
    CREATE INDEX IX_BuoiHoc_GiaoVien ON dbo.BuoiHoc (PhienBanThoiKhoaBieuId, GiaoVienId, SoTuan);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BuoiHoc_Phong' AND object_id = OBJECT_ID('dbo.BuoiHoc'))
    CREATE INDEX IX_BuoiHoc_Phong ON dbo.BuoiHoc (PhienBanThoiKhoaBieuId, PhongHocId, SoTuan);

EXEC(N'UPDATE dbo.TaiKhoan SET MaBaoMatPhien = LOWER(REPLACE(CONVERT(nvarchar(36), NEWID()), N''-'', N'''')) WHERE MaBaoMatPhien IS NULL OR MaBaoMatPhien = N'''';');
