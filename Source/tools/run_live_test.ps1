param(
    [Parameter(Mandatory = $true)][string]$Executable,
    [Parameter(Mandatory = $true)][string]$Report
)
$ErrorActionPreference = "Stop"
$Executable = [IO.Path]::GetFullPath($Executable)
$Report = [IO.Path]::GetFullPath($Report)
$worker = Start-Process -FilePath $Executable -ArgumentList @("--shared-live-test", ('"' + $Report + '"')) -Verb RunAs -WindowStyle Hidden -PassThru
if (-not $worker.WaitForExit(120000)) { throw "The elevated live test has not completed within 120 seconds." }
exit $worker.ExitCode
