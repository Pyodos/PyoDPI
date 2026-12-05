param([string]$ProjectRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = "Stop"
$ProjectRoot = [System.IO.Path]::GetFullPath($ProjectRoot)
$source = Join-Path $ProjectRoot "app"
$compiler = Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:SystemRoot "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path -LiteralPath $compiler)) { throw "The .NET Framework C# compiler is not available." }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$build = Join-Path $ProjectRoot (".exe-build-" + [guid]::NewGuid().ToString("N"))
[void][System.IO.Directory]::CreateDirectory($build)
try {
    $payload = Join-Path $build "engine.zip"
    $files = @(
        "discord_smart.ps1", "discord_common.ps1", "discord_domains.txt", "discord_tray_session.ps1",
        "discord_tray.cs", "discord_tray.ps1", "discord_tray_labels.txt", "dpi_icon.ico",
        "x86\goodbyedpi.exe", "x86\WinDivert.dll", "x86\WinDivert32.sys", "x86\WinDivert64.sys",
        "x86_64\goodbyedpi.exe", "x86_64\WinDivert.dll", "x86_64\WinDivert64.sys",
        "x86\goodbyedpi-live.exe", "x86_64\goodbyedpi-live.exe", "shared_engine_hashes.json", "LICENSE-GoodbyeDPI.txt", "NOTICE-shared-engine.txt"
    )
    $stream = [System.IO.File]::Open($payload, [System.IO.FileMode]::CreateNew)
    $archive = [System.IO.Compression.ZipArchive]::new($stream, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $files) {
            $path = Join-Path (Join-Path $ProjectRoot "lib") $name
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "An engine file is missing: $path" }
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, $name.Replace("\", "/"), [System.IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose(); $stream.Dispose() }
    $output = Join-Path (Split-Path -Parent $ProjectRoot) "PyoDPI.exe"
    $arguments = @(
        "/nologo", "/target:winexe", "/platform:anycpu", "/langversion:5", "/optimize+",
        "/out:$output", "/win32manifest:$(Join-Path $source 'app.manifest')", "/win32icon:$(Join-Path $ProjectRoot 'lib\dpi_icon.ico')",
        "/resource:$payload,DiscordDpi.Payload", "/resource:$(Join-Path $ProjectRoot 'lib\dpi_icon.ico'),DiscordDpi.Icon",
        "/resource:$(Join-Path $source 'ui_labels.txt'),DiscordDpi.Labels", "/resource:$(Join-Path $source 'ui_labels_en.txt'),DiscordDpi.LabelsEn",
        "/resource:$(Join-Path $ProjectRoot 'lib\dpi_icon.png'),DiscordDpi.Artwork",
        "/reference:System.dll", "/reference:System.Core.dll", "/reference:System.Windows.Forms.dll", "/reference:System.Drawing.dll",
        "/reference:System.IO.Compression.dll", "/reference:System.IO.Compression.FileSystem.dll", "/reference:Microsoft.CSharp.dll", "/reference:System.Web.Extensions.dll", "/reference:System.ServiceProcess.dll"
    )
    $arguments += @(Get-ChildItem -LiteralPath $source -Filter *.cs | ForEach-Object { $_.FullName })
    & $compiler $arguments
    if ($LASTEXITCODE -ne 0) { throw "The executable build failed." }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($sha.ComputeHash([System.IO.File]::ReadAllBytes($output))).Replace("-", "") }
    finally { $sha.Dispose() }
    Write-Output "Executable: $output"
    Write-Output "SHA-256: $digest"
    # Keep a clean end-user folder (Desktop\PyoDPI) current when it exists outside this project.
    $userFolder = Join-Path ([Environment]::GetFolderPath("Desktop")) "PyoDPI"
    $projectParent = [System.IO.Path]::GetFullPath((Split-Path -Parent $ProjectRoot)).TrimEnd('\')
    if ((Test-Path -LiteralPath $userFolder -PathType Container) -and -not [string]::Equals([System.IO.Path]::GetFullPath($userFolder).TrimEnd('\'), $projectParent, [StringComparison]::OrdinalIgnoreCase)) {
        try {
            Copy-Item -LiteralPath $output -Destination $userFolder -Force
            Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $ProjectRoot) "WinDivert_Clear.bat") -Destination $userFolder -Force
            Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $ProjectRoot) "README_EXE.txt") -Destination $userFolder -Force
            Remove-Item -LiteralPath (Join-Path $userFolder "WinDivert_Temizle.bat") -Force -ErrorAction SilentlyContinue
            Write-Output "User folder updated: $userFolder"
        } catch { Write-Warning "User folder was not updated (is PyoDPI.exe running from it?): $($_.Exception.Message)" }
    }
} finally {
    $resolvedBuild = [System.IO.Path]::GetFullPath($build)
    if ($resolvedBuild.StartsWith($ProjectRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolvedBuild)) {
        Remove-Item -LiteralPath $resolvedBuild -Recurse -Force
    }
}
