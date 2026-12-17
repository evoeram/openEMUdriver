// C ABI bridge used by the WPF control panel.
// SPDX-License-Identifier: LGPL-2.1-or-later
#include "../src/emu_usb.h"
#include <windows.h>
#include <stdint.h>
#include <string.h>

using namespace oed;

struct EmuPanelStatus {
    uint32_t current_rate;
    int32_t  rate_valid;
    int32_t  clock_source;
    int32_t  clock_valid;
    int32_t  spdif_format;
    int32_t  spdif_valid;
    int32_t  soft_limit;
    int32_t  soft_limit_valid;
    int32_t  digital_locked;
    int32_t  digital_lock_valid;
    uint32_t digital_rate;
    int32_t  digital_rate_valid;
    int32_t  input_channels;
    int32_t  output_channels;
};

struct PanelHandle {
    EmuDevice device;
    DeviceInfo info{};
    bool open = false;
};

static bool OpenFirst(PanelHandle* h) {
    h->open = false;
    DeviceInfo list[8]{};
    const int n = enumerateDevices(list, 8);
    for (int i = 0; i < n; i++) {
        if (h->device.open(list[i])) {
            h->info = list[i];
            h->open = true;
            return true;
        }
    }
    return false;
}

static const uint32_t kRates[] = {44100, 48000, 88200, 96000, 176400, 192000};

extern "C" {

__declspec(dllexport) void* __stdcall EmuPanel_Create() {
    PanelHandle* h = new PanelHandle();
    OpenFirst(h);
    return h;
}

__declspec(dllexport) void __stdcall EmuPanel_Destroy(void* handle) {
    PanelHandle* h = (PanelHandle*)handle;
    if (!h) return;
    h->device.close();
    delete h;
}

__declspec(dllexport) int __stdcall EmuPanel_Refresh(void* handle) {
    PanelHandle* h = (PanelHandle*)handle;
    if (!h) return 0;
    h->device.close();
    return OpenFirst(h) ? 1 : 0;
}

__declspec(dllexport) int __stdcall EmuPanel_IsOpen(void* handle) {
    PanelHandle* h = (PanelHandle*)handle;
    return h && h->open && h->device.isOpen() ? 1 : 0;
}

__declspec(dllexport) int __stdcall EmuPanel_GetDeviceName(void* handle, wchar_t* out, int cap) {
    PanelHandle* h = (PanelHandle*)handle;
    if (!out || cap <= 0) return 0;
    out[0] = 0;
    if (!h || !h->open) return 0;
    switch (h->info.model) {
    case MODEL_0202: wcscpy_s(out, (rsize_t)cap, L"E-MU 0202 USB"); break;
    case MODEL_0404: wcscpy_s(out, (rsize_t)cap, L"E-MU 0404 USB"); break;
    case MODEL_TRACKER: wcscpy_s(out, (rsize_t)cap, L"E-MU Tracker Pre USB"); break;
    case MODEL_0204: wcscpy_s(out, (rsize_t)cap, L"E-MU 0204 USB"); break;
    default: wcscpy_s(out, (rsize_t)cap, L"E-MU USB Audio"); break;
    }
    return 1;
}

__declspec(dllexport) int __stdcall EmuPanel_GetRates(void* handle, uint32_t* out, int cap) {
    PanelHandle* h = (PanelHandle*)handle;
    if (!h || !h->open || !out || cap <= 0) return 0;
    int n = 0;
    for (uint32_t rate : kRates) {
        bool supported = false;
        for (int i = 0; i < h->device.formatCount(0); i++)
            if (h->device.formats(0)[i].rate == rate) supported = true;
        if (supported && n < cap) out[n++] = rate;
    }
    return n;
}

__declspec(dllexport) int __stdcall EmuPanel_GetStatus(void* handle, EmuPanelStatus* out) {
    PanelHandle* h = (PanelHandle*)handle;
    if (!out) return 0;
    memset(out, 0, sizeof(*out));
    if (!h || !h->open || !h->device.isOpen()) return 0;

    uint32_t rate = 0;
    out->rate_valid = h->device.getClockRate(rate) && rate != 0 ? 1 : 0;
    out->current_rate = rate;

    uint8_t value = 0;
    out->clock_valid = h->device.getClockSource(value) ? 1 : 0;
    out->clock_source = value;

    value = 0;
    out->spdif_valid = h->device.getSpdifFormat(value) ? 1 : 0;
    out->spdif_format = value;

    value = 0;
    out->soft_limit_valid = h->device.getSoftLimit(value) ? 1 : 0;
    out->soft_limit = value;

    value = 0;
    out->digital_lock_valid = h->device.getDigLock(value) ? 1 : 0;
    out->digital_locked = value;
    rate = 0;
    out->digital_rate_valid = h->device.getDigRate(rate) ? 1 : 0;
    out->digital_rate = rate;

    int maxIn = 0, maxOut = 0;
    for (int i = 0; i < h->device.formatCount(1); i++)
        if ((int)h->device.formats(1)[i].channels > maxIn) maxIn = h->device.formats(1)[i].channels;
    for (int i = 0; i < h->device.formatCount(0); i++)
        if ((int)h->device.formats(0)[i].channels > maxOut) maxOut = h->device.formats(0)[i].channels;
    out->input_channels = maxIn;
    out->output_channels = maxOut;
    return 1;
}

__declspec(dllexport) int __stdcall EmuPanel_SetRate(void* handle, uint32_t rate) {
    PanelHandle* h = (PanelHandle*)handle;
    return h && h->open && h->device.setClockRate(rate) ? 1 : 0;
}

__declspec(dllexport) int __stdcall EmuPanel_SetClockSource(void* handle, int source) {
    PanelHandle* h = (PanelHandle*)handle;
    return h && h->open && source >= 0 && source <= 1 &&
           h->device.setClockSource((uint8_t)source) ? 1 : 0;
}

__declspec(dllexport) int __stdcall EmuPanel_SetSpdifFormat(void* handle, int format) {
    PanelHandle* h = (PanelHandle*)handle;
    return h && h->open && format >= 0 && format <= 2 &&
           h->device.setSpdifFormat((uint8_t)format) ? 1 : 0;
}

__declspec(dllexport) int __stdcall EmuPanel_SetSoftLimit(void* handle, int on) {
    PanelHandle* h = (PanelHandle*)handle;
    return h && h->open && h->device.setSoftLimit(on ? 1 : 0) ? 1 : 0;
}

}
