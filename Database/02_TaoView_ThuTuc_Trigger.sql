-- ============================================================================
-- 02_TaoView_ThuTuc_Trigger.sql
-- Views, Stored Procedures và Triggers giúp thao tác dữ liệu song song
-- giữa SSMS và giao diện Web Blazor một cách đồng bộ và an toàn.
-- ============================================================================
USE [QuanLyThoiKhoaBieu];
GO

-- ==================== 1. VIEWS TRA CỨU & THỐNG KÊ ====================

CREATE OR ALTER VIEW dbo.vw_ThoiKhoaBieuChiTiet
AS
SELECT
    pb.Id                AS MaPhienBan,
    pb.TenPhienBan       AS PhienBan,
    CASE pb.TrangThai
        WHEN 1 THEN N'Dự thảo'
        WHEN 2 THEN N'Chờ duyệt'
        WHEN 3 THEN N'Đã công bố'
        WHEN 4 THEN N'Từ chối'
        ELSE N'Lưu trữ'
    END                  AS TrangThaiPhienBan,
    nh.NienKhoa          AS NamHoc,
    bh.Id                AS MaBuoiHoc,
    bh.SoTuan            AS Tuan,
    bh.ThuTrongTuan      AS Thu,
    CASE bh.CaHoc
        WHEN 1 THEN N'S1'
        WHEN 2 THEN N'S2'
        WHEN 3 THEN N'C1'
        ELSE N'C2'
    END                  AS CaHoc,
    bh.TietBatDau        AS TietBatDau,
    bh.SoTiet            AS SoTiet,
    lop.MaLop            AS MaLop,
    lop.TenLop           AS TenLop,
    mon.VietTat          AS VietTatMon,
    mon.TenMonHoc        AS TenMonHoc,
    gv.MaGiaoVien        AS MaGiaoVien,
    gv.HoTen             AS TenGiaoVien,
    ph.MaPhong           AS MaPhong,
    ph.SucChua           AS SucChuaPhong,
    bh.LaLichThi         AS LaLichThi,
    bh.LaHocBu           AS LaHocBu,
    CASE bh.TrangThai
        WHEN 1 THEN N'Đang áp dụng'
        WHEN 2 THEN N'Hoãn do sự kiện'
        ELSE N'Học bù đã duyệt'
    END                  AS TrangThaiTiet,
    bh.GhiChu            AS GhiChu
FROM dbo.BuoiHoc bh
INNER JOIN dbo.PhienBanThoiKhoaBieu pb ON bh.PhienBanThoiKhoaBieuId = pb.Id
INNER JOIN dbo.NamHoc nh               ON pb.NamHocId = nh.Id
INNER JOIN dbo.LopHoc lop              ON bh.LopHocId = lop.Id
INNER JOIN dbo.MonHoc mon              ON bh.MonHocId = mon.Id
INNER JOIN dbo.GiaoVien gv             ON bh.GiaoVienId = gv.Id
INNER JOIN dbo.PhongHoc ph             ON bh.PhongHocId = ph.Id;
GO

CREATE OR ALTER VIEW dbo.vw_PhanCongDayDu
AS
SELECT
    pc.Id                 AS MaPhanCong,
    nh.NienKhoa           AS NamHoc,
    lop.MaLop             AS MaLop,
    lop.SiSo              AS SiSoLop,
    mon.VietTat           AS VietTatMon,
    mon.TenMonHoc         AS TenMonHoc,
    gv.MaGiaoVien         AS MaGiaoVien,
    gv.HoTen              AS TenGiaoVien,
    pc.TongSoTiet         AS TongTietNam,
    pc.SoTietMoiTuan      AS TietTrenTuan,
    pc.SoTietMoiCa        AS TietMoiCa,
    pc.SucChuaPhongYeuCau AS SucChuaPhongYeuCau,
    pc.DotHocUuTien       AS DotHoc
FROM dbo.PhanCongGiangDay pc
INNER JOIN dbo.NamHoc nh   ON pc.NamHocId = nh.Id
INNER JOIN dbo.LopHoc lop  ON pc.LopHocId = lop.Id
INNER JOIN dbo.MonHoc mon  ON pc.MonHocId = mon.Id
INNER JOIN dbo.GiaoVien gv ON pc.GiaoVienId = gv.Id
WHERE pc.DaLuuTru = 0;
GO

CREATE OR ALTER VIEW dbo.vw_ThongKeTaiGiangDay
AS
SELECT
    gv.MaGiaoVien AS MaGV,
    gv.HoTen AS HoTen,
    kd.TenKhoa AS KhoaDonVi,
    COUNT(DISTINCT CASE WHEN pb.TrangThai = 3 AND bh.LaLichThi = 0 AND bh.TrangThai <> 2 THEN bh.LopHocId END) AS SoLopPhuTrach,
    COUNT(CASE WHEN pb.TrangThai = 3 AND bh.LaLichThi = 0 AND bh.TrangThai <> 2 THEN 1 END) AS SoBuoiDayCaNam,
    ISNULL(SUM(CASE WHEN pb.TrangThai = 3 AND bh.LaLichThi = 0 AND bh.TrangThai <> 2 THEN bh.SoTiet ELSE 0 END), 0) AS TongTietDayCaNam
FROM dbo.GiaoVien gv
INNER JOIN dbo.KhoaDonVi kd ON gv.KhoaDonViId = kd.Id
LEFT JOIN dbo.BuoiHoc bh ON bh.GiaoVienId = gv.Id
LEFT JOIN dbo.PhienBanThoiKhoaBieu pb ON bh.PhienBanThoiKhoaBieuId = pb.Id
GROUP BY gv.MaGiaoVien, gv.HoTen, kd.TenKhoa;
GO

CREATE OR ALTER VIEW dbo.vw_ThongKeSuDungPhong
AS
SELECT
    ph.MaPhong AS MaPhong,
    ph.TenPhong AS TenPhong,
    ph.SucChua AS SucChua,
    ph.ToaNha AS ToaNha,
    COUNT(CASE WHEN pb.TrangThai = 3 AND bh.TrangThai <> 2 THEN 1 END) AS SoCaSuDung,
    ISNULL(SUM(CASE WHEN pb.TrangThai = 3 AND bh.TrangThai <> 2 THEN bh.SoTiet ELSE 0 END), 0) AS TongTietSuDung
FROM dbo.PhongHoc ph
LEFT JOIN dbo.BuoiHoc bh ON bh.PhongHocId = ph.Id
LEFT JOIN dbo.PhienBanThoiKhoaBieu pb ON bh.PhienBanThoiKhoaBieuId = pb.Id
GROUP BY ph.MaPhong, ph.TenPhong, ph.SucChua, ph.ToaNha;
GO

-- ==================== 2. TRIGGERS ĐỒNG BỘ SSMS <-> WEB ====================

-- Khi thêm Giáo viên trực tiếp trong SSMS, tự động tạo tài khoản đăng nhập riêng (mật khẩu mặc định: 123456)
CREATE OR ALTER TRIGGER dbo.trg_GiaoVien_SauKhiThem_TuTaoTaiKhoan
ON dbo.GiaoVien
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.TaiKhoan (TenDangNhap, MatKhauBam, HoTen, Email, SoDienThoai, VaiTro, DangHoatDong, GiaoVienId, LopHocId, NgayTao, BatBuocDoiMatKhau, MaBaoMatPhien, SoLanDangNhapSai)
    SELECT
        LOWER(LTRIM(RTRIM(moi.MaGiaoVien))),
        N'nuHuRdk5LTvVs18PYmuTOw==:qMtyh9ugUd75kvMjMmrIQB7/y6KeLE7Rt2kBNcZFyhY=', -- PBKDF2-SHA256 của '123456'
        moi.HoTen,
        moi.Email,
        moi.SoDienThoai,
        3, -- UserRole.GiaoVien
        1,
        moi.Id,
        NULL,
        SYSUTCDATETIME(),
        0,
        LOWER(REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N'')),
        0
    FROM inserted moi
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.TaiKhoan tk WHERE LOWER(tk.TenDangNhap) = LOWER(LTRIM(RTRIM(moi.MaGiaoVien)))
    );
END;
GO

-- Khi sửa trực tiếp BuoiHoc trong SSMS, tự động ghi vào nhật ký NhatKyLuuVet
CREATE OR ALTER TRIGGER dbo.trg_BuoiHoc_SauKhiSua_GhiNhatKy
ON dbo.BuoiHoc
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    -- Chỉ ghi nếu thay đổi tuần, thứ, tiết, phòng hoặc trạng thái và không phải từ trigger lồng nhau
    IF TRIGGER_NESTLEVEL() > 1 RETURN;

    INSERT INTO dbo.NhatKyLuuVet (
        NamHocId, LoaiDoiTuong, MaDoiTuong, LoaiHanhDong,
        GiaTriCuJson, GiaTriMoiJson, LyDo,
        NguoiThucHienId, TenNguoiThucHien, ThoiGian
    )
    SELECT
        pb.NamHocId,
        N'BuoiHoc',
        moi.Id,
        N'DirectSqlUpdate',
        CONCAT(N'{"Tuan":', cu.SoTuan, N',"Thu":', cu.ThuTrongTuan, N',"TietBatDau":', cu.TietBatDau, N',"PhongHocId":', cu.PhongHocId, N',"TrangThai":', cu.TrangThai, N'}'),
        CONCAT(N'{"Tuan":', moi.SoTuan, N',"Thu":', moi.ThuTrongTuan, N',"TietBatDau":', moi.TietBatDau, N',"PhongHocId":', moi.PhongHocId, N',"TrangThai":', moi.TrangThai, N'}'),
        N'Cập nhật trực tiếp dữ liệu từ SQL Server / SSMS',
        0,
        N'SSMS Direct SQL',
        SYSUTCDATETIME()
    FROM inserted moi
    INNER JOIN deleted cu ON moi.Id = cu.Id
    INNER JOIN dbo.PhienBanThoiKhoaBieu pb ON moi.PhienBanThoiKhoaBieuId = pb.Id
    WHERE cu.SoTuan <> moi.SoTuan
       OR cu.ThuTrongTuan <> moi.ThuTrongTuan
       OR cu.TietBatDau <> moi.TietBatDau
       OR cu.PhongHocId <> moi.PhongHocId
       OR cu.TrangThai <> moi.TrangThai;
END;
GO

-- ==================== 3. STORED PROCEDURES THAO TÁC NHANH ====================

CREATE OR ALTER PROCEDURE dbo.sp_ThemGiaoVienKemTaiKhoan
    @MaGiaoVien NVARCHAR(30),
    @HoTen NVARCHAR(150),
    @Email NVARCHAR(150) = N'',
    @SoDienThoai NVARCHAR(30) = N'',
    @ChuyenMon NVARCHAR(150) = N'',
    @MaKhoa NVARCHAR(20) = N'NV7'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @KhoaDonViId INT = (SELECT TOP 1 Id FROM dbo.KhoaDonVi WHERE MaKhoa = @MaKhoa);
    IF @KhoaDonViId IS NULL SET @KhoaDonViId = (SELECT TOP 1 Id FROM dbo.KhoaDonVi ORDER BY Id);

    INSERT INTO dbo.GiaoVien (MaGiaoVien, HoTen, Email, SoDienThoai, ChuyenMon, KhoaDonViId)
    VALUES (UPPER(@MaGiaoVien), @HoTen, @Email, @SoDienThoai, @ChuyenMon, @KhoaDonViId);

    SELECT gv.*, tk.TenDangNhap
    FROM dbo.GiaoVien gv
    LEFT JOIN dbo.TaiKhoan tk ON tk.GiaoVienId = gv.Id
    WHERE gv.MaGiaoVien = UPPER(@MaGiaoVien);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ThemLopHoc
    @MaLop NVARCHAR(30),
    @TenLop NVARCHAR(150),
    @SiSo INT = 45,
    @NamNhapHoc INT = 2026,
    @MaKhoa NVARCHAR(20) = N'NV7'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @KhoaDonViId INT = (SELECT TOP 1 Id FROM dbo.KhoaDonVi WHERE MaKhoa = @MaKhoa);
    IF @KhoaDonViId IS NULL SET @KhoaDonViId = (SELECT TOP 1 Id FROM dbo.KhoaDonVi ORDER BY Id);

    INSERT INTO dbo.LopHoc (MaLop, TenLop, SiSo, NamNhapHoc, KhoaDonViId)
    VALUES (UPPER(@MaLop), @TenLop, @SiSo, @NamNhapHoc, @KhoaDonViId);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ThemPhongHoc
    @MaPhong NVARCHAR(30),
    @TenPhong NVARCHAR(120),
    @SucChua INT = 55,
    @LoaiPhong INT = 1,
    @ToaNha NVARCHAR(100) = N'Nhà H2'
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.PhongHoc (MaPhong, TenPhong, SucChua, LoaiPhong, ToaNha, DangHoatDong)
    VALUES (UPPER(@MaPhong), @TenPhong, @SucChua, @LoaiPhong, @ToaNha, 1);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_TraCuuLichLop
    @MaLop NVARCHAR(30)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Tuan, Thu, CaHoc, TietBatDau, SoTiet, VietTatMon, TenMonHoc, TenGiaoVien, MaPhong, LaLichThi, LaHocBu, TrangThaiTiet, GhiChu
    FROM dbo.vw_ThoiKhoaBieuChiTiet
    WHERE TrangThaiPhienBan = N'Đã công bố' AND MaLop = @MaLop
    ORDER BY Tuan, Thu, TietBatDau;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_TraCuuLichGiaoVien
    @MaGiaoVien NVARCHAR(30)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Tuan, Thu, CaHoc, TietBatDau, SoTiet, MaLop, VietTatMon, TenMonHoc, MaPhong, LaLichThi, LaHocBu, TrangThaiTiet, GhiChu
    FROM dbo.vw_ThoiKhoaBieuChiTiet
    WHERE TrangThaiPhienBan = N'Đã công bố' AND MaGiaoVien = @MaGiaoVien
    ORDER BY Tuan, Thu, TietBatDau;
END;
GO
