# WhynotEQ

A lightweight, portable Windows system equalizer with a custom blue interface.

## Project status

Early development. The first milestone is a portable Windows x64 desktop app that edits a dedicated Equalizer APO include file. It does not install a virtual audio device, inject into games, install services, or create background tasks.

## Audio architecture

WhynotEQ uses Equalizer APO as the system audio processing layer. Equalizer APO must be installed separately and enabled for the intended playback device using its Configurator. WhynotEQ manages only its own `WhynotEQ.txt` configuration include; it must preserve existing Equalizer APO configuration.

No zero-latency guarantee is made. Actual latency and stability must be measured on the target PC.

## Build

Requirements: Windows 10/11 x64 and .NET 8 SDK.

```powershell
dotnet publish .\src\WhynotEQ\WhynotEQ.csproj -c Release -r win-x64 --self-contained true
```

The publish output is a self-contained Windows x64 application.

## Safety principles

- No game process access, injection, overlays, or input hooks.
- No virtual audio endpoint or custom kernel driver.
- No service, scheduled task, or automatic background startup.
- Never replace the user's complete Equalizer APO configuration.
- Back up the main APO config before adding the WhynotEQ include.
- The user remains in control of device activation and removal.

## License

TBD.
