# WhynotEQ

A lightweight, portable Windows system equalizer with a custom blue interface.

## Current status

**Early prototype (v0.1 development).** The WPF interface and Equalizer APO configuration writer are on the `dev` branch. Windows x64 publishing and ZIP packaging have passed GitHub Actions. This confirms compilation and packaging only; audio-path behavior still requires testing on a Windows PC with Equalizer APO installed.

## Audio architecture

WhynotEQ uses **Equalizer APO** as its system audio processing layer. Equalizer APO is installed separately and must be enabled for the intended playback device using its Configurator. WhynotEQ does not create a virtual output device.

The app writes a dedicated `WhynotEQ.txt` include file and adds an `Include: WhynotEQ.txt` line to the end of Equalizer APO's `config.txt`. It creates a timestamped backup of `config.txt` before making that change and does not replace the user's existing filter configuration. If a `WhynotEQ.txt` already exists, it is backed up once as `WhynotEQ.txt.whynoteq-original-backup`; if it did not exist, a small marker file records that fact. If the include file is later edited or replaced by the user, WhynotEQ creates a timestamped backup before overwriting those newer contents. If updating `config.txt` fails after the include is written, the previous include is restored (or the newly created include is removed). Before replacing `config.txt`, WhynotEQ re-reads it and aborts if its bytes changed during preparation, then restores the include; this reduces the chance of overwriting a concurrent edit but is not a filesystem-wide lock. If that automatic rollback also fails, the app reports both failures and identifies the recovery backup; it preserves any rollback staging file that may help manual recovery. Because Equalizer APO's `Device:`, `Channel:`, and `Stage:` directives affect following lines, the app checks the scope at an existing `Include: WhynotEQ.txt` line, or the final scope if it needs to append that line. It warns about restrictive scopes, duplicate WhynotEQ includes, and includes inside an `If:` block. It also warns when other `Include:` files are present, because their contents are not parsed and may change scope. Check these warnings if the EQ does not affect the intended playback device or channels.

## Features in the prototype

- 10-band graphic EQ (31 Hz to 16 kHz).
- Built-in presets: Flat, Bass Boost, Bass Cut, Vocal Clarity, Treble Boost, and Gaming / Footsteps. Presets change the on-screen EQ curve; click Apply settings to write them to Equalizer APO.
- Save, load, replace, delete, import and export named custom presets. Presets store the graphic EQ, preamp and all five parametric filters as JSON files in a portable `Presets` folder beside the executable; imported files are validated before being accepted.
- Live estimated frequency-response graph for the combined Graphic EQ, PEQ and preamp. The curve is an approximation for visualization, not a measurement of the audio device or Equalizer APO output.
- Five-band parametric EQ with independently enabled peaking filters (20–20000 Hz, ±12 dB, Q 0.1–10).
- Preamp control with a conservative post-apply clipping-headroom warning when positive EQ boosts may exceed available headroom.
- Apply and bypass controls.
- Remembers the selected APO config folder, graphic EQ values, parametric filter settings, preamp and bypass state in `WhynotEQ.settings.json` beside the executable.
- No virtual audio endpoint, custom kernel driver, game injection, overlay, input hook, Windows service, or scheduled task.

## Automated checks

The Windows CI runs the automated test suite before publishing the portable package. Tests cover custom preset validation and JSON round-trips, graphic EQ interpolation, peaking-filter response math, generated Equalizer APO commands, bypass output, include-line detection, and configuration-scope warnings. Passing CI confirms the tested logic and Windows build; it does not replace listening and latency checks on the target PC.

## Requirements

- Windows 10/11 x64.
- .NET 8 is included in the self-contained publish.
- Equalizer APO installed separately for system-wide audio processing.

## Build

Install the .NET 8 SDK on Windows, then run:

```powershell
dotnet publish .\src\WhynotEQ\WhynotEQ.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish
```

GitHub Actions builds the same Windows x64 portable package on pushes to `main` and `dev`.

## First use

1. Install Equalizer APO from its official project source.
2. Open Equalizer APO Configurator and enable it for the actual playback device (for example, the Realtek headphones output).
3. Restart Windows if the Configurator requests it.
4. Extract and run WhynotEQ from a folder where the current Windows user can write its settings file.
5. Select the Equalizer APO config folder containing `config.txt`.
6. Click **Apply settings**. If Windows denies writing under Program Files, close the app and run it as administrator only for the apply operation.
7. Keep the generated backup file. Do not manually remove Equalizer APO's other configuration entries.

## Latency and compatibility

WhynotEQ adds no virtual-device routing layer. Equalizer APO applies processing in the Windows audio path, but actual end-to-end latency depends on the device, driver, Windows audio mode, and buffer settings. **No zero-latency or universal anti-cheat compatibility guarantee is made.** WhynotEQ does not interact with game processes or anti-cheat processes.

## Safety and removal

- To bypass WhynotEQ, use the **Bypass** button; this leaves the Equalizer APO include in place but writes no active WhynotEQ filters.
- To fully detach it, remove only the `Include: WhynotEQ.txt` line added by WhynotEQ from Equalizer APO's `config.txt`, then delete `WhynotEQ.txt`.
- The timestamped `config.txt.whynoteq-backup-*` file is a recovery copy. Restore it only if you understand that it will roll back any later edits made to `config.txt`.

## License

TBD.
