@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0BaiTapLon"

where dotnet >nul 2>&1
if errorlevel 1 (
  echo [LOI] Chua cai .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0
  pause & exit /b 1
)

sc query MSSQLSERVER 2>nul | find "RUNNING" >nul
if errorlevel 1 echo [CANH BAO] Dich vu SQL Server (MSSQLSERVER) chua chay. Neu dung ban khac, sua ConnectionStrings trong appsettings.json.

set "URL=http://localhost:5104"
set "ASPNETCORE_URLS=%URL%"
set "ASPNETCORE_ENVIRONMENT=Development"

echo Dang build...
dotnet build -c Release --nologo -v q
if errorlevel 1 ( echo [LOI] Build that bai. & pause & exit /b 1 )

echo Chay tai %URL% (Ctrl+C de dung). Tai khoan: admin / 123456
start "" /b cmd /c "timeout /t 8 >nul & start %URL%"
dotnet run -c Release --no-build --no-launch-profile
pause
