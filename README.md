<p align="center">
  <img src="Assets/Unison-256.png" width="128" alt="Unison logo">
</p>

<h1 align="center">Unison</h1>

<p align="center">Play your PC's sound on several speakers and headphones at once, in sync.</p>

![Unison mixer](docs/mixer.png)

## What it does

Windows only plays sound on one device at a time. This small app takes everything playing on one device
and plays it on as many others as you like: speakers, headphones, a TV, a Bluetooth speaker, without limits.
Additionally, you also have a few funky effects to add to the playback.

- **Pick a source and outputs.** Choose the device to capture the audio from, then switch on every output that
  should play it. It has to be selected as the output device in Windows or whatever source you want to mirror the sound from.
- **Volume per output.** Each output has its own separate volume.
- **Delay sync.** Outputs often lag each other (Bluetooth especially). The app figures out a delay per-device and plays the sound accordingly.
- **Effects.** Reverb, echo, muffle and bass, plus a master volume. Each output has an FX switch, so
  you can use effects on some outputs and keep others clean.
- **Remembers your setup.** Devices, volumes, delays and effects are saved between runs.

![Device screen](docs/devices.png)

## Which version to download

Go to [Releases](../../releases) and download one of these:

| File | Size | Pick it if |
|---|---|---|
| **`Unison.exe`** | ~60 MB | You're not sure. Works on any 64-bit Windows 10/11 PC, nothing else to install. |
| **`Unison-small.exe`** | ~2 MB | You already have the [.NET Desktop Runtime](https://dotnet.microsoft.com/download/dotnet) (x64), version 9 or newer, or don't mind installing it once. If it's missing, Windows offers the download when you open the app. |

There's no installer, you can just run it. Windows SmartScreen may warn that the app
is unrecognised, because it isn't code-signed.

## How to use it

1. Under **Capture from**, pick the device whose sound you want to share. This is usually the one
   Windows is playing on.
2. Under **Play on**, switch on the outputs that should play it.
3. Press **Start**. Adjust volume and delay per output, and open **Effects** on the right.
4. If the outputs sound out of step, drag or scroll on the **Delay** box of the ones that play
   early until they match.

## Disclaimer

This is a small personal project I made for myself and some friends, so there will be some rough edges.
It was built with help from AI tools, mainly Claude Code.

## Built with

- C# and WPF on [.NET 9](https://dotnet.microsoft.com/)
- [NAudio](https://github.com/naudio/NAudio) (WASAPI): loopback capture of the source device and
  playback on each output. Each output is resampled to its own format and its speed is nudged by
  up to ±0.5 % so it doesn't drift out of sync.
- Settings are stored in `%AppData%\Unison\settings.json`.

## Building from source

Needs the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```powershell
# Standalone (Unison.exe)
dotnet publish Unison.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true

# Small (needs the .NET Desktop Runtime 9 or newer)
dotnet publish Unison.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```
