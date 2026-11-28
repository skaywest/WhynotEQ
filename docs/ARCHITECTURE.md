# WhynotEQ native audio architecture

## Decision

WhynotEQ will use its own native DSP engine hosted by a Windows Audio Processing Object (APO). Equalizer APO is explicitly out of scope. No virtual audio endpoint or custom kernel-mode audio driver will be created.

## Why APO

Windows documents APOs as user-mode COM objects containing DSP algorithms and inserted into the Windows audio engine's signal-processing graph. A graphic equalizer is a normal APO use case.

The APO processing callback runs on a real-time thread. It must not perform blocking operations, touch pageable memory, or call blocking system routines. Therefore the callback will only read already-published parameters and process the supplied audio buffers.

## Deployment constraint

The componentized APO installation model creates an APO device as a PnP child of the audio device. Microsoft explicitly states that this model does not support registering one APO globally for reuse by multiple unrelated audio drivers. Each driver must register its own APO.

The product must therefore use explicit, tested device support. The first milestone targets one Windows 11 x64 playback device. Additional device families need compatible extension packages and separate validation. Do not edit arbitrary OEM INF files or replace vendor drivers as an automatic fallback.

Windows 11 21H2+ APO packages use `Class=AudioProcessingObject`; Windows 10 packages use `Class=SoftwareComponent`. Keep these packaging paths separate.

## Runtime architecture

- `WhynotEQ.Dsp`: native, dependency-light DSP library. No Windows UI or COM dependencies.
- `WhynotEQ.Apo`: COM APO wrapper, format negotiation, channel handling, lifecycle and real-time callback.
- `WhynotEQ`: WPF control panel, preset library, settings validation and diagnostics.
- `WhynotEQ.Installer`: signed device-specific component package and reversible install/uninstall workflow.

### DSP pipeline

1. Input validation and channel/sample-format negotiation.
2. Optional preamp.
3. Ten-band graphic EQ, represented by stable biquad sections.
4. Five independently switchable parametric peaking filters.
5. Output clipping/headroom policy; no hidden automatic gain changes.
6. Pass-through when bypassed, unconfigured, or a configuration snapshot is invalid.

The exact filter topology and ordering will be locked by DSP tests before APO integration. Filter coefficients are computed outside the real-time callback and published as immutable snapshots. The audio callback must not allocate, lock, read files, access the registry, or call the UI.

## Settings exchange

The WPF app must never ask the APO to read a settings file from its processing callback. The bridge will publish a fully validated, versioned parameter snapshot from a non-real-time thread. The APO will consume a stable snapshot without waiting on the UI or disk. If no valid snapshot exists, audio passes through unchanged.

## Safety requirements

- No changes to the user's audio driver package without explicit installer consent.
- Install/uninstall must be reversible and preserve existing device configuration.
- No kernel-mode driver, virtual endpoint, system service, scheduled task, game process interaction or injection.
- APO failure, invalid configuration or unsupported audio format must result in pass-through or a clear initialization failure, never corrupted audio.
- Never claim universal device support, zero latency, or anti-cheat compatibility without measurement.

## Validation gates

- DSP math tests: coefficients, frequency response, stability, denormals, clipping, mono/stereo/multichannel.
- APO contract tests: COM activation, format negotiation, lock/unlock, buffer flags and pass-through.
- Driver package validation: INF syntax, architecture, signing and install/uninstall.
- Hardware tests on the exact target endpoint: playback, device switching, sleep/resume, exclusive mode, sample-rate changes, CPU and latency.
