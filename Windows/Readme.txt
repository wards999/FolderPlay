FOLDERPLAY  •  Windows x64  •  Preview 1.2

Extract the ZIP to a permanent local folder and open FolderPlay.exe.
The app is unsigned. The Source folder contains the complete project.
No separate .NET installation is needed to run the supplied executable.

1. Connect the PC and Sonos rooms to the same trusted home network.
   If Windows asks, allow access on Private networks only. The PC serves
   audio on a dynamic TCP port while the app runs. No router changes.
2. Open a folder or drop one onto the window. Subfolders are off by
   default. Toggling the option reloads the folder and resets your edits.
3. Tick a room to select its current group. Press Play folder or double-click a track.
4. Tick more rooms to add them. Untick a room to remove it, even during playback.
   Wait for Sonos to confirm each tick. Removing the coordinator requests a
   handover to another room. Unticking the final room stops FolderPlay.
   Changes to groups persist on Sonos. Stop keeps your selected rooms.
5. Select a room in the volume list or adjust the group. Keep the PC awake.
   Minimise to tray and double-click the icon to restore.

EXPLORER
For an optional Send to shortcut, press Win+R, open shell:sendto and
place a shortcut to FolderPlay.exe there. Right-click a music folder,
choose Show more options if needed, then Send to > FolderPlay.
This opens a new player window with that folder ready for room selection.
Remove the shortcut to undo.

TROUBLESHOOTING
If discovery fails, enter a speaker's IPv4 address in the box beside
Find rooms and click the button. Click Details for diagnostics. A working manual IP is saved in speaker.txt beside settings.json. Clear the box and click Find rooms for automatic discovery. This checks active multicast adapters and Sonos entries in Windows Explorer Network.
Check guest Wi-Fi isolation, VPN routing and Windows firewall access.
If a room cannot play, first test a normal local MP3. Some encodings,
sample rates, protected files and cloud-only placeholders may fail.
Files are streamed unchanged. This is an independent controller using
local Sonos UPnP commands. Firmware and network settings can affect it.

LIMITS
The PC manages the queue. Expect a short gap between tracks. Use Stop
in FolderPlay because stopping externally can look like the end of a
track. Very short tracks can end between playback checks. Avoid changing
groups in other apps during playback. The app remembers favourite and
recent paths in %LOCALAPPDATA%\FolderPlay\settings.json. Delete this
file with the app closed to forget them. The queue lasts for one session.
The server provides the current track over plain HTTP using a random
path and checks client IPs. Use only on a trusted private network.

BUILD AND TEST
With .NET 10 SDK, run from the extracted folder
  dotnet publish Source/FolderPlay.csproj -c Release -o publish
  dotnet run --project Tests/Check.csproj
Tests use loopback port 1400 for a simulated speaker and require that
port to be free. A Windows UI and real speaker test are still needed.

TagLibSharp 2.3.0 by Brian Nickel, Gabriel Burt, Stephen Shaw and others
is used for metadata under LGPL 2.1. See Notices and upstream sources
https://github.com/mono/taglib-sharp
To use a modified library replace its PackageReference with a reference
to your build and republish. Microsoft runtime notices are also included.
