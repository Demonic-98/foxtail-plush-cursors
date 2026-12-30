$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $scriptDir "cursors"
$syncSrc = Join-Path $scriptDir "FoxtailSizeSync.cs"
$destDir = Join-Path $env:LOCALAPPDATA "FoxtailPlushCursors"
$syncExe = Join-Path $destDir "FoxtailSizeSync.exe"
$stopEventName = "Local\FoxtailPlushCursors_SizeSync_Stop"
$runReg = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$runName = "FoxtailPlushSizeSync"

if (-not (Test-Path $srcDir)) {
    Write-Error "找不到 cursors 文件夹: $srcDir"
    exit 1
}

# 1. 先优雅停止已运行的 FoxtailSizeSync，避免 exe 文件被占用
try {
    $ev = [System.Threading.EventWaitHandle]::OpenExisting($stopEventName)
    $ev.Set() | Out-Null
    $ev.Dispose()
    Start-Sleep -Milliseconds 180
} catch { }
Get-Process -Name "FoxtailSizeSync" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 100

# 2. 复制 15 个多分辨率动态光标
New-Item -ItemType Directory -Force -Path $destDir | Out-Null
Copy-Item -Path (Join-Path $srcDir "*.ani") -Destination $destDir -Force

# 3. 本地编译开源无感滑块同步组件 FoxtailSizeSync.exe（基于 RegNotifyChangeKeyValue，平时 0% CPU）
$syncOk = $false
if (Test-Path $syncSrc) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) {
        $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
    }
    if (Test-Path $csc) {
        & $csc /target:winexe /optimize+ /nologo /utf8output "/out:$syncExe" "$syncSrc"
        if ($LASTEXITCODE -eq 0 -and (Test-Path $syncExe)) {
            $syncOk = $true
        }
    }
    if (-not $syncOk) {
        try {
            $csCode = [System.IO.File]::ReadAllText($syncSrc, [System.Text.Encoding]::UTF8)
            Add-Type -TypeDefinition $csCode -OutputAssembly $syncExe -OutputType WindowsApplication
            if (Test-Path $syncExe) { $syncOk = $true }
        } catch {
            Write-Warning "FoxtailSizeSync 编译失败，将仅安装静态光标方案: $($_.Exception.Message)"
        }
    }
}

# 4. 写入全部 17 个 Windows 10/11 光标槽位
$schemeName = "宫崎骏狗尾巴草"
$legacySchemeName = "狗尾巴草毛绒喜剧"
$map = [ordered]@{
    "Arrow"       = "01_normal.ani"
    "Help"        = "08_help.ani"
    "AppStarting" = "04_working.ani"
    "Wait"        = "03_wait.ani"
    "Crosshair"   = "09_precision.ani"
    "IBeam"       = "05_text.ani"
    "NWPen"       = "15_pen.ani"
    "No"          = "06_no.ani"
    "SizeNS"      = "10_resize_ns.ani"
    "SizeWE"      = "11_resize_ew.ani"
    "SizeNWSE"    = "12_resize_nwse.ani"
    "SizeNESW"    = "13_resize_nesw.ani"
    "SizeAll"     = "07_move.ani"
    "UpArrow"     = "14_alt.ani"
    "Hand"        = "02_link.ani"
    "Pin"         = "02_link.ani"
    "Person"      = "02_link.ani"
}

$curReg = "HKCU:\Control Panel\Cursors"
$schReg = "HKCU:\Control Panel\Cursors\Schemes"
if (-not (Test-Path $curReg)) { New-Item -Path $curReg -Force | Out-Null }
if (-not (Test-Path $schReg)) { New-Item -Path $schReg -Force | Out-Null }

$orderedPaths = @()
foreach ($k in $map.Keys) {
    $p = Join-Path $destDir $map[$k]
    Set-ItemProperty -Path $curReg -Name $k -Value $p -Type String
    $orderedPaths += $p
}

Set-ItemProperty -Path $curReg -Name "(Default)" -Value $schemeName -Type String
Set-ItemProperty -Path $curReg -Name "Scheme Source" -Value 1 -Type DWord
Set-ItemProperty -Path $schReg -Name $schemeName -Value ($orderedPaths -join ",") -Type String
Remove-ItemProperty -Path $schReg -Name $legacySchemeName -ErrorAction SilentlyContinue

# 防止切换 Windows 主题时重置鼠标指针
$themeReg = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes"
if (-not (Test-Path $themeReg)) { New-Item -Path $themeReg -Force | Out-Null }
Set-ItemProperty -Path $themeReg -Name "ThemeChangesMousePointers" -Value 0 -Type DWord

# 立即刷新系统光标（保留当前 CursorBaseSize）
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WinCursorRefresh {
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
}
"@ -ErrorAction SilentlyContinue
[WinCursorRefresh]::SystemParametersInfoW(0x0057, 0, [IntPtr]::Zero, 0x03) | Out-Null

# 5. 注册开机自启并立即启动零占用滑块同步守护组件
if ($syncOk) {
    if (-not (Test-Path $runReg)) { New-Item -Path $runReg -Force | Out-Null }
    Set-ItemProperty -Path $runReg -Name $runName -Value "`"$syncExe`"" -Type String
    Start-Process -FilePath $syncExe | Out-Null
}

Write-Host ""
Write-Host "  [成功] 已安装并立即启用「$schemeName」16 个多分辨率动态光标（17 槽位全覆盖）！" -ForegroundColor Green
Write-Host "  光标目录: $destDir" -ForegroundColor Gray
if ($syncOk) {
    Write-Host "  [已启用] 无感滑块同步 + 左键点击执草轻晃（文本输入框内自动禁用）已运行（0% CPU，随当前用户开机自启）。" -ForegroundColor DarkGreen
    Write-Host "  现在可直接打开 Windows「设置 -> 辅助功能 -> 鼠标指针与触控」，直接拖动「大小」滑块即可实时缩放狗尾巴草！" -ForegroundColor Cyan
} else {
    Write-Host "  [提示] 未能编译滑块同步组件；可在系统设置调完大小后再双击本脚本应用。" -ForegroundColor Yellow
}
Write-Host "  随时可双击「恢复系统默认鼠标.bat」还原默认并自动退出守护组件。" -ForegroundColor Yellow
Write-Host ""