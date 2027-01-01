param([switch]$NoBuild, [switch]$UpdateDesktop)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
# -NoBuild packages the last build as is (a rebuild changes its bytes).
if (-not $NoBuild) { & (Join-Path $PSScriptRoot "build_exe.ps1") }
$output = Join-Path $root "release"
$package = Join-Path $output "PyoDPI"
$sums = Join-Path $package "SHA256SUMS.txt"
$files = @(Get-ChildItem -LiteralPath $package -File -Recurse | Where-Object { $_.FullName -ne $sums } | ForEach-Object { $_.FullName.Substring($package.Length + 1).Replace("\", "/") } | Sort-Object)
$lines = @($files | ForEach-Object { "$((Get-FileHash -LiteralPath (Join-Path $package $_) -Algorithm SHA256).Hash) *$_" })
[IO.File]::WriteAllLines($sums, $lines, [Text.UTF8Encoding]::new($false))
$files += "SHA256SUMS.txt"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# Entries are written by hand: .NET Framework's CreateFromDirectory uses "\" separators. They sit in a PyoDPI folder so extracting yields one folder.
function Add-Package([string]$Archive, [IO.Compression.ZipArchiveMode]$Mode) {
    $zip = [IO.Compression.ZipFile]::Open($Archive, $Mode)
    try { foreach ($name in $files) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $package $name), "PyoDPI/" + $name, [IO.Compression.CompressionLevel]::Optimal) } }
    finally { $zip.Dispose() }
}
$archive = Join-Path $output "PyoDPI_Windows.zip"
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
Add-Package $archive ([IO.Compression.ZipArchiveMode]::Create)
Write-Output "Release archive: $archive"
# Second asset: the same files plus Source/ as committed (git archive leaves out local build and log files).
$full = Join-Path $output "PyoDPI_Windows_with_Source.zip"
if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Force }
& git -C (Split-Path -Parent $root) archive --format=zip -9 --prefix=PyoDPI/ -o $full HEAD Source
if ($LASTEXITCODE -ne 0) { throw "git archive failed; the source archive needs a git checkout." }
Add-Package $full ([IO.Compression.ZipArchiveMode]::Update)
Write-Output "Source release archive: $full"
if ($UpdateDesktop) {
    $userFolder = Join-Path ([Environment]::GetFolderPath("Desktop")) "PyoDPI"
    [void][IO.Directory]::CreateDirectory($userFolder)
    Copy-Item -Path (Join-Path $package "*") -Destination $userFolder -Recurse -Force
    Write-Output "User folder updated: $userFolder"
}
