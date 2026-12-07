#include "../Windowing/ResizeDebouncer.h"

#include <cassert>
#include <limits>

using NewAge::ResizeDebouncer;
using Size = ResizeDebouncer::Size;

int main()
{
    constexpr Size a{100, 200}, b{200, 300}, c{300, 400};
    ResizeDebouncer resize(0.125, 0.25);
    assert(!resize.HasPending() && !resize.Deadline() && !resize.Flush());

    resize.Submit(a, 1.0);
    assert(resize.HasPending() && resize.Deadline() == 1.125);
    resize.Submit(a, 1.0625); // Duplicate dimensions don't extend the deadline.
    assert(!resize.Poll(1.0625));
    assert(resize.Poll(1.125) == a);
    assert(!resize.Poll(1.125));

    resize.Submit(a, 2.0);
    resize.Submit(b, 2.0625);
    assert(resize.Deadline() == 2.1875);
    resize.Submit(c, 2.125);
    resize.Submit(a, 2.1875);
    resize.Submit(b, 2.25);
    assert(!resize.Poll(2.24));
    assert(resize.Poll(2.25) == b);

    resize.Submit(c, 2.25);
    assert(resize.Deadline() == 2.375);
    assert(!resize.Poll(2.3125));
    assert(resize.Poll(2.375) == c);

    ResizeDebouncer unlimited(0.125, 0);
    unlimited.Submit(a, 3.0);
    unlimited.Submit(b, 3.0625);
    unlimited.Submit(a, 3.125);
    unlimited.Submit(b, 3.1875);
    unlimited.Submit(c, 3.25);
    resize.Submit(b, 3.25);
    assert(resize.Flush() == b && !resize.HasPending());
    assert(unlimited.HasPending() && !unlimited.Poll(3.3125));
    assert(unlimited.Poll(3.375) == c);

    resize.Submit(a, 4.0);
    resize.Cancel();
    assert(!resize.HasPending() && !resize.Deadline() && !resize.Poll(5.0));
    resize.Submit(b, 5.0);
    assert(resize.Poll(5.125) == b);

    ResizeDebouncer immediate(0, 0.25);
    immediate.Submit(a, 6.0);
    assert(immediate.Poll(6.0) == a);

    auto invalid = [](double quiet, double timeout) {
        try { ResizeDebouncer bad(quiet, timeout); }
        catch (const std::invalid_argument&) { return true; }
        return false;
    };
    assert(invalid(-1, 0));
    assert(invalid(0, -1));
    assert(invalid(std::numeric_limits<double>::infinity(), 1));
    assert(invalid(1, std::numeric_limits<double>::quiet_NaN()));
}
