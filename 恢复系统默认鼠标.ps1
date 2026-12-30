param(
    [switch]$Uninstall,
    [switch]$KeepFiles
)

$ErrorActionPreference = "Stop"

$curReg = "HKCU:\Control Panel\Cursors"
$schReg = "HKCU:\Control Panel\Cursors\Schemes"
$themeReg = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes"
$runReg = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$runName = "FoxtailPlushSizeSync"
$stopEventName = "Local\FoxtailPlushCursors_SizeSync_Stop"
$destDir = Join-Path $env:LOCALAPPDATA "FoxtailPlushCursors"
$winCur = Join-Path $env:SystemRoot "Cursors"

# 1. 先停止滑块同步守护组件并移除开机自启项
try {
    $ev = [System.Threading.EventWaitHandle]::OpenExisting($stopEventName)
    $ev.Set() | Out-Null
    $ev.Dispose()
    Start-Sleep -Milliseconds 180
} catch { }
Get-Process -Name "FoxtailSizeSync" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
if (Test-Path $runReg) {
    Remove-ItemProperty -Path $runReg -Name $runName -ErrorAction SilentlyContinue
}

# 2. 还原全部 17 个 Windows Aero 默认槽位
$defaults = [ordered]@{
    "Arrow"       = "aero_arrow.cur"
    "Help"        = "aero_helpsel.cur"
    "AppStarting" = "aero_working.ani"
    "Wait"        = "aero_busy.ani"
    "Crosshair"   = ""
    "IBeam"       = ""
    "NWPen"       = "aero_pen.cur"
    "No"          = "aero_unavail.cur"
    "SizeNS"      = "aero_ns.cur"
    "SizeWE"      = "aero_ew.cur"
    "SizeNWSE"    = "aero_nwse.cur"
    "SizeNESW"    = "aero_nesw.cur"
    "SizeAll"     = "aero_move.cur"
    "UpArrow"     = "aero_up.cur"
    "Hand"        = "aero_link.cur"
    "Pin"         = "aero_pin.cur"
    "Person"      = "aero_person.cur"
}

foreach ($k in $defaults.Keys) {
    $val = ""
    if ($defaults[$k] -ne "") {
        $cand = Join-Path $winCur $defaults[$k]
        if (Test-Path $cand) { $val = $cand }
    }
    Set-ItemProperty -Path $curReg -Name $k -Value $val -Type String
}

Set-ItemProperty -Path $curReg -Name "(Default)" -Value "Windows Default" -Type String
Set-ItemProperty -Path $curReg -Name "Scheme Source" -Value 2 -Type DWord

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WinCursorRefresh2 {
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
}
"@ -ErrorAction SilentlyContinue
[WinCursorRefresh2]::SystemParametersInfoW(0x0057, 0, [IntPtr]::Zero, 0x03) | Out-Null

Write-Host ""
Write-Host "  [已还原] 已停止滑块同步守护组件并恢复 Windows 默认鼠标指针（全部 17 个槽位）！" -ForegroundColor Green

$doClean = $false
if ($Uninstall) {
    $doClean = $true
} elseif (-not $KeepFiles) {
    $ans = Read-Host "  是否同时彻底清理本地缓存目录与注册表方案项？(Y/N，默认 N)"
    if ($ans -match "^[Yy]$") { $doClean = $true }
}

if ($doClean) {
    if (Test-Path $destDir) {
        Start-Sleep -Milliseconds 150
        Remove-Item -Path $destDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "  [已清理] 已删除本地缓存目录（含 FoxtailSizeSync.exe）: $destDir" -ForegroundColor Gray
    }
    if (Test-Path $schReg) {
        Remove-ItemProperty -Path $schReg -Name "宫崎骏狗尾巴草" -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $schReg -Name "狗尾巴草毛绒喜剧" -ErrorAction SilentlyContinue
        Write-Host "  [已清理] 已移除注册表中的自定义光标方案。" -ForegroundColor Gray
    }
    if (Test-Path $themeReg) {
        Set-ItemProperty -Path $themeReg -Name "ThemeChangesMousePointers" -Value 1 -Type DWord
        Write-Host "  [已还原] 已重新允许 Windows 主题更改鼠标指针。" -ForegroundColor Gray
    }
}
Write-Host ""