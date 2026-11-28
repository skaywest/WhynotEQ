#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <mmdeviceapi.h>
#include <propvarutil.h>
#include <wrl/client.h>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <iomanip>
#include <iostream>
#include <string>

using Microsoft::WRL::ComPtr;

namespace
{
    class UniqueHandle final
    {
    public:
        explicit UniqueHandle(HANDLE handle = nullptr) noexcept : handle_(handle) {}
        ~UniqueHandle() { if (handle_ && handle_ != INVALID_HANDLE_VALUE) CloseHandle(handle_); }
        UniqueHandle(const UniqueHandle&) = delete;
        UniqueHandle& operator=(const UniqueHandle&) = delete;
        [[nodiscard]] HANDLE Get() const noexcept { return handle_; }
    private:
        HANDLE handle_{};
    };

    bool PrintFailure(const wchar_t* operation, HRESULT hr)
    {
        std::wcerr << L"[error] " << operation << L" failed (HRESULT=0x"
                   << std::hex << std::uppercase << static_cast<unsigned long>(hr)
                   << std::dec << L")\n";
        return false;
    }

    bool PrintDevice(IMMDevice* device, bool isDefault)
    {
        LPWSTR id = nullptr;
        HRESULT hr = device->GetId(&id);
        if (FAILED(hr))
            return PrintFailure(L"IMMDevice::GetId", hr);

        ComPtr<IPropertyStore> properties;
        hr = device->OpenPropertyStore(STGM_READ, &properties);
        if (FAILED(hr))
        {
            CoTaskMemFree(id);
            return PrintFailure(L"IMMDevice::OpenPropertyStore", hr);
        }

        PROPVARIANT name;
        PropVariantInit(&name);
        hr = properties->GetValue(PKEY_Device_FriendlyName, &name);
        if (FAILED(hr))
        {
            PropVariantClear(&name);
            CoTaskMemFree(id);
            return PrintFailure(L"IPropertyStore::GetValue", hr);
        }

        WAVEFORMATEX* format = nullptr;
        ComPtr<IAudioClient> audioClient;
        hr = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr,
                              reinterpret_cast<void**>(audioClient.GetAddressOf()));
        if (SUCCEEDED(hr))
            hr = audioClient->GetMixFormat(&format);

        std::wcout << (isDefault ? L"* " : L"  ")
                   << (name.vt == VT_LPWSTR && name.pwszVal ? name.pwszVal : L"(unnamed)")
                   << L"\n    ID: " << id;

        if (SUCCEEDED(hr) && format)
        {
            std::wcout << L"\n    Mix: " << format->nSamplesPerSec << L" Hz, "
                       << format->nChannels << L" ch, " << format->wBitsPerSample
                       << L" bits, tag=0x" << std::hex << format->wFormatTag << std::dec;
        }
        else
        {
            std::wcout << L"\n    Mix format: unavailable";
        }
        std::wcout << L"\n";

        if (format)
            CoTaskMemFree(format);
        PropVariantClear(&name);
        CoTaskMemFree(id);
        return true;
    }

    bool ListRenderDevices(IMMDeviceEnumerator* enumerator)
    {
        ComPtr<IMMDevice> defaultDevice;
        HRESULT hr = enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &defaultDevice);
        if (FAILED(hr))
            return PrintFailure(L"GetDefaultAudioEndpoint", hr);

        LPWSTR defaultId = nullptr;
        hr = defaultDevice->GetId(&defaultId);
        if (FAILED(hr))
            return PrintFailure(L"Default device GetId", hr);

        std::wcout << L"Default render endpoint:\n";
        const bool defaultPrinted = PrintDevice(defaultDevice.Get(), true);
        CoTaskMemFree(defaultId);
        if (!defaultPrinted)
            return false;

        ComPtr<IMMDeviceCollection> devices;
        hr = enumerator->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &devices);
        if (FAILED(hr))
            return PrintFailure(L"EnumAudioEndpoints", hr);

        UINT count = 0;
        hr = devices->GetCount(&count);
        if (FAILED(hr))
            return PrintFailure(L"IMMDeviceCollection::GetCount", hr);

        std::wcout << L"\nActive render endpoints:\n";
        for (UINT i = 0; i < count; ++i)
        {
            ComPtr<IMMDevice> device;
            hr = devices->Item(i, &device);
            if (FAILED(hr))
                return PrintFailure(L"IMMDeviceCollection::Item", hr);

            if (!PrintDevice(device.Get(), false))
                return false;
        }
        return true;
    }

    bool ProbeLoopback(IMMDevice* device, unsigned seconds)
    {
        WAVEFORMATEX* format = nullptr;
        ComPtr<IAudioClient> audioClient;
        HRESULT hr = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr,
                                      reinterpret_cast<void**>(audioClient.GetAddressOf()));
        if (FAILED(hr))
            return PrintFailure(L"Activate IAudioClient", hr);

        hr = audioClient->GetMixFormat(&format);
        if (FAILED(hr))
            return PrintFailure(L"GetMixFormat", hr);

        const auto freeFormat = [&]() { if (format) { CoTaskMemFree(format); format = nullptr; } };

        UniqueHandle eventHandle(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        if (!eventHandle.Get())
        {
            freeFormat();
            std::wcerr << L"[error] CreateEventW failed.\n";
            return false;
        }

        constexpr DWORD flags = AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_EVENTCALLBACK;
        hr = audioClient->Initialize(AUDCLNT_SHAREMODE_SHARED, flags, 0, 0, format, nullptr);
        if (FAILED(hr))
        {
            freeFormat();
            return PrintFailure(L"IAudioClient::Initialize (shared loopback)", hr);
        }

        hr = audioClient->SetEventHandle(eventHandle.Get());
        if (FAILED(hr))
        {
            freeFormat();
            return PrintFailure(L"IAudioClient::SetEventHandle", hr);
        }

        ComPtr<IAudioCaptureClient> capture;
        hr = audioClient->GetService(IID_PPV_ARGS(&capture));
        if (FAILED(hr))
        {
            freeFormat();
            return PrintFailure(L"GetService IAudioCaptureClient", hr);
        }

        UINT32 bufferFrames = 0;
        hr = audioClient->GetBufferSize(&bufferFrames);
        if (FAILED(hr))
        {
            freeFormat();
            return PrintFailure(L"IAudioClient::GetBufferSize", hr);
        }

        std::wcout << L"Loopback probe: " << format->nSamplesPerSec << L" Hz, "
                   << format->nChannels << L" channels, " << format->wBitsPerSample
                   << L" bits; endpoint buffer " << bufferFrames << L" frames.\n";
        freeFormat();

        hr = audioClient->Start();
        if (FAILED(hr))
            return PrintFailure(L"IAudioClient::Start", hr);

        std::uint64_t totalFrames = 0;
        std::uint64_t nonSilentPackets = 0;
        std::uint64_t silentPackets = 0;
        const auto stopAt = std::chrono::steady_clock::now() + std::chrono::seconds(seconds);

        while (std::chrono::steady_clock::now() < stopAt)
        {
            const DWORD wait = WaitForSingleObject(eventHandle.Get(), 1000);
            if (wait == WAIT_FAILED)
            {
                audioClient->Stop();
                std::wcerr << L"[error] WaitForSingleObject failed.\n";
                return false;
            }

            if (wait == WAIT_TIMEOUT)
                continue;

            for (;;)
            {
                UINT32 packetFrames = 0;
                hr = capture->GetNextPacketSize(&packetFrames);
                if (FAILED(hr))
                {
                    audioClient->Stop();
                    return PrintFailure(L"GetNextPacketSize", hr);
                }
                if (packetFrames == 0)
                    break;

                BYTE* data = nullptr;
                DWORD packetFlags = 0;
                UINT64 devicePosition = 0;
                UINT64 qpcPosition = 0;
                hr = capture->GetBuffer(&data, &packetFrames, &packetFlags,
                                        &devicePosition, &qpcPosition);
                if (FAILED(hr))
                {
                    audioClient->Stop();
                    return PrintFailure(L"IAudioCaptureClient::GetBuffer", hr);
                }

                totalFrames += packetFrames;
                if ((packetFlags & AUDCLNT_BUFFERFLAGS_SILENT) != 0)
                    ++silentPackets;
                else
                    ++nonSilentPackets;

                hr = capture->ReleaseBuffer(packetFrames);
                if (FAILED(hr))
                {
                    audioClient->Stop();
                    return PrintFailure(L"IAudioCaptureClient::ReleaseBuffer", hr);
                }
            }
        }

        hr = audioClient->Stop();
        if (FAILED(hr))
            return PrintFailure(L"IAudioClient::Stop", hr);

        std::wcout << L"Captured frames: " << totalFrames
                   << L"; non-silent packets: " << nonSilentPackets
                   << L"; silent packets: " << silentPackets << L"\n";
        if (totalFrames == 0)
        {
            std::wcout << L"[warning] No audio packets received. Play audio during the probe.\n";
            return false;
        }
        if (nonSilentPackets == 0)
        {
            std::wcout << L"[warning] All received packets were marked silent.\n";
            return false;
        }
        std::wcout << L"[ok] WASAPI loopback packets received. This does not validate a WhynotEQ virtual driver.\n";
        return true;
    }
}

int wmain(int argc, wchar_t** argv)
{
    const HRESULT init = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(init))
        return PrintFailure(L"CoInitializeEx", init) ? 0 : 1;

    ComPtr<IMMDeviceEnumerator> enumerator;
    HRESULT hr = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL,
                                  IID_PPV_ARGS(&enumerator));
    if (FAILED(hr))
    {
        CoUninitialize();
        return PrintFailure(L"CoCreateInstance MMDeviceEnumerator", hr) ? 0 : 1;
    }

    bool success = false;
    if (argc == 1 || std::wstring(argv[1]) == L"--list")
    {
        success = ListRenderDevices(enumerator.Get());
    }
    else if (std::wstring(argv[1]) == L"--probe-default-loopback")
    {
        unsigned seconds = 5;
        if (argc >= 3)
            seconds = std::clamp(static_cast<unsigned>(_wtoi(argv[2])), 1U, 30U);

        ComPtr<IMMDevice> device;
        hr = enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &device);
        success = FAILED(hr) ? PrintFailure(L"GetDefaultAudioEndpoint", hr)
                             : ProbeLoopback(device.Get(), seconds);
    }
    else if (std::wstring(argv[1]) == L"--probe-loopback" && argc >= 3)
    {
        unsigned seconds = 5;
        if (argc >= 4)
            seconds = std::clamp(static_cast<unsigned>(_wtoi(argv[3])), 1U, 30U);

        ComPtr<IMMDevice> device;
        hr = enumerator->GetDevice(argv[2], &device);
        success = FAILED(hr) ? PrintFailure(L"IMMDeviceEnumerator::GetDevice", hr)
                             : ProbeLoopback(device.Get(), seconds);
    }
    else
    {
        std::wcout << L"WhynotEQ.AudioEngine diagnostic\n"
                   << L"  --list\n"
                   << L"  --probe-default-loopback [seconds]\n"
                   << L"  --probe-loopback <endpoint-id> [seconds]\n";
        success = false;
    }

    enumerator.Reset();
    CoUninitialize();
    return success ? 0 : 1;
}
