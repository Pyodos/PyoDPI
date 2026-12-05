param([string]$OutputDirectory, [switch]$NoBuild)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = Join-Path $root "release" }
# -NoBuild packages the committed PyoDPI.exe as is (a rebuild changes its bytes).
if (-not $NoBuild) { & (Join-Path $PSScriptRoot "build_exe.ps1") }
$staging = Join-Path $root (".exe-release-" + [guid]::NewGuid().ToString("N"))
# Files go into a PyoDPI folder so extracting the zip yields one folder.
$package = Join-Path $staging "PyoDPI"
[void][IO.Directory]::CreateDirectory($package)
try {
    $lines = @()
    foreach ($name in @("PyoDPI.exe", "README_EXE.txt", "WinDivert_Clear.bat")) {
        $source = Join-Path (Split-Path -Parent $root) $name
        Copy-Item -LiteralPath $source -Destination (Join-Path $package $name)
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($source))).Replace("-", "") }
        finally { $sha.Dispose() }
        $lines += "$hash *$name"
    }
    [IO.File]::WriteAllLines((Join-Path $package "SHA256SUMS.txt"), $lines, [Text.UTF8Encoding]::new($false))
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $archive = Join-Path $OutputDirectory "PyoDPI_Windows.zip"
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    # Entries are written by hand: .NET Framework's CreateFromDirectory uses "\" separators in folder entries.
    $zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $package -File) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, "PyoDPI/" + $file.Name, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
    Write-Output "EXE release archive: $archive"
    # Second asset: the same files plus Source/ as committed (git archive leaves out local build and log files).
    $full = Join-Path $OutputDirectory "PyoDPI_Windows_with_Source.zip"
    if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Force }
    & git -C (Split-Path -Parent $root) archive --format=zip -9 --prefix=PyoDPI/ -o $full HEAD Source
    if ($LASTEXITCODE -ne 0) { throw "git archive failed; the source archive needs a git checkout." }
    $zip = [IO.Compression.ZipFile]::Open($full, [IO.Compression.ZipArchiveMode]::Update)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $package -File) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, "PyoDPI/" + $file.Name, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
    Write-Output "Source release archive: $full"
} finally {
    $resolved = [IO.Path]::GetFullPath($staging)
    if ($resolved.StartsWith([IO.Path]::GetFullPath($root).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
