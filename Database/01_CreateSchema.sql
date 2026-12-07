-- ============================================================================
-- 01_CreateSchema.sql
-- Script tao CSDL QuanLyThoiKhoaBieu tren SQL Server (tuong thich SSMS & EF Core 8)
-- ============================================================================
IF DB_ID(N'QuanLyThoiKhoaBieu') IS NULL
BEGIN
    CREATE DATABASE [QuanLyThoiKhoaBieu];
END
GO

USE [QuanLyThoiKhoaBieu];
GO

-- ==================== D1: DANH MUC NEN ====================

IF OBJECT_ID(N'dbo.Departments', N'U') IS NULL
CREATE TABLE dbo.Departments (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code        NVARCHAR(20)  NOT NULL UNIQUE,
    Name        NVARCHAR(150) NOT NULL,
    Description NVARCHAR(300) NOT NULL DEFAULT N''
);
GO

IF OBJECT_ID(N'dbo.AcademicTerms', N'U') IS NULL
CREATE TABLE dbo.AcademicTerms (
    Id           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicYear NVARCHAR(30) NOT NULL,
    Name         NVARCHAR(80) NOT NULL,
    StartDate    DATETIME2    NOT NULL DEFAULT '2026-08-03',
    EndDate      DATETIME2    NOT NULL DEFAULT '2027-08-01',
    TotalWeeks   INT          NOT NULL DEFAULT 52,
    IsCurrent    BIT          NOT NULL DEFAULT 0
);
GO

IF OBJECT_ID(N'dbo.ClassGroups', N'U') IS NULL
CREATE TABLE dbo.ClassGroups (
    Id           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code         NVARCHAR(30)  NOT NULL UNIQUE,
    Name         NVARCHAR(150) NOT NULL,
    StudentCount INT           NOT NULL DEFAULT 45 CHECK (StudentCount > 0),
    CohortYear   INT           NOT NULL DEFAULT 2026,
    DepartmentId INT           NOT NULL REFERENCES dbo.Departments(Id),
    MajorCode    NVARCHAR(30)  NOT NULL DEFAULT N'ANM',
    MajorName    NVARCHAR(150) NOT NULL DEFAULT N'An ninh mạng và phòng chống tội phạm',
    CohortName   NVARCHAR(30)  NOT NULL DEFAULT N'D56'
);
GO

IF OBJECT_ID(N'dbo.Teachers', N'U') IS NULL
CREATE TABLE dbo.Teachers (
    Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code           NVARCHAR(30)  NOT NULL UNIQUE,
    FullName       NVARCHAR(150) NOT NULL,
    Email          NVARCHAR(150) NOT NULL DEFAULT N'',
    Phone          NVARCHAR(30)  NOT NULL DEFAULT N'',
    Specialization NVARCHAR(150) NOT NULL DEFAULT N'',
    DepartmentId   INT           NOT NULL REFERENCES dbo.Departments(Id)
);
GO

IF OBJECT_ID(N'dbo.Subjects', N'U') IS NULL
CREATE TABLE dbo.Subjects (
    Id                  INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code                NVARCHAR(30)  NOT NULL UNIQUE,
    ShortCode           NVARCHAR(20)  NOT NULL,
    Name                NVARCHAR(180) NOT NULL,
    Credits             INT           NOT NULL DEFAULT 2,
    DefaultTotalPeriods INT           NOT NULL DEFAULT 42,
    DefaultRoomType     INT           NOT NULL DEFAULT 1, -- 1:LyThuyet, 2:ThucHanh, 3:PhongMay, 4:HoiTruong
    HasFinalExam        BIT           NOT NULL DEFAULT 1,
    DepartmentId        INT           NOT NULL REFERENCES dbo.Departments(Id)
);
GO

IF OBJECT_ID(N'dbo.Rooms', N'U') IS NULL
CREATE TABLE dbo.Rooms (
    Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code        NVARCHAR(30)  NOT NULL UNIQUE,
    Name        NVARCHAR(120) NOT NULL,
    Capacity    INT           NOT NULL DEFAULT 50 CHECK (Capacity > 0),
    RoomType    INT           NOT NULL DEFAULT 1,
    Building    NVARCHAR(100) NOT NULL DEFAULT N'',
    IsAvailable BIT           NOT NULL DEFAULT 1
);
GO

-- ==================== D2: DU LIEU DAO TAO & RANG BUOC ====================

IF OBJECT_ID(N'dbo.TrainingPrograms', N'U') IS NULL
CREATE TABLE dbo.TrainingPrograms (
    Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code           NVARCHAR(80)  NOT NULL,
    MajorCode      NVARCHAR(30)  NOT NULL,
    MajorName      NVARCHAR(150) NOT NULL,
    CohortName     NVARCHAR(30)  NOT NULL DEFAULT N'D56',
    VersionName    NVARCHAR(120) NOT NULL DEFAULT N'Phiên bản 1 – Đang áp dụng',
    AcademicTermId INT NOT NULL REFERENCES dbo.AcademicTerms(Id),
    IsActive       BIT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.CurriculumItems', N'U') IS NULL
CREATE TABLE dbo.CurriculumItems (
    Id                  INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId      INT NOT NULL REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    TrainingProgramId   INT NULL REFERENCES dbo.TrainingPrograms(Id) ON DELETE CASCADE,
    ClassGroupId        INT NULL REFERENCES dbo.ClassGroups(Id),
    SubjectId           INT NOT NULL REFERENCES dbo.Subjects(Id),
    Semester            NVARCHAR(20)  NOT NULL DEFAULT N'HK1',
    Credits             INT           NOT NULL DEFAULT 2,
    PlannedTotalPeriods INT           NOT NULL DEFAULT 42,
    PeriodsPerWeek      INT           NOT NULL DEFAULT 8,
    RoomType            INT           NOT NULL DEFAULT 1,
    IsRequired          BIT           NOT NULL DEFAULT 1,
    Notes               NVARCHAR(250) NOT NULL DEFAULT N''
);
GO

IF OBJECT_ID(N'dbo.TeachingAssignments', N'U') IS NULL
CREATE TABLE dbo.TeachingAssignments (
    Id                   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId       INT NOT NULL REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    ClassGroupId         INT NOT NULL REFERENCES dbo.ClassGroups(Id),
    SubjectId            INT NOT NULL REFERENCES dbo.Subjects(Id),
    TeacherId            INT NOT NULL REFERENCES dbo.Teachers(Id),
    PeriodsPerWeek       INT NOT NULL DEFAULT 8,
    TotalPeriods         INT NOT NULL DEFAULT 42,
    SessionLength        INT NOT NULL DEFAULT 2,
    RequiredRoomType     INT NOT NULL DEFAULT 1,
    RequiredRoomCapacity INT NOT NULL DEFAULT 45,
    PreferredPhase       INT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.TeacherUnavailabilities', N'U') IS NULL
CREATE TABLE dbo.TeacherUnavailabilities (
    Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId INT NOT NULL REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    TeacherId      INT NOT NULL REFERENCES dbo.Teachers(Id),
    DayOfWeek      INT NOT NULL DEFAULT 2 CHECK (DayOfWeek BETWEEN 2 AND 7),
    StartPeriod    INT NOT NULL DEFAULT 1,
    EndPeriod      INT NOT NULL DEFAULT 4,
    Reason         NVARCHAR(250) NOT NULL DEFAULT N'',
    IsApproved     BIT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.AnnualCalendarEvents', N'U') IS NULL
CREATE TABLE dbo.AnnualCalendarEvents (
    Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId INT NOT NULL REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    StartDate      DATETIME2 NOT NULL DEFAULT '2026-08-03',
    EndDate        DATETIME2 NOT NULL DEFAULT '2026-08-03',
    Title          NVARCHAR(180) NOT NULL,
    BlocksClasses  BIT NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID(N'dbo.ScheduleConfigs', N'U') IS NULL
CREATE TABLE dbo.ScheduleConfigs (
    Id                         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId             INT NOT NULL UNIQUE REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    MorningPeriods             INT NOT NULL DEFAULT 4,
    AfternoonPeriods           INT NOT NULL DEFAULT 4,
    AllowedRegularDays         NVARCHAR(30) NOT NULL DEFAULT N'2,3,4,5,6',
    AllowSaturdayMakeup        BIT NOT NULL DEFAULT 1,
    SaturdayAllowedSessions    NVARCHAR(30) NOT NULL DEFAULT N'Sang',
    AllowSunday                BIT NOT NULL DEFAULT 0,
    MaxPeriodsPerDayPerTeacher INT NOT NULL DEFAULT 8,
    SoftWeightMinimizeGaps     INT NOT NULL DEFAULT 10,
    SoftWeightBalanceTeacherLoad INT NOT NULL DEFAULT 8,
    SoftWeightMinimalDisruption INT NOT NULL DEFAULT 15
);
GO

-- ==================== D3: THOI KHOA BIEU 52 TUAN ====================

IF OBJECT_ID(N'dbo.TimetableVersions', N'U') IS NULL
CREATE TABLE dbo.TimetableVersions (
    Id                 INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId     INT NOT NULL REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    Name               NVARCHAR(150) NOT NULL,
    Status             INT NOT NULL DEFAULT 1, -- 1:Draft, 2:Pending, 3:Published, 4:Rejected, 5:Archived
    CreatedByUserId    INT NOT NULL DEFAULT 1,
    CreatedAt          DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    ApprovedByUserId   INT NULL,
    ApprovedAt         DATETIME2 NULL,
    SolverElapsedMs    FLOAT NOT NULL DEFAULT 0,
    InitialSoftScore     INT NOT NULL DEFAULT 0,
    OptimizedSoftScore   INT NOT NULL DEFAULT 0,
    Notes                NVARCHAR(300) NOT NULL DEFAULT N'',
    DigitalSignaturePath NVARCHAR(300) NULL,
    SignedByName         NVARCHAR(150) NULL,
    SignedByTitle        NVARCHAR(150) NULL,
    SignedAt             DATETIME2 NULL,
    SignatureHash        NVARCHAR(128) NULL
);
GO

IF OBJECT_ID(N'dbo.ScheduleSlots', N'U') IS NULL
CREATE TABLE dbo.ScheduleSlots (
    Id                   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TimetableVersionId   INT NOT NULL REFERENCES dbo.TimetableVersions(Id) ON DELETE CASCADE,
    TeachingAssignmentId INT NULL REFERENCES dbo.TeachingAssignments(Id) ON DELETE NO ACTION,
    ClassGroupId         INT NOT NULL REFERENCES dbo.ClassGroups(Id),
    SubjectId            INT NOT NULL REFERENCES dbo.Subjects(Id),
    TeacherId            INT NOT NULL REFERENCES dbo.Teachers(Id),
    RoomId               INT NOT NULL REFERENCES dbo.Rooms(Id),
    WeekNumber           INT NOT NULL DEFAULT 1,
    DayOfWeek            INT NOT NULL DEFAULT 2,
    SessionBlock         INT NOT NULL DEFAULT 1,
    StartPeriod          INT NOT NULL DEFAULT 1,
    PeriodCount          INT NOT NULL DEFAULT 2,
    IsExam               BIT NOT NULL DEFAULT 0,
    IsMakeup             BIT NOT NULL DEFAULT 0,
    ReplacedSlotId       INT NULL,
    EmergencyEventId     INT NULL,
    SpecificDate         DATETIME2 NULL,
    Status               INT NOT NULL DEFAULT 1, -- 1:Active, 2:CancelledByEvent, 3:MakeupApproved
    Notes                NVARCHAR(300) NOT NULL DEFAULT N''
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ScheduleSlots_Version_Week_Day_Start' AND object_id = OBJECT_ID(N'dbo.ScheduleSlots'))
CREATE INDEX IX_ScheduleSlots_Version_Week_Day_Start
ON dbo.ScheduleSlots (TimetableVersionId, WeekNumber, DayOfWeek, StartPeriod);
GO

-- ==================== D4: SU KIEN DOT XUAT & HOC BU ====================

IF OBJECT_ID(N'dbo.EmergencyEvents', N'U') IS NULL
CREATE TABLE dbo.EmergencyEvents (
    Id              INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId  INT NOT NULL REFERENCES dbo.AcademicTerms(Id) ON DELETE CASCADE,
    Title           NVARCHAR(180) NOT NULL,
    Reason          NVARCHAR(400) NOT NULL DEFAULT N'',
    EventDate       DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    WeekNumber      INT NOT NULL DEFAULT 1,
    DayOfWeek       INT NOT NULL DEFAULT 2,
    StartPeriod     INT NOT NULL DEFAULT 1,
    EndPeriod       INT NOT NULL DEFAULT 4,
    Status          INT NOT NULL DEFAULT 1,
    CreatedByUserId INT NOT NULL DEFAULT 1,
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

IF OBJECT_ID(N'dbo.EmergencyEventClasses', N'U') IS NULL
CREATE TABLE dbo.EmergencyEventClasses (
    Id               INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    EmergencyEventId INT NOT NULL REFERENCES dbo.EmergencyEvents(Id) ON DELETE CASCADE,
    ClassGroupId     INT NOT NULL REFERENCES dbo.ClassGroups(Id)
);
GO

IF OBJECT_ID(N'dbo.MakeupProposals', N'U') IS NULL
CREATE TABLE dbo.MakeupProposals (
    Id                   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    EmergencyEventId     INT NOT NULL REFERENCES dbo.EmergencyEvents(Id) ON DELETE CASCADE,
    AffectedSlotId       INT NOT NULL REFERENCES dbo.ScheduleSlots(Id) ON DELETE NO ACTION,
    ProposedWeekNumber   INT NOT NULL DEFAULT 1,
    ProposedDayOfWeek    INT NOT NULL DEFAULT 2,
    ProposedSessionBlock INT NOT NULL DEFAULT 1,
    ProposedStartPeriod  INT NOT NULL DEFAULT 1,
    PeriodCount          INT NOT NULL DEFAULT 2,
    ProposedRoomId       INT NOT NULL REFERENCES dbo.Rooms(Id),
    IsSaturday           BIT NOT NULL DEFAULT 0,
    Score                INT NOT NULL DEFAULT 0,
    Status               INT NOT NULL DEFAULT 1,
    Notes                NVARCHAR(300) NOT NULL DEFAULT N''
);
GO

-- ==================== D5: LUU VET & THONG BAO ====================

IF OBJECT_ID(N'dbo.ScheduleAuditLogs', N'U') IS NULL
CREATE TABLE dbo.ScheduleAuditLogs (
    Id                INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    AcademicTermId    INT NULL,
    EntityType        NVARCHAR(80)  NOT NULL,
    EntityId          INT           NOT NULL,
    ActionType        NVARCHAR(80)  NOT NULL,
    OldValueJson      NVARCHAR(MAX) NOT NULL DEFAULT N'{}',
    NewValueJson      NVARCHAR(MAX) NOT NULL DEFAULT N'{}',
    Reason            NVARCHAR(400) NOT NULL DEFAULT N'',
    PerformedByUserId INT           NOT NULL DEFAULT 0,
    PerformedByName   NVARCHAR(150) NOT NULL DEFAULT N'',
    ApprovedByUserId  INT NULL,
    ApprovedByName    NVARCHAR(150) NULL,
    Timestamp         DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

IF OBJECT_ID(N'dbo.SystemNotifications', N'U') IS NULL
CREATE TABLE dbo.SystemNotifications (
    Id                 INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Title              NVARCHAR(180) NOT NULL,
    Message            NVARCHAR(500) NOT NULL,
    TargetRole         INT NULL,
    TargetUserId       INT NULL,
    TargetClassGroupId INT NULL,
    IsRead             BIT NOT NULL DEFAULT 0,
    CreatedAt          DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

-- ==================== D6: TAI KHOAN & PHAN QUYEN ====================

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
CREATE TABLE dbo.Users (
    Id           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Username     NVARCHAR(60)  NOT NULL UNIQUE,
    PasswordHash NVARCHAR(300) NOT NULL,
    FullName     NVARCHAR(150) NOT NULL,
    Email        NVARCHAR(150) NOT NULL DEFAULT N'',
    Phone        NVARCHAR(30)  NOT NULL DEFAULT N'',
    Role         INT           NOT NULL DEFAULT 4, -- 1:Admin (gộp Phòng ĐT), 3:GiaoVien, 4:SinhVien
    IsActive     BIT           NOT NULL DEFAULT 1,
    TeacherId    INT NULL REFERENCES dbo.Teachers(Id) ON DELETE SET NULL,
    ClassGroupId INT NULL REFERENCES dbo.ClassGroups(Id) ON DELETE SET NULL,
    CreatedAt    DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    LastLoginAt  DATETIME2 NULL
);
GO
