#include "../Platform/Linux/CrystalApplication_X11.h"

#include <array>
#include <cassert>
#include <chrono>
#include <cstring>
#include <iostream>
#include <thread>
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
        int leaves = 0;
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
            assert(x == -1 && y == -1);
            ++traces.at(h).ups;
            Native(h)->MouseRelease();
        };
        callbacks.on_mouse_leave = [](WindowHandle* h) {
            ++traces.at(h).leaves;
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
    const int drawsBefore = a.draws;
    const int leavesBefore = a.leaves;
    Native(first)->SetSize(195, 137);
    Dispatch(app);
    assert(a.sizes.size() == 1 && a.leaves == leavesBefore + 1 && a.ups == 1);
    int32_t actualWidth, actualHeight;
    Native(first)->GetSize(actualWidth, actualHeight);
    assert((Size{actualWidth, actualHeight} == Size{195, 137}));
    Button(app, first, ButtonRelease);
    Button(app, first, ButtonPress);
    Button(app, first, ButtonRelease);
    assert(a.downs == 1 && a.ups == 1);
    Native(first)->QueueRedraw();
    Dispatch(app);
    assert(a.draws == drawsBefore);

    // A return to the committed size resumes drawing immediately without a resize callback.
    Native(first)->SetSize(160, 120);
    Dispatch(app);
    Until(app, [&] { return a.draws > drawsBefore; });
    assert(a.sizes.size() == 1);

    Native(second)->SetSize(180, 140);
    Dispatch(app);
    const auto started = Clock::now();
    int width = 200;
    do {
        Native(first)->SetSize(width++, 150);
        Dispatch(app);
        std::this_thread::sleep_for(std::chrono::milliseconds(12));
    } while (Clock::now() - started < std::chrono::milliseconds(390));
    assert((b.sizes.size() == 2 && b.sizes.back() == Size{180, 140}));
    assert(a.sizes.size() > 1);
    Until(app, [&] { return a.sizes.back().width == width - 1; });
    std::cout << (gl ? "GL" : "CPU") << ": " << width - 200
              << " resize requests -> " << a.sizes.size() - 1 << " callbacks, final "
              << a.sizes.back().width << 'x' << a.sizes.back().height << '\n';

    Native(second)->SetSize(190, 145);
    Dispatch(app);
    assert(Native(second)->ResizeDeadline());
    XUnmapWindow(app.globalDisplay, Native(second)->window);
    Dispatch(app);
    assert(!Native(second)->ResizeDeadline() && b.sizes.size() == 2);
    Native(second)->Show(false);
    Until(app, [&] { return b.sizes.size() == 3; });
    assert((b.sizes.back() == Size{190, 145}));

    Native(first)->SetSize(310, 160);
    Dispatch(app);
    assert(Native(first)->ResizeDeadline());
    const auto count = a.sizes.size();
    Native(first)->Close();
    assert(!Native(first)->ResizeDeadline());

    // The resize callback can destroy its own window.
    const Window secondId = Native(second)->window;
    b.removeOnResize = true;
    Native(second)->SetSize(200, 155);
    Dispatch(app);
    Until(app, [&] { return app.FindWindow(secondId) == nullptr; });
    assert(a.sizes.size() == count);
    TheApplication = nullptr;
}
