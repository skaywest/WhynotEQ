# WhynotEQ

A Windows system equalizer with a custom blue interface. The intended product is a **standalone DSP + Windows Audio Processing Object (APO)**. Equalizer APO is not part of the target architecture.

## Project status

**Architecture migration in progress. Do not use the current v0.1 executable to apply audio settings.** The existing WPF prototype still contains the old Equalizer APO configuration writer. During migration, its Apply/Bypass actions are being disabled so this legacy code cannot modify an Equalizer APO installation.

The current CI success only proves that the legacy WPF project and its unit tests build. It does not prove that a standalone APO exists or that system audio is being processed by WhynotEQ.

## Target architecture

- A native C++ DSP core, shared by the APO and tested independently.
- A native Windows APO COM component that processes audio inside the Windows audio engine.
- The WPF app remains the control panel and edits WhynotEQ settings; it does not process or reroute audio itself.
- No Equalizer APO, VB-CABLE, virtual audio endpoint, game injection, overlay, input hooks, custom kernel-mode audio driver, Windows service, or scheduled task.
- No blocking work, file I/O, locks, heap allocations, or UI calls on the APO real-time processing path.
- Install/uninstall must be explicit, reversible, and use a correctly packaged Windows component. The APO must fail safely to pass-through if settings are unavailable or invalid.

## Important Windows deployment limitation

A custom APO is a user-mode COM component, but Windows does not provide a supported global registration switch that attaches one third-party APO to every unrelated audio driver. The componentized APO model associates the APO device with a particular audio device; Microsoft explicitly documents that a componentized APO cannot be globally registered and reused by multiple different drivers.

Therefore, initial support must target a specific, tested playback-device driver/package. Wider support may require separate compatible extension packages for additional device families. We will not modify arbitrary vendor driver INF files automatically, replace the user's audio driver, or claim universal Realtek/USB/Bluetooth support.

Windows 11 21H2 and later use the `AudioProcessingObject` INF class. Windows 10 uses `SoftwareComponent` and has separate packaging requirements. The first native deployment milestone will target Windows 11 x64; Windows 10 support is a separate packaging milestone, not an assumption.

## Development milestones

1. **DSP core:** portable C++ biquad engine, 10-band graphic EQ, preamp, five parametric peaking filters, stable parameter validation, deterministic tests.
2. **APO shell:** COM activation, format negotiation, lock/unlock lifecycle, real-time-safe processing, channel/sample-format handling, pass-through fallback.
3. **Settings bridge:** validated configuration exchange between WPF and APO without blocking or file access in the real-time callback; safe update semantics.
4. **Device integration:** one explicitly supported Windows 11 playback device, using a componentized APO package based on Microsoft's documented model and samples.
5. **Installer and recovery:** signed package strategy, install/uninstall, restore previous device configuration, diagnostics and clear rollback.
6. **Hardware validation:** actual playback tests, device switching, sleep/resume, sample rates, channel layouts, latency and CPU measurement on a real PC.

## Existing prototype

The current `src/WhynotEQ` WPF application contains the visual EQ, preset management, response-curve display and legacy Equalizer APO writer. The UI and preset model may be reused, but the configuration writer and all Equalizer APO-specific settings/diagnostics must be removed before the app can be called standalone.

## Build status

The old WPF prototype has a passing Windows CI build. Native APO code, its INF package, signing, installation and actual audio processing are **not implemented yet**. A successful compile or DSP unit test will never be described as proof of working system audio.

## References

- [Microsoft: Audio Processing Object Architecture](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/audio-processing-object-architecture)
- [Microsoft: Implementing Audio Processing Objects](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/implementing-audio-processing-objects)
- [Microsoft: Deploying Audio Processing Objects](https://learn.microsoft.com/en-us/windows-hardware/drivers/dashboard/deploying-audio-processing-objects)
- [Microsoft Windows Driver Samples: SysVAD APO](https://github.com/microsoft/Windows-driver-samples/tree/main/audio/sysvad/APO)

