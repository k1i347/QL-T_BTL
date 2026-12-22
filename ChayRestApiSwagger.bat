@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

where dotnet >nul 2>&1
if errorlevel 1 (
  echo [LOI] Chua cai .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0
  pause & exit /b 1
)

sc query MSSQLSERVER 2>nul | find "RUNNING" >nul
if errorlevel 1 echo [CANH BAO] Dich vu SQL Server (MSSQLSERVER) chua chay. Neu dung ban khac, sua ConnectionStrings trong QLDaoTao.Api\appsettings.json.

set "API_URL=http://localhost:5204"
set "WEB_URL=http://localhost:5105"

echo Dang build ca Backend REST API + Frontend Web...
dotnet build QLDaoTao.Api.sln -c Release --nologo -v q
if errorlevel 1 ( echo [LOI] Build that bai. & pause & exit /b 1 )

echo Khoi chay QLDaoTao.Api tai %API_URL%/swagger ...
set "ASPNETCORE_URLS=%API_URL%"
set "ASPNETCORE_ENVIRONMENT=Development"
start "QLDaoTao.Api (Swagger :5204)" /D "%~dp0QLDaoTao.Api" cmd /k dotnet run -c Release --no-build --no-launch-profile

echo Cho API khoi dong va mo trinh duyet...
start "" /b cmd /c "timeout /t 6 >nul & start %API_URL%/swagger & timeout /t 2 >nul & start %WEB_URL%"

echo Khoi chay QLDaoTao.Web tai %WEB_URL% (Ctrl+C de dung Web)...
cd /d "%~dp0QLDaoTao.Web"
set "ASPNETCORE_URLS=%WEB_URL%"
set "ASPNETCORE_ENVIRONMENT=Development"
dotnet run -c Release --no-build --no-launch-profile
pause
