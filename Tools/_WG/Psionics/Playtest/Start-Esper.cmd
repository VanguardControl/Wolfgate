@echo off
setlocal EnableExtensions DisableDelayedExpansion
title Wolfgate - Esper playtest
cd /d "%~dp0" || exit /b 1
set "KIT=%CD%"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
echo.
echo    WOLFGATE    /    ASF ESPER LAB
echo    Single-PC rehearsal   -   127.0.0.1:18149
echo.
if exist "runtime\dotnet.exe" (
    set "DOTNET_ROOT=%CD%\runtime"
    set "DOTNET_ROOT_X64=%CD%\runtime"
    set "PATH=%CD%\runtime;%PATH%"
)
where dotnet.exe >nul 2>nul || goto :runtime
dotnet --list-runtimes | findstr /b /l /c:"Microsoft.NETCore.App 10." >nul || goto :runtime
if exist "bin\Content.Server\Content.Server.dll" goto :ready
call "%KIT%\Build-Esper.cmd"
if errorlevel 1 goto :failed
cd /d "%GAME%" || goto :failed
:ready
if not exist "Resources\Prototypes" goto :missing
if not exist "RobustToolbox\Resources" goto :missing
if not exist "bin\Content.Client\Content.Client.dll" goto :missing
if not exist "bin\Content.Server\Content.Server.dll" goto :missing
set "PROFILEDIR=bin\Content.Client\user_data"
if not exist "%PROFILEDIR%" mkdir "%PROFILEDIR%"
if not exist "%PROFILEDIR%" goto :failed
for %%G in ("%KIT%\console\*.cfg") do copy /y "%%~fG" "%PROFILEDIR%\" >nul || goto :failed
echo    Starting a private server. Keep its console open.
echo    Type shutdown in that console after you quit the game.
echo.
powershell.exe -NoLogo -NoProfile -NonInteractive -Command ^
 "$ErrorActionPreference='Stop'; $port=18149; $ip=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties();" ^
 "if ($ip.GetActiveUdpListeners().Port -contains $port) {throw 'Port 18149 is in use. Close the previous demo server before starting another.'};" ^
 "$log='esper-'+[guid]::NewGuid().ToString('N')+'.txt'; $path=Join-Path (Get-Location) ('bin\Content.Server\logs\'+$log);" ^
 "$params='bin\Content.Server\Content.Server.dll --cvar net.bindto=127.0.0.1 --cvar net.port=18149 --cvar net.upnp=false --cvar hub.advertise=false --cvar status.enabled=false --cvar wg.psionics.enabled=true --cvar log.enabled=true --cvar log.path=logs --cvar log.format='+$log;" ^
 "$server=Start-Process -FilePath (Get-Command dotnet.exe).Source -ArgumentList $params -WorkingDirectory (Get-Location).Path -PassThru;" ^
 "if($env:WG_ESPER_CI -eq '1'){Set-Content -Path 'esper-runner-pid.txt' -Value $server.Id}; Write-Host ('    Server log: '+$path); for($i=0;$i -lt 360;$i++){Start-Sleep -Seconds 1; if($server.HasExited){throw ('Server exited. See '+$path)};" ^
 "if((Test-Path -LiteralPath $path) -and (Select-String -LiteralPath $path -SimpleMatch '-> Ready' -Quiet -ErrorAction SilentlyContinue)){exit 0}; if(($i+1) -in 15,45,90,150,240,330){Write-Host '    Loading the station...'}}; throw 'Startup took over six minutes. See the server window and the troubleshooting notes.'"
if errorlevel 1 goto :failed
if "%WG_ESPER_CI%"=="1" exit /b 0
echo.
echo    Ready up. F5 is the spawn menu. Use the console key under Esc.
echo    In the lobby:          startround
echo    Once in your body:     exec esper.cfg
echo    Other props:           exec coil.cfg  /  exec bench.cfg  /  exec pads.cfg  /  exec lab.cfg
echo.
dotnet bin\Content.Client\Content.Client.dll --self-contained --username EsperDemo --connect --connect-address udp://127.0.0.1:18149
if errorlevel 1 goto :failed
echo Quit the separate server with shutdown when finished.
pause
exit /b 0
:runtime
echo Install the Windows x64 .NET 10 SDK to build from source, or the .NET 10 runtime for a complete binary package.
echo https://dotnet.microsoft.com/download/dotnet/10.0
goto :failed
:missing
echo The game files are incomplete. Extract the entire kit before launching.
:failed
if "%WG_ESPER_CI%"=="1" exit /b 1
echo.
echo The demo did not finish normally. See the message above and README.txt.
echo If the server window is still open, type shutdown there before trying again.
pause
exit /b 1
