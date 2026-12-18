// GhostDTaskbar.dll
//
// ghost|D's taskbar helper. It is loaded into explorer.exe for the taskbar UI
// thread only while the user has taskbar styling switched on. The helper:
//   1. creates a message-only control window on the taskbar thread,
//   2. attaches a XAML diagnostics TAP to that thread,
//   3. finds the taskbar's BackgroundFill / BackgroundStroke rectangles and
//      replaces their brush with a transparent or acrylic one,
//   4. paints the matching window accent on Shell_TrayWnd, and
//   5. restores every saved brush when ghost|D exits or asks it to stop.
//
// This is an independent implementation. It uses public Windows interfaces and
// our own protocol, class name and CLSID; no code or assets are copied from
// other taskbar tools.

#include <windows.h>
#include <ocidl.h>
#include <xamlom.h>
#include <dwmapi.h>
#include <stdarg.h>
#include <stdio.h>
#include <string>
#include <vector>

#undef GetCurrentTime
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>

namespace wux = winrt::Windows::UI::Xaml;
namespace wf = winrt::Windows::Foundation;
using winrt::Windows::UI::Color;

#define GHOSTD_TASKBAR_PROTOCOL 2
#define GHOSTD_INJECT_MSG L"GhostD.Taskbar.Inject.v2"
#define GHOSTD_CTL_CLASS L"GhostD.Taskbar.Control.v2"

// Host -> helper. wParam: low byte mode, bit 8 = show top line. lParam:
// 0xAARRGGBB tint. QUERY returns MAKELRESULT(protocol, tracked rectangles).
#define GHOSTD_MSG_SET (WM_APP + 1)
#define GHOSTD_MSG_HOST_EXIT (WM_APP + 2)
#define GHOSTD_MSG_QUERY (WM_APP + 3)
#define GHOSTD_MSG_HELLO (WM_APP + 4)
#define GHOSTD_MSG_RESTORE (WM_APP + 5)
#define GHOSTD_MSG_REAPPLY (WM_APP + 6)

// Keep these values in step with TaskbarMode in src/Taskbar.cs.
enum GhostDMode {
    ModeOriginal = 0,
    ModeClear = 1,
    ModeAcrylic = 2,
    ModeOpaque = 3,
    ModeBlur = 4,
};

static const CLSID CLSID_GhostDTap =
    {0x9f2c4b71, 0x6d3a, 0x4e58, {0x8a, 0x11, 0x2c, 0x7f, 0x5b, 0x90, 0xd4, 0x63}};

static HMODULE g_module;
static bool g_inExplorer;
static HANDLE g_log = INVALID_HANDLE_VALUE;

static DWORD g_uiThread;
static HWND g_ctl;
static int g_mode = ModeOriginal;
static DWORD g_tint = 0xFF101114;
static bool g_line = true;
static bool g_tapStarted;
static bool g_applying;
static volatile LONG g_override;
static DWORD g_hostPid;
static HANDLE g_hostProcess;
static HANDLE g_hostWait;

static winrt::com_ptr<IXamlDiagnostics> g_diag;
static winrt::com_ptr<IVisualTreeService> g_service;

struct Target {
    InstanceHandle handle;
    bool stroke;
    winrt::weak_ref<wux::Shapes::Shape> shape;
    int64_t token;
    bool saved;
    wf::IInspectable value{nullptr};
};

static std::vector<Target> g_targets;

static LRESULT CALLBACK CtlProc(HWND, UINT, WPARAM, LPARAM);
static void ApplyAll();
static void InitOnUiThread();

// ---------------------------------------------------------------------------
// Small, bounded diagnostic log. It never contains user content, only helper
// state transitions and HRESULTs, and it stops growing at 256 KiB.

static void OpenLog()
{
    wchar_t buffer[MAX_PATH];
    DWORD length = GetEnvironmentVariableW(L"LOCALAPPDATA", buffer, MAX_PATH);
    if (!length || length >= MAX_PATH) return;
    std::wstring folder(buffer);
    folder += L"\\GhostD";
    CreateDirectoryW(folder.c_str(), nullptr);
    std::wstring file = folder + L"\\taskbar-hook.log";

    WIN32_FILE_ATTRIBUTE_DATA info;
    bool tooBig = GetFileAttributesExW(file.c_str(), GetFileExInfoStandard, &info) &&
        (info.nFileSizeHigh || info.nFileSizeLow > 256 * 1024);
    g_log = CreateFileW(file.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
        nullptr, tooBig ? CREATE_ALWAYS : OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
}

static void Log(const wchar_t* format, ...)
{
    if (g_log == INVALID_HANDLE_VALUE) return;
    wchar_t text[512];
    va_list args;
    va_start(args, format);
    int count = vswprintf(text, 512, format, args);
    va_end(args);
    if (count < 0) text[511] = 0;

    SYSTEMTIME now;
    GetLocalTime(&now);
    wchar_t line[640];
    swprintf(line, 640, L"%02u:%02u:%02u.%03u %s\r\n",
        now.wHour, now.wMinute, now.wSecond, now.wMilliseconds, text);

    char utf8[2048];
    int bytes = WideCharToMultiByte(CP_UTF8, 0, line, -1, utf8, (int)sizeof(utf8) - 1, nullptr, nullptr);
    if (bytes > 1) {
        DWORD written;
        WriteFile(g_log, utf8, (DWORD)(bytes - 1), &written, nullptr);
        FlushFileBuffers(g_log);
    }
}

// ---------------------------------------------------------------------------
// Window accent

enum AccentState {
    AccentDisabled = 0,
    AccentGradient = 1,
    AccentTransparentGradient = 2,
    AccentBlurBehind = 3,
    AccentAcrylic = 4,
};

struct AccentPolicy {
    int state;
    int flags;
    DWORD color; // 0xAABBGGRR
    int animation;
};

struct WinCompAttrData {
    int attribute; // 19 = WCA_ACCENT_POLICY
    void* data;
    ULONG size;
};

typedef BOOL(WINAPI* SetWindowCompositionAttributeFn)(HWND, WinCompAttrData*);
typedef HRESULT(WINAPI* DwmSetWindowAttributeFn)(HWND, DWORD, LPCVOID, DWORD);

static SetWindowCompositionAttributeFn g_realSwca;
static DwmSetWindowAttributeFn g_realDwmSet;

static bool IsTaskbar(HWND hwnd)
{
    wchar_t name[64];
    if (!hwnd || !GetClassNameW(hwnd, name, 64)) return false;
    return wcscmp(name, L"Shell_TrayWnd") == 0 || wcscmp(name, L"Shell_SecondaryTrayWnd") == 0;
}

template <class F>
static void ForEachTaskbar(F fn)
{
    if (HWND primary = FindWindowW(L"Shell_TrayWnd", nullptr)) fn(primary);
    HWND secondary = nullptr;
    while ((secondary = FindWindowExW(nullptr, secondary, L"Shell_SecondaryTrayWnd", nullptr)) != nullptr)
        fn(secondary);
}

static DWORD ToAbgr(DWORD argb)
{
    return (argb & 0xFF00FF00) | ((argb & 0x000000FF) << 16) | ((argb >> 16) & 0x000000FF);
}

static bool SetAccent(HWND hwnd, int state, DWORD abgr, int flags)
{
    if (!g_realSwca) return false;
    AccentPolicy policy = {state, flags, abgr, 0};
    WinCompAttrData data = {19, &policy, (ULONG)sizeof(policy)};
    return g_realSwca(hwnd, &data) != FALSE;
}

// The colour itself comes from the XAML brush, which sits above the window
// backdrop. The accent is only asked to make the window behind that brush see
// through to the desktop; a tint here as well would be applied twice.
static void PaintTaskbar(HWND hwnd, int mode, DWORD tint)
{
    switch (mode) {
    case ModeOpaque:
    case ModeClear:
    case ModeBlur:
    case ModeAcrylic:
        SetAccent(hwnd, AccentTransparentGradient, 0, 2);
        break;
    default:
        break;
    }
}

// ---------------------------------------------------------------------------
// Import guard
//
// Explorer repaints its own accent on the taskbar after theme changes and on a
// number of shell events. While a custom look is active those calls would undo
// ours, so the helper redirects the imported functions. The original functions
// are always called for every other window.

static void WriteSlot(void** slot, void* value)
{
    DWORD old = 0;
    if (VirtualProtect(slot, sizeof(void*), PAGE_READWRITE, &old)) {
        InterlockedExchangePointer((PVOID volatile*)slot, value);
        VirtualProtect(slot, sizeof(void*), old, &old);
    }
}

static int PatchImports(HMODULE module, const char* dllPrefix, const char* function, void* replacement)
{
    if (!module) return 0;
    BYTE* base = (BYTE*)module;
    IMAGE_DOS_HEADER* dos = (IMAGE_DOS_HEADER*)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return 0;
    IMAGE_NT_HEADERS* nt = (IMAGE_NT_HEADERS*)(base + dos->e_lfanew);
    size_t prefixLength = strlen(dllPrefix);
    int patched = 0;

    auto scan = [&](IMAGE_THUNK_DATA* names, IMAGE_THUNK_DATA* iat) {
        for (; names->u1.AddressOfData; ++names, ++iat) {
            if (IMAGE_SNAP_BY_ORDINAL(names->u1.Ordinal)) continue;
            IMAGE_IMPORT_BY_NAME* import = (IMAGE_IMPORT_BY_NAME*)(base + names->u1.AddressOfData);
            if (strcmp((const char*)import->Name, function) == 0) {
                WriteSlot((void**)&iat->u1.Function, replacement);
                ++patched;
            }
        }
    };

    IMAGE_DATA_DIRECTORY& imports =
        nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    if (imports.VirtualAddress) {
        for (IMAGE_IMPORT_DESCRIPTOR* d = (IMAGE_IMPORT_DESCRIPTOR*)(base + imports.VirtualAddress); d->Name; ++d) {
            if (_strnicmp((const char*)(base + d->Name), dllPrefix, prefixLength) != 0) continue;
            if (!d->OriginalFirstThunk) continue;
            scan((IMAGE_THUNK_DATA*)(base + d->OriginalFirstThunk),
                (IMAGE_THUNK_DATA*)(base + d->FirstThunk));
        }
    }

    IMAGE_DATA_DIRECTORY& delay =
        nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_DELAY_IMPORT];
    if (delay.VirtualAddress) {
        for (IMAGE_DELAYLOAD_DESCRIPTOR* d = (IMAGE_DELAYLOAD_DESCRIPTOR*)(base + delay.VirtualAddress); d->DllNameRVA; ++d) {
            if (_strnicmp((const char*)(base + d->DllNameRVA), dllPrefix, prefixLength) != 0) continue;
            scan((IMAGE_THUNK_DATA*)(base + d->ImportNameTableRVA),
                (IMAGE_THUNK_DATA*)(base + d->ImportAddressTableRVA));
        }
    }
    return patched;
}

static BOOL WINAPI HookedSwca(HWND hwnd, WinCompAttrData* data)
{
    if (InterlockedCompareExchange(&g_override, 0, 0) && data && data->attribute == 19 && IsTaskbar(hwnd))
        return TRUE;
    return g_realSwca ? g_realSwca(hwnd, data) : FALSE;
}

static HRESULT WINAPI HookedDwmSet(HWND hwnd, DWORD attribute, LPCVOID value, DWORD size)
{
    // 38 = DWMWA_SYSTEMBACKDROP_TYPE, 1029 = DWMWA_USE_HOSTBACKDROPBRUSH.
    if (InterlockedCompareExchange(&g_override, 0, 0) && IsTaskbar(hwnd) &&
        (attribute == 38 || attribute == 1029))
        return S_OK;
    return g_realDwmSet ? g_realDwmSet(hwnd, attribute, value, size) : E_NOTIMPL;
}

static void InstallAccentGuard()
{
    static bool installed;
    if (installed) return;
    installed = true;

    g_realSwca = (SetWindowCompositionAttributeFn)GetProcAddress(
        GetModuleHandleW(L"user32.dll"), "SetWindowCompositionAttribute");
    HMODULE dwm = LoadLibraryExW(L"dwmapi.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    g_realDwmSet = dwm ? (DwmSetWindowAttributeFn)GetProcAddress(dwm, "DwmSetWindowAttribute") : nullptr;

    for (const wchar_t* name : {L"Taskbar.dll", L"Taskbar.View.dll", L"explorer.exe"}) {
        HMODULE module = GetModuleHandleW(name);
        if (!module) continue;
        int accent = g_realSwca
            ? PatchImports(module, "user32", "SetWindowCompositionAttribute", (void*)&HookedSwca)
            : 0;
        int backdrop = g_realDwmSet
            ? PatchImports(module, "dwmapi", "DwmSetWindowAttribute", (void*)&HookedDwmSet)
            : 0;
        Log(L"guard %s: accent %d, backdrop %d", name, accent, backdrop);
    }
}

// ---------------------------------------------------------------------------
// XAML brushes

static bool IsUnset(wf::IInspectable const& value)
{
    return !value || value == wux::DependencyProperty::UnsetValue();
}

static wux::Media::Brush MakeAcrylic(DWORD argb, bool blurOnly)
{
    BYTE alpha = (BYTE)(argb >> 24);
    BYTE red = (BYTE)(argb >> 16);
    BYTE green = (BYTE)(argb >> 8);
    BYTE blue = (BYTE)argb;

    wux::Media::AcrylicBrush brush;
    brush.BackgroundSource(wux::Media::AcrylicBackgroundSource::Backdrop);
    brush.TintColor(Color{255, red, green, blue});
    double opacity = blurOnly ? 0.0 : alpha / 255.0;
    brush.TintOpacity(opacity);
    brush.TintLuminosityOpacity(winrt::box_value(opacity).as<wf::IReference<double>>());
    brush.FallbackColor(Color{(BYTE)(alpha < 0x80 ? 0x80 : alpha), red, green, blue});
    return brush;
}

static void ApplyOne(Target& target)
{
    try {
        auto shape = target.shape.get();
        if (!shape) return;

        g_applying = true;
        wux::DependencyProperty fill = wux::Shapes::Shape::FillProperty();
        if (g_mode == ModeOriginal) {
            if (target.saved) {
                if (IsUnset(target.value)) shape.ClearValue(fill);
                else shape.SetValue(fill, target.value);
                target.saved = false;
                target.value = nullptr;
            }
        } else {
            if (!target.saved) {
                target.value = shape.ReadLocalValue(fill);
                target.saved = true;
            }
            if (target.stroke) {
                // The top line keeps its stock brush while the user wants it.
                if (g_line) {
                    if (IsUnset(target.value)) shape.ClearValue(fill);
                    else shape.SetValue(fill, target.value);
                } else {
                    shape.Fill(wux::Media::SolidColorBrush(Color{0, 0, 0, 0}));
                }
            } else if (g_mode == ModeAcrylic) {
                shape.Fill(MakeAcrylic(g_tint, false));
            } else if (g_mode == ModeBlur) {
                shape.Fill(MakeAcrylic(g_tint, true));
            } else if (g_mode == ModeOpaque) {
                BYTE red = (BYTE)(g_tint >> 16), green = (BYTE)(g_tint >> 8), blue = (BYTE)g_tint;
                shape.Fill(wux::Media::SolidColorBrush(Color{255, red, green, blue}));
            } else {
                BYTE alpha = (BYTE)(g_tint >> 24);
                BYTE red = (BYTE)(g_tint >> 16), green = (BYTE)(g_tint >> 8), blue = (BYTE)g_tint;
                shape.Fill(wux::Media::SolidColorBrush(Color{alpha, red, green, blue}));
            }
        }
    } catch (winrt::hresult_error const& error) {
        Log(L"apply failed %08x", error.code().value);
    } catch (...) {
        Log(L"apply failed (unknown)");
    }
    g_applying = false;
}

static void ApplyAll()
{
    for (Target& target : g_targets) ApplyOne(target);
    ForEachTaskbar([](HWND taskbar) { PaintTaskbar(taskbar, g_mode, g_tint); });
}

static void SetMode(int mode, DWORD tint, bool line)
{
    g_mode = mode;
    g_tint = tint;
    g_line = line;
    ApplyAll();

    bool active = mode != ModeOriginal;
    LONG wasActive = InterlockedExchange(&g_override, active ? 1 : 0);
    if (wasActive && !active) {
        ForEachTaskbar([](HWND taskbar) {
            SetAccent(taskbar, AccentDisabled, 0, 0);
            PostMessageW(taskbar, WM_DWMCOMPOSITIONCHANGED, 0, 0);
        });
    }
    Log(L"set mode %d tint %08X line %d targets %u", mode, tint, line ? 1 : 0, (unsigned)g_targets.size());
}

// ---------------------------------------------------------------------------
// Visual tree tracking

static void OnFillChanged(InstanceHandle handle)
{
    if (g_applying || g_mode == ModeOriginal) return;
    for (Target& target : g_targets) {
        if (target.handle != handle) continue;
        if (auto shape = target.shape.get()) {
            target.value = shape.ReadLocalValue(wux::Shapes::Shape::FillProperty());
            target.saved = true;
            if (g_ctl) PostMessageW(g_ctl, GHOSTD_MSG_REAPPLY, 0, 0);
        }
        return;
    }
}

static void OnElementAdded(InstanceHandle handle, const wchar_t* name)
{
    if (!name) return;
    bool stroke;
    if (wcscmp(name, L"BackgroundFill") == 0) stroke = false;
    else if (wcscmp(name, L"BackgroundStroke") == 0) stroke = true;
    else return;

    try {
        winrt::com_ptr<IInspectable> inspectable;
        winrt::check_hresult(g_diag->GetIInspectableFromHandle(handle, inspectable.put()));
        auto shape = inspectable.try_as<wux::Shapes::Shape>();
        if (!shape) return;

        // Only the two rectangles inside Taskbar.TaskbarBackground belong to us.
        bool mine = false;
        wux::DependencyObject current = shape;
        for (int depth = 0; depth < 4 && current; ++depth) {
            current = wux::Media::VisualTreeHelper::GetParent(current);
            if (!current) break;
            auto element = current.try_as<wux::FrameworkElement>();
            if (!element) continue;
            std::wstring elementName(element.Name().c_str());
            std::wstring className(winrt::get_class_name(element).c_str());
            if (elementName == L"BackgroundControl" || className == L"Taskbar.TaskbarBackground") {
                mine = true;
                break;
            }
        }
        if (!mine) return;

        for (Target& target : g_targets)
            if (target.handle == handle) return;

        Target target;
        target.handle = handle;
        target.stroke = stroke;
        target.shape = winrt::make_weak(shape);
        target.token = 0;
        target.saved = false;
        target.value = nullptr;
        target.token = shape.RegisterPropertyChangedCallback(
            wux::Shapes::Shape::FillProperty(),
            [handle](wux::DependencyObject const&, wux::DependencyProperty const&) { OnFillChanged(handle); });
        g_targets.push_back(target);
        ApplyOne(g_targets.back());
        Log(L"tracking %s (%u total)", name, (unsigned)g_targets.size());
    } catch (winrt::hresult_error const& error) {
        Log(L"track %s failed %08x", name, error.code().value);
    } catch (...) {
        Log(L"track %s failed (unknown)", name);
    }
}

static void OnElementRemoved(InstanceHandle handle)
{
    for (size_t i = 0; i < g_targets.size(); ++i) {
        if (g_targets[i].handle != handle) continue;
        try {
            if (auto shape = g_targets[i].shape.get())
                shape.UnregisterPropertyChangedCallback(
                    wux::Shapes::Shape::FillProperty(), g_targets[i].token);
        } catch (...) {
        }
        g_targets.erase(g_targets.begin() + i);
        return;
    }
}

// ---------------------------------------------------------------------------
// XAML diagnostics TAP

struct Tap : IObjectWithSite, IVisualTreeServiceCallback2 {
    LONG refs = 1;

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** out) override
    {
        if (!out) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == __uuidof(IObjectWithSite)) {
            *out = static_cast<IObjectWithSite*>(this);
        } else if (riid == __uuidof(IVisualTreeServiceCallback2) ||
                   riid == __uuidof(IVisualTreeServiceCallback)) {
            *out = static_cast<IVisualTreeServiceCallback2*>(this);
        } else {
            *out = nullptr;
            return E_NOINTERFACE;
        }
        AddRef();
        return S_OK;
    }

    ULONG STDMETHODCALLTYPE AddRef() override
    {
        return (ULONG)InterlockedIncrement(&refs);
    }

    ULONG STDMETHODCALLTYPE Release() override
    {
        LONG left = InterlockedDecrement(&refs);
        if (!left) delete this;
        return (ULONG)left;
    }

    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) override
    {
        if (!site) {
            if (g_service) g_service->UnadviseVisualTreeChange(
                static_cast<IVisualTreeServiceCallback*>(static_cast<IVisualTreeServiceCallback2*>(this)));
            g_service = nullptr;
            g_diag = nullptr;
            return S_OK;
        }

        site->QueryInterface(__uuidof(IXamlDiagnostics), g_diag.put_void());
        site->QueryInterface(__uuidof(IVisualTreeService), g_service.put_void());
        if (!g_service) return E_NOINTERFACE;

        // AdviseVisualTreeChange replays the current tree and blocks until that
        // is finished, so it cannot run on the taskbar UI thread itself.
        AddRef();
        HANDLE thread = CreateThread(nullptr, 0, [](LPVOID data) -> DWORD {
            Tap* tap = (Tap*)data;
            HRESULT result = tap->RunAdvise();
            Log(L"advise %08x", result);
            tap->Release();
            return 0;
        }, this, 0, nullptr);
        if (thread) CloseHandle(thread);
        else Release();
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE GetSite(REFIID, void** out) override
    {
        if (out) *out = nullptr;
        return E_NOTIMPL;
    }

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(
        ParentChildRelation, VisualElement element, VisualMutationType type) override
    {
        if (GetCurrentThreadId() != g_uiThread) return S_OK;
        if (type == Add) OnElementAdded(element.Handle, element.Name ? element.Name : L"");
        else OnElementRemoved(element.Handle);
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(
        InstanceHandle, VisualElementState, LPCWSTR) override
    {
        return S_OK;
    }

private:
    HRESULT RunAdvise()
    {
        if (!g_service) return E_FAIL;
        return g_service->AdviseVisualTreeChange(
            static_cast<IVisualTreeServiceCallback*>(static_cast<IVisualTreeServiceCallback2*>(this)));
    }
};

struct TapFactory : IClassFactory {
    LONG refs = 2;

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** out) override
    {
        if (!out) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == __uuidof(IClassFactory)) {
            *out = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        *out = nullptr;
        return E_NOINTERFACE;
    }

    ULONG STDMETHODCALLTYPE AddRef() override
    {
        return (ULONG)InterlockedIncrement(&refs);
    }

    ULONG STDMETHODCALLTYPE Release() override
    {
        return (ULONG)InterlockedDecrement(&refs);
    }

    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** out) override
    {
        if (outer) return CLASS_E_NOAGGREGATION;
        Tap* tap = new (std::nothrow) Tap();
        if (!tap) return E_OUTOFMEMORY;
        HRESULT result = tap->QueryInterface(riid, out);
        tap->Release();
        return result;
    }

    HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
};

static TapFactory g_factory;

extern "C" HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID clsid, REFIID riid, void** out)
{
    if (IsEqualCLSID(clsid, CLSID_GhostDTap)) return g_factory.QueryInterface(riid, out);
    return CLASS_E_CLASSNOTAVAILABLE;
}

extern "C" HRESULT STDAPICALLTYPE DllCanUnloadNow()
{
    return S_FALSE;
}

// ---------------------------------------------------------------------------
// Host watchdog

static void CALLBACK HostGone(PVOID, BOOLEAN)
{
    if (g_ctl) PostMessageW(g_ctl, GHOSTD_MSG_HOST_EXIT, 0, 0);
}

static void WatchHost(DWORD pid)
{
    if (g_hostWait) {
        UnregisterWaitEx(g_hostWait, nullptr);
        g_hostWait = nullptr;
    }
    if (g_hostProcess) {
        CloseHandle(g_hostProcess);
        g_hostProcess = nullptr;
    }
    g_hostPid = pid;
    if (!pid) return;

    g_hostProcess = OpenProcess(SYNCHRONIZE, FALSE, pid);
    if (g_hostProcess) {
        RegisterWaitForSingleObject(&g_hostWait, g_hostProcess, HostGone, nullptr,
            INFINITE, WT_EXECUTEONLYONCE);
    }
}

// ---------------------------------------------------------------------------
// Taskbar thread setup

typedef HRESULT(WINAPI* InitializeXamlDiagnosticsExFn)(
    PCWSTR, DWORD, PCWSTR, PCWSTR, CLSID, PCWSTR);

static void StartTap()
{
    if (g_tapStarted) return;

    HMODULE xaml = LoadLibraryExW(L"Windows.UI.Xaml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    auto initialize = xaml
        ? (InitializeXamlDiagnosticsExFn)GetProcAddress(xaml, "InitializeXamlDiagnosticsEx")
        : nullptr;
    if (!initialize) {
        Log(L"InitializeXamlDiagnosticsEx not found");
        return;
    }

    wchar_t path[MAX_PATH];
    GetModuleFileNameW(g_module, path, MAX_PATH);
    HRESULT result = E_FAIL;
    for (int i = 1; i <= 64; ++i) {
        wchar_t connection[64];
        swprintf(connection, 64, L"VisualDiagConnection%d", i);
        result = initialize(connection, GetCurrentProcessId(), L"", path, CLSID_GhostDTap, nullptr);
        if (result != HRESULT_FROM_WIN32(ERROR_NOT_FOUND)) break;
    }
    g_tapStarted = SUCCEEDED(result);
    Log(L"tap %08x", result);
}

static void InitOnUiThread()
{
    if (g_ctl) {
        if (!g_tapStarted) StartTap();
        return;
    }

    // The TAP and the control window have to outlive the temporary hook.
    HMODULE pinned;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
        GET_MODULE_HANDLE_EX_FLAG_PIN, (LPCWSTR)&CtlProc, &pinned);

    WNDCLASSW windowClass = {};
    windowClass.lpfnWndProc = CtlProc;
    windowClass.hInstance = g_module;
    windowClass.lpszClassName = GHOSTD_CTL_CLASS;
    RegisterClassW(&windowClass);

    g_uiThread = GetCurrentThreadId();
    g_ctl = CreateWindowExW(0, GHOSTD_CTL_CLASS, nullptr, 0, 0, 0, 0, 0,
        HWND_MESSAGE, nullptr, g_module, nullptr);
    Log(L"init thread %u, control %p", g_uiThread, g_ctl);

    InstallAccentGuard();
    StartTap();
    if (g_mode != ModeOriginal) ApplyAll();
}

static LRESULT CALLBACK CtlProc(HWND hwnd, UINT message, WPARAM wParam, LPARAM lParam)
{
    switch (message) {
    case GHOSTD_MSG_SET:
        SetMode((int)(wParam & 0xFF), (DWORD)lParam, (wParam & 0x100) != 0);
        return 1;
    case GHOSTD_MSG_HELLO:
        WatchHost((DWORD)wParam);
        Log(L"host %u watching", (unsigned)wParam);
        return GHOSTD_TASKBAR_PROTOCOL;
    case GHOSTD_MSG_HOST_EXIT:
        WatchHost(0);
        SetMode(ModeOriginal, g_tint, g_line);
        return 0;
    case GHOSTD_MSG_RESTORE:
        SetMode(ModeOriginal, g_tint, g_line);
        return 0;
    case GHOSTD_MSG_REAPPLY: {
        MSG duplicate;
        while (PeekMessageW(&duplicate, hwnd, GHOSTD_MSG_REAPPLY, GHOSTD_MSG_REAPPLY, PM_REMOVE)) {
        }
        ApplyAll();
        return 0;
    }
    case GHOSTD_MSG_QUERY:
        return MAKELRESULT(GHOSTD_TASKBAR_PROTOCOL, (WORD)g_targets.size());
    case WM_DESTROY:
        g_ctl = nullptr;
        return 0;
    }
    return DefWindowProcW(hwnd, message, wParam, lParam);
}

// ---------------------------------------------------------------------------
// Hook entry point and module lifetime

extern "C" __declspec(dllexport) LRESULT CALLBACK GhostDTaskbarHookProc(
    int code, WPARAM wParam, LPARAM lParam)
{
    if (code == HC_ACTION && g_inExplorer) {
        CWPSTRUCT* message = (CWPSTRUCT*)lParam;
        static UINT inject = RegisterWindowMessageW(GHOSTD_INJECT_MSG);
        if (message->message == inject) InitOnUiThread();
    }
    return CallNextHookEx(nullptr, code, wParam, lParam);
}

// Called by GhostDTaskbarHost from ghost|D. Installing the hook inside the
// helper keeps the whole operation native and gives Explorer a real DLL entry
// point; the hook is removed as soon as the taskbar thread has initialised.
extern "C" __declspec(dllexport) BOOL WINAPI GhostDInstallHook(HWND taskbar)
{
    if (!taskbar || !IsWindow(taskbar)) return FALSE;
    DWORD thread = GetWindowThreadProcessId(taskbar, nullptr);
    if (!thread) return FALSE;

    HHOOK hook = SetWindowsHookExW(WH_CALLWNDPROC, GhostDTaskbarHookProc, g_module, thread);
    if (!hook) {
        Log(L"install hook failed %lu", GetLastError());
        return FALSE;
    }

    UINT message = RegisterWindowMessageW(GHOSTD_INJECT_MSG);
    DWORD_PTR result = 0;
    SendMessageTimeoutW(taskbar, message, 0, 0, SMTO_ABORTIFHUNG, 2000, &result);
    UnhookWindowsHookEx(hook);
    return TRUE;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) {
        g_module = module;
        DisableThreadLibraryCalls(module);

        wchar_t exe[MAX_PATH];
        GetModuleFileNameW(nullptr, exe, MAX_PATH);
        const wchar_t* file = wcsrchr(exe, L'\\');
        g_inExplorer = file && _wcsicmp(file + 1, L"explorer.exe") == 0;
        if (g_inExplorer) {
            OpenLog();
            Log(L"loaded into explorer %u", GetCurrentProcessId());
        }
    }
    return TRUE;
}
