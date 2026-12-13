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
