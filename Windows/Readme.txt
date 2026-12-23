FOLDERPLAY  •  Windows x64  •  Preview 2.1.6
Songs start ticked. Untick to skip on future plays. The current song finishes.
Repeat on loops all ticked songs. Tick just one to repeat a single song.
Drag the position slider to seek within a track. Times show elapsed and total duration.

Extract the ZIP to a permanent local folder and open FolderPlay.exe.
The app is unsigned. The Windows folder contains the Windows project.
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
Keep FolderPlay.exe in a permanent local folder. Tick Explorer right-click menu.
Play a folder once in this version to remember the rooms. In File Explorer
right-click a music folder and choose Play folder on Sonos. On Windows 11,
look under Show more options. This uses the current selection in an open
window or the last played rooms if the app is closed. A changed group
requires room selection. Playback replaces the queue with the audio files
directly in that folder. Subfolders are excluded.
Untick Explorer right-click menu before moving or deleting the app.
The setting only affects the current Windows user.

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

Hover over a room for its IP address and firmware. A green dot indicates FolderPlay playback. The slider below each room changes its volume independently, even outside the active group. Use Find rooms to refresh. Artwork represents model families.

Choose Edit beside a room to set its speaker model. The choice is saved locally by speaker ID. Choose Automatic to reset and retry.

Find rooms checks all Sonos discovery replies and any IP you enter. Details lists which rooms each speaker reports. Room grouping across separate Sonos systems is not supported.

FolderPlay 2.0 reliability preview

Use Check IP with the missing speaker's private IPv4 address from your router.
It only requests device and room information. It cannot reboot a speaker.
A reply can restore a visible room to the list while FolderPlay is idle.
Use Find rooms to refresh the entire list.

The Log button opens a local rolling playback log containing times, room names,
local IP addresses and connection events. Review it before sharing.
When a selected speaker stops responding, the app spaces out automatic checks
to a maximum interval of 32 seconds. It does not reset the speaker.

On normal exit FolderPlay tries to verify its stream before sending Stop.
No Stop is sent for an unknown or different source. If a track ends without
timing or source information the queue may stop. Next or double-click a
song to continue. Very short songs can finish between checks.

FolderPlay 2.1.2 • Speaker settings

Choose Edit next to a room, choose Black or White under Colour, then Done.
Changes save immediately by Sonos device ID. Colour is a visual preference.
Automatic model detection stays enabled unless you override the model.
Black is the default. Model illustrations represent product families.

Export settings saves a JSON file containing saved device IDs, model overrides
and colours only. Transfer it to your other computer, click Import settings
and review the confirmation. Matching device IDs are updated, others are kept.
Export your current choices first if you want a backup.
Existing 2.0 speaker model overrides are migrated automatically.
Local settings live in speakers.json under %LOCALAPPDATA%\FolderPlay on
Windows or ~/Library/Application Support/FolderPlay on macOS.

FolderPlay 2.1.3 • Updated black and white Arc and Era 300 artwork.

FolderPlay 2.1.4 • Smoother speaker graphics and faster startup.
After a successful scan, discovery.json in the settings directory remembers room IDs and local IP addresses. Startup checks the group list live. Find rooms always does a complete scan.

FolderPlay 2.1.5 • Add folder.jpg to a music folder to display its cover next to the queue heading.

FolderPlay 2.1.6 • Queue artwork and fallback artwork for songs without an embedded picture use folder.jpg, folder.png, cover.jpg or cover.png, in that order, ignoring case.
