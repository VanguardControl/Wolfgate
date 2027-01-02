[CmdletBinding()]
param([switch]$Pair, [switch]$Capture, [switch]$Vanguard, [ValidateRange(1025,65534)][int]$Port=18384)
$ErrorActionPreference='Stop'
if ($Pair -and $Vanguard) {throw 'Choose the two-person Lantern watch or the single Vanguard plotting seat.'}
$frames = if ($Vanguard) { @('PdvBridge','PdvRadar','PdvChart') } else { @('AsfBridge','Radar','Chart','Departure','Relief','Folio','Note','Home') }
$root=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$exe=(Get-Command dotnet.exe).Source
$logs=Join-Path $root ('bin\WatchTrials\'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null=New-Item -ItemType Directory -Force -Path $logs
if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains $Port) {
    throw "UDP port $Port is busy."
}
function Start-BridgeProcess([string]$Name,[string]$Options) {
    $log=Join-Path $logs "$Name.log"
    $style=if ($Capture -or $Name -eq 'server') {'Hidden'} else {'Normal'}
    $proc=Start-Process -FilePath $exe -WorkingDirectory $root -WindowStyle $style -ArgumentList $Options -PassThru -RedirectStandardOutput $log -RedirectStandardError ($log+'.err')
    $null=$proc.Handle
    return $proc
}
Write-Host "Lantern Register on loopback. Logs in $logs"
$server=Start-BridgeProcess 'server' "bin\Content.Server\Content.Server.dll --data-dir bin\BridgePractice --cvar net.bindto=127.0.0.1 --cvar net.port=$Port --cvar net.upnp=false --cvar hub.advertise=false --cvar status.enabled=false --cvar wg.watch.exercise=true --cvar game.lobbyenabled=false --cvar game.map=Empty --cvar game.defaultpreset=Sandbox --cvar game.fallbackpreset=Sandbox --cvar game.hostname=Lantern-Register --cvar wg.newbie.welcome=false"
$clients=@()
try {
    $log=Join-Path $logs 'server.log'
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while (!(Select-String -LiteralPath $log -SimpleMatch '-> Ready' -Quiet)) {
        if ($server.HasExited -or $timer.Elapsed.TotalSeconds -gt 220) {throw "Server startup failed. See $logs"}
        Start-Sleep -Seconds 1
    }
    $extra=if ($Capture) {' --cvar wg.watch.capture=true --cvar audio.mastervolume=0'} else {''}
    $seats=if ($Vanguard) {@('Plotter')} elseif ($Capture -or $Pair) {@('Keeper','Relief')} else {@('Keeper')}
    foreach ($name in $seats) {
        $clients+=Start-BridgeProcess $name "bin\Content.Client\Content.Client.dll --self-contained --username $name --connect --connect-address udp://127.0.0.1:$Port --cvar display.width=1400 --cvar display.height=900 --cvar display.uiScale=1 --cvar display.max_fps=60 --cvar discord.enabled=false$extra"
        if ($name -eq 'Keeper' -and ($Pair -or $Capture)) {
            $timer.Restart()
            while (!(Select-String -LiteralPath $log -SimpleMatch 'Practice desk opened' -Quiet)) {
                if ($clients[0].HasExited -or $server.HasExited -or $timer.Elapsed.TotalSeconds -gt 185 -or (Select-String -LiteralPath $log -SimpleMatch 'Practice desk unavailable' -Quiet)) {throw "First seat failed. See $logs"}
                Start-Sleep -Seconds 1
            }
        }
    }
    Write-Host 'Close the client windows to finish. Use a desk to reopen its instruments.'
    $timer.Restart()
    while (!$server.HasExited -and ($clients | Where-Object { !$_.HasExited })) {
        if ($Capture) {
            $done = if ($Vanguard) {
                Select-String -LiteralPath (Join-Path $logs 'Plotter.log') -SimpleMatch 'Watch frame PdvChart saved.' -Quiet
            } else {
                (Select-String -LiteralPath (Join-Path $logs 'Relief.log') -SimpleMatch 'Watch frame Home saved.' -Quiet) -and
                (Select-String -LiteralPath (Join-Path $logs 'Keeper.log') -SimpleMatch 'Outgoing watch lost access.' -Quiet)
            }
            if ($done) {
                Start-Sleep -Seconds 1
                foreach ($frame in $frames) {
                    $shot = Join-Path $root "bin\Content.Client\user_data\$frame.png"
                    $author = if ($Vanguard) { 'Plotter' } elseif ($frame -in @('AsfBridge','Radar','Chart','Departure')) { 'Keeper' } else { 'Relief' }
                    if (!(Select-String -LiteralPath (Join-Path $logs "$author.log") -SimpleMatch "Watch frame $frame saved." -Quiet)) {
                        throw "No new capture of $frame. See $logs"
                    }
                    Copy-Item -LiteralPath $shot -Destination $logs
                }
                Write-Host "Saved the bridge and instrument views in $logs"
                break
            }
            if ($timer.Elapsed.TotalSeconds -gt 220) {throw "Practice capture timed out. See $logs"}
        }
        Start-Sleep -Seconds 1
    }
    if ($server.HasExited -or ($Capture -and !(Test-Path (Join-Path $logs ($frames[-1]+'.png'))))) {throw "Practice failed. See $logs"}
}
finally {
    foreach ($proc in $clients) {
        if (!$proc.HasExited) {
            $null=$proc.CloseMainWindow()
            if (!$proc.WaitForExit(6000)) {Stop-Process -InputObject $proc}
        }
    }
    if (!$server.HasExited) {Stop-Process -InputObject $server}
}
