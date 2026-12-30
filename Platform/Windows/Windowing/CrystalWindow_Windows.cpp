// MIT License
// Copyright (c) 2024 John W. Cornell
// See LICENSE file in the project root for full license information.
#include "CrystalWindow_Windows.h"
#include "KeyCode_Windows.h"
#include <windows.h>
#include <windowsx.h>
#include <shlobj.h>
#include <ole2.h>
#include <strsafe.h>
#include <iostream>
#include <cstring>
#include <vector>
#include <cstdio>
#include <sstream>

// WGL Extensions
#ifndef WGL_ARB_pixel_format
#define WGL_DRAW_TO_WINDOW_ARB            0x2001
#define WGL_SUPPORT_OPENGL_ARB            0x2010
#define WGL_DOUBLE_BUFFER_ARB             0x2011
#define WGL_STEREO_ARB                    0x2012
#define WGL_PIXEL_TYPE_ARB                0x2013
#define WGL_TYPE_RGBA_ARB                 0x202B
#define WGL_COLOR_BITS_ARB                0x2014
#define WGL_ALPHA_BITS_ARB                0x201B
#define WGL_DEPTH_BITS_ARB                0x2022
#define WGL_STENCIL_BITS_ARB               0x2023
#define WGL_ACCELERATION_ARB              0x2003
#define WGL_FULL_ACCELERATION_ARB         0x2027
#endif

#ifndef WGL_ARB_create_context
#define WGL_CONTEXT_MAJOR_VERSION_ARB     0x2091
#define WGL_CONTEXT_MINOR_VERSION_ARB     0x2092
#define WGL_CONTEXT_LAYER_PLANE_ARB       0x2093
#define WGL_CONTEXT_FLAGS_ARB             0x2094
#define WGL_CONTEXT_PROFILE_MASK_ARB      0x9126
#define WGL_CONTEXT_CORE_PROFILE_BIT_ARB  0x00000001
#define WGL_CONTEXT_COMPATIBILITY_PROFILE_BIT_ARB 0x00000002
#endif

#ifndef WGL_CONTEXT_DEBUG_BIT_ARB
#define WGL_CONTEXT_DEBUG_BIT_ARB         0x00000001
#endif
#ifndef WGL_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB
#define WGL_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB 0x00000002
#endif

typedef BOOL (WINAPI * PFNWGLCHOOSEPIXELFORMATARBPROC) (HDC hdc, const int *piAttribIList, const FLOAT *pfAttribFList, UINT nMaxFormats, int *piFormats, UINT *nNumFormats);
typedef HGLRC (WINAPI * PFNWGLCREATECONTEXTATTRIBSARBPROC) (HDC hDC, HGLRC hShareContext, const int *attribList);
typedef BOOL (WINAPI * PFNWGLSWAPINTERVALEXTPROC) (int interval);

//this is here for IDE compatability on Linux
#ifndef CALLBACK
#define CALLBACK
#endif

#ifdef mod_header
#undef mod_header
#endif

#define mod_header() "CrystalWindow_Windows:"

using namespace JWCEssentials;

namespace NewAge
{
    static int32_t TranslateWindowsKeyCode(uint32_t keyCode, LPARAM keyInfo) {
        const uint32_t scanCode = (static_cast<uintptr_t>(keyInfo) >> 16) & 0xFF;
        const bool extended = (static_cast<uintptr_t>(keyInfo) & (1U << 24)) != 0;
        const int32_t namedKey = TranslateWindowsNamedKey(keyCode, scanCode, extended);
        if (namedKey) return namedKey;

        // Preserve the legacy printable-key callback behavior. This is not a
        // composed-text API: one callback still carries one integer. Do not
        // change dead-key state already handled by TranslateMessage (bit 2,
        // supported since Windows 10 version 1607).
        BYTE keyboardState[256] = {};
        if (!GetKeyboardState(keyboardState)) return 0;

        const bool control = (keyboardState[VK_CONTROL] | keyboardState[VK_LCONTROL] | keyboardState[VK_RCONTROL]) & 0x80;
        const bool alt = (keyboardState[VK_MENU] | keyboardState[VK_LMENU] | keyboardState[VK_RMENU]) & 0x80;
        const bool altGr = control && (keyboardState[VK_RMENU] & 0x80);
        if (const int32_t command = TranslateWindowsControlKey(keyCode, control, alt)) return command;

        wchar_t unicodeChar[2] = {};
        int32_t result = ToUnicodeEx(keyCode, scanCode, keyboardState, unicodeChar, 2,
                                    1U << 2, GetKeyboardLayout(0));

        if (result > 0) {
            if (altGr) {
                uint32_t scalar = unicodeChar[0];
                if (result == 2 && scalar >= 0xd800 && scalar <= 0xdbff &&
                    unicodeChar[1] >= 0xdc00 && unicodeChar[1] <= 0xdfff)
                    scalar = 0x10000 + ((scalar - 0xd800) << 10) + (unicodeChar[1] - 0xdc00);
                return WindowsComposedText(scalar);
            }
            return unicodeChar[0];
        }
        return 0;
    }

    static void DispatchMouseButtonDown(P_INSTANCE(WindowHandle) handle, P_INSTANCE(CrystalWindow_Windows) wnd, int32_t button, int32_t x, int32_t y) {
        if (wnd->callbacks.on_mouse_down) {
            wnd->callbacks.on_mouse_down(handle, button, x, y);
        }
    }

    static void DispatchMouseButtonUp(P_INSTANCE(WindowHandle) handle, P_INSTANCE(CrystalWindow_Windows) wnd, int32_t button, int32_t x, int32_t y) {
        if (wnd->callbacks.on_mouse_up) {
            wnd->callbacks.on_mouse_up(handle, button, x, y);
        }
    }

    /*
        [LeftShift]    CrystalWindow_X11:KeyPress, unicodeChar = 65505
        [LeftCtrl]    CrystalWindow_X11:KeyPress, unicodeChar = 65507
        [LeftAlt]    CrystalWindow_X11:KeyPress, unicodeChar = 65513
     */


    LRESULT CALLBACK WindowProc(HWND hwnd, uint32_t  uMsg, WPARAM wParam, LPARAM lParam);

    static void CleanupWGLContext(HGLRC& context) {
        if (context) {
            wglMakeCurrent(NULL, NULL);
            wglDeleteContext(context);
            context = nullptr;
        }
    }

    bool CrystalWindow_Windows::GLInitAdvanced(const GLOptions& options) {
        {
            std::ostringstream oss;
            oss << mod_header() << " Windows GLInitAdvanced started";
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (gl_context) {
            GLMakeCurrent();
            int actual_major = 0;
            int actual_minor = 0;
            GLGetVersion(actual_major, actual_minor);
            bool satisfies_request =
                actual_major > options.major ||
                (actual_major == options.major && actual_minor >= options.minor);
            {
                std::ostringstream oss;
                oss << mod_header() << " OpenGL context already exists: " << actual_major << "." << actual_minor;
                Application_DiagnosticMessage(oss.str().c_str());
            }
            return options.strict ? satisfies_request : true;
        }
        {
            std::ostringstream oss;
            oss << mod_header() << " Requested OpenGL version: " << options.major << "." << options.minor;
            Application_DiagnosticMessage(oss.str().c_str());
        }

        // 1. Create a dummy window for bootstrap
        HINSTANCE hInst = GetModuleHandle(NULL);
        WNDCLASSA dummy_wc = {0};
        dummy_wc.lpfnWndProc = DefWindowProcA;
        dummy_wc.hInstance = hInst;
        dummy_wc.lpszClassName = "CrystalWGLBootstrap";
        RegisterClassA(&dummy_wc);

        HWND dummy_hwnd = CreateWindowA(
            dummy_wc.lpszClassName, "Dummy",
            0, 0, 0, 0, 0,
            NULL, NULL, dummy_wc.hInstance, NULL
        );

        if (!dummy_hwnd) {
            std::cerr << mod_header() << " Failed to create bootstrap window" << std::endl;
            UnregisterClassA(dummy_wc.lpszClassName, hInst);
            return false;
        }

        HDC dummy_dc = GetDC(dummy_hwnd);
        PIXELFORMATDESCRIPTOR pfd = { sizeof(pfd), 1 };
        pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
        if (options.stereo) pfd.dwFlags |= PFD_STEREO;
        pfd.iPixelType = PFD_TYPE_RGBA;
        pfd.cColorBits = 32;
        pfd.cDepthBits = 24;
        pfd.cStencilBits = 8;
        pfd.iLayerType = PFD_MAIN_PLANE;

        int dummy_pf = ChoosePixelFormat(dummy_dc, &pfd);
        SetPixelFormat(dummy_dc, dummy_pf, &pfd);

        HGLRC dummy_context = wglCreateContext(dummy_dc);
        if (!dummy_context) {
            std::cerr << mod_header() << " Failed to create bootstrap context" << std::endl;
            ReleaseDC(dummy_hwnd, dummy_dc);
            DestroyWindow(dummy_hwnd);
            UnregisterClassA(dummy_wc.lpszClassName, hInst);
            return false;
        }

        wglMakeCurrent(dummy_dc, dummy_context);

        // 2. Load WGL extensions
        auto wglChoosePixelFormatARB = (PFNWGLCHOOSEPIXELFORMATARBPROC)wglGetProcAddress("wglChoosePixelFormatARB");
        auto wglCreateContextAttribsARB = (PFNWGLCREATECONTEXTATTRIBSARBPROC)wglGetProcAddress("wglCreateContextAttribsARB");
        auto wglSwapIntervalEXT = (PFNWGLSWAPINTERVALEXTPROC)wglGetProcAddress("wglSwapIntervalEXT");

        bool has_modern_pf = (wglChoosePixelFormatARB != nullptr);
        bool has_modern_ctx = (wglCreateContextAttribsARB != nullptr);

        {
            std::ostringstream oss;
            oss << mod_header() << " WGL_ARB_pixel_format: " << (has_modern_pf ? "YES" : "NO");
            Application_DiagnosticMessage(oss.str().c_str());
        }
        {
            std::ostringstream oss;
            oss << mod_header() << " WGL_ARB_create_context: " << (has_modern_ctx ? "YES" : "NO");
            Application_DiagnosticMessage(oss.str().c_str());
        }

        // Cleanup bootstrap
        wglMakeCurrent(NULL, NULL);
        wglDeleteContext(dummy_context);
        ReleaseDC(dummy_hwnd, dummy_dc);
        DestroyWindow(dummy_hwnd);
        UnregisterClassA(dummy_wc.lpszClassName, hInst);

        // 3. Setup real window
        HDC hdc = GetDC(hwnd);
        int pixel_format = 0;

        if (has_modern_pf) {
            std::vector<int> pix_attribs;
            pix_attribs.push_back(WGL_DRAW_TO_WINDOW_ARB); pix_attribs.push_back(GL_TRUE);
            pix_attribs.push_back(WGL_SUPPORT_OPENGL_ARB); pix_attribs.push_back(GL_TRUE);
            pix_attribs.push_back(WGL_DOUBLE_BUFFER_ARB); pix_attribs.push_back(options.doubleBuffer ? GL_TRUE : GL_FALSE);
            pix_attribs.push_back(WGL_STEREO_ARB); pix_attribs.push_back(options.stereo ? GL_TRUE : GL_FALSE);
            pix_attribs.push_back(WGL_PIXEL_TYPE_ARB); pix_attribs.push_back(WGL_TYPE_RGBA_ARB);
            pix_attribs.push_back(WGL_COLOR_BITS_ARB); pix_attribs.push_back(32);
            pix_attribs.push_back(WGL_ALPHA_BITS_ARB); pix_attribs.push_back(options.alphaBits);
            pix_attribs.push_back(WGL_DEPTH_BITS_ARB); pix_attribs.push_back(options.depthBits);
            pix_attribs.push_back(WGL_STENCIL_BITS_ARB); pix_attribs.push_back(options.stencilBits);
            pix_attribs.push_back(WGL_ACCELERATION_ARB); pix_attribs.push_back(WGL_FULL_ACCELERATION_ARB);
            pix_attribs.push_back(0);

            UINT num_formats = 0;
            if (!wglChoosePixelFormatARB(hdc, pix_attribs.data(), NULL, 1, &pixel_format, &num_formats) || num_formats == 0) {
                std::ostringstream oss;
                oss << mod_header() << " wglChoosePixelFormatARB failed, falling back to legacy";
                Application_DiagnosticMessage(oss.str().c_str());
                pixel_format = ChoosePixelFormat(hdc, &pfd);
            } else {
                std::ostringstream oss;
                oss << mod_header() << " Selected accelerated pixel format: " << pixel_format;
                Application_DiagnosticMessage(oss.str().c_str());
            }
        } else {
            std::ostringstream oss;
            oss << mod_header() << " WGL_ARB_pixel_format not available, using legacy ChoosePixelFormat";
            Application_DiagnosticMessage(oss.str().c_str());
            pixel_format = ChoosePixelFormat(hdc, &pfd);
        }

        if (pixel_format == 0) {
            std::cerr << mod_header() << " Failed to find a suitable pixel format" << std::endl;
            ReleaseDC(hwnd, hdc);
            return false;
        }

        int current_pf = GetPixelFormat(hdc);
        if (current_pf == 0) {
            if (!SetPixelFormat(hdc, pixel_format, &pfd)) {
                DWORD error = GetLastError();
                std::cerr << mod_header() << " SetPixelFormat failed with error: " << error << std::endl;
                ReleaseDC(hwnd, hdc);
                return false;
            }
        } else {
            std::ostringstream oss;
            oss << mod_header() << " Pixel format already set to " << current_pf << ". Skipping SetPixelFormat.";
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (has_modern_ctx) {
            std::vector<int> ctx_attribs;
            ctx_attribs.push_back(WGL_CONTEXT_MAJOR_VERSION_ARB); ctx_attribs.push_back(options.major);
            ctx_attribs.push_back(WGL_CONTEXT_MINOR_VERSION_ARB); ctx_attribs.push_back(options.minor);
            
            int profile_mask = 0;
            if (options.profile == GLProfile::Core) profile_mask = WGL_CONTEXT_CORE_PROFILE_BIT_ARB;
            else if (options.profile == GLProfile::Compatibility) profile_mask = WGL_CONTEXT_COMPATIBILITY_PROFILE_BIT_ARB;

            if (profile_mask != 0) {
                ctx_attribs.push_back(WGL_CONTEXT_PROFILE_MASK_ARB); ctx_attribs.push_back(profile_mask);
            }

            int flags = 0;
            if (options.debug) flags |= WGL_CONTEXT_DEBUG_BIT_ARB;
            if (options.forwardCompatible) flags |= WGL_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB;
            if (flags != 0) {
                ctx_attribs.push_back(WGL_CONTEXT_FLAGS_ARB); ctx_attribs.push_back(flags);
            }
            ctx_attribs.push_back(0);

            gl_context = wglCreateContextAttribsARB(hdc, 0, ctx_attribs.data());
            if (!gl_context) {
                std::ostringstream oss;
                oss << mod_header() << " wglCreateContextAttribsARB failed, falling back to legacy context";
                Application_DiagnosticMessage(oss.str().c_str());
                gl_context = wglCreateContext(hdc);
            }
        } else {
            std::ostringstream oss;
            oss << mod_header() << " WGL_ARB_create_context not available, using legacy wglCreateContext";
            Application_DiagnosticMessage(oss.str().c_str());
            gl_context = wglCreateContext(hdc);
        }

        if (!gl_context) {
            std::cerr << mod_header() << " CRITICAL: Failed to create any OpenGL context" << std::endl;
            ReleaseDC(hwnd, hdc);
            return false;
        }

        if (!wglMakeCurrent(hdc, gl_context)) {
            std::cerr << mod_header() << " wglMakeCurrent failed" << std::endl;
            CleanupWGLContext(gl_context);
            ReleaseDC(hwnd, hdc);
            return false;
        }

        // Log resulting OpenGL version/vendor/renderer
        const char* gl_version = (const char*)glGetString(GL_VERSION);
        const char* gl_vendor = (const char*)glGetString(GL_VENDOR);
        const char* gl_renderer = (const char*)glGetString(GL_RENDERER);

        {
            std::ostringstream oss;
            oss << mod_header() << " Final OpenGL Version: " << (gl_version ? gl_version : "NULL");
            Application_DiagnosticMessage(oss.str().c_str());
        }
        {
            std::ostringstream oss;
            oss << mod_header() << " Final OpenGL Vendor: " << (gl_vendor ? gl_vendor : "NULL");
            Application_DiagnosticMessage(oss.str().c_str());
        }
        {
            std::ostringstream oss;
            oss << mod_header() << " Final OpenGL Renderer: " << (gl_renderer ? gl_renderer : "NULL");
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (gl_renderer && strstr(gl_renderer, "GDI Generic")) {
            std::ostringstream oss;
            oss << mod_header() << " WARNING: Still using GDI Generic renderer. Acceleration might be missing.";
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (wglSwapIntervalEXT) {
            wglSwapIntervalEXT(options.doubleBuffer ? 1 : 0);
        }

        int actual_major = 0, actual_minor = 0;
        GLGetVersion(actual_major, actual_minor);
        if (options.strict && (actual_major < options.major || (actual_major == options.major && actual_minor < options.minor))) {
            std::cerr << mod_header() << " Error: Created context version (" << actual_major << "." << actual_minor 
                      << ") is less than requested (" << options.major << "." << options.minor << ") and strict mode is enabled." << std::endl;
            CleanupWGLContext(gl_context);
            ReleaseDC(hwnd, hdc);
            return false;
        }

        ReleaseDC(hwnd, hdc);
        {
            std::ostringstream oss;
            oss << mod_header() << " OpenGL context initialized successfully";
            Application_DiagnosticMessage(oss.str().c_str());
        }
        return true;
    }

    void CrystalWindow_Windows::GLGetVersion(int32_t& major, int32_t& minor) {
        major = 0; minor = 0;
        const char* gl_version = (const char*)glGetString(GL_VERSION);
        if (gl_version) {
            sscanf(gl_version, "%d.%d", &major, &minor);
        }
    }

    void CrystalWindow_Windows::GLMakeCurrent() {
        if (!gl_context) return;
        HDC hdc = GetDC(hwnd);
        wglMakeCurrent(hdc, gl_context);
        ReleaseDC(hwnd, hdc);
    }

    void CrystalWindow_Windows::GLPresent() {
        HDC hdc = GetDC(hwnd);
        SwapBuffers(hdc);
        ReleaseDC(hwnd, hdc);
    }

    void* CrystalWindow_Windows::GLGetProcAddress(const char* name) {
        void* p = (void*)wglGetProcAddress(name);
        if (p == 0 || (p == (void*)0x1) || (p == (void*)0x2) || (p == (void*)0x3) || (p == (void*)-1)) {
            HMODULE module = GetModuleHandleA("opengl32.dll");
            p = (void*)GetProcAddress(module, name);
        }
        return p;
    }

    void CrystalWindow_Windows::Show(bool restore)
    {
        ShowWindow(hwnd, restore ? SW_SHOWNORMAL : SW_SHOW);
        UpdateWindow(hwnd);
    }

    void CrystalWindow_Windows::Close()
    {
        if (is_closed) { return; }
        is_closed = true;

        if (!hwnd) {return; }

        HWND closing_hwnd = hwnd;

        if (callbacks.on_close) {
            callbacks.on_close(myHandle);
        }

        RevokeDragDrop(closing_hwnd);

        if (GetCapture() == closing_hwnd) {
            ReleaseCapture();
        }

        if (gl_context) {
            wglMakeCurrent(nullptr, nullptr);
            wglDeleteContext(gl_context);
            gl_context = nullptr;
        }

        SetWindowLongPtr(closing_hwnd, GWLP_USERDATA, 0);

        hwnd = nullptr;
        ready = false;

        DestroyWindow(closing_hwnd);
    }

    void CrystalWindow_Windows::PostClose()
    {
        if (!hwnd) return;
        PostMessage(hwnd, WM_CLOSE, 0, 0);
    }


    void CrystalWindow_Windows::MouseCapture() {
        SetCapture(hwnd);
    }

    void CrystalWindow_Windows::MouseRelease() {
        ReleaseCapture();
    }

    void CrystalWindow_Windows::SetSize(int32_t width, int32_t height) {
        if (!hwnd) return;
        RECT rect = { 0, 0, width, height };
        DWORD style = GetWindowLong(hwnd, GWL_STYLE);
        DWORD exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        AdjustWindowRectEx(&rect, style, FALSE, exStyle);
        SetWindowPos(hwnd, nullptr, 0, 0, rect.right - rect.left, rect.bottom - rect.top, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void CrystalWindow_Windows::GetSize(int32_t& width, int32_t& height) {
        if (!hwnd) { width = 0; height = 0; return; }
        RECT rect;
        GetClientRect(hwnd, &rect);
        width = rect.right - rect.left;
        height = rect.bottom - rect.top;
    }

    void CrystalWindow_Windows::SetLocation(int32_t x, int32_t y) {
        if (!hwnd) return;
        RECT rect = { x, y, x, y };
        DWORD style = GetWindowLong(hwnd, GWL_STYLE);
        DWORD exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        AdjustWindowRectEx(&rect, style, FALSE, exStyle);
        SetWindowPos(hwnd, nullptr, rect.left, rect.top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void CrystalWindow_Windows::GetLocation(int32_t& x, int32_t& y) {
        if (!hwnd) { x = 0; y = 0; return; }
        POINT pt = { 0, 0 };
        ClientToScreen(hwnd, &pt);
        x = pt.x;
        y = pt.y;
    }

    static void ApplyCursorIfOverClient(HWND hwnd, HCURSOR cursor)
    {
        POINT point;
        RECT client;
        if (GetCapture() == hwnd ||
            (GetCursorPos(&point) && WindowFromPoint(point) == hwnd &&
             ScreenToClient(hwnd, &point) && GetClientRect(hwnd, &client) && PtInRect(&client, point)))
            ::SetCursor(cursor);
    }

    void CrystalWindow_Windows::SetCursor(utf8_string_struct pixformat, P_ELEMENTS(void) pixdata, size_t pixdata_length, int32_t width, int32_t height, int32_t hot_x, int32_t hot_y) {
        if (!hwnd || !pixdata || !pixformat || height <= 0 || width <= 0) return;

        // Preserve the source scale and hotspot. A square backing avoids artifacts
        // observed with rectangular color cursors on Windows.
        const int32_t side = width > height ? width : height;
        if (static_cast<size_t>(side) > MAXDWORD / 4 / static_cast<size_t>(side)) return;

        PixData proxy = Pixels_ConvertPixels(pixformat, "bgra:int8", pixdata, pixdata_length, width, height);
        if (!proxy && proxy.pix_format.c_str && strcmp(proxy.pix_format.c_str, "error") == 0) return;
        P_ELEMENTS(void) m = proxy ? proxy.pix_data : pixdata;
        if (!m) return;

        // Use standard BITMAPINFOHEADER. Much safer for alpha cursors than an empty V5 header.
        BITMAPINFOHEADER bi = { 0 };
        bi.biSize = sizeof(BITMAPINFOHEADER);
        bi.biWidth = side;
        bi.biHeight = -side; // Negative means top-down
        bi.biPlanes = 1;
        bi.biBitCount = 32;
        bi.biCompression = BI_RGB; // 32-bit BI_RGB inherently implies BGRA layout

        void* bits = nullptr;
        HDC hdc = GetDC(nullptr);
        HBITMAP hBitmap = CreateDIBSection(hdc, (BITMAPINFO*)&bi, DIB_RGB_COLORS, &bits, nullptr, 0);
        ReleaseDC(nullptr, hdc);

        // Match the color DIB's top-down geometry. The AND mask must also describe
        // transparent pixels for renderers that use the mask instead of color alpha.
        struct {
            BITMAPINFOHEADER header;
            RGBQUAD colors[2];
        } maskInfo = {};
        maskInfo.header = bi;
        maskInfo.header.biBitCount = 1;
        maskInfo.header.biClrUsed = 2;
        maskInfo.colors[1] = {255, 255, 255, 0};
        void* maskBits = nullptr;
        HBITMAP hMask = hBitmap && bits
            ? CreateDIBSection(nullptr, reinterpret_cast<BITMAPINFO*>(&maskInfo),
                               DIB_RGB_COLORS, &maskBits, nullptr, 0)
            : nullptr;

        if (hMask && maskBits) {
            const size_t copyBytes = static_cast<size_t>(width) * 4;
            const size_t colorStride = static_cast<size_t>(side) * 4;
            const size_t sourceStride = proxy ? copyBytes : pixdata_length / height;
            const size_t maskStride = ((static_cast<size_t>(side) + 31) / 32) * 4;
            const auto* source = static_cast<const uint8_t*>(m);
            auto* color = static_cast<uint8_t*>(bits);
            auto* mask = static_cast<uint8_t*>(maskBits);
            memset(mask, 0xff, maskStride * side);
            if (width != height) memset(color, 0, colorStride * side);

            for (int32_t y = 0; y < height; ++y) {
                auto* row = color + y * colorStride;
                auto* maskRow = mask + y * maskStride;
                memcpy(row, source + y * sourceStride, copyBytes);
                for (int32_t x = 0; x < width; ++x) {
                    auto* pixel = row + static_cast<size_t>(x) * 4;
                    if (pixel[3] == 0) {
                        // Transparent pixels must also contribute zero color on the mask path.
                        pixel[0] = pixel[1] = pixel[2] = 0;
                    } else {
                        maskRow[x / 8] &= static_cast<uint8_t>(~(0x80 >> (x % 8)));
                    }
                }
            }

            ICONINFO ii = { 0 };
            ii.fIcon = FALSE;
            ii.xHotspot = (DWORD)hot_x;
            ii.yHotspot = (DWORD)hot_y;
            ii.hbmMask = hMask;
            ii.hbmColor = hBitmap;

            HCURSOR hCursor = CreateIconIndirect(&ii);
            if (hCursor) {
                ApplyCursorIfOverClient(hwnd, hCursor);
                if (current_hCursor && owns_cursor) DestroyCursor(current_hCursor);
                current_hCursor = hCursor;
                owns_cursor = true;
            }

        }
        if (hMask) DeleteObject(hMask);
        if (hBitmap) DeleteObject(hBitmap);
        if (proxy) proxy.free();
    }

    void CrystalWindow_Windows::SetStandardCursor(CrystalCursor cursor_enum) {
        if (!hwnd) return;
        if (cursor_enum == CRYSTAL_CURSOR_DEFAULT) {
            auto classCursor = reinterpret_cast<HCURSOR>(GetClassLongPtr(hwnd, GCLP_HCURSOR));
            ApplyCursorIfOverClient(hwnd, classCursor ? classCursor : LoadCursor(nullptr, IDC_ARROW));
            if (current_hCursor && owns_cursor) DestroyCursor(current_hCursor);
            current_hCursor = nullptr;
            owns_cursor = false;
            return;
        }
        LPCSTR idc;
        switch (cursor_enum) {
        case CRYSTAL_CURSOR_ARROW: idc = IDC_ARROW; break;
        case CRYSTAL_CURSOR_TEXT: idc = IDC_IBEAM; break;
        case CRYSTAL_CURSOR_WAIT: idc = IDC_WAIT; break;
        case CRYSTAL_CURSOR_CROSSHAIR: idc = IDC_CROSS; break;
        case CRYSTAL_CURSOR_MOVE: idc = IDC_SIZEALL; break;
        case CRYSTAL_CURSOR_NWSE_RESIZE: idc = IDC_SIZENWSE; break;
        case CRYSTAL_CURSOR_NESW_RESIZE: idc = IDC_SIZENESW; break;
        case CRYSTAL_CURSOR_WE_RESIZE: idc = IDC_SIZEWE; break;
        case CRYSTAL_CURSOR_NS_RESIZE: idc = IDC_SIZENS; break;
        case CRYSTAL_CURSOR_HAND: idc = IDC_HAND; break;
        case CRYSTAL_CURSOR_NOT_ALLOWED: idc = IDC_NO; break;
        default: idc = IDC_ARROW; break;
        }
        HCURSOR hCursor = LoadCursor(nullptr, idc);

        if (!hCursor) return;
        ApplyCursorIfOverClient(hwnd, hCursor);
        if (current_hCursor && owns_cursor) DestroyCursor(current_hCursor);
        current_hCursor = hCursor;
        owns_cursor = false;
    }

    void CrystalWindow_Windows::SetIcon(utf8_string_struct pixformat, P_ELEMENTS(void) pixdata, size_t pixdata_length, int32_t width, int32_t height) {
        if (!hwnd || !pixdata || !pixformat) return;
        PixData proxy = Pixels_ConvertPixels(pixformat, "bgra:int8", pixdata, pixdata_length, width, height);
        if (!proxy && proxy.pix_format.c_str && strcmp(proxy.pix_format.c_str, "error") == 0) return;
        P_ELEMENTS(void) m = proxy ? proxy.pix_data : pixdata;
        if (!m) return;

        BITMAPV5HEADER bi = { 0 };
        bi.bV5Size = sizeof(BITMAPV5HEADER);
        bi.bV5Width = width;
        bi.bV5Height = -height;
        bi.bV5Planes = 1;
        bi.bV5BitCount = 32;
        bi.bV5Compression = BI_BITFIELDS;
        bi.bV5RedMask = 0x00FF0000;
        bi.bV5GreenMask = 0x0000FF00;
        bi.bV5BlueMask = 0x000000FF;
        bi.bV5AlphaMask = 0xFF000000;

        void* bits = nullptr;
        HDC hdc = GetDC(nullptr);
        HBITMAP hBitmap = CreateDIBSection(hdc, (BITMAPINFO*)&bi, DIB_RGB_COLORS, &bits, nullptr, 0);
        ReleaseDC(nullptr, hdc);

        if (hBitmap && bits) {
            memcpy(bits, m, width * height * 4);
            
            int mask_stride = ((width + 15) / 16) * 2;
            int mask_size = mask_stride * height;
            void* mask_bits = calloc(1, mask_size);
            HBITMAP hMask = CreateBitmap(width, height, 1, 1, mask_bits);
            free(mask_bits);

            ICONINFO ii = { 0 };
            ii.fIcon = TRUE;
            ii.hbmMask = hMask;
            ii.hbmColor = hBitmap;
            HICON hIcon = CreateIconIndirect(&ii);

            if (hIcon) {
                SendMessage(hwnd, WM_SETICON, ICON_BIG, (LPARAM)hIcon);
                SendMessage(hwnd, WM_SETICON, ICON_SMALL, (LPARAM)hIcon);

                if (current_hIcon) DestroyIcon(current_hIcon);
                current_hIcon = hIcon;
            }
            
            DeleteObject(hMask);
            DeleteObject(hBitmap);
        }
        if (proxy) proxy.free();
    }

    void CrystalWindow_Windows::SetTitle(utf8_string_struct title) {
        if (!hwnd) return;
        SetWindowText(hwnd, title);
    }

    void CrystalWindow_Windows::GetTitle(P_OUT(utf8_string_struct) title) {
        if (!hwnd) { *title = ""; return; }
        int len = GetWindowTextLength(hwnd);
        if (len > 0) {
            std::string buffer(len, '\0');
            GetWindowText(hwnd, &buffer[0], len + 1);
            *title = buffer.c_str();
        }
        else {
            *title = "";
        }
    }
    
    

#define WM_USER_POSTCREATE WM_USER + 1

    static POINT ScreenPointFromLParam(HWND hwnd, LPARAM lParam)
    {
        POINT pt;
        pt.x = GET_X_LPARAM(lParam);
        pt.y = GET_Y_LPARAM(lParam);
        ScreenToClient(hwnd, &pt);
        return pt;
    }

    LRESULT CALLBACK CrystalWindow_Windows_WindowProc(HWND hwnd, uint32_t  uMsg, WPARAM wParam, LPARAM lParam) {
        P_INSTANCE(WindowHandle) handle = nullptr;

        if (uMsg == WM_NCCREATE)
        {
            auto* pCreate = (CREATESTRUCT*)lParam;
            handle = (P_INSTANCE(WindowHandle) ) pCreate->lpCreateParams;
            SetWindowLongPtr(hwnd, GWLP_USERDATA, (LONG_PTR)handle);
        } else  handle = (P_INSTANCE(WindowHandle) ) GetWindowLongPtr(hwnd, GWLP_USERDATA);

        if (!handle) {
            return DefWindowProc(hwnd, uMsg, wParam, lParam);
        }

        auto* wnd = (P_INSTANCE(CrystalWindow_Windows) ) handle->crystal_window;

        if (!wnd->received_first_message) { wnd->reset_uptime(); wnd->received_first_message = true; }

        if (uMsg == WM_CREATE)
        {
            wnd->hwnd = hwnd;
        }

        switch (uMsg) {
        case WM_CREATE: {
                int32_t rc = DefWindowProc(hwnd, uMsg, wParam, lParam);
                if (rc == 0) {
                    wnd->ready = true;
                    PostMessage(hwnd, WM_USER_POSTCREATE, 0, 0);
                }
                return rc;
        }
        case WM_USER_POSTCREATE: {
                //if (HRESULT_IsError(RegisterDragDrop(hwnd, reinterpret_cast<IDropTarget *>(handle->crystal_window)),
                //    "RegisterDragDrop")) return 1;

                wnd->ready = true;
                return 0;
        }
        case WM_ERASEBKGND: {
                return 1; // Tell Windows we handled it, preventing automatic background clearing
        }
        case WM_SETCURSOR:
            if (LOWORD(lParam) == HTCLIENT)
            {
                if (wnd->current_hCursor) {
                    ::SetCursor(wnd->current_hCursor);
                    return TRUE;
                }
            }        
            return DefWindowProc(hwnd, uMsg, wParam, lParam);            
        case WM_PAINT: {
                PAINTSTRUCT ps;
                HDC hdc = BeginPaint(hwnd, &ps);
                wnd->paint_hdc = hdc;

                if (wnd->callbacks.on_draw) {
                    wnd->callbacks.
                            on_draw(handle);
                }
                wnd->paint_hdc = nullptr;
                EndPaint(hwnd, &ps);
        }
            break;
        case WM_KEYDOWN:
        case WM_SYSKEYDOWN:
            if (wnd->callbacks.on_key_down) {
                int32_t key = TranslateWindowsKeyCode((uint32_t) wParam, lParam);
                wnd->callbacks.on_key_down(handle, key);
            }
            if (uMsg == WM_SYSKEYDOWN) return DefWindowProc(hwnd, uMsg, wParam, lParam);
            break;
        case WM_KEYUP:
        case WM_SYSKEYUP:
            if (wnd->callbacks.on_key_up) {
                int32_t key = TranslateWindowsKeyCode((uint32_t) wParam, lParam);
                wnd->callbacks.
                        on_key_up(handle,
                                  (int) key);
            }
            if (uMsg == WM_SYSKEYUP) return DefWindowProc(hwnd, uMsg, wParam, lParam);
            break;
        case WM_MOUSEMOVE:
            if (!wnd->mouse_tracked) {
                TRACKMOUSEEVENT tme;
                tme.cbSize = sizeof(TRACKMOUSEEVENT);
                tme.dwFlags = TME_LEAVE;
                tme.hwndTrack = hwnd;
                if (TrackMouseEvent(&tme)) {
                    wnd->mouse_tracked = true;
                    if (wnd->callbacks.on_mouse_enter) {
                        wnd->callbacks.on_mouse_enter(handle);
                    }
                }
            }
            if (wnd->callbacks.on_mouse_move) {
                wnd->callbacks.
                        on_mouse_move(handle, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)
                );
            }
            break;
        case WM_MOUSELEAVE:
            wnd->mouse_tracked = false;
            if (wnd->callbacks.on_mouse_leave) {
                wnd->callbacks.on_mouse_leave(handle);
            }
            break;
        case WM_LBUTTONDOWN:
            DispatchMouseButtonDown(handle, wnd, CRYSTAL_MOUSE_BUTTON_LEFT, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
            break;
        case WM_LBUTTONUP:
            DispatchMouseButtonUp(handle, wnd, CRYSTAL_MOUSE_BUTTON_LEFT, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
            break;
        case WM_MBUTTONDOWN:
            DispatchMouseButtonDown(handle, wnd, CRYSTAL_MOUSE_BUTTON_MIDDLE, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
            break;
        case WM_MBUTTONUP:
            DispatchMouseButtonUp(handle, wnd, CRYSTAL_MOUSE_BUTTON_MIDDLE, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
            break;
        case WM_RBUTTONDOWN:
            DispatchMouseButtonDown(handle, wnd, CRYSTAL_MOUSE_BUTTON_RIGHT, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
            break;
        case WM_RBUTTONUP:
            DispatchMouseButtonUp(handle, wnd, CRYSTAL_MOUSE_BUTTON_RIGHT, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
            break;
        case WM_MOUSEWHEEL: {
                POINT pt = ScreenPointFromLParam(hwnd, lParam);
                int32_t button = GET_WHEEL_DELTA_WPARAM(wParam) > 0
                    ? CRYSTAL_MOUSE_BUTTON_WHEEL_UP
                    : CRYSTAL_MOUSE_BUTTON_WHEEL_DOWN;

                DispatchMouseButtonDown(handle, wnd, button, pt.x, pt.y);
                DispatchMouseButtonUp(handle, wnd, button, pt.x, pt.y);
                break;
        }
        case WM_MOUSEHWHEEL: {
                POINT pt = ScreenPointFromLParam(hwnd, lParam);
                int32_t button = GET_WHEEL_DELTA_WPARAM(wParam) < 0
                    ? CRYSTAL_MOUSE_BUTTON_WHEEL_LEFT
                    : CRYSTAL_MOUSE_BUTTON_WHEEL_RIGHT;

                DispatchMouseButtonDown(handle, wnd, button, pt.x, pt.y);
                DispatchMouseButtonUp(handle, wnd, button, pt.x, pt.y);
                break;
        }
        case WM_XBUTTONDOWN: {
                int32_t button = GET_XBUTTON_WPARAM(wParam) == XBUTTON1
                    ? CRYSTAL_MOUSE_BUTTON_X1
                    : CRYSTAL_MOUSE_BUTTON_X2;

                DispatchMouseButtonDown(handle, wnd, button, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
                return TRUE;
        }
        case WM_XBUTTONUP: {
                int32_t button = GET_XBUTTON_WPARAM(wParam) == XBUTTON1
                    ? CRYSTAL_MOUSE_BUTTON_X1
                    : CRYSTAL_MOUSE_BUTTON_X2;

                DispatchMouseButtonUp(handle, wnd, button, GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam));
                return TRUE;
        }
        case WM_SIZE:
            if (wnd->callbacks.on_resize) {
                wnd->callbacks.
                        on_resize(handle, LOWORD(lParam), HIWORD(lParam)
                );
            }
            break;
        case WM_SETFOCUS:
            if (wnd->callbacks.on_focus_in) {
                wnd->callbacks.
                        on_focus_in(handle);
            }
            break;
        case WM_KILLFOCUS:
            if (wnd->callbacks.on_focus_out) {
                wnd->callbacks.
                        on_focus_out(handle);
            }
            break;
        case WM_CLOSE:
            wnd->RequestClose();
            return 0;

        case WM_DESTROY:
            wnd->hwnd = nullptr;
            return 0;

        case WM_QUIT:
            break;
        default:
            //std::cout << "MESSAGE:" << uMsg << std::endl;
            return DefWindowProc(hwnd, uMsg, wParam, lParam);
        }
        return 0;
    }

    void CrystalWindow_Windows::PresentImage(utf8_string_struct pixformat, P_ELEMENTS(void)  pixdata, size_t pixdata_length, int32_t width, int32_t height)
    {
        if (!pixdata || !pixformat) return;

        PixData proxy= Pixels_ConvertPixels(pixformat, "bgra:int8", pixdata, pixdata_length, width, height);
        if (!proxy && proxy.pix_format.c_str && strcmp(proxy.pix_format.c_str, "error") == 0) return;

        P_ELEMENTS(void) m = proxy ? proxy.pix_data : pixdata;

        bool use_paint_dc = (paint_hdc != nullptr);
        HDC hdc = use_paint_dc ? paint_hdc : GetDC(hwnd);


        BITMAPINFO bmi;
        memset(&bmi, 0, sizeof(bmi));
        bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = width;
        bmi.bmiHeader.biHeight = -height; // Top-down image
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32; // 32 bits per pixel
        bmi.bmiHeader.biCompression = BI_RGB;

        StretchDIBits(hdc, 0, 0, width, height, 0, 0, width, height, m, &bmi, DIB_RGB_COLORS, SRCCOPY);

        if (proxy) proxy.free();

        if (!use_paint_dc) {
            ReleaseDC(hwnd, hdc);
        }
    }

    void CrystalWindow_Windows::QueueRedraw()
    {
        // Let the message loop paint after the current callback has returned.
        if (hwnd && !is_closed) InvalidateRect(hwnd, nullptr, FALSE);
    }


    CrystalWindow_Windows::CrystalWindow_Windows() : m_cRef(1)
    {

    }

    CrystalWindow_Windows::~CrystalWindow_Windows() {
        if (gl_context) {
            wglMakeCurrent(nullptr, nullptr);
            wglDeleteContext(gl_context);
            gl_context = nullptr;
        }
        if (hwnd) {
            SetWindowLongPtr(hwnd, GWLP_USERDATA, 0);
            DestroyWindow(hwnd);
            hwnd = nullptr;
        }
        if (current_hIcon) DestroyIcon(current_hIcon);
        if (current_hCursor && owns_cursor) DestroyCursor(current_hCursor);
    }

    HRESULT __stdcall CrystalWindow_Windows::QueryInterface(REFIID iid, P_ELEMENTS(void) * ppvObject)
    {
        if(iid == IID_IUnknown)
        {
            AddRef();
            *ppvObject = static_cast<IDropTarget *>(this);
            return S_OK;
        } else if (iid == IID_IDropTarget)
        {
            AddRef();
            *ppvObject = static_cast<IDropTarget *>(this);
            return S_OK;

        }
        else if (iid == IID_IDropSource) {
            AddRef();
            *ppvObject = static_cast<IDropSource *>(this);
            return S_OK;
        } else
        {
            *ppvObject = 0;
            return E_NOINTERFACE;
        }
    }

    void CrystalWindow_Windows::Activate()
    {
        // 1. Restore the window if it was minimized
        ShowWindow(hwnd, SW_RESTORE);

        // 2. Bring the window to the top of the Z-order
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);

        // 3. Force the window to be the foreground window and active
        SetForegroundWindow(hwnd);
        SetActiveWindow(hwnd);
    }

    ULONG __stdcall CrystalWindow_Windows::AddRef()
    {
        return InterlockedIncrement(&m_cRef);
    }

    ULONG __stdcall CrystalWindow_Windows::Release()
    {
        if(InterlockedDecrement(&m_cRef) == 0)
        {
            delete this;
            return 0;
        }

        return m_cRef;
    }
}
