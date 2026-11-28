# WhynotEQ virtual audio architecture

## Decision

WhynotEQ will use a custom Windows virtual playback endpoint, a user-mode audio passthrough engine, a native DSP library and a WPF control panel. This follows the virtual-soundcard pattern used by the classic FxSound architecture. Equalizer APO, APO registration on physical devices and third-party virtual cables are out of scope.

## Components

- `WhynotEQ.VirtualAudio`: minimal WDK-based virtual audio driver/package. It exposes a virtual playback endpoint to Windows and transports audio to the user-mode engine. Keep kernel-mode code minimal; do not put EQ/DSP algorithms in the driver.
- `WhynotEQ.AudioEngine`: user-mode process that owns WASAPI capture/render clients, device enumeration, output selection, format conversion, buffering, clock-drift handling, device notifications and recovery. The first checked-in target is a diagnostic CLI that lists render endpoints and probes shared-mode WASAPI loopback; it is not yet the continuous audio forwarding engine.
- `WhynotEQ.Dsp`: native C++ DSP library, independent of Windows UI, COM and endpoint APIs.
- `WhynotEQ`: WPF control panel for presets, EQ, bypass, physical output selection, processing state and diagnostics.
- `WhynotEQ.Installer`: signed driver package plus application installation, explicit default-device setup, rollback and uninstall.

## Signal flow

1. Windows shared-mode applications render to the WhynotEQ virtual playback endpoint.
2. The engine opens a WASAPI loopback-capture client on the WhynotEQ virtual render endpoint and receives the rendered shared-mode stream.
3. The engine captures the stream and validates the negotiated format.
4. Audio is converted to the DSP's supported float format only when necessary.
5. The DSP processes bounded buffers using precomputed filter coefficients and immutable parameter snapshots.
6. The engine renders audio to the selected physical output using WASAPI shared mode.
7. Bypass skips DSP but keeps the transport active.

The first prototype targets shared-mode PCM. Exclusive mode, raw/bitstream formats, protected content, spatial audio and low-level hardware offload are unsupported until individually proven.

## Real-time and reliability requirements

- Audio callbacks must have bounded execution time and must not allocate, block on a mutex, access disk/registry, or call UI code.
- Use preallocated buffers and a bounded producer/consumer handoff between capture, DSP and render where separate clocks require it.
- Handle endpoint invalidation, sample-rate/format changes, underruns, overruns, device removal, sleep/resume and engine shutdown explicitly.
- Avoid uncontrolled buffer growth. Report measured end-to-end latency and xruns.
- Parameter updates are validated off the audio thread and published as immutable snapshots; the callback never reads settings files.
- When DSP is bypassed, the audio stream still passes through the transport unchanged.
- If the engine cannot render to the selected physical endpoint, show a clear error and provide a recovery action. Do not claim sound is processed when it is not.
- Do not automatically switch the user's default playback device without explicit opt-in. Save the previous default and restore it on uninstall if the user confirms.

## Reference implementation and licensing

The FxSound repositories are architectural references only. The FxSound driver repository declares AGPL-3.0 and also includes a Microsoft Limited Public License file. Do not copy or adapt its source into WhynotEQ until the exact license obligations and compatibility with WhynotEQ distribution have been reviewed. The initial implementation should be independently authored against the Windows WDK and documented Windows audio interfaces.

## Driver and installation constraints

The virtual endpoint requires a WDK-based driver package and a properly signed driver for normal end-user installation. Test-signing mode is for development only and is not an end-user installer solution.

The driver should expose only the formats and channel layouts actually supported by the end-to-end engine. Start with a conservative PCM format matrix; expand only after hardware testing. The kernel component must not contain the DSP engine, preset logic, network access, telemetry or application policy.

Installation must be explicit and reversible. It must not modify unrelated OEM audio INF files, replace physical audio drivers, create scheduled tasks, or install an always-on Windows service. The user-mode audio engine runs only while WhynotEQ processing is enabled; it is not a Windows service or scheduled task. Closing/stopping the engine means the virtual endpoint can no longer forward audio, so the app must clearly show this state and provide a safe way to switch back to the physical output.

## Windows 11 loopback requirements

WASAPI loopback capture is available only for shared-mode render streams. It does not create an audio tap by itself: the virtual endpoint/driver must expose a real loopback path that returns the actual rendered stream. The Microsoft SysVAD sample is useful as a WDK reference, but its sample virtual driver simulates loopback with a generated tone rather than implementing a production mixer. We must not mistake a successful SysVAD build or an active loopback meter for proof that WhynotEQ audio is being transported.

For the WhynotEQ driver:
- Implement a real render-to-loopback data path (a loopback pin or an explicitly paired capture endpoint) that exposes the actual mixed PCM stream.
- Verify that the capture data is the same signal sent to the virtual render endpoint, with the intended pre/post volume and mute behavior.
- For Windows 11 24H2 and later, review and implement the `KSPROPERTY_AUDIOLOOPBACK_TAPPOINT_CAPS` capability query and honor the OS-selected loopback tap-point attribute. This requirement is documented for Windows 11 24H2.
- The first audio-engine milestone is shared-mode PCM only. WASAPI loopback cannot capture an exclusive-mode render stream.
- Test silence, impulses, left/right channel identity, multiple simultaneous application streams, endpoint volume/mute, format changes, device stop/start and sleep/resume.

The exact minimum Windows 11 release/build will be set after confirming the target machine's `winver` version. Do not assume every Windows 11 release has identical loopback-driver requirements.

## DSP pipeline

1. Input format conversion to interleaved float32.
2. Optional preamp.
3. Ten-band graphic EQ using stable biquad sections.
4. Five independently switchable parametric peaking filters.
5. Headroom/clipping policy, exposed and tested rather than silently changing gain.
6. Output conversion to the negotiated physical endpoint format.

The current DSP core's `Configure` operation is not safe to call concurrently with `Process`. Before live UI integration, implement immutable double-buffered snapshots or another lock-free bounded handoff; do not add a mutex to the audio callback.

## Validation gates

- DSP math: frequency response, coefficients, stability, parameter validation, headroom, denormals, mono/stereo/multichannel.
- Engine: WASAPI initialization, format negotiation, capture/render synchronization, clock drift, buffer sizing, endpoint changes and shutdown.
- Driver: INF/package validation, supported format matrix, install/uninstall, device enumeration, signing and recovery.
- End-to-end: audible playback through several physical output classes, bypass, output switching, sleep/resume, sample-rate changes, latency, CPU and memory under gaming load.
- Release: signed installer, rollback, diagnostics and documented limitations.

## Windows 11 development target

The first supported development platform is Windows 11 x64. The exact minimum Windows 11 release/build is not yet fixed; verify the target PC with `winver` before locking the driver's loopback property implementation and package target. Windows 11 24H2 and later require the audio loopback tap-point capability/property path documented by Microsoft.

## Current implementation status

The native DSP library and CI test target exist. The virtual driver, user-mode WASAPI engine, DSP-to-engine settings bridge, WPF integration, installer/signing and end-to-end playback do not exist yet. No current build should be described as a working system equalizer.
