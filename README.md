# Unison

Plays the sound from one audio device on several outputs at once (speakers, headphones, a second PC's
audio, …), with volume, delay sync and effects for each output.

## Install

Download `Unison.exe` from the latest release and run it. Nothing else to install (Windows 10/11, 64-bit).
Windows SmartScreen may warn that the app is unrecognised: click **More info → Run anyway**.

## Use

1. Under **Capture from**, pick the device whose sound you want to share.
2. Under **Play on**, switch on every output that should play it.
3. Press **Start**. Use **Measure delays** to line the outputs up so they play in sync.

## Build

Needs the .NET 9 SDK.

```
dotnet publish Unison.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```
