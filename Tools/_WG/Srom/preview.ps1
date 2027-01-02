[CmdletBinding()]
param([switch] $Pair, [switch] $Skrell, [switch] $Capture, [switch] $Sample, [ValidateRange(1025,65534)] [int] $Port = 18273)
$ErrorActionPreference = 'Stop'
if ($Skrell) { $Pair = $true }
if ($Capture -and $Pair) { throw 'Capture needs the solo rehearsal. Use -Pair or -Skrell for interactive play.' }
$base = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$exe = (Get-Command dotnet.exe).Source
$logs = Join-Path $base ('bin\SromSessions\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$null = New-Item -ItemType Directory -Force -Path $logs
if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains $Port) {
    throw "UDP port $Port is already in use."
}
function Start-SromProcess([string] $Name, [string] $Arguments) {
    $file = Join-Path $logs "$Name.log"
    $style = if ($Capture -or $Name -eq 'server') {'Hidden'} else {'Normal'}
    $proc = Start-Process -FilePath $exe -WorkingDirectory $base -WindowStyle $style -ArgumentList $Arguments -PassThru -RedirectStandardOutput $file -RedirectStandardError ($file + '.err')
    $null = $proc.Handle
    return $proc
}
Write-Host "The Srom on loopback. Logs in $logs"
$data = 'bin\SromData'
if ($Sample) {
    $data = 'bin\SromReturningTide'
    $dir = Join-Path (Join-Path $base $data) 'srom'
    $null = New-Item -ItemType Directory -Force -Path $dir
    $save = Join-Path $dir 'rehearsal.json'
    if (!(Test-Path -LiteralPath $save) -and !(Test-Path -LiteralPath ($save + '.bak'))) {
        [IO.File]::Copy((Join-Path $PSScriptRoot 'returning-tide.json'), $save, $false)
    }
}
$server = Start-SromProcess 'server' "bin\Content.Server\Content.Server.dll --data-dir $data --cvar net.bindto=127.0.0.1 --cvar net.port=$Port --cvar net.upnp=false --cvar hub.advertise=false --cvar status.enabled=false --cvar wg.srom.enabled=true --cvar wg.srom.rehearsal=true --cvar game.lobbyenabled=false --cvar game.map=Empty --cvar game.defaultpreset=Sandbox --cvar game.fallbackpreset=Sandbox --cvar game.hostname=The-Srom --cvar wg.newbie.welcome=false"
$clients = @()
try {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $logs 'server.log'
    while (!(Select-String -LiteralPath $log -SimpleMatch "Socket bound to 127.0.0.1:$Port" -Quiet)) {
        if ($server.HasExited -or $timer.Elapsed.TotalMinutes -gt 4) { throw "Server startup failed. See $log" }
        Start-Sleep -Seconds 1
    }
    $extra = if ($Capture) {' --cvar audio.mastervolume=0 --cvar wg.srom.capture=true'} else {''}
    $names = if ($Skrell) { @('Tidekeeper', 'Drifter') } elseif ($Pair) { @('Tidekeeper', 'MoonJelly') } else { @('Dreamer') }
    foreach ($name in $names) {
        $clients += Start-SromProcess $name "bin\Content.Client\Content.Client.dll --self-contained --username $name --connect --connect-address udp://127.0.0.1:$Port --cvar display.width=1400 --cvar display.height=900 --cvar display.uiScale=1 --cvar display.max_fps=60 --cvar discord.enabled=false$extra"
        if ($Pair) { Start-Sleep -Seconds 5 }
    }
    Write-Host 'Close the client windows to finish.'
    $timer.Restart()
    while (!$server.HasExited -and ($clients | Where-Object { !$_.HasExited })) {
        if ($Capture) {
            if (Select-String -LiteralPath (Join-Path $logs 'Dreamer.log') -SimpleMatch 'Srom frame saved.' -Quiet) {
                Start-Sleep -Seconds 1
                Copy-Item -LiteralPath (Join-Path $base 'bin\Content.Client\user_data\Srom.png') -Destination $logs
                Write-Host "Saved $logs\Srom.png"
                break
            }
            if ($timer.Elapsed.TotalSeconds -gt 185) {throw "Srom capture timed out. See $logs"}
        }
        Start-Sleep -Seconds 1
    }
    if ($server.HasExited) {throw "Server stopped. See $logs"}
    if ($Capture -and !(Test-Path -LiteralPath (Join-Path $logs 'Srom.png'))) {throw "Capture failed. See $logs"}
}
finally {
    foreach ($proc in $clients) {
        if (!$proc.HasExited) {
            $null = $proc.CloseMainWindow()
            if (!$proc.WaitForExit(7000)) {Stop-Process -InputObject $proc}
        }
    }
    if (!$server.HasExited) {Stop-Process -InputObject $server}
}
