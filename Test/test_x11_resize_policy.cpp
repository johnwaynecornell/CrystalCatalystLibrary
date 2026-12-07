#include "../Platform/Linux/CrystalApplication_X11.h"

#include <array>
#include <cassert>
#include <chrono>
#include <cstring>
#include <iostream>
#include <unordered_map>

namespace {
    using namespace NewAge;
    using Size = ResizeDebouncer::Size;
    using Clock = std::chrono::steady_clock;

    struct Trace {
        std::vector<Size> sizes;
        int draws = 0;
        int downs = 0;
        int ups = 0;
        bool redrawFromDraw = false;
        bool useGL = false;
        bool removeOnResize = false;
    };

    std::unordered_map<WindowHandle*, Trace> traces;

    CrystalWindow_X11* Native(WindowHandle* handle)
    {
        return static_cast<CrystalWindow_X11*>(handle->crystal_window);
    }

    void Resize(WindowHandle* handle, int32_t width, int32_t height)
    {
        auto& trace = traces.at(handle);
        trace.sizes.push_back({width, height});
        if (trace.removeOnResize) {
            TheApplication->WindowRemove(handle);
            return;
        }
        if (trace.useGL) {
            Native(handle)->GLMakeCurrent();
            glViewport(0, 0, width, height);
        }
    }

    void Draw(WindowHandle* handle)
    {
        auto& trace = traces.at(handle);
        assert(!trace.sizes.empty());
        ++trace.draws;
        if (trace.redrawFromDraw) {
            trace.redrawFromDraw = false;
            Native(handle)->QueueRedraw();
        }
        if (trace.useGL) {
            Native(handle)->GLMakeCurrent();
            glClearColor(.1f, .2f, .3f, 1);
            glClear(GL_COLOR_BUFFER_BIT);
            Native(handle)->GLPresent();
        } else {
            std::array<unsigned char, 4> pixel{60, 40, 20, 255};
            Native(handle)->PresentImage("bgra:int8", pixel.data(), pixel.size(), 1, 1);
        }
    }

    WindowHandle* Create(CrystalApplication_X11& app, bool gl)
    {
        auto* handle = app.WindowCreate(160, 120, "Crystal resize regression");
        assert(handle);
        auto* win = Native(handle);
        if (gl) assert(win->GLInitAdvanced(GLOptions{}));
        traces[handle] = {};
        traces[handle].useGL = gl;
        auto& callbacks = win->callbacks;
        callbacks.on_resize = Resize;
        callbacks.on_draw = Draw;
        callbacks.on_mouse_down = [](WindowHandle* h, int32_t, int32_t, int32_t) {
            ++traces.at(h).downs;
            Native(h)->MouseCapture();
            std::array<unsigned char, 16> cursor{255, 255, 255, 255};
            Native(h)->SetCursor("bgra:int8", cursor.data(), cursor.size(), 2, 2, 0, 0);
        };
        callbacks.on_mouse_up = [](WindowHandle* h, int32_t, int32_t x, int32_t y) {
            assert(x == 20 && y == 20);
            ++traces.at(h).ups;
            Native(h)->MouseRelease();
        };
        callbacks.on_mouse_leave = [](WindowHandle* h) {
            Native(h)->SetStandardCursor(CRYSTAL_CURSOR_DEFAULT);
        };
        win->Show(false);
        return handle;
    }

    void Dispatch(CrystalApplication_X11& app)
    {
        XSync(app.globalDisplay, False);
        app.DispatchCycle();
    }

    template<class Predicate>
    void Until(CrystalApplication_X11& app, Predicate condition)
    {
        const auto limit = Clock::now() + std::chrono::seconds(3);
        while (!condition() && Clock::now() < limit) {
            app.HasMessage();
            Dispatch(app);
        }
        assert(condition());
    }

    XEvent ExposeWindow(CrystalApplication_X11& app, WindowHandle* handle)
    {
        XEvent expose{};
        expose.xexpose.type = Expose;
        expose.xexpose.display = app.globalDisplay;
        expose.xexpose.window = Native(handle)->window;
        return expose;
    }

    void Button(CrystalApplication_X11& app, WindowHandle* handle, int kind)
    {
        XEvent event{};
        event.xbutton.type = kind;
        event.xbutton.display = app.globalDisplay;
        event.xbutton.window = Native(handle)->window;
        event.xbutton.button = Button1;
        event.xbutton.x = event.xbutton.y = 20;
        app.DispatchEvent(event);
    }
}

int main(int argc, char** argv)
{
    const bool gl = argc > 1 && std::strcmp(argv[1], "--gl") == 0;
    CrystalApplication_X11 app;
    TheApplication = &app;
    app.Init();
    auto* first = Create(app, gl);
    auto* second = Create(app, false);
    auto& a = traces.at(first);
    auto& b = traces.at(second);
    Until(app, [&] { return a.draws > 0 && b.draws > 0; });
    assert((a.sizes == std::vector<Size>{{160, 120}}));
    assert((b.sizes == a.sizes));

    Button(app, first, ButtonPress);
    Native(first)->SetSize(195, 137);
    Dispatch(app);
    assert((a.sizes.back() == Size{195, 137} && !Native(first)->ResizeDeadline()));
    assert(a.downs == 1 && a.ups == 0); // Immediate resize did not cancel the press.
    int32_t actualWidth, actualHeight;
    Native(first)->GetSize(actualWidth, actualHeight);
    assert((Size{actualWidth, actualHeight} == a.sizes.back()));
    Button(app, first, ButtonRelease);
    assert(a.ups == 1);

    Dispatch(app);
    const int drawsBefore = a.draws;
    const auto sizesBefore = a.sizes.size();
    for (int width = 219; width >= 200; --width) {
        auto expose = ExposeWindow(app, first);
        XPutBackEvent(app.globalDisplay, &expose);
        XEvent configure{};
        configure.xconfigure.type = ConfigureNotify;
        configure.xconfigure.display = app.globalDisplay;
        configure.xconfigure.event = configure.xconfigure.window = Native(first)->window;
        configure.xconfigure.width = width;
        configure.xconfigure.height = 150;
        XPutBackEvent(app.globalDisplay, &configure);
    }
    Dispatch(app);
    assert((a.sizes.size() == sizesBefore + 20 && a.sizes.back() == Size{219, 150}));
    assert(a.draws == drawsBefore + 1);
    std::cout << (gl ? "GL" : "CPU") << ": 20 interleaved resize callbacks, 1 paint\n";

    a.redrawFromDraw = true;
    for (int i = 0; i < 20; ++i) Native(first)->QueueRedraw();
    assert(a.draws == drawsBefore + 1 && app.HasMessage());
    Dispatch(app);
    assert(a.draws == drawsBefore + 2);
    assert(app.HasMessage());
    Dispatch(app);
    assert(a.draws == drawsBefore + 3);

    const int secondDraws = b.draws;
    auto expose = ExposeWindow(app, first);
    for (int i = 0; i < 1024; ++i) XPutBackEvent(app.globalDisplay, &expose);
    Native(second)->QueueRedraw();
    Dispatch(app);
    assert(b.draws == secondDraws + 1 && XPending(app.globalDisplay) > 0);
    while (XPending(app.globalDisplay)) Dispatch(app);

    XUnmapWindow(app.globalDisplay, Native(second)->window);
    Dispatch(app);
    const int hiddenDraws = b.draws;
    Native(second)->QueueRedraw();
    Native(second)->SetSize(190, 145);
    Dispatch(app);
    assert(b.draws == hiddenDraws && b.sizes.size() == 1);
    Native(second)->Show(false);
    Until(app, [&] { return b.draws > hiddenDraws; });
    assert((b.sizes.size() == 2 && b.sizes.back() == Size{190, 145}));

    const int beforeClose = a.draws;
    Native(first)->QueueRedraw();
    Native(first)->Close();
    Dispatch(app);
    assert(a.draws == beforeClose);

    // The resize callback can destroy its own window before the paint pass.
    const Window secondId = Native(second)->window;
    b.removeOnResize = true;
    Native(second)->QueueRedraw();
    Native(second)->SetSize(200, 155);
    Until(app, [&] { return app.FindWindow(secondId) == nullptr; });
    assert(b.draws == hiddenDraws + 1);
    TheApplication = nullptr;
}
