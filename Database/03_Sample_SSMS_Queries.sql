-- ============================================================================
-- 03_Sample_SSMS_Queries.sql
-- Cac cau lenh mau de ban thao tac truc tiep du lieu trong SSMS.
-- Moi thay doi tu SSMS deu duoc Web App doc thay ngay lap tuc!
-- ============================================================================
USE [QuanLyThoiKhoaBieu];
GO

-- 1. Xem danh sach lop, giao vien, phong hoc hien co
SELECT * FROM dbo.ClassGroups;
SELECT * FROM dbo.Teachers;
SELECT * FROM dbo.Rooms;
GO

-- 2. Them 1 Giao vien moi truc tiep tu SSMS -> Trigger se tu dong tao tai khoan gv28 (pass: 123456)
EXEC dbo.sp_ThemGiaoVienKemTaiKhoan
    @Code = N'GV28',
    @FullName = N'TS. Nguyễn Minh Thành',
    @Email = N'gv28@hvannd.edu.vn',
    @Phone = N'0901000028',
    @Specialization = N'An toàn hệ điều hành',
    @DepartmentCode = N'NV7';
GO

-- Kiem tra tai khoan vua duoc tu dong tao
SELECT Username, FullName, Role, TeacherId, IsActive FROM dbo.Users WHERE Username = N'gv28';
GO

-- 3. Them 1 Phong hoc moi bang Procedure hoac INSERT truc tiep
EXEC dbo.sp_ThemPhongHoc @Code = N'GĐ305', @Name = N'Giảng đường 305', @Capacity = 60, @RoomType = 1, @Building = N'Nhà H3';
GO

-- 4. Tra cuu Thoi khoa bieu 52 tuan cua lop D56.B8.ANM va cua Giao vien GV01
EXEC dbo.sp_TraCuuLichLop @ClassCode = N'D56.B8.ANM';
EXEC dbo.sp_TraCuuLichGiaoVien @TeacherCode = N'GV01';
GO

-- 5. Xem thong ke tai giang day va tan suat phong hoc
SELECT * FROM dbo.vw_ThongKeTaiGiangDay ORDER BY TongTietDayCaNam DESC;
SELECT * FROM dbo.vw_ThongKeSuDungPhong ORDER BY TongTietSuDung DESC;
GO

-- 6. Kiem tra tinh toan ven khong trung lich tren CSDL
SELECT VersionId, Tuan, Thu, TietBatDau, MaPhong, COUNT(*) AS SoLopTrungPhong
FROM dbo.vw_ThoiKhoaBieuChiTiet
WHERE TrangThaiPhienBan = N'Đã công bố' AND TrangThaiTiet <> N'Hoãn do sự kiện'
GROUP BY VersionId, Tuan, Thu, TietBatDau, MaPhong
HAVING COUNT(*) > 1;
GO

-- 7. Xem nhat ky luu vet thay doi (bao gom ca sua tu Web lan sua tu SSMS)
SELECT TOP 50 Timestamp, ActionType, Reason, PerformedByName, ApprovedByName, OldValueJson, NewValueJson
FROM dbo.ScheduleAuditLogs
ORDER BY Timestamp DESC;
GO
