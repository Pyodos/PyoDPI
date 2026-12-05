[CmdletBinding()]
param(
    [string]$OutputDirectory
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $projectRoot "release"
}

$packageName = "Discord_Smart_Bypass_Windows"
$archivePath = Join-Path $OutputDirectory "$packageName.zip"
$stagingRoot = Join-Path $projectRoot (".release-staging-{0}" -f [guid]::NewGuid().ToString("N"))
$packageRoot = Join-Path $stagingRoot $packageName
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)

$files = @(
    "SCRIPTS_README.txt",
    "discord_smart.cmd",
    "discord_recalibrate.cmd",
    "DiscorDPI_Uninstall.cmd",
    "lib\discord_common.ps1",
    "lib\discord_domains.txt",
    "lib\discord_smart.ps1",
    "lib\discord_tray.cs",
    "lib\discord_tray.ps1",
    "lib\discord_tray_session.ps1",
    "lib\discord_tray_labels.txt",
    "lib\dpi_icon.ico",
    "lib\dpi_icon.png",
    "lib\uninstall.ps1",
    "lib\docs\README.txt",
    "lib\docs\QUICK_START.txt",
    "lib\docs\BINARY_SOURCES.txt",
    "lib\docs\HOW_IT_WORKS.txt",
    "lib\x86\goodbyedpi.exe",
    "lib\x86\WinDivert.dll",
    "lib\x86\WinDivert32.sys",
    "lib\x86\WinDivert64.sys",
    "lib\x86_64\goodbyedpi.exe",
    "lib\x86_64\WinDivert.dll",
    "lib\x86_64\WinDivert64.sys"
)

try {
    foreach ($relativePath in $files) {
        $source = Join-Path $projectRoot $relativePath
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "Required release file is missing: $source"
        }

        $destination = Join-Path $packageRoot ($relativePath -replace "^SCRIPTS_README\.txt$", "README.txt")
        [void][System.IO.Directory]::CreateDirectory((Split-Path -Parent $destination))
        Copy-Item -LiteralPath $source -Destination $destination -Force
    }

    [System.IO.File]::WriteAllText((Join-Path $packageRoot "lib\discord_log.txt"), "", $utf8NoBom)

    $hashLines = @(
        Get-ChildItem -LiteralPath $packageRoot -File -Recurse |
            Sort-Object FullName |
            ForEach-Object {
                $relativePath = $_.FullName.Substring($packageRoot.Length + 1).Replace("\", "/")
                $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
                "$hash *$relativePath"
            }
    )
    [System.IO.File]::WriteAllLines((Join-Path $packageRoot "SHA256SUMS.txt"), $hashLines, $utf8NoBom)

    [void][System.IO.Directory]::CreateDirectory($OutputDirectory)
    if (Test-Path -LiteralPath $archivePath) { Remove-Item -LiteralPath $archivePath -Force }
    Compress-Archive -Path (Join-Path $packageRoot "*") -DestinationPath $archivePath -CompressionLevel Optimal

    $archiveHash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash
    Write-Host "Release archive: $archivePath"
    Write-Host "SHA-256: $archiveHash"
}
finally {
    $normalizedProjectRoot = [System.IO.Path]::GetFullPath($projectRoot).TrimEnd("\")
    $normalizedStagingRoot = [System.IO.Path]::GetFullPath($stagingRoot)
    if ($normalizedStagingRoot.StartsWith("$normalizedProjectRoot\", [StringComparison]::OrdinalIgnoreCase) -and
        (Test-Path -LiteralPath $normalizedStagingRoot)) {
        Remove-Item -LiteralPath $normalizedStagingRoot -Recurse -Force
    }
}
