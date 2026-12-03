param(
    [string]$InstallDir = "",
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"

# 1. 编译最新版本
& "$PSScriptRoot\build.ps1"
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$sourceExe = Join-Path $PSScriptRoot "bin\Release\DesktopPocket.exe"
$verInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($sourceExe)
$versionText = "v$($verInfo.FileMajorPart).$($verInfo.FileMinorPart).$($verInfo.FileBuildPart)"

# 2. 解析安装目录（命令行 > install_prefs.json > 默认目录）
$appDataDir = Join-Path $env:LOCALAPPDATA "DesktopPocket"
$prefsFile = Join-Path $appDataDir "install_prefs.json"

if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    if (Test-Path $prefsFile) {
        try {
            $prefs = Get-Content -Path $prefsFile -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($prefs -and -not [string]::IsNullOrWhiteSpace($prefs.InstallDir)) {
                $InstallDir = $prefs.InstallDir.Trim()
            }
        } catch {
        }
    }
}

if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = Join-Path $env:LOCALAPPDATA "Programs\DesktopPocket"
}

if (-not (Test-Path $appDataDir)) {
    New-Item -ItemType Directory -Path $appDataDir -Force | Out-Null
}
@{ InstallDir = $InstallDir } | ConvertTo-Json | Set-Content -Path $prefsFile -Encoding UTF8

# 3. 停止正在运行的旧进程
$running = Get-Process DesktopPocket -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Stopping running DesktopPocket instance..." -ForegroundColor Yellow
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

# 4. 清理目标安装目录并部署新版本
$installedExe = Join-Path $InstallDir "DesktopPocket.exe"
if (-not (Test-Path $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}
Get-ChildItem -Path $InstallDir -File -ErrorAction SilentlyContinue | Remove-Item -Force
Copy-Item -Path $sourceExe -Destination $installedExe -Force

# 5. 清理桌面残留旧 exe 并自动创建/更新桌面与开始菜单快捷方式
$desktopDir = [Environment]::GetFolderPath("DesktopDirectory")
$programsDir = [Environment]::GetFolderPath("Programs")

$oldDesktopExe = Join-Path $desktopDir "DesktopPocket.exe"
if (Test-Path $oldDesktopExe) {
    Remove-Item -Path $oldDesktopExe -Force
}

$wsh = New-Object -ComObject WScript.Shell
foreach ($lnk in @((Join-Path $desktopDir "DesktopPocket.lnk"), (Join-Path $programsDir "DesktopPocket.lnk"))) {
    $sc = $wsh.CreateShortcut($lnk)
    $sc.TargetPath = $installedExe
    $sc.WorkingDirectory = $InstallDir
    $sc.IconLocation = "$installedExe,0"
    $sc.Description = "DesktopPocket $versionText - 桌面手机式图标收纳盒"
    $sc.Save()
}

# 6. 若已开启开机自启动，同步更新注册表指向当前安装路径
$runKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Test-Path $runKeyPath) {
    $existingRun = (Get-ItemProperty -Path $runKeyPath -Name "DesktopPocket" -ErrorAction SilentlyContinue).DesktopPocket
    if ($existingRun) {
        Set-ItemProperty -Path $runKeyPath -Name "DesktopPocket" -Value "`"$installedExe`""
    }
}

Write-Host "Installed DesktopPocket $versionText to $installedExe" -ForegroundColor Green
Write-Host "Desktop shortcut updated: $(Join-Path $desktopDir 'DesktopPocket.lnk')" -ForegroundColor Green

# 7. 启动新版
if (-not $NoLaunch) {
    Start-Process -FilePath $installedExe
    Write-Host "Started DesktopPocket $versionText" -ForegroundColor Cyan
}
