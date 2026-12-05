# The UI runs in a separate STA process so network probes cannot block the tray.
$script:trayStop = $null
$script:trayReady = $null
$script:trayProcess = $null
$script:shutdownStarted = $false

function Assert-TerminalRunning {
    if (-not $script:shutdownStarted -and $GuiMode -and $OwnerProcessId -gt 0 -and
        -not (Get-Process -Id $OwnerProcessId -ErrorAction SilentlyContinue)) {
        throw [System.OperationCanceledException]::new("The GUI owner exited; shutting down the engine safely.")
    }
    if (-not $script:shutdownStarted -and $script:trayStop -and $script:trayStop.WaitOne(0)) {
        throw [System.OperationCanceledException]::new("Terminal shutdown requested from the tray menu.")
    }
    if (-not $script:shutdownStarted -and $script:trayProcess -and $script:trayProcess.HasExited) {
        throw "The tray helper exited unexpectedly. Restart the application."
    }
}

function Start-TerminalTray {
    if ($GuiMode) {
        if ([string]::IsNullOrWhiteSpace($ExternalStopEventName) -or [string]::IsNullOrWhiteSpace($ExternalReadyEventName)) {
            throw "GUI control event names are required."
        }
        $script:trayStop = [System.Threading.EventWaitHandle]::OpenExisting($ExternalStopEventName)
        $script:trayReady = [System.Threading.EventWaitHandle]::OpenExisting($ExternalReadyEventName)
        return
    }
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class DiscordSmartConsole {
    [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
}
'@
    $window = [DiscordSmartConsole]::GetConsoleWindow()
    if ($window -eq [IntPtr]::Zero -or -not [DiscordSmartConsole]::IsWindowVisible($window)) {
        throw "A classic console window is required. Start the application using discord_smart.cmd or discord_recalibrate.cmd."
    }
    $stopName = "Local\DiscordSmartStop-$PID"
    $readyName = "Local\DiscordSmartReady-$PID"
    $script:trayStop = [System.Threading.EventWaitHandle]::new($false, [System.Threading.EventResetMode]::ManualReset, $stopName)
    $script:trayReady = [System.Threading.EventWaitHandle]::new($false, [System.Threading.EventResetMode]::ManualReset, $readyName)
    $arguments = @(
        "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass",
        "-File", ('"{0}"' -f (Join-Path $scriptDir "discord_tray.ps1")),
        "-OwnerId", $PID, "-WindowHandle", $window.ToInt64(),
        "-StopEventName", $stopName, "-ReadyEventName", $readyName
    )
    $script:trayProcess = Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $script:trayReady.WaitOne(15000)) {
        throw "The tray helper did not start. Check the tray files and Windows PowerShell access."
    }
}

function Wait-TerminalCalibrationInput {
    while (-not [Console]::KeyAvailable) {
        Assert-TerminalRunning
        Start-Sleep -Milliseconds 100
    }
    while ([Console]::ReadKey($true).Key -ne [ConsoleKey]::Enter) {
        Assert-TerminalRunning
        while (-not [Console]::KeyAvailable) {
            Assert-TerminalRunning
            Start-Sleep -Milliseconds 100
        }
    }
}

function Stop-TerminalTray {
    if ($script:trayProcess) {
        if (-not $script:trayProcess.HasExited) {
            # Return visibility before stopping the helper, including after errors.
            $window = [DiscordSmartConsole]::GetConsoleWindow()
            [void][DiscordSmartConsole]::ShowWindow($window, 9)
            [void]$script:trayReady.Reset()
            if (-not $script:trayProcess.WaitForExit(3000)) {
                Stop-Process -Id $script:trayProcess.Id -Force -ErrorAction SilentlyContinue
            }
        }
        $script:trayProcess.Dispose()
    }
    if ($script:trayStop) { $script:trayStop.Dispose() }
    if ($script:trayReady) { $script:trayReady.Dispose() }
}
