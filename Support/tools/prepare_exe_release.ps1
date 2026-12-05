param([string]$OutputDirectory)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = Join-Path $root "release" }
& (Join-Path $PSScriptRoot "build_exe.ps1")
$staging = Join-Path $root (".exe-release-" + [guid]::NewGuid().ToString("N"))
[void][IO.Directory]::CreateDirectory($staging)
try {
    $lines = @()
    foreach ($name in @("DiscordDPI.exe", "README_EXE.txt", "WinDivert_Temizle.bat")) {
        $source = if ($name -eq "DiscordDPI.exe") { Join-Path (Split-Path -Parent $root) $name } else { Join-Path $root $name }
        Copy-Item -LiteralPath $source -Destination (Join-Path $staging $name)
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($source))).Replace("-", "") }
        finally { $sha.Dispose() }
        $lines += "$hash *$name"
    }
    [IO.File]::WriteAllLines((Join-Path $staging "SHA256SUMS.txt"), $lines, [Text.UTF8Encoding]::new($false))
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $archive = Join-Path $OutputDirectory "DiscordDPI_Windows.zip"
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($staging, $archive)
    Write-Output "EXE release archive: $archive"
} finally {
    $resolved = [IO.Path]::GetFullPath($staging)
    if ($resolved.StartsWith([IO.Path]::GetFullPath($root).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
