$ErrorActionPreference = "Stop"
$stage = Split-Path -Parent $PSScriptRoot
$checks = 0
function Assert-Check([bool]$Condition, [string]$Description) {
    if (-not $Condition) { throw $Description }
    $script:checks++
    Write-Output "PASS: $Description"
}

foreach ($path in @(Get-ChildItem -LiteralPath (Join-Path $stage "lib") -Filter *.ps1) + @(Get-Item -LiteralPath (Join-Path $stage "tools\prepare_release.ps1"))) {
    $tokens = $null
    $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($path.FullName, [ref]$tokens, [ref]$errors)
    Assert-Check ($errors.Count -eq 0) "PowerShell syntax: $($path.Name)"
}
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Path (Join-Path $stage "lib\discord_tray.cs") -ReferencedAssemblies System.Windows.Forms, System.Drawing
Assert-Check ($null -ne ('DiscordSmart.TrayContext' -as [type])) "C# tray code compiles on Windows PowerShell"

$stopName = "Local\DiscordSmartTestStop-$PID"
$readyName = "Local\DiscordSmartTestReady-$PID"
$stop = [System.Threading.EventWaitHandle]::new($false, [System.Threading.EventResetMode]::ManualReset, $stopName)
$ready = [System.Threading.EventWaitHandle]::new($false, [System.Threading.EventResetMode]::ManualReset, $readyName)
$form = [System.Windows.Forms.Form]::new()
$form.Text = "Discord tray isolated test"
$form.ShowInTaskbar = $true
$form.Size = [System.Drawing.Size]::new(360, 160)
$context = $null
try {
    $form.Show()
    [System.Windows.Forms.Application]::DoEvents()
    $labels = [System.IO.File]::ReadAllLines((Join-Path $stage "lib\discord_tray_labels.txt"))
    $iconPath = Join-Path $stage "lib\dpi_icon.ico"
    $context = [DiscordSmart.TrayContext]::new($PID, $form.Handle, $stopName, $readyName, $labels, $iconPath)
    Assert-Check ($ready.WaitOne(0)) "Tray startup handshake"
    $flags = [System.Reflection.BindingFlags]'Instance,NonPublic'
    $icon = $context.GetType().GetField('icon', $flags).GetValue($context)
    $customIcon = $context.GetType().GetField('trayIcon', $flags).GetValue($context)
    Assert-Check ([object]::ReferenceEquals($icon.Icon, $customIcon)) "Notification icon uses the custom DPI artwork"
    Assert-Check ($icon.Icon.Size -eq [System.Windows.Forms.SystemInformation]::SmallIconSize) "Custom DPI icon loads at the current system tray size"
    $menu = $icon.ContextMenuStrip
    Assert-Check ($icon.Visible -and $menu.Items.Count -eq 2) "Tray icon has two context menu actions"
    Assert-Check ($menu.Items[0].Text -eq $labels[0] -and $menu.Items[1].Text -eq $labels[1]) "Menu reads the requested labels from UTF-8 resources"
    [void][DiscordSmart.TrayContext]::ShowWindow($form.Handle, 6)
    [System.Windows.Forms.Application]::DoEvents()
    $context.PollWindow()
    Assert-Check (-not [DiscordSmart.TrayContext]::IsWindowVisible($form.Handle)) "Minimized window is hidden from the desktop and taskbar"
    $menu.Items[0].PerformClick()
    [System.Windows.Forms.Application]::DoEvents()
    Assert-Check ([DiscordSmart.TrayContext]::IsWindowVisible($form.Handle) -and -not [DiscordSmart.TrayContext]::IsIconic($form.Handle)) "Open action restores the original window"
    Assert-Check (-not $stop.WaitOne(0)) "Open action leaves the owner running"
    [void][DiscordSmart.TrayContext]::ShowWindow($form.Handle, 6)
    $context.PollWindow()
    $menu.Items[1].PerformClick()
    Assert-Check ($stop.WaitOne(0) -and -not $menu.Items[1].Enabled) "Close action requests graceful shutdown exactly once"
    Assert-Check ([DiscordSmart.TrayContext]::IsWindowVisible($form.Handle)) "Close action reveals shutdown progress"
    [void]$ready.Reset()
    $context.PollWindow()
    Assert-Check (-not $icon.Visible) "Completed shutdown disposes the tray icon"
    $context = $null

    # Verify cooperative cancellation without loading or running the network engine.
    . (Join-Path $stage "lib\discord_tray_session.ps1")
    $script:trayStop = $stop
    $caught = $false
    try { Assert-TerminalRunning } catch [System.OperationCanceledException] { $caught = $true }
    Assert-Check $caught "Tray stop request interrupts the worker cooperatively"
    $script:shutdownStarted = $true
    Assert-TerminalRunning
    Assert-Check $true "Cleanup can log safely after a shutdown request"
    [void]$stop.Reset()
    $script:shutdownStarted = $false
    $script:trayStop = $null

    # Test the actual helper process startup and graceful disposal.
    [void]$ready.Reset()
    $helperPath = Join-Path $stage "lib\discord_tray.ps1"
    $arguments = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', ('"{0}"' -f $helperPath), '-OwnerId', $PID, '-WindowHandle', $form.Handle.ToInt64(), '-StopEventName', $stopName, '-ReadyEventName', $readyName)
    $helper = Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList $arguments -WindowStyle Hidden -PassThru
    try {
        Assert-Check ($ready.WaitOne(15000)) "Actual hidden helper process starts and signals readiness"
        [void][DiscordSmart.TrayContext]::ShowWindow($form.Handle, 6)
        Start-Sleep -Milliseconds 600
        Assert-Check (-not [DiscordSmart.TrayContext]::IsWindowVisible($form.Handle)) "Independent helper detects minimize while the owner is busy"
        [void]$ready.Reset()
        Assert-Check ($helper.WaitForExit(5000) -and $helper.ExitCode -eq 0) "Independent helper exits cleanly when the owner finishes"
        Assert-Check ([DiscordSmart.TrayContext]::IsWindowVisible($form.Handle)) "Helper cleanup restores a hidden terminal"
    } finally {
        if (-not $helper.HasExited) { Stop-Process -Id $helper.Id -Force }
        $helper.Dispose()
    }
} finally {
    if ($context) { $context.Dispose() }
    $form.Dispose()
    $ready.Dispose()
    $stop.Dispose()
}
Write-Output "Passed $checks checks. The DPI engine, hosts file and services were not touched."
