param([string]$ProjectRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = "Stop"
$ProjectRoot = [System.IO.Path]::GetFullPath($ProjectRoot)
$source = Join-Path $ProjectRoot "app"
$compiler = Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:SystemRoot "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path -LiteralPath $compiler)) { throw "The .NET Framework C# compiler is not available." }
# The engine files stay separate, readable files next to the EXE; the EXE only carries their pinned hashes.
$hashFile = Join-Path $ProjectRoot "lib\engine_hashes.json"
$hashes = Get-Content -LiteralPath $hashFile -Raw | ConvertFrom-Json
$package = Join-Path $ProjectRoot "release\PyoDPI"
[void][System.IO.Directory]::CreateDirectory($package)
$output = Join-Path $package "PyoDPI.exe"
foreach ($entry in $hashes.PSObject.Properties) {
    $from = Join-Path (Join-Path $ProjectRoot "lib") $entry.Name.Replace("/", "\")
    if ((Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ne $entry.Value) { throw "Engine file does not match engine_hashes.json: $from" }
    $to = Join-Path (Join-Path $package "engine") $entry.Name.Replace("/", "\")
    [void][System.IO.Directory]::CreateDirectory((Split-Path -Parent $to))
    Copy-Item -LiteralPath $from -Destination $to -Force
}
foreach ($name in @("LICENSE-GoodbyeDPI.txt", "NOTICE-shared-engine.txt")) { Copy-Item -LiteralPath (Join-Path $ProjectRoot "lib\$name") -Destination (Join-Path $package "engine") -Force }
foreach ($name in @("README_EXE.txt", "WinDivert_Clear.bat")) { Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $ProjectRoot) $name) -Destination $package -Force }
$arguments = @(
    "/nologo", "/target:winexe", "/platform:anycpu", "/langversion:5", "/optimize+",
    "/out:$output", "/win32manifest:$(Join-Path $source 'app.manifest')", "/win32icon:$(Join-Path $ProjectRoot 'lib\dpi_icon.ico')",
    "/resource:$hashFile,DiscordDpi.EngineHashes", "/resource:$(Join-Path $ProjectRoot 'lib\dpi_icon.ico'),DiscordDpi.Icon",
    "/resource:$(Join-Path $source 'ui_labels.txt'),DiscordDpi.Labels", "/resource:$(Join-Path $source 'ui_labels_en.txt'),DiscordDpi.LabelsEn",
    "/resource:$(Join-Path $ProjectRoot 'lib\dpi_icon.png'),DiscordDpi.Artwork",
    "/reference:System.dll", "/reference:System.Core.dll", "/reference:System.Windows.Forms.dll", "/reference:System.Drawing.dll",
    "/reference:Microsoft.CSharp.dll", "/reference:System.Web.Extensions.dll", "/reference:System.ServiceProcess.dll"
)
$arguments += @(Get-ChildItem -LiteralPath $source -Filter *.cs | ForEach-Object { $_.FullName })
& $compiler $arguments
if ($LASTEXITCODE -ne 0) { throw "The executable build failed." }
Write-Output "Package folder: $package"
Write-Output "PyoDPI.exe SHA-256: $((Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash)"
