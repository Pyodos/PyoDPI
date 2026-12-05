#Requires -RunAsAdministrator
param()

$ErrorActionPreference = "Stop"
$libraryDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
$packageRoot = Split-Path -Parent $libraryDirectory
$commonFile = Join-Path $libraryDirectory "discord_common.ps1"

if (-not (Test-Path -LiteralPath $commonFile)) { throw "Ortak yardimci dosya bulunamadi: $commonFile" }
. $commonFile

function Uninstall-Log {
    param([string]$Message)
    Write-Host "[Uninstall] $Message"
}
$logger = { param($Message) Uninstall-Log $Message }

Write-Host ""
Write-Host "Discord Smart Bypass guvenli bicimde kaldiriliyor..." -ForegroundColor Cyan
Write-Host "Paket klasoru: $packageRoot"
Write-Host ""

foreach ($executable in @(
    (Join-Path $libraryDirectory "x86\goodbyedpi.exe"),
    (Join-Path $libraryDirectory "x86_64\goodbyedpi.exe")
)) {
    if (Test-Path -LiteralPath $executable) {
        Stop-PackageGoodbyeDPI -ExecutablePath $executable -Logger $logger | Out-Null
    }
}

Remove-StoppedPackageWinDivertServices -LibraryDirectory $libraryDirectory -Logger $logger -WaitSeconds 5 -ForceStopOwned

$hostsFile = "$env:windir\System32\drivers\etc\hosts"
try {
    if (Remove-DiscordSmartHostsBlock -HostsFile $hostsFile) {
        ipconfig /flushdns | Out-Null
        Uninstall-Log "Yalnizca uygulamanin yonettigi hosts blogu kaldirildi."
    } else {
        Uninstall-Log "Uygulamaya ait hosts blogu bulunamadi; hosts dosyasina dokunulmadi."
    }
}
catch {
    throw "Hosts temizligi basarisiz; uygulama dosyalari silinmedi: $($_.Exception.Message)"
}

$commonData = [Environment]::GetFolderPath([Environment+SpecialFolder]::CommonApplicationData)
$cleanupRuntime = Get-WritableRuntimeDirectory -FallbackDirectory (Join-Path $commonData "DiscordSmart\Runtime")
$cleanupScript = Join-Path $cleanupRuntime ("discord-smart-uninstall-{0}.ps1" -f [guid]::NewGuid().ToString("N"))
$cleanupSource = @'
param(
    [Parameter(Mandatory = $true)][int]$ParentId,
    [Parameter(Mandatory = $true)][string]$PackageRoot
)
$ErrorActionPreference = "SilentlyContinue"
for ($wait = 0; $wait -lt 60; $wait++) {
    if (-not (Get-Process -Id $ParentId -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 500
}
Start-Sleep -Seconds 2

$libraryDirectory = Join-Path $PackageRoot "lib"
for ($attempt = 1; $attempt -le 30; $attempt++) {
    if (-not (Test-Path -LiteralPath $libraryDirectory)) { break }
    Remove-Item -LiteralPath $libraryDirectory -Recurse -Force
    if (Test-Path -LiteralPath $libraryDirectory) { Start-Sleep -Seconds 1 }
}

foreach ($name in @(
    "README.txt",
    "BENI_OKU.txt",
    "discord_smart.cmd",
    "discord_recalibrate.cmd",
    "DiscorDPI_Uninstall.cmd"
)) {
    $path = Join-Path $PackageRoot $name
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
}

if (Test-Path -LiteralPath $PackageRoot) {
    $remaining = @(Get-ChildItem -LiteralPath $PackageRoot -Force)
    if ($remaining.Count -eq 0) { Remove-Item -LiteralPath $PackageRoot -Force }
}

Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force
'@

[System.IO.File]::WriteAllText($cleanupScript, $cleanupSource, [System.Text.UTF8Encoding]::new($false))
$arguments = @(
    "-NoProfile",
    "-ExecutionPolicy", "Bypass",
    "-File", "`"$cleanupScript`"",
    "-ParentId", "$PID",
    "-PackageRoot", "`"$packageRoot`""
)
Start-Process -FilePath "powershell.exe" -ArgumentList $arguments -WindowStyle Hidden | Out-Null

Uninstall-Log "Temizlik planlandi. Bu pencere kapandiktan sonra EDIT paket dosyalari silinecek."
Uninstall-Log "Klasorde uygulamaya ait olmayan dosyalar varsa korunacak."
