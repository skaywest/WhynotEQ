# WhynotEQ

A standalone Windows system equalizer with a custom blue interface. The target architecture is a **virtual audio endpoint + user-mode audio passthrough engine + native DSP**.

## Project status

**Architecture migration in progress. Do not use the current v0.1 executable to apply audio settings.** The existing WPF prototype still contains the old Equalizer APO configuration writer. Its Apply/Bypass actions are disabled while that legacy backend is being replaced.

The native DSP core has been added and its Windows CI build/tests have passed on commit `f4e7aeaabb0fd373241eb0d88e928b34f9033d0b`. This validates the DSP test target only; it does not mean a virtual driver or working system audio path exists yet.

## Target architecture

- A custom Windows virtual playback endpoint (WDK-based driver package) appears as a selectable Windows output device.
- The user selects **WhynotEQ Virtual Audio** as the Windows default output. WhynotEQ then forwards processed audio to the selected physical output (Realtek, USB, Bluetooth, HDMI, etc.).
- A user-mode audio engine captures the virtual endpoint stream, runs the native C++ DSP, and renders it to the chosen physical endpoint.
- The WPF app remains the control panel for EQ, presets, output selection, bypass, status and diagnostics.
- The existing native DSP core is shared by the audio engine; it must remain independent of UI and device APIs.
- No Equalizer APO, VB-CABLE or other third-party virtual cable, game injection, overlays, input hooks, or game-process interaction.
- The driver is the only kernel-mode component. DSP and UI stay in user mode. The driver should be as small and close to a standard virtual audio transport as possible.
- The audio engine must use bounded real-time processing: no unbounded work, blocking locks, disk I/O or UI calls in the audio callback.
- If the engine stops or the physical output becomes unavailable, WhynotEQ must report the failure clearly and provide a safe recovery path. We must not silently claim that audio is being processed.

## Audio routing

1. Windows applications send shared-mode playback audio to the WhynotEQ virtual endpoint.
2. The user-mode engine captures the virtual render endpoint through WASAPI loopback.
3. The engine captures buffers, converts only supported formats as needed, and runs the DSP.
4. The engine renders the processed stream to the selected physical output using WASAPI.
5. The user can bypass DSP without changing the selected physical output.

The first prototype will prioritize shared-mode PCM playback. The virtual driver must expose a real loopback path containing the actual rendered stream; WASAPI loopback alone does not manufacture this path. The Microsoft SysVAD sample simulates loopback with a tone and is a development reference, not a ready-made WhynotEQ transport. Exclusive-mode streams, protected content, spatial audio, encoded bitstreams and every unusual format are not assumed to work until explicitly tested. We will not promise bit-perfect output or zero latency.

## Development milestones

1. **DSP core:** native C++ biquad engine, 10-band graphic EQ, preamp, five parametric filters and deterministic tests.
2. **Audio-engine prototype:** a Windows-only WASAPI diagnostic target now lists render endpoints and probes loopback packet delivery. Next, build the continuous capture/DSP/render loop with explicit endpoint selection, format negotiation, bounded buffers, drift handling, underrun/overrun reporting and clean shutdown.
3. **Virtual endpoint:** WDK-based virtual audio driver package, device enumeration, supported formats, installation/uninstallation and rollback.
4. **End-to-end routing:** Windows default output → WhynotEQ virtual endpoint → DSP → physical output, with bypass and recovery tests.
5. **WPF integration:** live parameter updates, presets, output selector, processing state and diagnostics.
6. **Performance and compatibility:** measure latency, CPU, memory, stability, sleep/resume, device changes, sample-rate changes, Bluetooth and game workloads on real hardware.
7. **Installer and signing:** properly signed driver package, explicit consent, clean uninstall and restoration of the previous default output.

## Existing prototype

The current `src/WhynotEQ` WPF application contains the visual EQ, preset management, response-curve display and legacy Equalizer APO writer. The UI and preset model may be reused, but the configuration writer and all Equalizer APO-specific settings/diagnostics must be removed before the app can be called standalone.

## Important trade-offs

A virtual-endpoint design is more independent of the physical audio driver's APO registration, but it introduces a driver installation and an always-running user-mode audio transport while processing is enabled. The user must select WhynotEQ as the Windows playback device (or explicitly enable a supported automatic default-device switch). The user-mode engine must remain running to forward sound while WhynotEQ is selected as the Windows output; it is not a Windows service and runs only while processing is enabled. A crash or shutdown can interrupt playback, so recovery and clear status are release blockers.

The driver will require WDK-based development, package validation and appropriate signing for normal installation. Test-signing mode is not an acceptable end-user deployment strategy.

## Build status

The native DSP library and its test target have passed CI. The initial Windows-only WASAPI endpoint/loopback diagnostic target is now in the build workflow; its first CI result is pending. Continuous audio forwarding, the virtual driver, DSP integration, settings bridge, installer/signing and actual end-to-end playback are **not implemented yet**. The current CI artifact is not a usable WhynotEQ audio product.

## References

- [FxSound application and DSP source](https://github.com/fxsound2/fxsound-app)
- [FxSound virtual audio driver source](https://github.com/fxsound2/fxsound-driver) (architecture reference only; its repository declares AGPL-3.0 and includes a Microsoft Limited Public License file)
- [Microsoft: Virtual Audio Devices](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/virtual-audio-devices)
- [Microsoft: WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi)
- [Microsoft: WASAPI loopback recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)
- [Microsoft: Audio loopback tap-point property (Windows 11 24H2+)](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/ksproperty-audioloopback)
- [Microsoft: SysVAD audio driver sample](https://github.com/microsoft/Windows-driver-samples/tree/main/audio/sysvad)
