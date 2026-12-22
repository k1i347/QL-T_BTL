@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

set "SCRIPT=%~dp0Tools\HoTroMSSMSQL.ps1"
if not exist "%SCRIPT%" (
    echo [LOI] Khong tim thay file "%SCRIPT%".
    pause
    exit /b 1
)

:: Tu dong xin quyen Administrator (UAC) de co the Bat/Tat dich vu SQL Server (MSSQLSERVER)
net session >nul 2>&1
if errorlevel 1 (
    echo Dang yeu cau quyen Administrator de quan ly dich vu SQL Server ^(MSSQLSERVER^)...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
    exit /b 0
)

where pwsh >nul 2>&1
if not errorlevel 1 (
    pwsh -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" %*
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" %*
)

if errorlevel 1 (
    echo.
    echo [THONG BAO] Chuong trinh ket thuc voi ma loi %errorlevel%.
    pause
)
endlocal
