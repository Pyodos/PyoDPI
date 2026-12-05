$script:DiscordSmartHostsStart = "# BEGIN Discord Smart Bypass (managed)"
$script:DiscordSmartHostsEnd = "# END Discord Smart Bypass (managed)"
$script:DiscordSmartLegacyHeader = "# Discord Real IPs (Bypass ISP DNS Hijack)"
$script:DiscordSmartManagedDomains = @(
    "discord.com",
    "gateway.discord.gg",
    "cdn.discordapp.com",
    "discordapp.com",
    "discordapp.net",
    "media.discordapp.net",
    "discord.media",
    "updates.discord.com"
)

function Write-OptionalLog {
    param([scriptblock]$Logger, [string]$Message)
    if ($Logger) { & $Logger $Message }
}

function Get-NormalizedPath {
    param([Parameter(Mandatory = $true)][string]$Path)
    try {
        return [System.IO.Path]::GetFullPath($Path).TrimEnd("\")
    }
    catch {
        return $null
    }
}

function Test-PathEqual {
    param([string]$Left, [string]$Right)
    $leftPath = Get-NormalizedPath $Left
    $rightPath = Get-NormalizedPath $Right
    if (-not $leftPath -or -not $rightPath) { return $false }
    return [string]::Equals($leftPath, $rightPath, [System.StringComparison]::OrdinalIgnoreCase)
}

function Test-DirectoryWritable {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path) -or -not [System.IO.Directory]::Exists($Path)) {
        return $false
    }

    $probePath = Join-Path $Path ("discord-smart-write-test-{0}.tmp" -f [guid]::NewGuid().ToString("N"))
    $stream = $null
    try {
        $stream = [System.IO.File]::Open(
            $probePath,
            [System.IO.FileMode]::CreateNew,
            [System.IO.FileAccess]::Write,
            [System.IO.FileShare]::None
        )
        return $true
    }
    catch {
        return $false
    }
    finally {
        if ($stream) { $stream.Dispose() }
        try {
            if ([System.IO.File]::Exists($probePath)) { [System.IO.File]::Delete($probePath) }
        }
        catch {}
    }
}

function Get-WritableRuntimeDirectory {
    param(
        [Parameter(Mandatory = $true)][string]$FallbackDirectory,
        [string[]]$CandidateDirectory
    )

    if ($PSBoundParameters.ContainsKey("CandidateDirectory")) {
        $candidates = @($CandidateDirectory)
    }
    else {
        $candidates = @($env:TEMP, $env:TMP)
        try { $candidates += [System.IO.Path]::GetTempPath() } catch {}
    }

    foreach ($candidate in @($candidates | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique)) {
        try {
            $fullPath = [System.IO.Path]::GetFullPath([string]$candidate)
            if (Test-DirectoryWritable $fullPath) { return $fullPath }
        }
        catch {}
    }

    try {
        $fallbackPath = [System.IO.Path]::GetFullPath($FallbackDirectory)
        [void][System.IO.Directory]::CreateDirectory($fallbackPath)
        if (Test-DirectoryWritable $fallbackPath) { return $fallbackPath }
    }
    catch {
        throw "No writable runtime directory is available. Fallback path: $FallbackDirectory. $($_.Exception.Message)"
    }

    throw "No writable runtime directory is available. Fallback path: $FallbackDirectory."
}

function Remove-FilesSafely {
    param(
        [string[]]$Path,
        [scriptblock]$Logger
    )

    $removed = 0
    foreach ($item in @($Path)) {
        if ([string]::IsNullOrWhiteSpace($item)) { continue }
        try {
            if ([System.IO.File]::Exists($item)) {
                [System.IO.File]::Delete($item)
                $removed++
            }
        }
        catch {
            Write-OptionalLog $Logger "WARNING: A temporary file could not be removed: $item. $($_.Exception.Message)"
        }
    }
    return $removed
}

function Stop-PackageGoodbyeDPI {
    param(
        [Parameter(Mandatory = $true)][string]$ExecutablePath,
        [scriptblock]$Logger
    )

    $stopped = 0
    foreach ($process in @(Get-Process -Name "goodbyedpi" -ErrorAction SilentlyContinue)) {
        $processPath = $null
        try { $processPath = $process.Path } catch {}

        if (-not $processPath -or -not (Test-PathEqual $processPath $ExecutablePath)) {
            Write-OptionalLog $Logger "Baska bir GoodbyeDPI islemi bulundu; bu pakete ait olmadigi icin dokunulmadi (PID $($process.Id))."
            continue
        }

        try {
            Stop-Process -Id $process.Id -Force -ErrorAction Stop
            $stopped++
            Write-OptionalLog $Logger "Bu pakete ait GoodbyeDPI durduruldu (PID $($process.Id))."
        }
        catch {
            if (-not (Get-Process -Id $process.Id -ErrorAction SilentlyContinue)) { continue }
            throw "Bu pakete ait GoodbyeDPI islemi durdurulamadi (PID $($process.Id)): $($_.Exception.Message)"
        }
    }
    return $stopped
}

function Get-WinDivertDriverState {
    param([Parameter(Mandatory = $true)][string]$ServiceName)
    $output = @(sc.exe query $ServiceName 2>$null)
    if ($LASTEXITCODE -ne 0) { return 0 }

    foreach ($line in $output) {
        if ($line -match "STATE\s*:\s*(\d+)") { return [int]$Matches[1] }
    }
    throw "$ServiceName surucu durumu okunamadi."
}

function Get-ServiceImagePath {
    param([Parameter(Mandatory = $true)][string]$ServiceName)
    $key = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
    try {
        return [string](Get-ItemPropertyValue -LiteralPath $key -Name "ImagePath" -ErrorAction Stop)
    }
    catch {
        return $null
    }
}

function Convert-ServiceImagePath {
    param([string]$ImagePath)
    if (-not $ImagePath) { return $null }

    $path = $ImagePath.Trim().Trim('"')
    $path = $path -replace '^\\\?\?\\', ''
    $path = $path -replace '^\\SystemRoot\\', "$env:windir\"
    return Get-NormalizedPath $path
}

function Get-PackageDriverPaths {
    param([Parameter(Mandatory = $true)][string]$LibraryDirectory)
    return @(
        (Join-Path $LibraryDirectory "x86\WinDivert32.sys"),
        (Join-Path $LibraryDirectory "x86\WinDivert64.sys"),
        (Join-Path $LibraryDirectory "x86_64\WinDivert64.sys")
    ) | ForEach-Object { Get-NormalizedPath $_ }
}

function Test-ServiceBelongsToPackage {
    param(
        [Parameter(Mandatory = $true)][string]$ServiceName,
        [Parameter(Mandatory = $true)][string]$LibraryDirectory
    )

    $servicePath = Convert-ServiceImagePath (Get-ServiceImagePath $ServiceName)
    if (-not $servicePath) { return $false }
    foreach ($driverPath in @(Get-PackageDriverPaths $LibraryDirectory)) {
        if (Test-PathEqual $servicePath $driverPath) { return $true }
    }
    return $false
}

function Get-ForeignWinDivertServices {
    param([Parameter(Mandatory = $true)][string]$LibraryDirectory)

    $foreignServices = @()
    foreach ($serviceName in @("WinDivert", "WinDivert14")) {
        $state = Get-WinDivertDriverState $serviceName
        if ($state -eq 0 -or (Test-ServiceBelongsToPackage $serviceName $LibraryDirectory)) { continue }

        $imagePath = Convert-ServiceImagePath (Get-ServiceImagePath $serviceName)
        if (-not $imagePath) { $imagePath = "unknown path" }
        $foreignServices += [pscustomobject]@{
            Name = $serviceName
            State = $state
            ImagePath = $imagePath
        }
    }
    return $foreignServices
}

function Assert-NoForeignWinDivertServices {
    param([Parameter(Mandatory = $true)][string]$LibraryDirectory)

    $foreignServices = @(Get-ForeignWinDivertServices -LibraryDirectory $LibraryDirectory)
    if ($foreignServices.Count -eq 0) { return }

    $details = @($foreignServices | ForEach-Object {
        "$($_.Name) (state $($_.State)): $($_.ImagePath)"
    }) -join "; "
    throw "Another application owns a WinDivert service: $details. Close the other DPI/network tool or restart Windows, then run this package again. The foreign driver was not modified."
}

function Remove-StoppedPackageWinDivertServices {
    param(
        [Parameter(Mandatory = $true)][string]$LibraryDirectory,
        [scriptblock]$Logger,
        [int]$WaitSeconds = 5,
        [switch]$ForceStopOwned
    )

    foreach ($serviceName in @("WinDivert", "WinDivert14")) {
        $state = Get-WinDivertDriverState $serviceName
        if ($state -eq 0) { continue }

        if (-not (Test-ServiceBelongsToPackage $serviceName $LibraryDirectory)) {
            Write-OptionalLog $Logger "$serviceName baska bir dosya konumuna ait; dokunulmadi."
            continue
        }

        if ($state -gt 1) {
            if (-not $ForceStopOwned) {
                Write-OptionalLog $Logger "$serviceName bu pakete ait ancak hala calisiyor; zorla durdurma istenmedigi icin birakildi."
                continue
            }

            Write-OptionalLog $Logger "Bu pakete ait $serviceName zorla durduruluyor..."
            sc.exe stop $serviceName 2>$null | Out-Null
            $deadline = (Get-Date).AddSeconds($WaitSeconds)
            do {
                Start-Sleep -Milliseconds 200
                $state = Get-WinDivertDriverState $serviceName
            } while ($state -gt 1 -and (Get-Date) -lt $deadline)

            if ($state -gt 1) {
                sc.exe delete $serviceName 2>$null | Out-Null
                if ($LASTEXITCODE -eq 0) {
                    Write-OptionalLog $Logger "UYARI: $serviceName zamaninda durmadi; servis kaydi zorla silinmek uzere isaretlendi."
                } else {
                    Write-OptionalLog $Logger "UYARI: $serviceName zorla durdurulamadi veya silinemedi; yeniden baslatma gerekebilir."
                }
                continue
            }
        }

        if ($state -eq 0) {
            Write-OptionalLog $Logger "$serviceName islem kapaninca otomatik olarak kaldirildi."
            continue
        }

        sc.exe delete $serviceName 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) {
            Write-OptionalLog $Logger "Bu pakete ait, durmus $serviceName servis kaydi silindi."
        } else {
            Write-OptionalLog $Logger "UYARI: Bu pakete ait $serviceName servis kaydi silinemedi."
        }
    }
}

function Test-HostsLineForManagedDomain {
    param([string]$Line)
    if (-not $Line -or $Line.TrimStart().StartsWith("#")) { return $false }
    $parts = @($Line -split '\s+' | Where-Object { $_ })
    if ($parts.Count -lt 2) { return $false }
    $hostName = $parts[1].TrimEnd('.').ToLowerInvariant()
    return $script:DiscordSmartManagedDomains -contains $hostName
}

function Remove-DiscordSmartHostsLines {
    param(
        [string[]]$Lines,
        [switch]$MigrateLegacy
    )

    $startIndexes = New-Object System.Collections.Generic.List[int]
    $endIndexes = New-Object System.Collections.Generic.List[int]
    for ($index = 0; $index -lt @($Lines).Count; $index++) {
        if ($Lines[$index].Trim() -eq $script:DiscordSmartHostsStart) { $startIndexes.Add($index) }
        if ($Lines[$index].Trim() -eq $script:DiscordSmartHostsEnd) { $endIndexes.Add($index) }
    }
    if ($startIndexes.Count -ne $endIndexes.Count -or $startIndexes.Count -gt 1 -or
        ($startIndexes.Count -eq 1 -and $endIndexes[0] -lt $startIndexes[0])) {
        throw "Discord Smart Bypass hosts blogu bozuk; kullanici verisini korumak icin dosya degistirilmedi."
    }

    $legacyFingerprintFound = $false
    if ($MigrateLegacy -and $startIndexes.Count -eq 0) {
        $legacyNames = @(
            foreach ($line in @($Lines)) {
                if (Test-HostsLineForManagedDomain $line) {
                    $parts = @($line -split '\s+' | Where-Object { $_ })
                    $parts[1].TrimEnd('.').ToLowerInvariant()
                }
            }
        ) | Select-Object -Unique
        $legacyFingerprintFound = $legacyNames.Count -ge 5 -and
            $legacyNames -contains "discord.com" -and
            $legacyNames -contains "updates.discord.com"
    }

    $result = New-Object System.Collections.Generic.List[string]
    $insideManagedBlock = $false
    $legacyHeaderFound = $false

    foreach ($line in @($Lines)) {
        if ($line.Trim() -eq $script:DiscordSmartHostsStart) {
            $insideManagedBlock = $true
            continue
        }
        if ($insideManagedBlock) {
            if ($line.Trim() -eq $script:DiscordSmartHostsEnd) { $insideManagedBlock = $false }
            continue
        }
        if ($MigrateLegacy -and $line.Trim() -eq $script:DiscordSmartLegacyHeader) {
            $legacyHeaderFound = $true
            continue
        }
        $result.Add($line)
    }

    if ($MigrateLegacy -and ($legacyHeaderFound -or $legacyFingerprintFound)) {
        $cleaned = New-Object System.Collections.Generic.List[string]
        foreach ($line in $result) {
            if (-not (Test-HostsLineForManagedDomain $line)) { $cleaned.Add($line) }
        }
        $result = $cleaned
    }

    while ($result.Count -gt 0 -and [string]::IsNullOrWhiteSpace($result[$result.Count - 1])) {
        $result.RemoveAt($result.Count - 1)
    }
    return [string[]]$result.ToArray()
}

function Test-DiscordSmartHostsBlockPresent {
    param([string[]]$Lines)
    return @($Lines | Where-Object { $_.Trim() -eq $script:DiscordSmartHostsStart }).Count -gt 0
}

function Write-HostsFileAtomically {
    param(
        [Parameter(Mandatory = $true)][string]$HostsFile,
        [Parameter(Mandatory = $true)][AllowEmptyString()][string[]]$Lines
    )

    $directory = Split-Path -Parent $HostsFile
    $temporary = Join-Path $directory ("hosts.discord-smart.{0}.tmp" -f [guid]::NewGuid().ToString("N"))
    $backup = "$temporary.bak"
    $encoding = [System.Text.UTF8Encoding]::new($false)

    try {
        [System.IO.File]::WriteAllLines($temporary, $Lines, $encoding)
        if (Test-Path -LiteralPath $HostsFile) {
            [System.IO.File]::Replace($temporary, $HostsFile, $backup, $true)
        } else {
            [System.IO.File]::Move($temporary, $HostsFile)
        }
        if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }
    }
    catch {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue }
        if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }
        throw
    }
}

function Set-DiscordSmartHostsBlock {
    param(
        [Parameter(Mandatory = $true)][string]$HostsFile,
        [Parameter(Mandatory = $true)][hashtable]$AddressMap
    )

    $current = @()
    if (Test-Path -LiteralPath $HostsFile) { $current = @(Get-Content -LiteralPath $HostsFile -ErrorAction Stop) }
    $baseLines = @(Remove-DiscordSmartHostsLines -Lines $current -MigrateLegacy)

    $newLines = New-Object System.Collections.Generic.List[string]
    foreach ($line in $baseLines) { $newLines.Add($line) }
    if ($newLines.Count -gt 0) { $newLines.Add("") }
    $newLines.Add($script:DiscordSmartHostsStart)
    $newLines.Add("# Updated: $((Get-Date).ToString('o'))")
    foreach ($domain in $script:DiscordSmartManagedDomains) {
        if (-not $AddressMap.ContainsKey($domain)) { throw "$domain icin dogrulanmis IPv4 adresi yok." }
        $newLines.Add("$($AddressMap[$domain]) $domain")
    }
    $newLines.Add($script:DiscordSmartHostsEnd)

    Write-HostsFileAtomically -HostsFile $HostsFile -Lines $newLines.ToArray()
}

function Remove-DiscordSmartHostsBlock {
    param([Parameter(Mandatory = $true)][string]$HostsFile)
    if (-not (Test-Path -LiteralPath $HostsFile)) { return $false }

    $current = @(Get-Content -LiteralPath $HostsFile -ErrorAction Stop)
    $cleaned = @(Remove-DiscordSmartHostsLines -Lines $current -MigrateLegacy)
    if (($current -join "`n") -eq ($cleaned -join "`n")) { return $false }

    Write-HostsFileAtomically -HostsFile $HostsFile -Lines $cleaned
    return $true
}
