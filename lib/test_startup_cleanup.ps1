$ErrorActionPreference = "Stop"

$commonPath = Join-Path $PSScriptRoot "discord_common.ps1"
$mainPath = Join-Path $PSScriptRoot "discord_smart.ps1"
$uninstallPath = Join-Path $PSScriptRoot "uninstall.ps1"

foreach ($path in @($commonPath, $mainPath, $uninstallPath)) {
    $tokens = $null
    $parseErrors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count -gt 0) { throw "$path parse edilemiyor: $($parseErrors | Out-String)" }
}

$mainTokens = $null
$mainErrors = $null
$mainAst = [System.Management.Automation.Language.Parser]::ParseFile($mainPath, [ref]$mainTokens, [ref]$mainErrors)
$testableFunctions = @("Get-Median", "Get-LatestDiscordExecutable", "Measure-DiscordConnectivity", "Get-SavedStrategy", "Assert-NoForeignGoodbyeDPI", "Assert-SupportedEnvironment", "Assert-BinaryIntegrity", "Run-Calibration")
$functionAsts = $mainAst.FindAll({
    param($node)
    $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
    $testableFunctions -contains $node.Name
}, $true)
if ($functionAsts.Count -ne $testableFunctions.Count) { throw "Ana betikte test edilecek fonksiyonlar bulunamadi." }
$functionAsts | ForEach-Object { Invoke-Expression $_.Extent.Text }

. $commonPath

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function Start-Sleep { param($Seconds, $Milliseconds) }

Assert-SupportedEnvironment
Assert-BinaryIntegrity -Architecture "x86_64" -LibraryDirectory $PSScriptRoot

# Runtime files must fall back to a package-owned directory when all configured candidates are invalid.
$runtimeTestRoot = Join-Path $PSScriptRoot ("runtime test {0}" -f [guid]::NewGuid().ToString("N"))
$runtimeFallback = Join-Path $runtimeTestRoot "fallback"
$invalidRuntime = Join-Path $runtimeTestRoot "missing\temp"
try {
    $selectedRuntime = Get-WritableRuntimeDirectory -FallbackDirectory $runtimeFallback -CandidateDirectory @($invalidRuntime)
    Assert-True (Test-PathEqual $selectedRuntime $runtimeFallback) "Runtime fallback was not selected for an invalid TEMP path."

    $cleanupProbe = Join-Path $runtimeFallback "cleanup probe.txt"
    [System.IO.File]::WriteAllText($cleanupProbe, "test")
    Remove-FilesSafely -Path @($cleanupProbe, $invalidRuntime) | Out-Null
    Assert-True (-not [System.IO.File]::Exists($cleanupProbe)) "Safe temporary-file cleanup did not remove an existing file."
}
finally {
    Remove-Item -LiteralPath $runtimeTestRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# Paket yalnizca ayni dosya yolundan calisan GoodbyeDPI islemini durdurmali.
$packageExe = Join-Path $PSScriptRoot "x86_64\goodbyedpi.exe"
$foreignExe = "C:\Tools\OtherApp\goodbyedpi.exe"
$script:fakeProcesses = @(
    [pscustomobject]@{ Id = 101; Path = $packageExe },
    [pscustomobject]@{ Id = 202; Path = $foreignExe }
)
$script:stoppedProcessIds = @()
function Get-Process {
    [CmdletBinding()]
    param([string]$Name)
    return $script:fakeProcesses
}
function Stop-Process {
    [CmdletBinding()]
    param([int]$Id, [switch]$Force)
    $script:stoppedProcessIds += $Id
}

Stop-PackageGoodbyeDPI -ExecutablePath $packageExe | Out-Null
Assert-True ($script:stoppedProcessIds.Count -eq 1 -and $script:stoppedProcessIds[0] -eq 101) `
    "Yabanci GoodbyeDPI islemi de durduruldu."
$script:fakeProcesses = @([pscustomobject]@{ Id = 202; Path = $foreignExe })
$foreignProcessBlocked = $false
try { Assert-NoForeignGoodbyeDPI } catch { $foreignProcessBlocked = $true }
Assert-True $foreignProcessBlocked "Yabanci GoodbyeDPI calisirken yeni oturuma izin verildi."

# Yalnizca paketin yoluna ait ve STOPPED durumundaki servis kaydi silinmeli.
$script:driverStates = @{ WinDivert = 1; WinDivert14 = 1 }
$script:driverDeletes = @()
$script:driverStops = @()
function Get-ServiceImagePath {
    param([string]$ServiceName)
    if ($ServiceName -eq "WinDivert") { return "\??\$PSScriptRoot\x86_64\WinDivert64.sys" }
    return "\??\C:\Tools\OtherApp\WinDivert64.sys"
}
function sc.exe {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Arguments)
    $operation = $Arguments[0]
    $serviceName = $Arguments[1]
    switch ($operation) {
        "query" {
            $state = $script:driverStates[$serviceName]
            if ($state -eq 0) { $global:LASTEXITCODE = 1060 }
            else { $global:LASTEXITCODE = 0; "STATE              : $state" }
        }
        "delete" {
            $script:driverDeletes += $serviceName
            $script:driverStates[$serviceName] = 0
            $global:LASTEXITCODE = 0
        }
        "stop" {
            $script:driverStops += $serviceName
            $script:driverStates[$serviceName] = 1
            $global:LASTEXITCODE = 0
        }
        default { throw "Beklenmeyen sc.exe islemi: $operation" }
    }
}

Remove-StoppedPackageWinDivertServices -LibraryDirectory $PSScriptRoot -WaitSeconds 0
Assert-True (@($script:driverDeletes) -contains "WinDivert") "Pakete ait durmus WinDivert kaydi silinmedi."
Assert-True (@($script:driverDeletes) -notcontains "WinDivert14") "Yabanci WinDivert14 kaydi silindi."

$foreignDriverBlocked = $false
try { Assert-NoForeignWinDivertServices -LibraryDirectory $PSScriptRoot } catch { $foreignDriverBlocked = $true }
Assert-True $foreignDriverBlocked "A foreign WinDivert service was not blocked during preflight."

$script:driverStates.WinDivert = 4
$script:driverDeletes = @()
Remove-StoppedPackageWinDivertServices -LibraryDirectory $PSScriptRoot -WaitSeconds 0
Assert-True ($script:driverDeletes.Count -eq 0) "Calisan WinDivert servisi zorla silindi."

$script:driverStates.WinDivert = 4
$script:driverDeletes = @()
$script:driverStops = @()
Remove-StoppedPackageWinDivertServices -LibraryDirectory $PSScriptRoot -WaitSeconds 1 -ForceStopOwned
Assert-True (@($script:driverStops) -contains "WinDivert") "Pakete ait WinDivert zorla durdurulmadi."
Assert-True (@($script:driverDeletes) -contains "WinDivert") "Zorla durdurulan WinDivert servis kaydi silinmedi."

# Isaretli hosts blogu kaldirilirken kullanici satirlari korunmali.
$sampleHosts = @(
    "127.0.0.1 localhost",
    "# kullanicinin discord notu",
    "1.2.3.4 custom.discord.example",
    $script:DiscordSmartHostsStart,
    "# Updated: 2026-01-01T00:00:00+03:00",
    "162.159.1.1 discord.com",
    "162.159.1.1 updates.discord.com",
    $script:DiscordSmartHostsEnd,
    "9.9.9.9 example.com"
)
$cleanedHosts = @(Remove-DiscordSmartHostsLines -Lines $sampleHosts)
Assert-True ($cleanedHosts -contains "# kullanicinin discord notu") "Kullanici yorumu silindi."
Assert-True ($cleanedHosts -contains "1.2.3.4 custom.discord.example") "Kullanici host kaydi silindi."
Assert-True ($cleanedHosts -notcontains "162.159.1.1 discord.com") "Yonetilen hosts blogu kaldirilmadi."

# Eski surum gecisi yalnizca bilinen baslik varsa kesin domain satirlarini temizlemeli.
$legacyHosts = @(
    "# kullanicinin discord notu",
    $script:DiscordSmartLegacyHeader,
    "162.159.1.1 discord.com",
    "162.159.1.1 updates.discord.com",
    "1.2.3.4 custom.discord.example"
)
$cleanedLegacy = @(Remove-DiscordSmartHostsLines -Lines $legacyHosts -MigrateLegacy)
Assert-True ($cleanedLegacy -contains "# kullanicinin discord notu") "Eski surum gecisi kullanici yorumunu sildi."
Assert-True ($cleanedLegacy -contains "1.2.3.4 custom.discord.example") "Eski surum gecisi ozel domaini sildi."
Assert-True ($cleanedLegacy -notcontains "162.159.1.1 discord.com") "Eski uygulama kaydi temizlenmedi."

$fingerprintHosts = @(
    "162.159.1.1 discord.com",
    "162.159.1.1 gateway.discord.gg",
    "162.159.1.1 cdn.discordapp.com",
    "162.159.1.1 discordapp.com",
    "162.159.1.1 media.discordapp.net",
    "162.159.1.1 updates.discord.com",
    "1.2.3.4 custom.discord.example",
    "9.9.9.9 user.example"
)
$cleanedFingerprint = @(Remove-DiscordSmartHostsLines -Lines $fingerprintHosts -MigrateLegacy)
Assert-True ($cleanedFingerprint -contains "1.2.3.4 custom.discord.example") "Basliksiz eski surum gecisi ozel domaini sildi."
Assert-True ($cleanedFingerprint -contains "9.9.9.9 user.example") "Basliksiz eski surum gecisi ilgisiz kaydi sildi."
Assert-True ($cleanedFingerprint -notcontains "162.159.1.1 discord.com") "Basliksiz eski uygulama parmak izi temizlenmedi."

$singleUserDiscordEntry = @("1.2.3.4 discord.com", "9.9.9.9 user.example")
$preservedSingleEntry = @(Remove-DiscordSmartHostsLines -Lines $singleUserDiscordEntry -MigrateLegacy)
Assert-True ($preservedSingleEntry -contains "1.2.3.4 discord.com") "Tekil kullanici Discord kaydi yanlislikla silindi."

# Atomik yazma ve kaldirma gecici bir hosts dosyasi uzerinde dogrulanir.
$testDirectory = Join-Path $PSScriptRoot ("discord-smart-test-{0}" -f [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
try {
    $testHostsFile = Join-Path $testDirectory "hosts"
    [System.IO.File]::WriteAllLines($testHostsFile, @("127.0.0.1 localhost", "5.6.7.8 user.example"))
    $map = @{}
    foreach ($domain in $script:DiscordSmartManagedDomains) { $map[$domain] = "162.159.1.1" }
    Set-DiscordSmartHostsBlock -HostsFile $testHostsFile -AddressMap $map
    $written = @(Get-Content -LiteralPath $testHostsFile)
    Assert-True (Test-DiscordSmartHostsBlockPresent $written) "Yonetilen hosts blogu yazilmadi."
    Assert-True ($written -contains "5.6.7.8 user.example") "Atomik yazma kullanici kaydini bozdu."
    Assert-True (Remove-DiscordSmartHostsBlock -HostsFile $testHostsFile) "Yonetilen hosts blogu kaldirilamadi."
    $afterRemoval = @(Get-Content -LiteralPath $testHostsFile)
    Assert-True ($afterRemoval -contains "5.6.7.8 user.example") "Kaldirici kullanici kaydini bozdu."

    $malformed = @("127.0.0.1 localhost", $script:DiscordSmartHostsStart, "5.6.7.8 user.example")
    [System.IO.File]::WriteAllLines($testHostsFile, $malformed)
    $malformedRejected = $false
    try { Set-DiscordSmartHostsBlock -HostsFile $testHostsFile -AddressMap $map } catch { $malformedRejected = $true }
    Assert-True $malformedRejected "Eksik bitis isaretli hosts blogu kabul edildi."
    $afterMalformedAttempt = @(Get-Content -LiteralPath $testHostsFile)
    Assert-True (($afterMalformedAttempt -join "`n") -eq ($malformed -join "`n")) "Bozuk hosts blogu reddedilirken dosya degisti."
}
finally {
    Remove-Item -LiteralPath $testDirectory -Recurse -Force -ErrorAction SilentlyContinue
}

# Baslaticilar hem UAC hem de ana PowerShell cikis kodunu denetlemeli.
foreach ($launcherName in @("discord_smart.cmd", "discord_recalibrate.cmd")) {
    $launcherPath = Join-Path (Split-Path $PSScriptRoot) $launcherName
    $launcherText = Get-Content -LiteralPath $launcherPath -Raw
    $errorChecks = [regex]::Matches($launcherText, "IF (?:%ERRORLEVEL% NEQ 0|ERRORLEVEL 1)").Count
    if ($errorChecks -lt 2) { throw "$launcherName hata kontrolleri eksik." }
}

$uninstallText = Get-Content -LiteralPath (Join-Path (Split-Path $PSScriptRoot) "DiscorDPI_Uninstall.cmd") -Raw
Assert-True ($uninstallText -notmatch "rmdir /s /q") "Eski genis kapsamli CMD kaldiricisi hala kullaniliyor."

$uninstallSource = Get-Content -LiteralPath $uninstallPath -Raw
$mainSource = Get-Content -LiteralPath $mainPath -Raw
$domainSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot "discord_domains.txt")
Assert-True ($domainSource -contains "updates.discord.com") "The updater domain is missing from the GoodbyeDPI blacklist."
Assert-True ($mainSource -notmatch '\$env:(TEMP|TMP)') "The main launcher still depends directly on TEMP or TMP."
Assert-True ($uninstallSource -notmatch '\$env:(TEMP|TMP)') "The uninstaller still depends directly on TEMP or TMP."
Assert-True ($uninstallSource -match 'Get-WritableRuntimeDirectory') "The uninstaller does not use the safe runtime-directory resolver."
$cleanupMatch = [regex]::Match($uninstallSource, '(?s)\$cleanupSource\s*=\s*@''\r?\n(.*?)\r?\n''@')
Assert-True $cleanupMatch.Success "Gecikmeli kaldirma betigi bulunamadi."
$cleanupTokens = $null
$cleanupErrors = $null
[void][System.Management.Automation.Language.Parser]::ParseInput(
    $cleanupMatch.Groups[1].Value, [ref]$cleanupTokens, [ref]$cleanupErrors
)
Assert-True ($cleanupErrors.Count -eq 0) "Gecikmeli kaldirma betiginde sozdizimi hatasi var."

Assert-True ((Get-Median @(10, 100, 20)) -eq 20) "Tek sayili medyan hesabi yanlis."
Assert-True ((Get-Median @(10, 20, 30, 40)) -eq 25) "Cift sayili medyan hesabi yanlis."

# Kalibrasyon her hedefte 2/3 cogunluk ve birlesik medyan kullanmali.
$testEndpoints = @(
    @{ Name = "API"; Uri = "test://api"; Required = $true },
    @{ Name = "Gateway"; Uri = "test://gateway"; Required = $true },
    @{ Name = "CDN"; Uri = "test://cdn"; Required = $true },
    @{ Name = "Updater"; Uri = "test://updater"; Required = $false }
)
$script:failedEndpoint = $null
$script:failFirstEndpoint = $null
$script:attemptsByUri = @{}
$script:probeNumber = 0
function Invoke-EndpointProbe {
    param([string]$Uri)
    $script:probeNumber++
    if (-not $script:attemptsByUri.ContainsKey($Uri)) { $script:attemptsByUri[$Uri] = 0 }
    $script:attemptsByUri[$Uri]++
    if ($Uri -eq $script:failedEndpoint) {
        return [pscustomobject]@{ Success = $false; TimeMs = -1; Detail = "mock failure" }
    }
    if ($Uri -eq $script:failFirstEndpoint -and $script:attemptsByUri[$Uri] -eq 1) {
        return [pscustomobject]@{ Success = $false; TimeMs = -1; Detail = "transient failure" }
    }
    return [pscustomobject]@{ Success = $true; TimeMs = [long](10 + $script:probeNumber); Detail = 200 }
}
function Log { param([string]$Message) }
function Get-MachineBinding { return "test-binding" }

$healthyMeasurement = Measure-DiscordConnectivity -Attempts 3
Assert-True $healthyMeasurement.Success "Tum endpointler basariliyken kalibrasyon basarisiz sayildi."
Assert-True ($healthyMeasurement.SuccessCount -eq 12) "Kalibrasyon basari sayisini yanlis hesapladi."

$script:failedEndpoint = "test://updater"
$script:probeNumber = 0
$optionalFailureMeasurement = Measure-DiscordConnectivity -Attempts 3
Assert-True $optionalFailureMeasurement.Success "An optional updater failure rejected an otherwise healthy strategy."

$script:failedEndpoint = "test://api"
$script:probeNumber = 0
$failedMeasurement = Measure-DiscordConnectivity -Attempts 3
Assert-True (-not $failedMeasurement.Success) "A failed required API endpoint was accepted."

$script:failedEndpoint = $null
$script:failFirstEndpoint = "test://api"
$script:attemptsByUri = @{}
$script:probeNumber = 0
$transientMeasurement = Measure-DiscordConnectivity -Attempts 2 -RequiredSuccesses 1
Assert-True $transientMeasurement.Success "A single transient screening failure rejected a healthy strategy."

# Iki asamali kalibrasyon tum stratejileri bir kez, yalnizca en iyi ucu iki tur dogrulamali.
$calibrationFile = Join-Path $PSScriptRoot ("discord-calibration-test-{0}.json" -f [guid]::NewGuid().ToString("N"))
$strategyFile = $calibrationFile
$script:utf8NoBom = [System.Text.UTF8Encoding]::new($false)
$strategies = @(
    @{ Name = "S1"; Args = "a1" },
    @{ Name = "S2"; Args = "a2" },
    @{ Name = "S3"; Args = "a3" },
    @{ Name = "S4"; Args = "a4" }
)
$script:activeStrategy = $null
$script:calibrationMeasurements = 0
function Stop-GoodbyeDPI {}
function Start-GoodbyeDPI {
    param([string]$Arguments)
    $script:activeStrategy = $Arguments
    return [pscustomobject]@{ Id = 1 }
}
function Measure-DiscordConnectivity {
    param([int]$Attempts, [int]$RequiredSuccesses, [switch]$WriteDetails)
    $script:calibrationMeasurements++
    $base = @{ a1 = 40; a2 = 20; a3 = 30; a4 = 50 }[$script:activeStrategy]
    if ($Attempts -eq 3 -and $script:activeStrategy -eq "a3") { $base = 15 }
    return [pscustomobject]@{
        Success = $true; SuccessCount = 4 * $Attempts; AttemptCount = 4 * $Attempts
        MedianMs = $base; JitterMs = 2; Endpoints = @()
    }
}
try {
    $calibrationWinner = Run-Calibration
    Assert-True ($script:calibrationMeasurements -eq 7) "Iki asamali kalibrasyon beklenmeyen sayida olcum yapti."
    Assert-True ($calibrationWinner.Name -eq "S3") "Final dogrulama sonucu dogru stratejiyi secmedi."
    $calibrationJson = Get-Content -LiteralPath $calibrationFile -Raw | ConvertFrom-Json
    Assert-True ([int]$calibrationJson.schema_version -eq 3) "Yeni kalibrasyon semasi kaydedilmedi."
}
finally {
    Remove-Item -LiteralPath $calibrationFile -Force -ErrorAction SilentlyContinue
}

# Kayitli strateji adi kadar argumanlari da izin verilen listeyle eslesmeli.
$strategyTestFile = Join-Path $PSScriptRoot ("discord-strategy-test-{0}.json" -f [guid]::NewGuid().ToString("N"))
$strategyFile = $strategyTestFile
$strategies = @(@{ Name = "Allowed"; Args = "-5 --set-ttl 3" })
try {
    [System.IO.File]::WriteAllText($strategyFile, '{"schema_version":3,"machine_binding":"test-binding","best_strategy":"Allowed","best_args":"-5 --set-ttl 3"}')
    Assert-True ((Get-SavedStrategy).Name -eq "Allowed") "Gecerli kayitli strateji reddedildi."
    [System.IO.File]::WriteAllText($strategyFile, '{"schema_version":3,"machine_binding":"test-binding","best_strategy":"Allowed","best_args":"--unexpected"}')
    Assert-True ($null -eq (Get-SavedStrategy)) "Beklenmeyen strateji argumani kabul edildi."
    [System.IO.File]::WriteAllText($strategyFile, '{"schema_version":3,"machine_binding":"another-machine","best_strategy":"Allowed","best_args":"-5 --set-ttl 3"}')
    Assert-True ($null -eq (Get-SavedStrategy)) "Baska bilgisayara ait kalibrasyon kabul edildi."
}
finally {
    Remove-Item -LiteralPath $strategyTestFile -Force -ErrorAction SilentlyContinue
}

# Discord app-* klasorleri metinsel degil semantik surum olarak siralanmali.
$oldLocalAppData = $env:LOCALAPPDATA
$versionTestRoot = Join-Path $PSScriptRoot ("discord-version-test-{0}" -f [guid]::NewGuid().ToString("N"))
try {
    $env:LOCALAPPDATA = $versionTestRoot
    foreach ($version in @("1.0.999", "1.0.1000")) {
        $directory = Join-Path $versionTestRoot "Discord\app-$version"
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
        New-Item -ItemType File -Path (Join-Path $directory "Discord.exe") -Force | Out-Null
    }
    $latestExecutable = Get-LatestDiscordExecutable
    Assert-True ($latestExecutable -like "*app-1.0.1000\Discord.exe") "Discord surumu semantik olarak siralanmadi."
}
finally {
    $env:LOCALAPPDATA = $oldLocalAppData
    Remove-Item -LiteralPath $versionTestRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# Gecikmeli kaldirici paket dosyalarini silmeli, yabanci dosyayi korumali.
$cleanupTestRoot = Join-Path $PSScriptRoot ("discord cleanup test {0}" -f [guid]::NewGuid().ToString("N"))
$cleanupTestScript = Join-Path $PSScriptRoot ("discord cleanup test {0}.ps1" -f [guid]::NewGuid().ToString("N"))
try {
    New-Item -ItemType Directory -Path (Join-Path $cleanupTestRoot "lib") -Force | Out-Null
    New-Item -ItemType File -Path (Join-Path $cleanupTestRoot "lib\owned.bin") -Force | Out-Null
    foreach ($name in @("BENI_OKU.txt", "discord_smart.cmd", "discord_recalibrate.cmd", "DiscorDPI_Uninstall.cmd", "foreign.txt")) {
        New-Item -ItemType File -Path (Join-Path $cleanupTestRoot $name) -Force | Out-Null
    }
    [System.IO.File]::WriteAllText($cleanupTestScript, $cleanupMatch.Groups[1].Value)
    $cleanupArguments = @(
        "-NoProfile", "-ExecutionPolicy", "Bypass",
        "-File", "`"$cleanupTestScript`"",
        "-ParentId", "2147483647",
        "-PackageRoot", "`"$cleanupTestRoot`""
    )
    $cleanupProcess = Start-Process -FilePath "powershell.exe" -ArgumentList $cleanupArguments -Wait -PassThru
    Assert-True ($cleanupProcess.ExitCode -eq 0) "Gecikmeli kaldirici alt sureci hata verdi."
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $cleanupTestRoot "lib"))) "Kaldirici lib klasorunu silmedi."
    Assert-True (Test-Path -LiteralPath (Join-Path $cleanupTestRoot "foreign.txt")) "Kaldirici yabanci dosyayi sildi."
    Assert-True (Test-Path -LiteralPath $cleanupTestRoot) "Kaldirici yabanci dosya varken ana klasoru sildi."
}
finally {
    Remove-Item -LiteralPath $cleanupTestScript -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $cleanupTestRoot -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "PASS: syntax, portable runtime fallback, binary integrity, driver ownership, calibration, hosts management, uninstall and launchers."
