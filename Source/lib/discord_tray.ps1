param(
    [Parameter(Mandatory = $true)][int]$OwnerId,
    [Parameter(Mandatory = $true)][long]$WindowHandle,
    [Parameter(Mandatory = $true)][string]$StopEventName,
    [Parameter(Mandatory = $true)][string]$ReadyEventName
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot "discord_tray.cs") -ReferencedAssemblies System.Windows.Forms, System.Drawing
$labels = [System.IO.File]::ReadAllLines((Join-Path $PSScriptRoot "discord_tray_labels.txt"), [System.Text.Encoding]::UTF8)
$context = $null
try {
    [System.Windows.Forms.Application]::EnableVisualStyles()
    $iconPath = Join-Path $PSScriptRoot "dpi_icon.ico"
    $context = [DiscordSmart.TrayContext]::new($OwnerId, [IntPtr]$WindowHandle, $StopEventName, $ReadyEventName, $labels, $iconPath)
    [System.Windows.Forms.Application]::Run($context)
}
finally {
    if ($context) { $context.Dispose() }
}
