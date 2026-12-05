@ECHO OFF
:: Discord Smart Bypass - WinDivert surucu temizleyici (tek dosya: PowerShell kismi asagida)

NET SESSION >nul 2>&1
IF %ERRORLEVEL% NEQ 0 (
    SET "DISCORD_SMART_ELEVATE=%~f0"
    powershell -NoProfile -Command "Start-Process -FilePath $env:DISCORD_SMART_ELEVATE -Verb RunAs"
    IF ERRORLEVEL 1 (
        echo.
        echo HATA: Yonetici izni alinamadi.
        pause
        exit /b 1
    )
    exit /b 0
)

SET "DPI_CLEANUP_ROOT=%~dp0"
SET "DPI_CLEANUP_SELF=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $text=[IO.File]::ReadAllText($env:DPI_CLEANUP_SELF); $body=$text.Substring($text.IndexOf('#POWERSHELL' + '-BEGIN')); & ([ScriptBlock]::Create($body))"
SET "CLEANUP_EXIT=%ERRORLEVEL%"
IF NOT "%CLEANUP_EXIT%"=="0" (
    echo.
    echo HATA: Temizlik tamamlanamadi. Yukaridaki mesaji kontrol edin.
)
echo.
echo Pencereyi kapatmak icin herhangi bir tusa basin.
pause >nul
exit /b %CLEANUP_EXIT%
#POWERSHELL-BEGIN
# Shows the live WinDivert state, then stops and unregisters stuck drivers.
# Drivers of other programs are only touched after an explicit "E" answer.
$ErrorActionPreference = "Stop"
$packageRoot = $env:DPI_CLEANUP_ROOT.TrimEnd([char]92)
# Only the legacy package's lib folder and the app's own folders count as this application;
# the folder holding this file may also hold other tools (for example Downloads).
$roots = @((Join-Path $packageRoot "lib"), (Join-Path $env:ProgramFiles "DiscordDPI"), (Join-Path $env:LOCALAPPDATA "DiscordDPI"))

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class WinDivertModules {
    [DllImport("psapi.dll", SetLastError = true)] static extern bool EnumDeviceDrivers([Out] IntPtr[] drivers, uint size, out uint needed);
    [DllImport("psapi.dll", CharSet = CharSet.Unicode)] static extern uint GetDeviceDriverFileName(IntPtr driver, StringBuilder name, uint size);
    public static string[] Loaded() {
        uint needed; EnumDeviceDrivers(null, 0, out needed);
        IntPtr[] drivers = new IntPtr[needed / (uint)IntPtr.Size + 16];
        EnumDeviceDrivers(drivers, (uint)(drivers.Length * IntPtr.Size), out needed);
        List<string> result = new List<string>();
        StringBuilder name = new StringBuilder(1024);
        for (int i = 0; i < Math.Min(drivers.Length, (int)(needed / (uint)IntPtr.Size)); i++) {
            name.Length = 0;
            if (GetDeviceDriverFileName(drivers[i], name, (uint)name.Capacity) == 0) continue;
            string file = System.IO.Path.GetFileName(name.ToString());
            if (file.Equals("WinDivert64.sys", StringComparison.OrdinalIgnoreCase) || file.Equals("WinDivert32.sys", StringComparison.OrdinalIgnoreCase)) result.Add(name.ToString());
        }
        return result.ToArray();
    }
}
'@

function ConvertTo-Win32Path([string]$Raw) {
    $path = $Raw.Trim().Trim('"')
    if ($path.StartsWith('\??\')) { $path = $path.Substring(4) }
    if ($path -like '\SystemRoot\*') { $path = Join-Path $env:windir $path.Substring(12) }
    return [Environment]::ExpandEnvironmentVariables($path)
}

function Test-Owned([string]$Path) {
    foreach ($root in $roots) {
        $prefix = [IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
        if ($Path -and $Path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { return $true }
    }
    return $false
}

function Show-State {
    $loaded = @([WinDivertModules]::Loaded() | ForEach-Object { ConvertTo-Win32Path $_ })
    if ($loaded.Count -eq 0) { Write-Host "  Cekirdekte yuklu WinDivert yok." -ForegroundColor Green }
    foreach ($path in $loaded) {
        $owner = if (Test-Owned $path) { "bu uygulama" } else { "BASKA PROGRAM" }
        Write-Host "  Cekirdekte yuklu: $path ($owner)" -ForegroundColor Yellow
    }
    foreach ($name in "WinDivert", "WinDivert14") {
        $service = Get-CimInstance Win32_SystemDriver -Filter "Name='$name'" -ErrorAction SilentlyContinue
        if ($service) { Write-Host "  Hizmet kaydi: $name, durum $($service.State), $(ConvertTo-Win32Path $service.PathName)" }
    }
    return $loaded.Count
}

Write-Host ""
Write-Host "WinDivert durumu (temizlikten once):" -ForegroundColor Cyan
[void](Show-State)

foreach ($processName in "goodbyedpi", "goodbyedpi-live") {
    foreach ($process in @(Get-Process -Name $processName -ErrorAction SilentlyContinue)) {
        $path = $null; try { $path = $process.Path } catch {}
        if (Test-Owned $path) {
            Write-Host "  Bu uygulamaya ait $processName kapatiliyor (PID $($process.Id))."
            try { Stop-Process -Id $process.Id -Force -ErrorAction Stop; $process.WaitForExit(5000) | Out-Null } catch { if (Get-Process -Id $process.Id -ErrorAction SilentlyContinue) { throw } }
        }
        else { Write-Host "  Baska bir programa ait $processName acik (PID $($process.Id), $path); dokunulmadi." -ForegroundColor Yellow }
    }
}

foreach ($name in "WinDivert", "WinDivert14") {
    $service = Get-CimInstance Win32_SystemDriver -Filter "Name='$name'" -ErrorAction SilentlyContinue
    if (-not $service) { continue }
    $path = ConvertTo-Win32Path $service.PathName
    if (-not (Test-Owned $path)) {
        Write-Host ""
        Write-Host "  $name baska bir programa ait: $path" -ForegroundColor Yellow
        Write-Host "  Durdurmak o programin ag baglantisini keser." -ForegroundColor Yellow
        if ((Read-Host "  Yine de durdurulup kaydi silinsin mi? (E/H)") -notmatch '^[Ee]$') { Write-Host "  Dokunulmadi."; continue }
    }
    Write-Host "  $name durduruluyor ve kaydi siliniyor..."
    sc.exe stop $name | Out-Null
    for ($i = 0; $i -lt 10 -and (Get-CimInstance Win32_SystemDriver -Filter "Name='$name'" -ErrorAction SilentlyContinue).State -eq "Running"; $i++) { Start-Sleep -Milliseconds 500 }
    sc.exe delete $name | Out-Null
}

Write-Host ""
Write-Host "WinDivert durumu (temizlikten sonra):" -ForegroundColor Cyan
if ((Show-State) -gt 0) {
    Write-Host ""
    Write-Host "  Surucu hala cekirdekte yuklu. Onu kullanan program kapaninca veya Windows yeniden baslatilinca kalkar." -ForegroundColor Yellow
}
