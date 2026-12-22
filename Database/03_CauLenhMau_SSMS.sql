-- ============================================================================
-- 03_CauLenhMau_SSMS.sql
-- Các câu lệnh mẫu để bạn thao tác trực tiếp dữ liệu trong SSMS.
-- Mọi thay đổi từ SSMS đều được Web App đọc thấy ngay lập tức!
-- ============================================================================
USE [QuanLyThoiKhoaBieu];
GO

-- 1. Xem danh sách lớp, giáo viên, phòng học hiện có
SELECT * FROM dbo.LopHoc;
SELECT * FROM dbo.GiaoVien;
SELECT * FROM dbo.PhongHoc;
GO

-- 2. Thêm 1 Giáo viên mới trực tiếp từ SSMS -> Trigger sẽ tự động tạo tài khoản gv98 (pass: 123456)
EXEC dbo.sp_ThemGiaoVienKemTaiKhoan
    @MaGiaoVien = N'GV98',
    @HoTen = N'TS. Nguyễn Minh Thành',
    @Email = N'gv98@hvannd.edu.vn',
    @SoDienThoai = N'0901000098',
    @ChuyenMon = N'An toàn hệ điều hành',
    @MaKhoa = N'NV7';
GO

-- Kiểm tra tài khoản vừa được tự động tạo
SELECT TenDangNhap, HoTen, VaiTro, GiaoVienId, DangHoatDong FROM dbo.TaiKhoan WHERE TenDangNhap = N'gv98';
GO

-- 3. Thêm 1 Phòng học mới bằng Procedure hoặc INSERT trực tiếp
EXEC dbo.sp_ThemPhongHoc @MaPhong = N'GĐ305', @TenPhong = N'Giảng đường 305', @SucChua = 60, @LoaiPhong = 1, @ToaNha = N'Nhà H3';
GO

-- 4. Tra cứu Thời khóa biểu 52 tuần của lớp D56.B8.ANM và của Giáo viên GV01
EXEC dbo.sp_TraCuuLichLop @MaLop = N'D56.B8.ANM';
EXEC dbo.sp_TraCuuLichGiaoVien @MaGiaoVien = N'GV01';
GO

-- 5. Xem thống kê tải giảng dạy và tần suất phòng học
SELECT * FROM dbo.vw_ThongKeTaiGiangDay ORDER BY TongTietDayCaNam DESC;
SELECT * FROM dbo.vw_ThongKeSuDungPhong ORDER BY TongTietSuDung DESC;
GO

-- 6. Kiểm tra tính toàn vẹn không trùng lịch trên CSDL
SELECT MaPhienBan, Tuan, Thu, TietBatDau, MaPhong, COUNT(*) AS SoLopTrungPhong
FROM dbo.vw_ThoiKhoaBieuChiTiet
WHERE TrangThaiPhienBan = N'Đã công bố' AND TrangThaiTiet <> N'Hoãn do sự kiện'
GROUP BY MaPhienBan, Tuan, Thu, TietBatDau, MaPhong
HAVING COUNT(*) > 1;
GO

-- 7. Xem nhật ký lưu vết thay đổi (bao gồm cả sửa từ Web lẫn sửa từ SSMS)
SELECT TOP 50 ThoiGian, LoaiHanhDong, LyDo, TenNguoiThucHien, TenNguoiDuyet, GiaTriCuJson, GiaTriMoiJson
FROM dbo.NhatKyLuuVet
ORDER BY ThoiGian DESC;
GO
