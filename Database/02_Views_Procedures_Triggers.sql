-- ============================================================================
-- 02_Views_Procedures_Triggers.sql
-- Views, Stored Procedures va Triggers giup thao tac du lieu song song
-- giua SSMS va giao dien Web Blazor mot cach dong bo va an toan.
-- ============================================================================
USE [QuanLyThoiKhoaBieu];
GO

-- ==================== 1. VIEWS TRA CUU & THONG KE ====================

CREATE OR ALTER VIEW dbo.vw_ThoiKhoaBieuChiTiet
AS
SELECT
    v.Id                 AS VersionId,
    v.Name               AS PhienBan,
    CASE v.Status
        WHEN 1 THEN N'Dự thảo'
        WHEN 2 THEN N'Chờ duyệt'
        WHEN 3 THEN N'Đã công bố'
        WHEN 4 THEN N'Từ chối'
        ELSE N'Lưu trữ'
    END                  AS TrangThaiPhienBan,
    t.AcademicYear       AS NamHoc,
    s.Id                 AS SlotId,
    s.WeekNumber         AS Tuan,
    s.DayOfWeek          AS Thu,
    CASE s.SessionBlock
        WHEN 1 THEN N'S1'
        WHEN 2 THEN N'S2'
        WHEN 3 THEN N'C1'
        ELSE N'C2'
    END                  AS CaHoc,
    s.StartPeriod        AS TietBatDau,
    s.PeriodCount        AS SoTiet,
    c.Code               AS MaLop,
    c.Name               AS TenLop,
    sub.ShortCode        AS VietTatMon,
    sub.Name             AS TenMonHoc,
    gv.Code              AS MaGiaoVien,
    gv.FullName          AS TenGiaoVien,
    r.Code               AS MaPhong,
    r.Capacity           AS SucChuaPhong,
    s.IsExam             AS LaLichThi,
    s.IsMakeup           AS LaHocBu,
    CASE s.Status
        WHEN 1 THEN N'Đang áp dụng'
        WHEN 2 THEN N'Hoãn do sự kiện'
        ELSE N'Học bù đã duyệt'
    END                  AS TrangThaiTiet,
    s.Notes              AS GhiChu
FROM dbo.ScheduleSlots s
INNER JOIN dbo.TimetableVersions v ON s.TimetableVersionId = v.Id
INNER JOIN dbo.AcademicTerms t     ON v.AcademicTermId = t.Id
INNER JOIN dbo.ClassGroups c       ON s.ClassGroupId = c.Id
INNER JOIN dbo.Subjects sub        ON s.SubjectId = sub.Id
INNER JOIN dbo.Teachers gv         ON s.TeacherId = gv.Id
INNER JOIN dbo.Rooms r             ON s.RoomId = r.Id;
GO

CREATE OR ALTER VIEW dbo.vw_PhanCongDayDu
AS
SELECT
    ta.Id                   AS PhanCongId,
    t.AcademicYear          AS NamHoc,
    c.Code                  AS MaLop,
    c.StudentCount          AS SiSoLop,
    sub.ShortCode           AS VietTatMon,
    sub.Name                AS TenMonHoc,
    gv.Code                 AS MaGiaoVien,
    gv.FullName             AS TenGiaoVien,
    ta.TotalPeriods         AS TongTietNam,
    ta.PeriodsPerWeek       AS TietTrenTuan,
    ta.SessionLength        AS TietMoiCa,
    ta.RequiredRoomCapacity AS SucChuaPhongYeuCau,
    ta.PreferredPhase       AS DotHoc
FROM dbo.TeachingAssignments ta
INNER JOIN dbo.AcademicTerms t ON ta.AcademicTermId = t.Id
INNER JOIN dbo.ClassGroups c   ON ta.ClassGroupId = c.Id
INNER JOIN dbo.Subjects sub    ON ta.SubjectId = sub.Id
INNER JOIN dbo.Teachers gv     ON ta.TeacherId = gv.Id;
GO

CREATE OR ALTER VIEW dbo.vw_ThongKeTaiGiangDay
AS
SELECT
    gv.Code AS MaGV,
    gv.FullName AS HoTen,
    d.Name AS KhoaDonVi,
    COUNT(DISTINCT CASE WHEN v.Status = 3 AND s.IsExam = 0 AND s.Status <> 2 THEN s.ClassGroupId END) AS SoLopPhuTrach,
    COUNT(CASE WHEN v.Status = 3 AND s.IsExam = 0 AND s.Status <> 2 THEN 1 END) AS SoBuoiDayCaNam,
    ISNULL(SUM(CASE WHEN v.Status = 3 AND s.IsExam = 0 AND s.Status <> 2 THEN s.PeriodCount ELSE 0 END), 0) AS TongTietDayCaNam
FROM dbo.Teachers gv
INNER JOIN dbo.Departments d ON gv.DepartmentId = d.Id
LEFT JOIN dbo.ScheduleSlots s ON s.TeacherId = gv.Id
LEFT JOIN dbo.TimetableVersions v ON s.TimetableVersionId = v.Id
GROUP BY gv.Code, gv.FullName, d.Name;
GO

CREATE OR ALTER VIEW dbo.vw_ThongKeSuDungPhong
AS
SELECT
    r.Code AS MaPhong,
    r.Name AS TenPhong,
    r.Capacity AS SucChua,
    r.Building AS ToaNha,
    COUNT(CASE WHEN v.Status = 3 AND s.Status <> 2 THEN 1 END) AS SoCaSuDung,
    ISNULL(SUM(CASE WHEN v.Status = 3 AND s.Status <> 2 THEN s.PeriodCount ELSE 0 END), 0) AS TongTietSuDung
FROM dbo.Rooms r
LEFT JOIN dbo.ScheduleSlots s ON s.RoomId = r.Id
LEFT JOIN dbo.TimetableVersions v ON s.TimetableVersionId = v.Id
GROUP BY r.Code, r.Name, r.Capacity, r.Building;
GO

-- ==================== 2. TRIGGERS DONG BO SSMS <-> WEB ====================

-- Khi them Giao vien truc tiep trong SSMS, tu dong tao tai khoan dang nhap rieng (mat khau mac dinh: 123456)
CREATE OR ALTER TRIGGER dbo.trg_Teachers_AfterInsert_AutoUser
ON dbo.Teachers
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.Users (Username, PasswordHash, FullName, Email, Phone, Role, IsActive, TeacherId, ClassGroupId, CreatedAt)
    SELECT
        LOWER(LTRIM(RTRIM(i.Code))),
        N'nuHuRdk5LTvVs18PYmuTOw==:qMtyh9ugUd75kvMjMmrIQB7/y6KeLE7Rt2kBNcZFyhY=', -- PBKDF2-SHA256 cua '123456'
        i.FullName,
        i.Email,
        i.Phone,
        3, -- UserRole.GiaoVien
        1,
        i.Id,
        NULL,
        SYSUTCDATETIME()
    FROM inserted i
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.Users u WHERE LOWER(u.Username) = LOWER(LTRIM(RTRIM(i.Code)))
    );
END;
GO

-- Khi sua truc tiep ScheduleSlots trong SSMS, tu dong ghi vao nhat ky ScheduleAuditLogs
CREATE OR ALTER TRIGGER dbo.trg_ScheduleSlots_AfterUpdate_Audit
ON dbo.ScheduleSlots
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    -- Chi ghi neu thay doi tuan, thu, tiet, phong hoac trang thai va khong phai tu trigger long nhau
    IF TRIGGER_NESTLEVEL() > 1 RETURN;

    INSERT INTO dbo.ScheduleAuditLogs (
        AcademicTermId, EntityType, EntityId, ActionType,
        OldValueJson, NewValueJson, Reason,
        PerformedByUserId, PerformedByName, Timestamp
    )
    SELECT
        v.AcademicTermId,
        N'ScheduleSlot',
        i.Id,
        N'DirectSqlUpdate',
        CONCAT(N'{"Week":', d.WeekNumber, N',"Day":', d.DayOfWeek, N',"Start":', d.StartPeriod, N',"RoomId":', d.RoomId, N',"Status":', d.Status, N'}'),
        CONCAT(N'{"Week":', i.WeekNumber, N',"Day":', i.DayOfWeek, N',"Start":', i.StartPeriod, N',"RoomId":', i.RoomId, N',"Status":', i.Status, N'}'),
        N'Cập nhật trực tiếp dữ liệu từ SQL Server / SSMS',
        0,
        N'SSMS Direct SQL',
        SYSUTCDATETIME()
    FROM inserted i
    INNER JOIN deleted d ON i.Id = d.Id
    INNER JOIN dbo.TimetableVersions v ON i.TimetableVersionId = v.Id
    WHERE d.WeekNumber <> i.WeekNumber
       OR d.DayOfWeek <> i.DayOfWeek
       OR d.StartPeriod <> i.StartPeriod
       OR d.RoomId <> i.RoomId
       OR d.Status <> i.Status;
END;
GO

-- ==================== 3. STORED PROCEDURES THAO TAC NHANH ====================

CREATE OR ALTER PROCEDURE dbo.sp_ThemGiaoVienKemTaiKhoan
    @Code NVARCHAR(30),
    @FullName NVARCHAR(150),
    @Email NVARCHAR(150) = N'',
    @Phone NVARCHAR(30) = N'',
    @Specialization NVARCHAR(150) = N'',
    @DepartmentCode NVARCHAR(20) = N'NV7'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @DeptId INT = (SELECT TOP 1 Id FROM dbo.Departments WHERE Code = @DepartmentCode);
    IF @DeptId IS NULL SET @DeptId = (SELECT TOP 1 Id FROM dbo.Departments ORDER BY Id);

    INSERT INTO dbo.Teachers (Code, FullName, Email, Phone, Specialization, DepartmentId)
    VALUES (UPPER(@Code), @FullName, @Email, @Phone, @Specialization, @DeptId);

    SELECT t.*, u.Username
    FROM dbo.Teachers t
    LEFT JOIN dbo.Users u ON u.TeacherId = t.Id
    WHERE t.Code = UPPER(@Code);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ThemLopHoc
    @Code NVARCHAR(30),
    @Name NVARCHAR(150),
    @StudentCount INT = 45,
    @CohortYear INT = 2026,
    @DepartmentCode NVARCHAR(20) = N'NV7'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @DeptId INT = (SELECT TOP 1 Id FROM dbo.Departments WHERE Code = @DepartmentCode);
    IF @DeptId IS NULL SET @DeptId = (SELECT TOP 1 Id FROM dbo.Departments ORDER BY Id);

    INSERT INTO dbo.ClassGroups (Code, Name, StudentCount, CohortYear, DepartmentId)
    VALUES (UPPER(@Code), @Name, @StudentCount, @CohortYear, @DeptId);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ThemPhongHoc
    @Code NVARCHAR(30),
    @Name NVARCHAR(120),
    @Capacity INT = 55,
    @RoomType INT = 1,
    @Building NVARCHAR(100) = N'Nhà H2'
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.Rooms (Code, Name, Capacity, RoomType, Building, IsAvailable)
    VALUES (UPPER(@Code), @Name, @Capacity, @RoomType, @Building, 1);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_TraCuuLichLop
    @ClassCode NVARCHAR(30)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Tuan, Thu, CaHoc, TietBatDau, SoTiet, VietTatMon, TenMonHoc, TenGiaoVien, MaPhong, LaLichThi, LaHocBu, TrangThaiTiet, GhiChu
    FROM dbo.vw_ThoiKhoaBieuChiTiet
    WHERE TrangThaiPhienBan = N'Đã công bố' AND MaLop = @ClassCode
    ORDER BY Tuan, Thu, TietBatDau;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_TraCuuLichGiaoVien
    @TeacherCode NVARCHAR(30)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Tuan, Thu, CaHoc, TietBatDau, SoTiet, MaLop, VietTatMon, TenMonHoc, MaPhong, LaLichThi, LaHocBu, TrangThaiTiet, GhiChu
    FROM dbo.vw_ThoiKhoaBieuChiTiet
    WHERE TrangThaiPhienBan = N'Đã công bố' AND MaGiaoVien = @TeacherCode
    ORDER BY Tuan, Thu, TietBatDau;
END;
GO
