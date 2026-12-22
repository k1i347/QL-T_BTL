param(
    [string]$Action = "",
    [string]$Server = "",
    [switch]$NoAutoStart
)

$ErrorActionPreference = "Continue"
[Console]::InputEncoding  = [System.Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding           = [System.Text.UTF8Encoding]::new($false)

# ============================================================================
# CONG CU HO TRO CHAY MSSQL SERVER (MSSQLSERVER) & SSMS - DU AN QL-T_BTL (API)
# ============================================================================

$ProjectRoot     = Split-Path -Parent $PSScriptRoot
$DatabaseDir     = Join-Path $ProjectRoot "Database"
$BackupDir       = Join-Path $DatabaseDir "Backups"
$AppSettingsPath = Join-Path $ProjectRoot "QLDaoTao.Api\appsettings.json"
$DefaultDbName   = "QuanLyThoiKhoaBieu"

function Test-IsAdmin {
    try {
        $id = [Security.Principal.WindowsIdentity]::GetCurrent()
        $p  = New-Object Security.Principal.WindowsPrincipal($id)
        return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch {
        return $false
    }
}

function Write-Header {
    param([string]$Title)
    try { Clear-Host } catch {}
    Write-Host "======================================================================" -ForegroundColor Cyan
    Write-Host "   CONG CU HO TRO CHAY MSSQL SERVER & SSMS - DU AN QL-T_BTL (API)" -ForegroundColor Yellow
    Write-Host "======================================================================" -ForegroundColor Cyan
    if ($Title) {
        Write-Host " $Title" -ForegroundColor White
        Write-Host "----------------------------------------------------------------------" -ForegroundColor DarkGray
    }
}

function Write-Ok([string]$Msg)   { Write-Host " [OK]   $Msg" -ForegroundColor Green }
function Write-Warn([string]$Msg) { Write-Host " [CANH BAO] $Msg" -ForegroundColor Yellow }
function Write-Err([string]$Msg)  { Write-Host " [LOI]  $Msg" -ForegroundColor Red }
function Write-Info([string]$Msg) { Write-Host " [INFO] $Msg" -ForegroundColor Cyan }

function Pause-Key {
    Write-Host ""
    Read-Host "Nhan Enter de quay lai menu" | Out-Null
}

function Get-AppSettingsDbInfo {
    $result = [PSCustomObject]@{
        Server           = "localhost"
        Database         = $DefaultDbName
        ConnectionString = ""
    }
    if (-not (Test-Path $AppSettingsPath)) {
        return $result
    }
    try {
        $json = Get-Content -Path $AppSettingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $conn = $json.ConnectionStrings.DefaultConnection
        if ($conn) {
            $result.ConnectionString = $conn
            if ($conn -match "(?i)(?:Server|Data Source)\s*=\s*([^;]+)") {
                $result.Server = $Matches[1].Trim()
            }
            if ($conn -match "(?i)(?:Database|Initial Catalog)\s*=\s*([^;]+)") {
                $result.Database = $Matches[1].Trim()
            }
        }
    } catch {
        Write-Warn "Khong doc duoc QLDaoTao.Api\appsettings.json: $($_.Exception.Message)"
    }
    return $result
}

function Get-SqlServiceName {
    param([string]$ServerName)
    if ($ServerName -like "*localdb*") { return $null }
    if ($ServerName -match "\\([^\\]+)$") {
        $inst = $Matches[1].Trim()
        if ($inst -and $inst -notlike "MSSQLLocalDB*") {
            return "MSSQL`$$inst"
        }
    }
    return "MSSQLSERVER"
}

function Get-SqlServiceStatusText {
    param([string]$ServerName)
    if ($ServerName -like "*localdb*") {
        return "LocalDB"
    }
    $svcName = Get-SqlServiceName -ServerName $ServerName
    try {
        $svc = Get-Service -Name $svcName -ErrorAction Stop
        $startType = try { (Get-CimInstance Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue).StartMode } catch { "" }
        if ($startType) {
            return "$svcName : $($svc.Status) ($startType)"
        }
        return "$svcName : $($svc.Status)"
    } catch {
        return "$svcName : Khong doc duoc trang thai"
    }
}

function Find-SqlCmdPath {
    $cmd = Get-Command sqlcmd -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        "C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE",
        "C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\170\Tools\Binn\SQLCMD.EXE",
        "C:\Program Files\Microsoft SQL Server\160\Tools\Binn\SQLCMD.EXE",
        "C:\Program Files\Microsoft SQL Server\150\Tools\Binn\SQLCMD.EXE",
        "C:\Program Files\Microsoft SQL Server\110\Tools\Binn\SQLCMD.EXE"
    )
    foreach ($p in $candidates) {
        if (Test-Path $p) { return $p }
    }
    return $null
}

function Find-SqlLocalDbPath {
    $cmd = Get-Command sqllocaldb -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        "C:\Program Files\Microsoft SQL Server\170\Tools\Binn\SqlLocalDB.exe",
        "C:\Program Files\Microsoft SQL Server\160\Tools\Binn\SqlLocalDB.exe",
        "C:\Program Files\Microsoft SQL Server\150\Tools\Binn\SqlLocalDB.exe",
        "C:\Program Files\Microsoft SQL Server\140\Tools\Binn\SqlLocalDB.exe"
    )
    foreach ($p in $candidates) {
        if (Test-Path $p) { return $p }
    }
    return $null
}

function Find-SsmsPath {
    $regPaths = @(
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Ssms.exe",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\Ssms.exe"
    )
    foreach ($rp in $regPaths) {
        try {
            $val = (Get-ItemProperty -Path $rp -ErrorAction SilentlyContinue).'(default)'
            if ($val) {
                $clean = $val.Trim('"')
                if (Test-Path $clean) { return $clean }
            }
        } catch {}
    }

    $roots = @(
        "C:\Program Files\Microsoft SQL Server Management Studio*",
        "C:\Program Files (x86)\Microsoft SQL Server Management Studio*"
    )
    $found = Get-ChildItem -Path $roots -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        ForEach-Object {
            Get-ChildItem -Path $_.FullName -Recurse -Filter "SSMS.exe" -ErrorAction SilentlyContinue
        } | Select-Object -First 1

    if ($found) { return $found.FullName }
    return $null
}

function Test-SqlConnection {
    param(
        [string]$ServerName,
        [int]$TimeoutSec = 3
    )
    $sqlcmd = Find-SqlCmdPath
    if (-not $sqlcmd) { return $false }

    $null = & $sqlcmd -S $ServerName -E -C -l $TimeoutSec -h -1 -W -Q "SET NOCOUNT ON; SELECT 1" 2>&1
    return ($LASTEXITCODE -eq 0)
}

function Invoke-SqlQuery {
    param(
        [string]$ServerName,
        [string]$DatabaseName = "master",
        [string]$Query
    )
    $sqlcmd = Find-SqlCmdPath
    if (-not $sqlcmd) {
        return [PSCustomObject]@{ ExitCode = 1; Output = "Khong tim thay sqlcmd.exe." }
    }
    $argsList = @("-S", $ServerName, "-d", $DatabaseName, "-E", "-C", "-b", "-W", "-s", "|", "-Q", $Query)
    $output = & $sqlcmd @argsList 2>&1
    return [PSCustomObject]@{
        ExitCode = $LASTEXITCODE
        Output   = ($output | Out-String).Trim()
    }
}

function Invoke-SqlFile {
    param(
        [string]$ServerName,
        [string]$DatabaseName,
        [string]$FilePath
    )
    $sqlcmd = Find-SqlCmdPath
    if (-not $sqlcmd) {
        return [PSCustomObject]@{ ExitCode = 1; Output = "Khong tim thay sqlcmd.exe." }
    }
    $argsList = @("-S", $ServerName, "-E", "-C", "-b", "-f", "65001", "-i", $FilePath)
    if ($DatabaseName) {
        $argsList = @("-S", $ServerName, "-d", $DatabaseName, "-E", "-C", "-b", "-f", "65001", "-i", $FilePath)
    }
    $output = & $sqlcmd @argsList 2>&1
    return [PSCustomObject]@{
        ExitCode = $LASTEXITCODE
        Output   = ($output | Out-String).Trim()
    }
}

function Start-SqlServerService {
    param(
        [string]$CurrentServer,
        [switch]$QuietHeader
    )
    if (-not $QuietHeader) {
        Write-Header "KHOI DONG DICH VU SQL SERVER (MSSQLSERVER)"
    }

    if ($CurrentServer -like "*localdb*") {
        $ldb = Find-SqlLocalDbPath
        if (-not $ldb) {
            Write-Err "Khong tim thay SqlLocalDB.exe tren may."
            return $false
        }
        Write-Info "Dang khoi dong (localdb)\MSSQLLocalDB..."
        & $ldb start MSSQLLocalDB
        if ($LASTEXITCODE -eq 0) {
            Write-Ok "Da khoi dong (localdb)\MSSQLLocalDB."
            return $true
        }
        Write-Err "Khoi dong LocalDB that bai."
        return $false
    }

    $svcName = Get-SqlServiceName -ServerName $CurrentServer
    try {
        $svc = Get-Service -Name $svcName -ErrorAction Stop
    } catch {
        Write-Err "Khong tim thay dich vu [$svcName] hoac khong co quyen truy cap Service Control Manager."
        Write-Info "Hay chay ChayMSSMSQL.bat bang quyen Administrator (Run as administrator)."
        return $false
    }

    if ($svc.Status -eq "Running") {
        Write-Ok "Dich vu SQL Server ($svcName) dang chay."
        return $true
    }

    # Neu dich vu bi Disabled thi chuyen ve Manual truoc khi start
    try {
        $wmi = Get-CimInstance Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue
        if ($wmi -and $wmi.StartMode -eq "Disabled") {
            Write-Warn "Dich vu [$svcName] dang bi Disabled -> tu dong chuyen sang Manual..."
            Set-Service -Name $svcName -StartupType Manual -ErrorAction Stop
        }
    } catch {}

    Write-Info "Dang khoi dong dich vu [$svcName]..."
    try {
        Start-Service -Name $svcName -ErrorAction Stop
        $svc.WaitForStatus("Running", [TimeSpan]::FromSeconds(30))
        Write-Ok "Da khoi dong thanh cong SQL Server ($svcName)!"
        return $true
    } catch {
        Write-Warn "Thu khoi dong bang 'net start $svcName'..."
        $out = & net.exe start $svcName 2>&1
        if ($LASTEXITCODE -eq 0) {
            Write-Ok "Da khoi dong thanh cong SQL Server ($svcName)!"
            return $true
        }
        Write-Err "Khong the khoi dong [$svcName]:"
        Write-Host ($out | Out-String).Trim() -ForegroundColor Red
        return $false
    }
}

function Stop-SqlServerService {
    param([string]$CurrentServer)
    Write-Header "DUNG DICH VU SQL SERVER (MSSQLSERVER)"

    if ($CurrentServer -like "*localdb*") {
        $ldb = Find-SqlLocalDbPath
        if ($ldb) {
            & $ldb stop MSSQLLocalDB
            Write-Ok "Da dung (localdb)\MSSQLLocalDB."
        }
        return
    }

    $svcName = Get-SqlServiceName -ServerName $CurrentServer
    try {
        $svc = Get-Service -Name $svcName -ErrorAction Stop
        if ($svc.Status -eq "Stopped") {
            Write-Ok "Dich vu [$svcName] da dung san."
            return
        }
        Write-Info "Dang dung dich vu [$svcName]..."
        Stop-Service -Name $svcName -Force -ErrorAction Stop
        $svc.WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
        Write-Ok "Da dung dich vu SQL Server ($svcName)."
    } catch {
        Write-Err "Khong the dung [$svcName]: $($_.Exception.Message)"
    }
}

function Restart-SqlServerService {
    param([string]$CurrentServer)
    Write-Header "KHOI DONG LAI DICH VU SQL SERVER (MSSQLSERVER)"

    if ($CurrentServer -like "*localdb*") {
        $ldb = Find-SqlLocalDbPath
        if ($ldb) {
            & $ldb stop MSSQLLocalDB
            & $ldb start MSSQLLocalDB
            Write-Ok "Da khoi dong lai LocalDB."
        }
        return
    }

    $svcName = Get-SqlServiceName -ServerName $CurrentServer
    try {
        Write-Info "Dang khoi dong lai dich vu [$svcName]..."
        Restart-Service -Name $svcName -Force -ErrorAction Stop
        $svc = Get-Service -Name $svcName
        $svc.WaitForStatus("Running", [TimeSpan]::FromSeconds(30))
        Write-Ok "Da khoi dong lai thanh cong SQL Server ($svcName)!"
    } catch {
        Write-Err "Khoi dong lai that bai: $($_.Exception.Message)"
    }
}

function Toggle-SqlStartupType {
    param([string]$CurrentServer)
    Write-Header "CAU HINH TU KHOI DONG CUNG WINDOWS (AUTOMATIC / MANUAL)"

    $svcName = Get-SqlServiceName -ServerName $CurrentServer
    if (-not $svcName) {
        Write-Warn "Che do nay chi ap dung cho Windows Service (MSSQLSERVER / SQLEXPRESS), khong ap dung cho LocalDB."
        return
    }

    $curMode = try { (Get-CimInstance Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue).StartMode } catch { "Unknown" }
    Write-Info "Che do khoi dong hien tai cua [$svcName]: $curMode"
    Write-Host ""
    Write-Host " [1] Automatic (Tu dong chay SQL Server moi khi bat may - khuyen dung)"
    Write-Host " [2] Manual    (Chi chay thu cong khi can - tiet kiem RAM)"
    Write-Host " [0] Quay lai"
    Write-Host ""

    $c = Read-Host "Chon che do"
    try {
        switch ($c) {
            "1" {
                Set-Service -Name $svcName -StartupType Automatic -ErrorAction Stop
                Write-Ok "Da chuyen [$svcName] sang Automatic (tu chay khi khoi dong Windows)."
            }
            "2" {
                Set-Service -Name $svcName -StartupType Manual -ErrorAction Stop
                Write-Ok "Da chuyen [$svcName] sang Manual."
            }
        }
    } catch {
        Write-Err "Khong the thay doi che do khoi dong: $($_.Exception.Message)"
    }
}

function Show-Status {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "KIEM TRA TRANG THAI SQL SERVER, SSMS & CSDL"

    $sqlcmd = Find-SqlCmdPath
    $ssms   = Find-SsmsPath
    $ldb    = Find-SqlLocalDbPath

    Write-Info ("Quyen Admin: " + $(if (Test-IsAdmin) { "CO (Administrator)" } else { "KHONG (Nen chay Run as Administrator)" }))
    if ($sqlcmd) { Write-Ok "sqlcmd.exe: $sqlcmd" } else { Write-Err "Khong tim thay sqlcmd.exe" }
    if ($ssms)   { Write-Ok "SSMS.exe  : $ssms" }   else { Write-Warn "Khong tim thay SSMS.exe" }
    if ($ldb)    { Write-Ok "LocalDB   : $ldb" }    else { Write-Warn "Khong tim thay SqlLocalDB.exe" }

    Write-Host ""
    Write-Info "Dich vu Windows SQL Server:"
    try {
        $svcs = Get-Service | Where-Object { $_.Name -like "MSSQL*" -or $_.Name -like "SQLBrowser" -or $_.Name -like "SQLSERVERAGENT" }
        if ($svcs) {
            foreach ($s in $svcs) {
                $color = if ($s.Status -eq "Running") { "Green" } else { "Yellow" }
                Write-Host ("   - {0,-22} | {1,-10} | {2}" -f $s.Name, $s.Status, $s.DisplayName) -ForegroundColor $color
            }
        } else {
            Write-Warn "Khong tim thay dich vu MSSQL* nao."
        }
    } catch {
        Write-Warn "Khong doc duoc danh sach dich vu Windows."
    }

    Write-Host ""
    Write-Info "Kiem tra ket noi toi Server dang chon: $CurrentServer"
    if (Test-SqlConnection -ServerName $CurrentServer -TimeoutSec 4) {
        Write-Ok "Ket noi thanh cong toi [$CurrentServer]!"

        $qInfo = @"
SET NOCOUNT ON;
SELECT 'VERSION', LEFT(@@VERSION, CHARINDEX(CHAR(10), @@VERSION + CHAR(10)) - 1);
SELECT 'DB_EXISTS', CASE WHEN DB_ID(N'$DatabaseName') IS NOT NULL THEN 'YES' ELSE 'NO' END;
"@
        $res = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName "master" -Query $qInfo
        if ($res.ExitCode -eq 0) {
            Write-Host $res.Output -ForegroundColor Gray
        }

        if ($res.Output -match "DB_EXISTS\|YES") {
            $qStats = @"
SET NOCOUNT ON;
SELECT 'Bang (Tables)', COUNT(*) FROM sys.tables;
SELECT 'Views', COUNT(*) FROM sys.views;
SELECT 'Stored Procedures', COUNT(*) FROM sys.procedures;
SELECT 'Triggers', COUNT(*) FROM sys.triggers;
"@
            $stats = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName $DatabaseName -Query $qStats
            if ($stats.ExitCode -eq 0) {
                Write-Host ""
                Write-Ok "Thong ke doi tuong trong CSDL [$DatabaseName]:"
                foreach ($line in ($stats.Output -split "`r?`n")) {
                    if ($line -match "^(.+?)\|(\d+)$") {
                        Write-Host ("   - {0,-20}: {1}" -f $Matches[1].Trim(), $Matches[2].Trim()) -ForegroundColor White
                    }
                }
            }
        } else {
            Write-Warn "CSDL [$DatabaseName] CHUA ton tai tren [$CurrentServer]. Chon muc [7] de khoi tao."
        }
    } else {
        Write-Err "Khong ket noi duoc toi [$CurrentServer]. Hay chon muc [1] de khoi dong SQL Server."
    }
}

function Launch-Ssms {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "MO SQL SERVER MANAGEMENT STUDIO (SSMS)"

    # Tu dam bao SQL Server da chay truoc khi mo SSMS
    if (-not (Test-SqlConnection -ServerName $CurrentServer -TimeoutSec 2)) {
        Write-Warn "SQL Server chua chay. Dang tu dong khoi dong truoc khi mo SSMS..."
        $null = Start-SqlServerService -CurrentServer $CurrentServer -QuietHeader
    }

    $ssms = Find-SsmsPath
    if (-not $ssms) {
        Write-Err "Khong tim thay SSMS.exe tren may tinh."
        return
    }

    Write-Ok "Tim thay SSMS: $ssms"
    Write-Info "Server  : $CurrentServer"
    Write-Info "Database: $DatabaseName"
    Write-Host ""
    Write-Host " Ban co muon mo kem file truy van mau (Database\03_CauLenhMau_SSMS.sql) khong?" -ForegroundColor White
    $openSample = Read-Host " Nhap Y (hoac Enter) de mo kem, N de chi mo SSMS [Y/n]"

    $argList = @("-S", $CurrentServer, "-E")
    if (Test-SqlConnection -ServerName $CurrentServer -TimeoutSec 2) {
        $checkDb = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName "master" -Query "SET NOCOUNT ON; SELECT CASE WHEN DB_ID(N'$DatabaseName') IS NOT NULL THEN 1 ELSE 0 END"
        if ($checkDb.ExitCode -eq 0 -and $checkDb.Output -match "1") {
            $argList += @("-d", $DatabaseName)
        }
    }

    $sampleSql = Join-Path $DatabaseDir "03_CauLenhMau_SSMS.sql"
    if (($openSample -eq "" -or $openSample -match "^[Yy]") -and (Test-Path $sampleSql)) {
        $argList += $sampleSql
        Write-Info "Se mo kem file: $sampleSql"
    }

    Write-Info "Dang khoi chay SSMS..."
    Start-Process -FilePath $ssms -ArgumentList $argList
    Write-Ok "Da gui lenh mo SSMS!"
}

function Run-AllInitScripts {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "CHAY TOAN BO SCRIPT KHOI TAO & NANG CAP CSDL"

    if (-not (Test-SqlConnection -ServerName $CurrentServer -TimeoutSec 3)) {
        Write-Warn "SQL Server chua chay -> tu dong khoi dong..."
        if (-not (Start-SqlServerService -CurrentServer $CurrentServer -QuietHeader)) { return }
    }

    $steps = @(
        @{ File = "01_TaoBangCoSoDuLieu.sql";     Db = "master";      Desc = "Tao CSDL va 20 bang co so du lieu" },
        @{ File = "02_TaoView_ThuTuc_Trigger.sql"; Db = $DatabaseName; Desc = "Tao 4 Views, 5 Stored Procedures va 2 Triggers" },
        @{ File = "04_DieuChinhLich.sql";          Db = $DatabaseName; Desc = "Nang cap bang dieu chinh lich & lich su" },
        @{ File = "05_NangCapNghiepVuQLXL.sql";    Db = $DatabaseName; Desc = "Nang cap nghiep vu QLXL" }
    )

    foreach ($st in $steps) {
        $path = Join-Path $DatabaseDir $st.File
        if (-not (Test-Path $path)) {
            Write-Warn "Bo qua (khong tim thay): $($st.File)"
            continue
        }
        Write-Info "Dang chay [$($st.File)] - $($st.Desc)..."
        $res = Invoke-SqlFile -ServerName $CurrentServer -DatabaseName $st.Db -FilePath $path
        if ($res.ExitCode -eq 0) {
            Write-Ok "Hoan tat $($st.File)"
        } else {
            Write-Err "Loi khi chay $($st.File):"
            Write-Host $res.Output -ForegroundColor Red
            return
        }
    }
    Write-Ok "Da chay thanh cong toan bo script khoi tao & nang cap CSDL!"
}

function Run-SingleSqlScript {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "CHAY RIENG 1 FILE .SQL TRONG THU MUC DATABASE"

    $sqlFiles = Get-ChildItem -Path $DatabaseDir -Filter "*.sql" | Sort-Object Name
    if (-not $sqlFiles) {
        Write-Warn "Khong tim thay file .sql nao trong $DatabaseDir"
        return
    }

    for ($i = 0; $i -lt $sqlFiles.Count; $i++) {
        Write-Host (" [{0}] {1}" -f ($i + 1), $sqlFiles[$i].Name) -ForegroundColor White
    }
    Write-Host " [0] Quay lai" -ForegroundColor DarkGray
    Write-Host ""

    $pick = Read-Host "Chon so thu tu file can chay"
    if ($pick -eq "0" -or -not ($pick -match "^\d+$")) { return }
    $idx = [int]$pick - 1
    if ($idx -lt 0 -or $idx -ge $sqlFiles.Count) {
        Write-Err "Lua chon khong hop le."
        return
    }

    $chosen = $sqlFiles[$idx]
    $targetDb = if ($chosen.Name -like "01_*") { "master" } else { $DatabaseName }

    Write-Info "Dang chay $($chosen.Name) tren [$CurrentServer] (DB: $targetDb)..."
    $res = Invoke-SqlFile -ServerName $CurrentServer -DatabaseName $targetDb -FilePath $chosen.FullName
    if ($res.ExitCode -eq 0) {
        Write-Ok "Chay thanh cong $($chosen.Name)."
        if ($res.Output) { Write-Host $res.Output -ForegroundColor Gray }
    } else {
        Write-Err "Chay that bai:"
        Write-Host $res.Output -ForegroundColor Red
    }
}

function Backup-Database {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "SAO LUU (BACKUP) CSDL RA FILE .BAK"

    if (-not (Test-SqlConnection -ServerName $CurrentServer -TimeoutSec 3)) {
        Write-Err "Khong ket noi duoc toi [$CurrentServer]."
        return
    }

    if (-not (Test-Path $BackupDir)) {
        New-Item -ItemType Directory -Path $BackupDir -Force | Out-Null
    }

    $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
    $bakFile = Join-Path $BackupDir "${DatabaseName}_backup_${stamp}.bak"
    $bakSqlPath = $bakFile.Replace("'", "''")

    Write-Info "Dang sao luu [$DatabaseName] ra: $bakFile"
    $query = "BACKUP DATABASE [$DatabaseName] TO DISK = N'$bakSqlPath' WITH FORMAT, INIT, NAME = N'$DatabaseName-Full Backup', STATS = 25;"
    $res = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName "master" -Query $query

    if ($res.ExitCode -eq 0) {
        Write-Ok "Sao luu thanh cong!"
        if (Test-Path $bakFile) {
            $sizeMb = [Math]::Round((Get-Item $bakFile).Length / 1MB, 2)
            Write-Info "Dung luong file: $sizeMb MB"
        }
    } else {
        Write-Err "Sao luu that bai:"
        Write-Host $res.Output -ForegroundColor Red
    }
}

function Restore-Database {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "KHOI PHUC (RESTORE) CSDL TU FILE .BAK"

    if (-not (Test-SqlConnection -ServerName $CurrentServer -TimeoutSec 3)) {
        Write-Err "Khong ket noi duoc toi [$CurrentServer]."
        return
    }

    if (-not (Test-Path $BackupDir)) {
        Write-Warn "Thu muc $BackupDir chua ton tai."
        return
    }

    $bakFiles = Get-ChildItem -Path $BackupDir -Filter "*.bak" | Sort-Object LastWriteTime -Descending
    if (-not $bakFiles) {
        Write-Warn "Khong tim thay file .bak nao trong $BackupDir"
        return
    }

    for ($i = 0; $i -lt $bakFiles.Count; $i++) {
        $mb = [Math]::Round($bakFiles[$i].Length / 1MB, 2)
        Write-Host (" [{0}] {1} ({2} MB - {3})" -f ($i + 1), $bakFiles[$i].Name, $mb, $bakFiles[$i].LastWriteTime.ToString("yyyy-MM-dd HH:mm")) -ForegroundColor White
    }
    Write-Host " [0] Quay lai" -ForegroundColor DarkGray
    Write-Host ""

    $pick = Read-Host "Chon so thu tu file .bak de khoi phuc"
    if ($pick -eq "0" -or -not ($pick -match "^\d+$")) { return }
    $idx = [int]$pick - 1
    if ($idx -lt 0 -or $idx -ge $bakFiles.Count) {
        Write-Err "Lua chon khong hop le."
        return
    }

    $chosen = $bakFiles[$idx]
    Write-Warn "Thao tac nay se GHI DE toan bo du lieu hien tai cua CSDL [$DatabaseName]!"
    $confirm = Read-Host "Nhap 'YES' de xac nhan khoi phuc"
    if ($confirm -ne "YES") {
        Write-Info "Da huy thao tac khoi phuc."
        return
    }

    $bakSqlPath = $chosen.FullName.Replace("'", "''")

    $qPaths = @"
SET NOCOUNT ON;
SELECT 'DATA', CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS NVARCHAR(4000));
SELECT 'LOG',  CAST(SERVERPROPERTY('InstanceDefaultLogPath')  AS NVARCHAR(4000));
"@
    $pRes = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName "master" -Query $qPaths
    $dataDir = ""
    $logDir  = ""
    foreach ($line in ($pRes.Output -split "`r?`n")) {
        if ($line -match "^DATA\|(.+)$") { $dataDir = $Matches[1].Trim() }
        if ($line -match "^LOG\|(.+)$")  { $logDir  = $Matches[1].Trim() }
    }

    $qList = "RESTORE FILELISTONLY FROM DISK = N'$bakSqlPath';"
    $listRes = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName "master" -Query $qList
    $moveClauses = New-Object System.Collections.Generic.List[string]

    if ($listRes.ExitCode -eq 0 -and $dataDir) {
        foreach ($line in ($listRes.Output -split "`r?`n")) {
            $cols = $line -split "\|"
            if ($cols.Count -ge 3 -and $cols[0] -and $cols[0] -notmatch "^LogicalName" -and $cols[0] -notmatch "^-+") {
                $logicalName = $cols[0].Trim()
                $fileType    = $cols[2].Trim()
                if ($fileType -eq "D") {
                    $dest = (Join-Path $dataDir "$DatabaseName.mdf").Replace("'", "''")
                    $moveClauses.Add("MOVE N'$logicalName' TO N'$dest'")
                } elseif ($fileType -eq "L") {
                    $dest = (Join-Path $logDir "${DatabaseName}_log.ldf").Replace("'", "''")
                    $moveClauses.Add("MOVE N'$logicalName' TO N'$dest'")
                }
            }
        }
    }

    $withClause = "REPLACE, RECOVERY, STATS = 25"
    if ($moveClauses.Count -gt 0) {
        $withClause = ($moveClauses -join ", ") + ", " + $withClause
    }

    $restoreSql = @"
IF DB_ID(N'$DatabaseName') IS NOT NULL
BEGIN
    ALTER DATABASE [$DatabaseName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
END
RESTORE DATABASE [$DatabaseName] FROM DISK = N'$bakSqlPath' WITH $withClause;
ALTER DATABASE [$DatabaseName] SET MULTI_USER;
"@

    Write-Info "Dang khoi phuc [$DatabaseName] tu $($chosen.Name)..."
    $res = Invoke-SqlQuery -ServerName $CurrentServer -DatabaseName "master" -Query $restoreSql
    if ($res.ExitCode -eq 0) {
        Write-Ok "Khoi phuc CSDL [$DatabaseName] thanh cong!"
    } else {
        Write-Err "Khoi phuc that bai:"
        Write-Host $res.Output -ForegroundColor Red
    }
}

function Backup-RestoreMenu {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "SAO LUU (BACKUP) & KHOI PHUC (RESTORE)"
    Write-Host " [1] Sao luu (Backup) CSDL [$DatabaseName] ra file .bak"
    Write-Host " [2] Khoi phuc (Restore) CSDL [$DatabaseName] tu file .bak"
    Write-Host " [0] Quay lai"
    Write-Host ""
    $c = Read-Host "Chon thao tac"
    switch ($c) {
        "1" { Backup-Database -CurrentServer $CurrentServer -DatabaseName $DatabaseName }
        "2" { Restore-Database -CurrentServer $CurrentServer -DatabaseName $DatabaseName }
    }
}

function Switch-ServerAndSaveConfig {
    param(
        [string]$CurrentServer,
        [string]$DatabaseName
    )
    Write-Header "DOI SQL SERVER & CAP NHAT APPSETTINGS.JSON"
    Write-Info "Server hien tai: $CurrentServer"
    Write-Host ""
    Write-Host " [1] localhost                 (SQL Server mac dinh - MSSQLSERVER)"
    Write-Host " [2] (localdb)\MSSQLLocalDB    (SQL Server LocalDB)"
    Write-Host " [3] .\SQLEXPRESS              (SQL Server Express)"
    Write-Host " [4] Nhap ten Server tuy chinh"
    Write-Host " [0] Quay lai"
    Write-Host ""

    $choice = Read-Host "Chon Server"
    $newServer = $CurrentServer
    switch ($choice) {
        "1" { $newServer = "localhost" }
        "2" { $newServer = "(localdb)\MSSQLLocalDB" }
        "3" { $newServer = ".\SQLEXPRESS" }
        "4" {
            $custom = Read-Host "Nhap ten Server (vi du: MYPC\SQLEXPRESS)"
            if ($custom.Trim()) { $newServer = $custom.Trim() }
        }
        default { return $CurrentServer }
    }

    $save = Read-Host "Cap nhat DefaultConnection trong QLDaoTao.Api\appsettings.json? [y/N]"
    if ($save -match "^[Yy]" -and (Test-Path $AppSettingsPath)) {
        try {
            $raw = Get-Content -Path $AppSettingsPath -Raw -Encoding UTF8
            $newConn = "Server=$newServer;Database=$DatabaseName;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
            $escapedConn = $newConn.Replace('\', '\\')
            $updated = [regex]::Replace(
                $raw,
                '("DefaultConnection"\s*:\s*)"[^"]*"',
                "`$1`"$escapedConn`""
            )
            [System.IO.File]::WriteAllText($AppSettingsPath, $updated, [System.Text.UTF8Encoding]::new($false))
            Write-Ok "Da cap nhat QLDaoTao.Api\appsettings.json -> Server=$newServer"
        } catch {
            Write-Err "Khong the cap nhat appsettings.json: $($_.Exception.Message)"
        }
    }

    return $newServer
}

# ==================== MAIN ====================

$cfg          = Get-AppSettingsDbInfo
$DatabaseName = $cfg.Database
$ActiveServer = if ($Server) { $Server } else { $cfg.Server }

if ($Action) {
    switch ($Action.ToLower()) {
        "status"  { Show-Status -CurrentServer $ActiveServer -DatabaseName $DatabaseName; exit 0 }
        "start"   { $ok = Start-SqlServerService -CurrentServer $ActiveServer; exit $(if ($ok) { 0 } else { 1 }) }
        "stop"    { Stop-SqlServerService -CurrentServer $ActiveServer; exit 0 }
        "restart" { Restart-SqlServerService -CurrentServer $ActiveServer; exit 0 }
        "ssms"    { Launch-Ssms -CurrentServer $ActiveServer -DatabaseName $DatabaseName; exit 0 }
        "init"    { Run-AllInitScripts -CurrentServer $ActiveServer -DatabaseName $DatabaseName; exit 0 }
        "backup"  { Backup-Database -CurrentServer $ActiveServer -DatabaseName $DatabaseName; exit 0 }
        default   { Write-Err "Tham so -Action khong hop le: $Action"; exit 1 }
    }
}

# Tu dong khoi dong SQL Server (MSSQLSERVER) ngay khi mo tool neu dang dung!
if (-not $NoAutoStart) {
    Write-Header "TU DONG KHOI DONG SQL SERVER"
    $null = Start-SqlServerService -CurrentServer $ActiveServer -QuietHeader
    Start-Sleep -Milliseconds 900
}

while ($true) {
    $svcStatus = Get-SqlServiceStatusText -ServerName $ActiveServer
    $statusColor = if ($svcStatus -match "Running") { "Green" } else { "Yellow" }

    Write-Header "MENU QUAN TRI NHANH"
    Write-Host " Thu muc du an    : $ProjectRoot" -ForegroundColor Gray
    Write-Host " Server / DB      : $ActiveServer  |  $DatabaseName" -ForegroundColor Cyan
    Write-Host " Trang thai dich vu: $svcStatus" -ForegroundColor $statusColor
    Write-Host "----------------------------------------------------------------------" -ForegroundColor DarkGray
    Write-Host " [1] Khoi dong SQL Server (MSSQLSERVER) - Start"
    Write-Host " [2] Dung SQL Server (MSSQLSERVER) - Stop"
    Write-Host " [3] Khoi dong lai SQL Server (MSSQLSERVER) - Restart"
    Write-Host " [4] Bat/Tat tu chay cung Windows (Automatic / Manual)"
    Write-Host " [5] Mo SSMS & tu ket noi san (+ mo file truy van mau)"
    Write-Host " [6] Kiem tra trang thai & thong ke CSDL QuanLyThoiKhoaBieu"
    Write-Host " [7] Chay toan bo script khoi tao & nang cap CSDL (01 -> 02 -> 04 -> 05)"
    Write-Host " [8] Chay rieng 1 file .sql trong thu muc Database\"
    Write-Host " [9] Sao luu (Backup) / Khoi phuc (Restore) file .bak"
    Write-Host " [10] Doi SQL Server (localhost / LocalDB / SQLEXPRESS) & luu appsettings.json"
    Write-Host " [0] Thoat"
    Write-Host "======================================================================" -ForegroundColor Cyan

    $opt = Read-Host "Nhap lua chon (0-10)"
    switch ($opt) {
        "1"  { $null = Start-SqlServerService -CurrentServer $ActiveServer; Pause-Key }
        "2"  { Stop-SqlServerService -CurrentServer $ActiveServer; Pause-Key }
        "3"  { Restart-SqlServerService -CurrentServer $ActiveServer; Pause-Key }
        "4"  { Toggle-SqlStartupType -CurrentServer $ActiveServer; Pause-Key }
        "5"  { Launch-Ssms -CurrentServer $ActiveServer -DatabaseName $DatabaseName; Pause-Key }
        "6"  { Show-Status -CurrentServer $ActiveServer -DatabaseName $DatabaseName; Pause-Key }
        "7"  { Run-AllInitScripts -CurrentServer $ActiveServer -DatabaseName $DatabaseName; Pause-Key }
        "8"  { Run-SingleSqlScript -CurrentServer $ActiveServer -DatabaseName $DatabaseName; Pause-Key }
        "9"  { Backup-RestoreMenu -CurrentServer $ActiveServer -DatabaseName $DatabaseName; Pause-Key }
        "10" { $ActiveServer = Switch-ServerAndSaveConfig -CurrentServer $ActiveServer -DatabaseName $DatabaseName; Pause-Key }
        "0"  { Write-Host "Tam biet!" -ForegroundColor Cyan; break }
        default { Write-Warn "Lua chon khong hop le."; Start-Sleep -Seconds 1 }
    }
    if ($opt -eq "0") { break }
}
