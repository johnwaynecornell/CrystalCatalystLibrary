// MIT License
// Copyright (c) 2024 John W. Cornell
// See LICENSE file in the project root for full license information.
#include "CrystalApplication_X11.h"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <iomanip>
#include <iostream>
#include <poll.h>
#include <X11/Xatom.h>

using namespace JWCEssentials;

namespace NewAge {
    int32_t handleXError(P_INSTANCE(Display) display, P_INSTANCE(XErrorEvent) error)
    {
        char errorText[256];
        XGetErrorText(display, error->error_code, errorText, sizeof errorText);

        fprintf(stderr, "XError: %s (req=%u, res=0x%lx, minor=%u)\n",
                errorText, error->request_code, error->resourceid, error->minor_code);

        return 0; // Return 0 to continue execution, non-zero will cause the program to exit
    }

    int32_t handleXIOError(P_INSTANCE(Display) display)
    {
        fprintf(stderr, "Received fatal I/O error on X server\n");
        return 1; // You may want to exit the program here as the connection to the X server is lost
    }

    thread_local CrystalApplication_X11 *AppX11 = nullptr;

    CrystalApplication_X11::~CrystalApplication_X11() {
        DestroyAllWindows();

        if (AppX11 == this) {
            AppX11 = nullptr;
        }
        if (globalDisplay) {
            XCloseDisplay(globalDisplay);
            globalDisplay = nullptr;
        }
    }

    void CrystalApplication_X11::Init()
    {
        XInitThreads();

        CrystalApplication::Init();

        windowContext = XUniqueContext();

        // Initialize global display connection
        globalDisplay = XOpenDisplay(nullptr);
        if (!globalDisplay) {
            std::cerr << "Unable to open X display in platform_init" << std::endl;
            exit(1);
        }

        InitAtoms();

        // Set up error handlers
        XSetErrorHandler(handleXError);
        XSetIOErrorHandler(handleXIOError);

        AppX11 = this;
    }

    P_INSTANCE(WindowHandle) CrystalApplication_X11::WindowCreate(int32_t width, int32_t height, utf8_string_struct title) {
        if (!globalDisplay) {
            std::cerr << "Global display is not initialized" << std::endl;
            return nullptr;
        }

        int32_t screen = DefaultScreen(globalDisplay);
        Window root = RootWindow(globalDisplay, screen);

        GLXFBConfig fb_config = nullptr;
        XVisualInfo* visual_info = nullptr;
        Colormap colormap = None;

        int fb_attrs[] = {
            GLX_X_RENDERABLE, True,
            GLX_DRAWABLE_TYPE, GLX_WINDOW_BIT,
            GLX_RENDER_TYPE, GLX_RGBA_BIT,
            GLX_X_VISUAL_TYPE, GLX_TRUE_COLOR,
            GLX_DOUBLEBUFFER, True,
            GLX_RED_SIZE, 8,
            GLX_GREEN_SIZE, 8,
            GLX_BLUE_SIZE, 8,
            GLX_ALPHA_SIZE, 8,
            GLX_DEPTH_SIZE, 24,
            GLX_STENCIL_SIZE, 8,
            None
        };

        int fb_count = 0;
        GLXFBConfig* fbc = glXChooseFBConfig(globalDisplay, screen, fb_attrs, &fb_count);
        if (fbc && fb_count > 0) {
            fb_config = fbc[0];
            XFree(fbc);
            visual_info = glXGetVisualFromFBConfig(globalDisplay, fb_config);
        } else {
            std::cerr << "CrystalApplication_X11: Failed to find a suitable GLX FBConfig. Falling back to default visual." << std::endl;
        }

        XSetWindowAttributes swa;
        swa.event_mask = ExposureMask | KeyPressMask | KeyReleaseMask | ButtonPressMask | ButtonReleaseMask | PointerMotionMask | StructureNotifyMask | EnterWindowMask | LeaveWindowMask | FocusChangeMask;
        
        swa.background_pixmap = None;
        // Preserve existing window contents during resize until
        // the next coordinated resize and redraw pass.
        swa.bit_gravity = NorthWestGravity;

        Window win;
        if (visual_info) {
            colormap = XCreateColormap(
                globalDisplay, root, visual_info->visual, AllocNone);

            swa.colormap = colormap;
            swa.border_pixel = 0;

            win = XCreateWindow(
                globalDisplay, root, 0, 0,
                (unsigned int)width, (unsigned int)height, 0,
                visual_info->depth, InputOutput, visual_info->visual,
                CWEventMask | CWColormap | CWBackPixmap |
                CWBorderPixel | CWBitGravity, &swa);
        } else {
            win = XCreateWindow(
                globalDisplay, root, 0, 0,
                (unsigned int)width, (unsigned int)height, 0,
                CopyFromParent, InputOutput, CopyFromParent,
                CWEventMask | CWBackPixmap | CWBitGravity, &swa);
        }

        if (!win) {
            std::cerr << "Failed to create window" << std::endl;
            if (visual_info) XFree(visual_info);
            return nullptr;
        }

        Atom protos[2] = {
            ((CrystalApplication_X11*)TheApplication)->atoms.window._delete,
            ((CrystalApplication_X11*)TheApplication)->atoms.window.take_focus
        };
        XSetWMProtocols(globalDisplay, win, protos, 2);

        XStoreName(globalDisplay, win, title);

        XSelectInput(globalDisplay, win, ExposureMask | KeyPressMask | KeyReleaseMask | ButtonPressMask | ButtonReleaseMask | PointerMotionMask | StructureNotifyMask | PropertyChangeMask | EnterWindowMask | LeaveWindowMask | FocusChangeMask);
        XFlush(globalDisplay);  // Ensure commands are sent to the X server

        auto* window_structure = new CrystalWindow_X11();
        if (!window_structure) {
            std::cerr << "Failed to allocate memory for window_structure" << std::endl;
            if (visual_info) XFree(visual_info);
            return nullptr;
        }

        window_structure->window = win;
        window_structure->display = globalDisplay;
        window_structure->gl_context = nullptr;
        window_structure->gl_fb_config = fb_config;
        window_structure->gl_visual_info = visual_info;
        window_structure->gl_colormap = colormap;
        window_structure->ready = true;

        auto* window_handle = (P_INSTANCE(WindowHandle))malloc(sizeof(WindowHandle));
        if (!window_handle) {
            std::cerr << "Failed to allocate memory for window_handle" << std::endl;
            delete window_structure;
            return nullptr;
        }
        window_handle->crystal_window = window_structure;
        window_handle->crystal_window->myHandle = window_handle;

        XSaveContext(globalDisplay, win, windowContext, (XPointer)window_handle);

        Application_WindowAdd(window_handle);
        XFlush(globalDisplay);

        return window_handle;
    }

    P_INSTANCE(WindowHandle) CrystalApplication_X11::WindowCreate_Simple(int32_t width, int32_t height, utf8_string_struct title) {
        if (!globalDisplay) {
            std::cerr << "Global display is not initialized" << std::endl;
            return nullptr;
        }

        int32_t screen = DefaultScreen(globalDisplay);
        Window root = RootWindow(globalDisplay, screen);
        //XSetWindowAttributes swa;
        //swa.event_mask = ExposureMask | KeyPressMask | KeyReleaseMask | ButtonPressMask | ButtonReleaseMask | PointerMotionMask | StructureNotifyMask;

        Window win = XCreateSimpleWindow(globalDisplay, root,-10000,-10000,width,height,0,0,0);

        if (!win) {
            std::cerr << "Failed to create window" << std::endl;
            return nullptr;
        }

        Atom protos[2] = {
            ((CrystalApplication_X11*)TheApplication)->atoms.window._delete,
            ((CrystalApplication_X11*)TheApplication)->atoms.window.take_focus
        };
        XSetWMProtocols(globalDisplay, win, protos, 2);


        XStoreName(globalDisplay, win, title);

        XSelectInput(globalDisplay, win, ExposureMask | KeyPressMask | KeyReleaseMask | ButtonPressMask | ButtonReleaseMask | PointerMotionMask | StructureNotifyMask | PropertyChangeMask | EnterWindowMask | LeaveWindowMask | FocusChangeMask);
        XFlush(globalDisplay);  // Ensure commands are sent to the X server

        Atom net_wm_state = XInternAtom(globalDisplay, "_NET_WM_STATE", False);
        Atom skip_taskbar = XInternAtom(globalDisplay, "_NET_WM_STATE_SKIP_TASKBAR", False);
        Atom skip_pager   = XInternAtom(globalDisplay, "_NET_WM_STATE_SKIP_PAGER", False);
        XChangeProperty(globalDisplay, win, net_wm_state, XA_ATOM, 32, PropModeReplace,
                        reinterpret_cast<unsigned char const*>(&skip_taskbar), 1);
        XChangeProperty(globalDisplay, win, net_wm_state, XA_ATOM, 32, PropModeAppend,
                        reinterpret_cast<unsigned char const*>(&skip_pager), 1);


        auto* window_structure = new CrystalWindow_X11();
        if (!window_structure) {
            std::cerr << "Failed to allocate memory for window_structure" << std::endl;
            return nullptr;
        }

        window_structure->window = win;
        window_structure->display = globalDisplay;
        window_structure->gl_context = nullptr;
        window_structure->ready = true;

        auto* window_handle = (P_INSTANCE(WindowHandle))malloc(sizeof(WindowHandle));
        if (!window_handle) {
            std::cerr << "Failed to allocate memory for window_handle" << std::endl;
            delete window_structure;
            return nullptr;
        }
        window_handle->crystal_window = window_structure;
        window_handle->crystal_window->myHandle = window_handle;

        XSaveContext(globalDisplay, win, windowContext, (XPointer)window_handle);

        Application_WindowAdd(window_handle);
        XSynchronize(globalDisplay, True);
        XFlush(globalDisplay);  // Ensure commands are sent to the X server
        return window_handle;
    }

    void CrystalApplication_X11::DispatchEvent(XEvent &event) {
        // X11 can send a synthetic release/press pair for autorepeat. Keep
        // the repeated press, but only deliver a release when the key goes up.
        if (event.type == KeyRelease && XPending(event.xkey.display)) {
            XEvent next;
            XPeekEvent(event.xkey.display, &next);
            if (next.type == KeyPress && next.xkey.window == event.xkey.window &&
                next.xkey.keycode == event.xkey.keycode && next.xkey.time == event.xkey.time)
                return;
        }

        if (auto* win = FindWindow(event.xany.window))
            win->handle_xevent(&event);
    }

    CrystalWindow_X11* CrystalApplication_X11::FindWindow(Window id) const
    {
        XPointer data = nullptr;
        if (XFindContext(globalDisplay, id, windowContext, &data) != 0) return nullptr;
        auto* handle = reinterpret_cast<WindowHandle*>(data);
        return handle ? static_cast<CrystalWindow_X11*>(handle->crystal_window) : nullptr;
    }

    double CrystalApplication_X11::ResizeTime()
    {
        using namespace std::chrono;
        static const auto origin = steady_clock::now();
        return duration<double>(steady_clock::now() - origin).count();
    }

    void CrystalApplication_X11::ProcessPendingResizes()
    {
        const double now = ResizeTime();
        std::vector<Window> due;
        for (auto* node = window_head.next; node; node = node->next) {
            auto* win = static_cast<CrystalWindow_X11*>(node->handle->crystal_window);
            if (auto deadline = win->ResizeDeadline(); deadline && *deadline <= now)
                due.push_back(win->window);
        }
        // Callbacks can close or remove any window. Resolve each XID again before use.
        for (Window id : due) {
            if (CloseSignalled) break;
            if (auto* win = FindWindow(id)) win->PollResize(now);
        }
    }

    std::optional<double> CrystalApplication_X11::NextResizeDeadline() const
    {
        std::optional<double> earliest;
        for (auto* node = window_head.next; node; node = node->next) {
            auto* win = static_cast<CrystalWindow_X11*>(node->handle->crystal_window);
            if (auto deadline = win->ResizeDeadline(); deadline && (!earliest || *deadline < *earliest))
                earliest = deadline;
        }
        return earliest;
    }

    void CrystalApplication_X11::ProcessPendingDraws()
    {
        std::vector<Window> pending;
        for (auto* node = window_head.next; node; node = node->next) {
            auto* win = static_cast<CrystalWindow_X11*>(node->handle->crystal_window);
            if (win->CanDrawPending()) pending.push_back(win->window);
        }
        for (Window id : pending) {
            if (CloseSignalled) break;
            if (auto* win = FindWindow(id)) win->DrawPending();
        }
    }

    bool CrystalApplication_X11::HasPendingDraw() const
    {
        for (auto* node = window_head.next; node; node = node->next) {
            auto* win = static_cast<CrystalWindow_X11*>(node->handle->crystal_window);
            if (win->CanDrawPending()) return true;
        }
        return false;
    }

    static bool CanCoalesceConfigure(const XConfigureEvent& first, const XEvent& next)
    {
        if (next.type != ConfigureNotify) return false;

        const auto& second = next.xconfigure;
        return first.display == second.display &&
               first.event == second.event && first.window == second.window &&
               first.send_event == second.send_event &&
               first.x == second.x && first.y == second.y &&
               first.border_width == second.border_width && first.above == second.above &&
               first.override_redirect == second.override_redirect;
    }

    void CrystalApplication_X11::DispatchCycle()
    {
        XEvent event;

        // Give paint and application idle a turn even when input stays queued.
        constexpr int dispatchBudget = 256;
        for (int dispatched = 0; dispatched < dispatchBudget &&
             !CloseSignalled && XPending(globalDisplay); ++dispatched) {
            XNextEvent(globalDisplay, &event);
            if (event.type == ConfigureNotify) {
                // Only consume the adjacent run already in Xlib's queue. Movement,
                // stacking, and unrelated events keep their own dispatch positions.
                int queued = std::min(XEventsQueued(globalDisplay, QueuedAlready),
                                      dispatchBudget - dispatched - 1);
                for (; queued > 0; --queued) {
                    XEvent next;
                    XPeekEvent(globalDisplay, &next);
                    if (!CanCoalesceConfigure(event.xconfigure, next)) break;
                    XNextEvent(globalDisplay, &event);
                    ++dispatched;
                }
            }
            DispatchEvent(event);
        }
        // Deliver the latest eligible size once per window before painting.
        ProcessPendingResizes();
        ProcessPendingDraws();
    }

    bool CrystalApplication_X11::HasMessage()
    {
        if (CloseSignalled) return false;
        if (HasPendingDraw() || XPending(globalDisplay)) return true;

        auto deadline = NextResizeDeadline();
        int waitMs = 16;
        if (deadline) {
            double remainingMs = (*deadline - ResizeTime()) * 1000;
            if (remainingMs <= 0) return true;
            waitMs = static_cast<int>(std::min(16.0, std::ceil(remainingMs)));
        }

        pollfd connection{ConnectionNumber(globalDisplay), POLLIN, 0};
        poll(&connection, 1, waitMs);
        return XPending(globalDisplay) || (deadline && *deadline <= ResizeTime());
    }
}
