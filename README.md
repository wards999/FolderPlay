# FolderPlay

Play a local folder or mounted network share on Sonos without indexing your music library. The computer serves each selected track over local HTTP. Keep the app open and the computer awake on a trusted network.

![FolderPlay playing Western Shore in Kitchen and Living Room, with a tickable queue and individual volume controls](docs/screenshots/player.png)

*FolderPlay 2.1.6 with sample rooms and music.*

## Preview downloads

FolderPlay 2.1.6 supports Windows x64 and macOS 15 or later (Apple silicon and Intel). The Windows build is unsigned and the Mac builds are ad hoc signed without Apple notarisation. Physical Sonos playback and Mac hardware testing are still pending.

## Changes in 2.1.6

Queue covers and fallback track artwork support folder.jpg, folder.png, cover.jpg and cover.png in that order, ignoring case. Embedded track artwork takes priority in Now Playing.

## FolderPlay 2.0 reliability preview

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

## FolderPlay 2.1 • Speaker settings

Choose Edit next to a room, choose Black or White under Colour, then Done.
Changes save immediately by Sonos device ID. Colour is a visual preference.
Automatic model detection stays enabled unless you override the model.
Black is the default. Model illustrations represent product families.

![Kitchen speaker settings showing the white PLAY:1 preview, model selector and colour selector](docs/screenshots/speaker.png)

Export settings saves a JSON file containing saved device IDs, model overrides
and colours only. Transfer it to your other computer, click Import settings
and review the confirmation. Matching device IDs are updated, others are kept.
Export your current choices first if you want a backup.
Existing 2.0 speaker model overrides are migrated automatically.
Local settings live in speakers.json under %LOCALAPPDATA%\FolderPlay on
Windows or ~/Library/Application Support/FolderPlay on macOS.

## Getting started

Version 1.9 combines room lists from responding speakers. Enter a missing speaker IP to include it in automatic discovery. Details shows what each speaker reported.

Version 1.8 retries model detection. Use Edit next to a speaker to choose its model. This is saved locally by device ID. Choose Automatic to clear the override.

Windows 1.7 adds an optional Explorer right-click menu. Extract to a permanent location, enable the checkbox and play once to remember your rooms. Right-click a directory and choose Play folder on Sonos. Untick the checkbox before moving the executable.

Version 1.6 shows model illustrations and individual room volume controls. A green dot indicates active FolderPlay playback. Hover over the speaker for its IP and firmware. Find rooms refreshes the cached values.

Version 1.5 adds song checkboxes, Tick all and Untick all. Repeat loops only ticked songs. Unticking a playing song lets it finish.

Version 1.4 adds a seek slider. Drag to preview the time and release to seek. Sonos must report the track duration.

Open a folder, tick a room and press **Play folder**. Tick additional rooms to group them. Group changes persist on Sonos. Untick the last room to stop. If discovery fails, enter a speaker IPv4 address and click **Find rooms**. Keep network shares mounted throughout playback.

## Build with the .NET 10 SDK

Run from the repository root. Each project includes its own version of the playback engine.

```sh
dotnet publish Windows/FolderPlay.csproj -c Release -r win-x64
dotnet publish macOS/FolderPlay.csproj -c Release -r osx-arm64
dotnet publish macOS/FolderPlay.csproj -c Release -r osx-x64
dotnet run --project Tests/Check.csproj
```

The publish commands build executables. Mac app bundling, signing and disk image creation are separate steps. Tests use a simulated speaker on loopback port 1400 and the Windows engine.
