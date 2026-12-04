#include "../Platform/Linux/CrystalApplication_X11.h"

#include <cassert>
#include <iostream>
#include <vector>

namespace {
    class RecordingApplication : public NewAge::CrystalApplication_X11 {
    public:
        std::vector<XEvent> delivered;

        void DispatchEvent(XEvent& event) override
        {
            delivered.push_back(event);
        }

        void Dispatch(std::vector<XEvent> events)
        {
            delivered.clear();
            for (auto it = events.rbegin(); it != events.rend(); ++it)
                XPutBackEvent(globalDisplay, &*it);
            DispatchCycle();
        }
    };

    XEvent Configure(Display* display, Window window, int width, int x = 0)
    {
        XEvent event{};
        event.xconfigure.type = ConfigureNotify;
        event.xconfigure.display = display;
        event.xconfigure.event = window;
        event.xconfigure.window = window;
        event.xconfigure.width = width;
        event.xconfigure.height = width + 10;
        event.xconfigure.x = x;
        return event;
    }
}

int main()
{
    RecordingApplication app;
    app.globalDisplay = XOpenDisplay(nullptr);
    if (!app.globalDisplay) {
        std::cerr << "An X11 display is required.\n";
        return 1;
    }

    auto first = Configure(app.globalDisplay, 1, 60);
    auto second = Configure(app.globalDisplay, 1, 70);
    auto other = Configure(app.globalDisplay, 2, 90);
    auto moved = Configure(app.globalDisplay, 1, 80, 5);
    auto synthetic = moved;
    synthetic.xconfigure.send_event = True;
    XEvent pointer{};
    pointer.xmotion.type = MotionNotify;
    XEvent key{};
    key.xkey.type = KeyPress;

    app.Dispatch({first, second, pointer, first, other, second, moved, synthetic, key});
    assert(app.delivered.size() == 8);
    assert(app.delivered[0].xconfigure.width == 70);
    assert(app.delivered[0].xconfigure.height == 80);
    assert(app.delivered[1].type == MotionNotify);
    assert(app.delivered[2].xconfigure.width == 60);
    assert(app.delivered[3].xconfigure.window == 2);
    assert(app.delivered[4].xconfigure.window == 1);
    assert(app.delivered[4].xconfigure.x == 0);
    assert(app.delivered[5].xconfigure.x == 5);
    assert(app.delivered[6].xconfigure.send_event == True);
    assert(app.delivered[7].type == KeyPress);

    std::vector<XEvent> burst;
    for (int width = 100; width < 220; ++width)
        burst.push_back(Configure(app.globalDisplay, 1, width));
    app.Dispatch(burst);
    std::cout << burst.size() << " queued sizes -> " << app.delivered.size() << " dispatches\n";
    assert(app.delivered.size() == 1);
    assert(app.delivered.back().xconfigure.width == 219);
    assert(app.delivered.back().xconfigure.height == 229);
}
