WOLFGATE    /    ASF ESPER LAB                                Windows x64
Local rehearsal for one player

START
  Extract all files into a short, writable path. Double-click Start-Esper.cmd.
  Use your ordinary Windows account. No administrator privileges are needed.
  The launcher leaves your other games and checkouts alone. It listens on
  127.0.0.1:18149 only. Screen share the client window for a remote audience.

  The complete Windows download includes a private .NET 10 runtime.
  If using the small source launcher instead, install
  Git for Windows and the .NET 10 x64 SDK. The SDK includes the runtime.
  https://dotnet.microsoft.com/download/dotnet/10.0
  https://git-scm.com/download/win

  The small launcher downloads this exact revision and the pinned submodules,
  then compiles the client and server. Allow several GB and time for the first
  build. Subsequent launches reuse the isolated build in %LOCALAPPDATA%\WGEsper.
  The game stores its own controls under bin\Content.Client\user_data.

GET INTO THE ROOM
  Keep the server console running. The client should connect automatically.
  Create a human character without implants and select an available job.
  Ready up. Open the IN-GAME console (the key under Esc) and enter

    startround

  If a round is already running, join it. Wait for a living character, walk
  to an open area of station floor and stand still. In the same console run

    exec esper.cfg

  This gives the local demo character rank 4 Kinesis and Echo, refills Holds
  to the rank cap, and drops a mechanical toolbox. Step aside so you can see it.
  You can run exec refill.cfg again at any time. These are local admin commands.
  Use each prop command on a different clear tile. Move a cabinet off any
  items underneath it before anchoring it. F5 also opens the entity spawner.

THE THREE-MINUTE DEMO
  1. Point at empty floor and tap U. Compare with U over the loose toolbox.
     Hold U, move to Grip and release. Move the mouse gently and release the
     toolbox with a click. If targeting opens, click the toolbox. Try it again
     with a shortcut. In Esper > Powers select a slot and Assign beside Grip.
     In Options > Controls set a free key for "Esper shortcut 1" if using slot 1.
     Close chat and the console before trying the key.

  2. Run exec coil.cfg. Take the wrench and secure the calibration coil to
     station floor in a room with working lights (it needs APC power). Open the Esper action, then Field > Toggle Look. Select
     Magnetic, walk away and return. Each ring covers two tiles. Switch to All
     to compare nearby machines. Turn Look off to clear readings. The Growth
     and Settings tabs show progression, wheel controls and colour options.

  3. Run exec bench.cfg on another tile. Wrench the bench down. Hold exactly
     one blue heat sink. Choose Thermal Exchange and click the anchored bench.
     The cells start at 90 and 20 C. Look for 70 and 40, then 55 and 55.
     Wait at least two seconds between casts. At equilibrium a third try should
     leave both readings and your Holds unchanged. This is a controlled bench
     experiment. It cannot cool a reactor.

  Extra    exec pads.cfg drops two pads. Pick up one, cast Pair on the other
           and use the first in hand. Examine the second for received pulses.
           Range is twelve tiles for up to ninety seconds.
           exec quiet.cfg spawns the isolation chamber. Wrench it down in a
           powered room and close it around yourself to see how readings
           change. Nothing can be cast from inside. It has no life support.
           exec lab.cfg drops the rest of the lab: the scanning chair, two
           superposition cradles, the survey fork and the kinetic balance.
           See Docs/_WG/Psionics/LAB.md for what each one does.

THE WHOLE LAB
  exec labroom.cfg builds a complete lab on its own map and takes you there as
  a rank 6 Esper with Tempest and King Tide: control console, blast door,
  detector plates, interference, scanning chair, chamber, coil and a cat.
  exec refill.cfg gives you your Holds back. wg_psion_flash 10 plays the
  overdraw flash slowly. The steps to try are 21 to 31 in
  Docs/_WG/Psionics/LAB.md. For two people, run this instead:
    wg_esper_lab <Esper's player name> <Handler's player name>

  The scanning chair prints a research disk; there is no research server here
  to read it.

EXIT AND RECOVERY
  Quit the client, then type shutdown in the separate server console.
  If auto-connect fails, use Direct Connect in this demo client and enter
  127.0.0.1:18149 after the server prints Ready. If the demo console reports
  an unknown player, run listplayers in the server console to check the session name.
  Replace localhost@EsperDemo with that name in these in-game commands:

    wg_psion make localhost@EsperDemo 4 WGPsionicKinesis WGPsionicEcho
    wg_psion holds localhost@EsperDemo 99
    spawn ToolboxMechanical

  If a console file is missing, its commands are plain text in console\.
  In a source checkout see esper-build.txt on build failure. Server logs
  live in bin\Content.Server\logs. Share only the first relevant error,
  omitting account names, personal paths, addresses and credentials.

  To reset, stop both programs and move the isolated game folder aside.
  The small kit creates a fresh checkout on next launch.

Source    https://github.com/Layla-Veridian/Wolfgate
Engine    https://github.com/VanguardControl/Lupine
See the game README.md, LEGAL.md, LICENSES and asset metadata for credits.
