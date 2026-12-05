#Requires -RunAsAdministrator
# Discord Smart Bypass - guvenli, kendi kendini kalibre eden Discord DPI bypass
param(
    [switch]$ForceRecalibrate,
    [switch]$GuiMode,
    [string]$ExternalStopEventName,
    [string]$ExternalReadyEventName,
    [int]$OwnerProcessId = 0,
    [string]$DataDirectory
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$arch = if ([Environment]::Is64BitOperatingSystem) { "x86_64" } else { "x86" }
$gdpiExe = Join-Path $scriptDir "$arch\goodbyedpi.exe"
$blacklist = Join-Path $scriptDir "discord_domains.txt"
$strategyFile = Join-Path $scriptDir "discord_strategy.json"
$logFile = Join-Path $scriptDir "discord_log.txt"
$commonFile = Join-Path $scriptDir "discord_common.ps1"
if ($GuiMode) {
    [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
    if ([string]::IsNullOrWhiteSpace($DataDirectory)) { throw "The GUI data directory is required." }
    [void][System.IO.Directory]::CreateDirectory($DataDirectory)
    $strategyFile = Join-Path $DataDirectory "discord_strategy.json"
    $logFile = Join-Path $DataDirectory "discord_log.txt"
}
$script:ownedGoodbyeDpiPid = $null
$script:utf8NoBom = [System.Text.UTF8Encoding]::new($false)

if (-not (Test-Path -LiteralPath $commonFile)) {
    throw "Ortak yardimci dosya bulunamadi: $commonFile"
}
. $commonFile
. (Join-Path $scriptDir "discord_tray_session.ps1")

$runtimeDirectory = Get-WritableRuntimeDirectory -FallbackDirectory (Join-Path $scriptDir "runtime")
$script:gdpiOutFile = Join-Path $runtimeDirectory "discord-smart-gdpi-$PID.out.txt"
$script:gdpiErrFile = Join-Path $runtimeDirectory "discord-smart-gdpi-$PID.err.txt"
$fallbackLogFile = Join-Path $runtimeDirectory "discord-smart.log"

function Log {
    param([string]$Message)
    Assert-TerminalRunning
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    $line = "[$timestamp] $Message"
    Write-Host $line
    try {
        [System.IO.File]::AppendAllText($logFile, "$line`r`n", $script:utf8NoBom)
    }
    catch {
        try { [System.IO.File]::AppendAllText($fallbackLogFile, "$line`r`n", $script:utf8NoBom) } catch {}
    }
}

$script:logger = { param($Message) Log $Message }

function Assert-RequiredFiles {
    $requiredFiles = @(
        $gdpiExe,
        $blacklist,
        $commonFile,
        (Join-Path $scriptDir "$arch\WinDivert.dll"),
        (Join-Path $scriptDir "$arch\$(if ($arch -eq 'x86_64') { 'WinDivert64.sys' } else { 'WinDivert32.sys' })")
    )
    $missing = @($requiredFiles | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
    if ($missing.Count -gt 0) {
        throw "Gerekli dosyalar eksik: $($missing -join ', ')"
    }
}

function Assert-BinaryIntegrity {
    param(
        [Parameter(Mandatory = $true)][string]$Architecture,
        [Parameter(Mandatory = $true)][string]$LibraryDirectory
    )

    $expected = if ($Architecture -eq "x86_64") {
        @(
            @{ RelativePath = "x86_64\goodbyedpi.exe"; Hash = "8D412B094BB9C137FF25BA9A794D1122ECC84BB776DEBFF6C249723A13CC31CD" },
            @{ RelativePath = "x86_64\WinDivert.dll"; Hash = "6110BFA44667405179C3E15E12AF1B62037E447ED59B054B19042032995E6C7E" },
            @{ RelativePath = "x86_64\WinDivert64.sys"; Hash = "E69B5BA3F0CD6CFB2983E442636E7F0B342B61B15264B0328317D4559C82CF50" }
        )
    }
    else {
        @(
            @{ RelativePath = "x86\goodbyedpi.exe"; Hash = "66E202C9FCE9E769E2BC791B7FD6F56F21EAB59F607F4ED0724E0C68C430DD1F" },
            @{ RelativePath = "x86\WinDivert.dll"; Hash = "625FFDD95BFABFF32D0E8A95BEABCD303C01C8BBA73B90402D4E84D6E15DD8E5" },
            @{ RelativePath = "x86\WinDivert32.sys"; Hash = "29CA5CEB59C9C6993A349E82B1FD46078E6F8A302764153AB84FA22E382FCDCA" }
        )
    }

    foreach ($entry in $expected) {
        $path = Join-Path $LibraryDirectory $entry.RelativePath
        $actualHash = (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash
        if (-not [string]::Equals($actualHash, $entry.Hash, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Binary integrity check failed: $path. Restore the original package; do not run a modified or partially quarantined binary."
        }
    }
}

function Assert-SupportedEnvironment {
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        throw "This package supports Windows only."
    }
    if ($PSVersionTable.PSVersion.Major -lt 5) {
        throw "Windows PowerShell 5.1 or newer is required."
    }

    $osArchitecture = $null
    try { $osArchitecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() }
    catch {
        # RuntimeInformation is unavailable on some older .NET installations; file validation remains authoritative.
    }
    if ($osArchitecture -eq "Arm64") {
        throw "Windows on ARM is not supported by the bundled WinDivert driver. Use an x64 or x86 Windows PC."
    }
}

function Stop-GoodbyeDPI {
    if ($script:ownedGoodbyeDpiPid) {
        $ownedProcess = Get-Process -Id $script:ownedGoodbyeDpiPid -ErrorAction SilentlyContinue
        if ($ownedProcess) {
            try {
                Stop-Process -Id $script:ownedGoodbyeDpiPid -Force -ErrorAction Stop
                Log "Bu oturumun baslattigi GoodbyeDPI durduruldu (PID $script:ownedGoodbyeDpiPid)."
            }
            catch {
                # The process may exit on its own (for example after Ctrl+C) between lookup and stop.
                if (Get-Process -Id $script:ownedGoodbyeDpiPid -ErrorAction SilentlyContinue) { throw }
                Log "Bu oturumun baslattigi GoodbyeDPI zaten kapanmisti (PID $script:ownedGoodbyeDpiPid)."
            }
        }
        $script:ownedGoodbyeDpiPid = $null
    }
    Stop-PackageGoodbyeDPI -ExecutablePath $gdpiExe -Logger $script:logger | Out-Null
    Remove-StoppedPackageWinDivertServices -LibraryDirectory $scriptDir -Logger $script:logger -WaitSeconds 4 -ForceStopOwned
}

function Assert-NoForeignGoodbyeDPI {
    $remaining = @(Get-Process -Name "goodbyedpi" -ErrorAction SilentlyContinue)
    if ($remaining.Count -gt 0) {
        $processIds = @($remaining | ForEach-Object { $_.Id }) -join ", "
        throw "Baska bir GoodbyeDPI oturumu calisiyor (PID: $processIds). Diger paketin penceresini kapatip yeniden deneyin; bu uygulama yabanci sureci zorla kapatmaz."
    }
}

function Start-GoodbyeDPI {
    param([Parameter(Mandatory = $true)][string]$Arguments)

    $fullArguments = "$Arguments --blacklist `"$blacklist`""
    Log "Baslatiliyor: goodbyedpi.exe $fullArguments"
    Remove-FilesSafely -Path @($script:gdpiOutFile, $script:gdpiErrFile) -Logger $script:logger | Out-Null

    try {
        $process = Start-Process -FilePath $gdpiExe -ArgumentList $fullArguments -PassThru -NoNewWindow `
            -RedirectStandardOutput $script:gdpiOutFile -RedirectStandardError $script:gdpiErrFile
    }
    catch {
        Log "HATA: GoodbyeDPI baslatilamadi: $($_.Exception.Message)"
        return $null
    }

    Start-Sleep -Milliseconds 1200
    if ($process.HasExited) {
        $exitCode = $process.ExitCode
        $details = @(Get-Content -LiteralPath $script:gdpiErrFile -Tail 4 -ErrorAction SilentlyContinue | Where-Object { $_ }) -join " | "
        Log "HATA: GoodbyeDPI hemen kapandi (exit code: $exitCode). $details"
        return $null
    }
    $script:ownedGoodbyeDpiPid = $process.Id
    return $process
}

function Resolve-DiscordIPv4 {
    param([Parameter(Mandatory = $true)][string]$Domain)

    $encodedDomain = [uri]::EscapeDataString($Domain)
    for ($attempt = 1; $attempt -le 2; $attempt++) {
        try {
            $response = Invoke-RestMethod -Uri "https://cloudflare-dns.com/dns-query?name=$encodedDomain&type=A" `
                -Headers @{ "accept" = "application/dns-json" } -TimeoutSec 10 -ErrorAction Stop
            foreach ($answer in @($response.Answer | Where-Object { $_.type -eq 1 })) {
                $parsed = $null
                if ([System.Net.IPAddress]::TryParse([string]$answer.data, [ref]$parsed) -and
                    $parsed.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork) {
                    return $parsed.ToString()
                }
            }
        }
        catch {
            if ($attempt -eq 2) { Log "UYARI: $Domain DoH sorgusu basarisiz: $($_.Exception.Message)" }
        }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

function Set-DNS {
    $hostsFile = "$env:windir\System32\drivers\etc\hosts"
    Log "Discord hosts blogu guvenli bicimde yenileniyor..."

    $addressMap = @{}
    $resolutionDomains = @(
        "discord.com",
        "gateway.discord.gg",
        "cdn.discordapp.com",
        "discordapp.com",
        "discordapp.net",
        "media.discordapp.net",
        "discord.media",
        "updates.discord.com"
    )

    foreach ($domain in $resolutionDomains) {
        $address = Resolve-DiscordIPv4 $domain
        if (-not $address) {
            Log "UYARI: Tum adresler dogrulanamadi; mevcut hosts blogu degistirilmedi."
            return $false
        }
        $addressMap[$domain] = $address
    }
    try {
        Set-DiscordSmartHostsBlock -HostsFile $hostsFile -AddressMap $addressMap
        ipconfig /flushdns | Out-Null
        Log "Discord hosts blogu atomik olarak guncellendi; updater yonlendirmesi dogrulandi."
        return $true
    }
    catch {
        Log "UYARI: Hosts dosyasi guncellenemedi; onceki icerik korundu: $($_.Exception.Message)"
        return $false
    }
}

$strategies = @(
    @{ Name = "Preset5_TTL5";       Args = "-5 --set-ttl 5" },
    @{ Name = "Preset5_TTL3";       Args = "-5 --set-ttl 3" },
    @{ Name = "Preset5_NoTTL";      Args = "-5" },
    @{ Name = "Preset9_TTL3";       Args = "-9 --set-ttl 3" },
    @{ Name = "Preset9_TTL5";       Args = "-9 --set-ttl 5" },
    @{ Name = "TTL3_Only";          Args = "--set-ttl 3" },
    @{ Name = "TTL5_Only";          Args = "--set-ttl 5" },
    @{ Name = "P9_FragSNI_TTL3";    Args = "-9 --frag-by-sni --set-ttl 3" },
    @{ Name = "P9_FakeGen_TTL3";    Args = "-9 --fake-gen 25 --fake-resend 3 --set-ttl 3" },
    @{ Name = "P9_NativeFrag_TTL3"; Args = "-9 --native-frag --set-ttl 3" },
    @{ Name = "P9_FragSNI_Chk";     Args = "-9 --frag-by-sni --wrong-chksum" },
    @{ Name = "P5_FragSNI_TTL5";    Args = "-5 --frag-by-sni --set-ttl 5" }
)
$fallbackStrategy = $strategies[0]
$testEndpoints = @(
    @{ Name = "API";     Uri = "https://discord.com/api/v10/gateway"; Required = $true },
    @{ Name = "Gateway"; Uri = "https://gateway.discord.gg/?v=10&encoding=json"; Required = $true },
    @{ Name = "CDN";     Uri = "https://cdn.discordapp.com/"; Required = $true },
    @{ Name = "Updater"; Uri = "https://updates.discord.com/"; Required = $false }
)

function Get-Median {
    param([long[]]$Values)
    if (-not $Values -or $Values.Count -eq 0) { return -1 }
    $sorted = @($Values | Sort-Object)
    $middle = [int][Math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { return [long]$sorted[$middle] }
    return [long][Math]::Round(($sorted[$middle - 1] + $sorted[$middle]) / 2.0)
}

function Invoke-EndpointProbe {
    param([Parameter(Mandatory = $true)][string]$Uri)

    Assert-TerminalRunning
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $response = $null
    try {
        $request = [System.Net.HttpWebRequest]::CreateHttp($Uri)
        $request.Method = "GET"
        $request.Timeout = 10000
        $request.ReadWriteTimeout = 10000
        $request.KeepAlive = $false
        $request.AllowAutoRedirect = $false
        $request.UserAgent = "Discord-Smart-Bypass/1.0"
        $response = $request.GetResponse()
        $stopwatch.Stop()
        return [pscustomobject]@{ Success = $true; TimeMs = $stopwatch.ElapsedMilliseconds; Detail = [int]$response.StatusCode }
    }
    catch [System.Net.WebException] {
        $stopwatch.Stop()
        if ($_.Exception.Response) {
            $response = $_.Exception.Response
            return [pscustomobject]@{ Success = $true; TimeMs = $stopwatch.ElapsedMilliseconds; Detail = [int]$response.StatusCode }
        }
        return [pscustomobject]@{ Success = $false; TimeMs = -1; Detail = $_.Exception.Status.ToString() }
    }
    catch {
        $stopwatch.Stop()
        return [pscustomobject]@{ Success = $false; TimeMs = -1; Detail = $_.Exception.Message }
    }
    finally {
        if ($response) { try { $response.Close() } catch {} }
    }
}

function Measure-DiscordConnectivity {
    param(
        [int]$Attempts = 3,
        [int]$RequiredSuccesses = 0,
        [switch]$WriteDetails
    )

    $allTimes = New-Object System.Collections.Generic.List[long]
    $endpointJitters = New-Object System.Collections.Generic.List[long]
    $endpointResults = @()
    $totalSuccesses = 0
    $totalAttempts = $testEndpoints.Count * $Attempts

    foreach ($endpoint in $testEndpoints) {
        $isRequired = if ($endpoint.ContainsKey("Required")) { [bool]$endpoint.Required } else { $true }
        $times = New-Object System.Collections.Generic.List[long]
        $failures = New-Object System.Collections.Generic.List[string]
        for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
            $probe = Invoke-EndpointProbe -Uri $endpoint.Uri
            if ($probe.Success) {
                $times.Add([long]$probe.TimeMs)
                $allTimes.Add([long]$probe.TimeMs)
                $totalSuccesses++
            } else {
                $failures.Add([string]$probe.Detail)
            }
            Start-Sleep -Milliseconds 250
        }

        $minimumSuccesses = if ($RequiredSuccesses -gt 0) {
            [Math]::Min($Attempts, $RequiredSuccesses)
        }
        else {
            [Math]::Max(1, [Math]::Ceiling($Attempts * 2 / 3.0))
        }
        $passed = $times.Count -ge $minimumSuccesses
        $endpointResults += [pscustomobject]@{
            Name = $endpoint.Name
            Required = $isRequired
            Successes = $times.Count
            Attempts = $Attempts
            Passed = $passed
            MedianMs = Get-Median $times.ToArray()
            Failures = @($failures.ToArray())
        }
        if ($times.Count -gt 1) {
            $endpointJitters.Add([long](($times | Measure-Object -Maximum).Maximum - ($times | Measure-Object -Minimum).Minimum))
        } else {
            $endpointJitters.Add(0)
        }
        if ($WriteDetails) {
            $status = if ($passed) { "OK" } else { "BASARISIZ" }
            $role = if ($isRequired) { "required" } else { "optional" }
            $failureSummary = @($failures.ToArray() | Select-Object -Unique) -join ", "
            if ($failureSummary) { $failureSummary = "; errors: $failureSummary" }
            Log "  $($endpoint.Name): $($times.Count)/$Attempts, median $(Get-Median $times.ToArray())ms, $status ($role)$failureSummary"
        }
    }

    $passedAll = @($endpointResults | Where-Object { $_.Required -and -not $_.Passed }).Count -eq 0
    $median = Get-Median $allTimes.ToArray()
    $jitter = if ($endpointJitters.Count -gt 0) { ($endpointJitters | Measure-Object -Maximum).Maximum } else { 0 }

    return [pscustomobject]@{
        Success = $passedAll
        SuccessCount = $totalSuccesses
        AttemptCount = $totalAttempts
        MedianMs = $median
        JitterMs = [long]$jitter
        Endpoints = $endpointResults
    }
}

function Get-MachineBinding {
    $identity = $null
    try {
        $identity = [string](Get-ItemPropertyValue -LiteralPath "HKLM:\SOFTWARE\Microsoft\Cryptography" -Name "MachineGuid" -ErrorAction Stop)
    }
    catch {
        $identity = [Environment]::MachineName
    }

    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes("DiscordSmartBypass|$identity")
        return ([System.BitConverter]::ToString($sha256.ComputeHash($bytes))).Replace("-", "").ToLowerInvariant()
    }
    finally {
        $sha256.Dispose()
    }
}

function Get-SavedStrategy {
    if (-not (Test-Path -LiteralPath $strategyFile)) { return $null }
    try {
        $data = Get-Content -LiteralPath $strategyFile -Raw | ConvertFrom-Json
        if ([int]$data.schema_version -ne 3 -or [string]$data.machine_binding -ne (Get-MachineBinding)) {
            Log "Kalibrasyon kaydi bu bilgisayara veya guncel semaya ait degil; yeniden kalibrasyon yapilacak."
            return $null
        }
        $known = @($strategies | Where-Object {
            $_.Name -eq [string]$data.best_strategy -and $_.Args -eq [string]$data.best_args
        })
        if ($known.Count -ne 1) {
            Log "UYARI: Kayitli strateji izin verilen listeyle eslesmiyor; yeniden kalibrasyon yapilacak."
            return $null
        }
        Log "Kayitli strateji dogrulandi: $($known[0].Name)"
        return $known[0]
    }
    catch {
        Log "UYARI: Strateji dosyasi okunamadi; yeniden kalibrasyon yapilacak: $($_.Exception.Message)"
        return $null
    }
}

function Run-Calibration {
    Log "========== HIZLI KALIBRASYON BASLIYOR =========="
    Log "Asama 1/2: 12 strateji API, Gateway, CDN ve updater uzerinde ikiser kez taranacak."
    $screeningResults = @()
    $strategyNumber = 0

    foreach ($strategy in $strategies) {
        $strategyNumber++
        Log "--- Hizli tarama $strategyNumber/$($strategies.Count): $($strategy.Name) ---"
        Stop-GoodbyeDPI
        $process = Start-GoodbyeDPI $strategy.Args
        if (-not $process) {
            $screeningResults += [pscustomobject]@{ Name = $strategy.Name; Args = $strategy.Args; Stage = "screening"; Success = $false; SuccessCount = 0; AttemptCount = 8; MedianMs = -1; JitterMs = -1 }
            continue
        }

        try {
            $measurement = Measure-DiscordConnectivity -Attempts 2 -RequiredSuccesses 1 -WriteDetails
        }
        finally {
            Stop-GoodbyeDPI
        }
        $screeningResults += [pscustomobject]@{
            Name = $strategy.Name
            Args = $strategy.Args
            Stage = "screening"
            Success = $measurement.Success
            SuccessCount = $measurement.SuccessCount
            AttemptCount = $measurement.AttemptCount
            MedianMs = $measurement.MedianMs
            JitterMs = $measurement.JitterMs
        }
        $screenStatus = if ($measurement.Success) { "$($measurement.SuccessCount)/$($measurement.AttemptCount), medyan $($measurement.MedianMs)ms" } else { "BASARISIZ" }
        Log "  Hizli sonuc: $screenStatus"
    }

    $screeningSuccessful = @($screeningResults | Where-Object { $_.Success } | Sort-Object MedianMs, JitterMs)
    if ($screeningSuccessful.Count -eq 0) {
        Log "HATA: Hizli taramada gerekli API, Gateway ve CDN hedeflerini gecen strateji bulunamadi."
        return $null
    }

    $finalists = @($screeningSuccessful | Select-Object -First 3)
    Log "Asama 2/2: En iyi $($finalists.Count) aday ucer olcumle dogrulanacak: $($finalists.Name -join ', ')"
    $validationResults = @()
    foreach ($candidate in $finalists) {
        Log "--- Final dogrulama: $($candidate.Name) ---"
        Stop-GoodbyeDPI
        $process = Start-GoodbyeDPI $candidate.Args
        if (-not $process) {
            $validationResults += [pscustomobject]@{ Name = $candidate.Name; Args = $candidate.Args; Stage = "validation"; Success = $false; SuccessCount = 0; AttemptCount = 12; MedianMs = -1; JitterMs = -1 }
            continue
        }

        try {
            $measurement = Measure-DiscordConnectivity -Attempts 3 -WriteDetails
        }
        finally {
            Stop-GoodbyeDPI
        }
        $validationResults += [pscustomobject]@{
            Name = $candidate.Name
            Args = $candidate.Args
            Stage = "validation"
            Success = $measurement.Success
            SuccessCount = $measurement.SuccessCount
            AttemptCount = $measurement.AttemptCount
            MedianMs = $measurement.MedianMs
            JitterMs = $measurement.JitterMs
        }
    }

    $finalistNames = @($finalists | ForEach-Object { $_.Name })
    $results = @($screeningResults | Where-Object { $finalistNames -notcontains $_.Name }) + @($validationResults)
    Log "========== KALIBRASYON SONUCLARI =========="
    foreach ($result in ($results | Sort-Object @{ Expression = "SuccessCount"; Descending = $true }, @{ Expression = "MedianMs"; Ascending = $true })) {
        $status = if ($result.Success) { "$($result.SuccessCount)/$($result.AttemptCount), medyan $($result.MedianMs)ms, jitter $($result.JitterMs)ms [$($result.Stage)]" } else { "BASARISIZ [$($result.Stage)]" }
        Log "  $($result.Name.PadRight(20)) : $status"
    }

    $successful = @($validationResults | Where-Object { $_.Success })
    if ($successful.Count -eq 0) {
        Log "HATA: Finalist stratejilerin hicbiri iki turlu dogrulamayi gecemedi."
        return $null
    }

    $best = $successful | Sort-Object `
        @{ Expression = "SuccessCount"; Descending = $true }, `
        @{ Expression = "MedianMs"; Ascending = $true }, `
        @{ Expression = "JitterMs"; Ascending = $true } | Select-Object -First 1
    Log "EN IYI STRATEJI: $($best.Name) (medyan $($best.MedianMs)ms, jitter $($best.JitterMs)ms)"

    $saveData = [ordered]@{
        schema_version = 3
        machine_binding = Get-MachineBinding
        best_strategy = $best.Name
        best_args = $best.Args
        median_time_ms = $best.MedianMs
        jitter_ms = $best.JitterMs
        success_count = $best.SuccessCount
        attempt_count = $best.AttemptCount
        calibrated_at = (Get-Date).ToString("o")
        all_results = @($results | ForEach-Object {
            [ordered]@{
                name = $_.Name; args = $_.Args; success = $_.Success
                stage = $_.Stage
                success_count = $_.SuccessCount; attempt_count = $_.AttemptCount
                median_time_ms = $_.MedianMs; jitter_ms = $_.JitterMs
            }
        })
    }
    [System.IO.File]::WriteAllText($strategyFile, ($saveData | ConvertTo-Json -Depth 4), $script:utf8NoBom)
    Log "Kalibrasyon sonuclari kaydedildi: $strategyFile"
    return @{ Name = $best.Name; Args = $best.Args }
}

function Get-LatestDiscordExecutable {
    $discordRoot = Join-Path $env:LOCALAPPDATA "Discord"
    if (-not (Test-Path -LiteralPath $discordRoot -PathType Container)) { return $null }

    $candidates = foreach ($directory in @(Get-ChildItem -LiteralPath $discordRoot -Filter "app-*" -Directory -ErrorAction SilentlyContinue)) {
        $versionText = $directory.Name.Substring(4)
        $version = $null
        if ([version]::TryParse($versionText, [ref]$version)) {
            $executable = Join-Path $directory.FullName "Discord.exe"
            if (Test-Path -LiteralPath $executable -PathType Leaf) {
                [pscustomobject]@{ Version = $version; Path = $executable }
            }
        }
    }
    $latest = $candidates | Sort-Object Version -Descending | Select-Object -First 1
    if ($latest) { return $latest.Path }
    return $null
}

function Start-OrReuseDiscord {
    $existing = @(Get-Process -Name "Discord" -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        Log "Discord zaten calisiyor; kullanici islemlerine dokunulmadan mevcut oturum kullanilacak."
        return $true
    }

    $discordExecutable = Get-LatestDiscordExecutable
    if (-not $discordExecutable) { throw "Discord.exe bulunamadi. Discord kurulumunu kontrol edin." }

    Log "Discord baslatiliyor: $discordExecutable"
    $started = Start-Process -FilePath $discordExecutable -PassThru -ErrorAction Stop
    $deadline = (Get-Date).AddSeconds(15)
    do {
        Start-Sleep -Milliseconds 500
        $running = @(Get-Process -Name "Discord" -ErrorAction SilentlyContinue)
    } while ($running.Count -eq 0 -and (Get-Date) -lt $deadline)

    if ($running.Count -eq 0) {
        $exitDescription = if ($started.HasExited) { "exit code $($started.ExitCode)" } else { "15 saniyelik zaman asimi" }
        throw "Discord baslatilamadi ($exitDescription)."
    }
    Log "Discord basariyla baslatildi."
    return $true
}

function Start-ValidatedGoodbyeDPI {
    param([hashtable]$PreferredStrategy)

    $candidates = @($PreferredStrategy)
    if ($PreferredStrategy.Args -ne $fallbackStrategy.Args) { $candidates += $fallbackStrategy }

    foreach ($candidate in $candidates) {
        Stop-GoodbyeDPI
        $process = Start-GoodbyeDPI $candidate.Args
        if (-not $process) { continue }

        $health = Measure-DiscordConnectivity -Attempts 3 -WriteDetails
        if ($health.Success) {
            Log "Baglanti dogrulandi: $($candidate.Name) ($($health.SuccessCount)/$($health.AttemptCount), medyan $($health.MedianMs)ms)."
            return $process
        }
        Log "UYARI: $($candidate.Name) gerekli API/Gateway/CDN kontrollerini gecemedi."
    }
    return $null
}

$exitCode = 0
$cleanupDone = $false
try {
    Log ""
    Log "===== Discord Smart Bypass Baslatiliyor ====="
    Assert-SupportedEnvironment
    Start-TerminalTray
    Assert-RequiredFiles
    Assert-BinaryIntegrity -Architecture $arch -LibraryDirectory $scriptDir
    Log "Runtime directory: $runtimeDirectory"

    Log "Yalnizca bu pakete ait eski islemler ve servis kayitlari temizleniyor..."
    Stop-GoodbyeDPI
    Assert-NoForeignGoodbyeDPI
    Assert-NoForeignWinDivertServices -LibraryDirectory $scriptDir
    $dnsReady = Set-DNS

    $strategy = $null
    if (-not $ForceRecalibrate) { $strategy = Get-SavedStrategy }
    if (-not $strategy) {
        if ($ForceRecalibrate) { Log "Manuel kalibrasyon baslatiliyor..." } else { Log "Ilk veya gecersiz kayit nedeniyle kalibrasyon baslatiliyor..." }
        Write-Host ""
        Write-Host "  Kalibrasyon 12 stratejiyi API, Gateway, CDN ve updater uzerinde test edecek." -ForegroundColor Cyan
        Write-Host "  Hizli iki asamali islem genellikle 1-2 dakika surer." -ForegroundColor Cyan
        Write-Host ""
        if ([Environment]::UserInteractive -and -not $GuiMode) {
            Write-Host "  Baslamak icin Enter'a basin..." -ForegroundColor White
            Wait-TerminalCalibrationInput
        }
        $strategy = Run-Calibration
        if (-not $strategy) { throw "Kullanilabilir bir DPI stratejisi bulunamadi." }
    }

    $gdpiProcess = Start-ValidatedGoodbyeDPI -PreferredStrategy $strategy
    if (-not $gdpiProcess) { throw "GoodbyeDPI baslatildi ancak Discord baglantisi dogrulanamadi." }
    # DoH can be blocked before the bypass starts; retry once while GoodbyeDPI is running.
    if (-not $dnsReady) { [void](Set-DNS) }

    [void](Start-OrReuseDiscord)
    if ($GuiMode) { [void]$script:trayReady.Set() }
    Log "Minimize this window to keep running in the system tray. Use the tray menu to reopen or close it."
    Write-Host ""
    Write-Host "  [+] BAGLANTI KURULDU VE DOGRULANDI" -ForegroundColor Green
    Write-Host "  Bu pencereyi acik birakin; Discord kapaninca guvenli temizlik yapilacak." -ForegroundColor Yellow
    Write-Host ""

    do {
        for ($wait = 0; $wait -lt 20; $wait++) {
            Assert-TerminalRunning
            Start-Sleep -Milliseconds 250
        }
        $discordProcesses = @(Get-Process -Name "Discord" -ErrorAction SilentlyContinue)
    } while ($discordProcesses.Count -gt 0)
    Log "Discord kapandi; bu pakete ait GoodbyeDPI temizleniyor."
}
catch {
    $script:shutdownStarted = $true
    if ($script:trayStop -and $script:trayStop.WaitOne(0)) {
        Log "Terminal shutdown requested; stopping the bypass safely."
    } else {
    $exitCode = 1
    Log "KRITIK HATA: $($_.Exception.Message)"
    }
}
finally {
    $script:shutdownStarted = $true
    if (-not $cleanupDone) {
        $cleanupDone = $true
        try {
            Stop-GoodbyeDPI
            Log "Guvenli kapatma tamamlandi."
        }
        catch {
            Log "UYARI: Kapatma temizligi tamamlanamadi: $($_.Exception.Message)"
            $exitCode = 1
        }
        Remove-FilesSafely -Path @($script:gdpiOutFile, $script:gdpiErrFile) -Logger $script:logger | Out-Null
    }
    Stop-TerminalTray
}

if ($exitCode -ne 0 -and [Environment]::UserInteractive -and -not $GuiMode) {
    Write-Host "Application stopped with an error. Press Enter to close."
    Read-Host | Out-Null
}
exit $exitCode
