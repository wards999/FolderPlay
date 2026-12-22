# FolderPlay

Play a local folder or mounted network share on Sonos without indexing your music library. The computer serves each selected track over local HTTP. Keep the app open and the computer awake on a trusted network.

## Preview downloads

See GitHub Releases for Windows 1.2 (x64 ZIP) and macOS 1.3 (Apple silicon and Intel DMGs, macOS 15 or later). The Windows build is unsigned and the Mac builds are ad hoc signed without Apple notarisation. Physical Sonos playback and Mac hardware testing are still pending.

## Getting started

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
