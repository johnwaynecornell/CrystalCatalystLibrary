#include "Clipboard_X11.h"
#include "Clipboard_Wayland.h"
#include "Clipboard_WaylandNative.h"

#include <algorithm>
#include <chrono>
#include <iostream>
#include <unistd.h>
#include <X11/Xatom.h>
#include <X11/Xlib.h>
#include <string.h>
#include <locale>
#include <codecvt>
#include <iomanip>
#include <sstream>
#include <string>

#include "CrystalWindow_X11.h"
#include "../CrystalApplication_X11.h"

#ifdef mod_header
#undef mod_header
#endif

#define mod_header() "Clipboard_X11:"

using namespace JWCEssentials;

namespace NewAge {
    // Mark the backend chosen at format discovery so Select uses the same backend.
    static char waylandPasteContext;

    bool ShouldUseWaylandClipboard(CrystalWindow_X11* interactiveWindow) {
        const char* display = getenv("WAYLAND_DISPLAY");
        bool wayland = display && *display;
        if (wayland && interactiveWindow) {
            // wl-clipboard may map a temporary window and take keyboard focus.
            // A visible XWayland window can use the compositor's X11 clipboard bridge.
            XWindowAttributes attributes;
            if (XGetWindowAttributes(interactiveWindow->display, interactiveWindow->window, &attributes) &&
                attributes.map_state == IsViewable) {
                wayland = false;
            }
        }
        return wayland;
    }

    static bool UseWaylandClipboard(const char* operation, CrystalWindow_X11* interactiveWindow = nullptr) {
        const bool wayland = ShouldUseWaylandClipboard(interactiveWindow);
        std::string message = std::string("Clipboard backend: ") +
            (wayland ? "Wayland (wl-copy/wl-paste)" : "X11") + " operation=" + operation;
        Application_DiagnosticMessage(message.c_str());
        return wayland;
    }

    struct DataContext {
        CrystalWindow_X11 *window;
    };

    void DataImterchange_FormatsFromAtomArray(P_INSTANCE(DataInterchange) dataInterchange, P_ELEMENTS(Atom) types, int num_types) {
        auto* xwin = static_cast<CrystalWindow_X11*>(dataInterchange->m_handle->crystal_window);
        Display *display = xwin->display;
        xwin->advertised_atoms.clear();

        for (int32_t i = 0; i < num_types; ++i) {
            if (types[i] != None) {
                xwin->advertised_atoms.push_back(types[i]);
                utf8_string_struct type_name = XGetAtomName_struct(display, types[i]);
                std::ostringstream oss;
                oss << mod_header() << "Format: " << type_name;
                Application_DiagnosticMessage(oss.str().c_str());

                if (strcmp(type_name, "text/uri-list") == 0) {
                    if (!DataInterchange_FormatExists(dataInterchange, "text/file-uri"))
                        DataInterchange_FormatAdd(dataInterchange, "text/file-uri");
                } else if (strcmp(type_name, "image/x-bmp") == 0 || strcmp(type_name, "image/x-MS-bmp") == 0) {
                    if (!DataInterchange_FormatExists(dataInterchange, "image/bmp"))
                        DataInterchange_FormatAdd(dataInterchange, "image/bmp");
                } else {
                    if (!DataInterchange_FormatExists(dataInterchange, type_name))
                        DataInterchange_FormatAdd(dataInterchange, type_name);
                }
            }
        }
    }

    bool FormatToAtom(
    Display* display,
    utf8_string_struct format,
    P_OUT(Atom) atom)
    {
        if (strcmp(format, "text/file-uri") == 0) {
            *atom = XInternAtom(display, "text/uri-list", False);
            return true;
        }

        *atom = XInternAtom(display, format, False);
        return *atom != None;
    }

    bool ClipboardTargetWasAdvertised(
        Display* display,
        P_INSTANCE(DataInterchange) data,
        Atom requested,
        P_OUT(utf8_string_struct) out_format)
    {
        if (!display || !data || requested == None) return false;

        for (P_INSTANCE(DragDropData::Node) node = DataInterchange_FormatEnum(data); node != nullptr; node = DataInterchange_FormatEnumNext(node)) {
            utf8_string_struct ty;
            DataInterchange_FormatEnumText(node, &ty);
            if (!ty.c_str) continue;

            if (strcmp(ty, "text/file-uri") == 0) {
                if (requested == XInternAtom(display, "text/uri-list", False)) {
                    if (out_format) *out_format = "text/file-uri";
                    return true;
                }
            } else if (strcmp(ty, "image/bmp") == 0) {
                if (requested == XInternAtom(display, "image/bmp", False) ||
                    requested == XInternAtom(display, "image/x-bmp", False) ||
                    requested == XInternAtom(display, "image/x-MS-bmp", False)) {
                    if (out_format) *out_format = "image/bmp";
                    return true;
                }
            } else if (strcmp(ty, "text/plain") == 0) {
                if (requested == XInternAtom(display, "text/plain", False) ||
                    requested == XInternAtom(display, "text/plain;charset=utf-8", False) ||
                    requested == XInternAtom(display, "UTF8_STRING", False) ||
                    requested == XInternAtom(display, "STRING", False) ||
                    requested == XInternAtom(display, "TEXT", False)) {
                    if (out_format) *out_format = "text/plain";
                    return true;
                }
            } else {
                Atom direct_atom = XInternAtom(display, ty, False);
                if (direct_atom != None && requested == direct_atom) {
                    if (out_format) *out_format = ty;
                    return true;
                }
            }
        }
        return false;
    }

    void DataImterchange_AtomArrayFromFormats(P_INSTANCE(DataInterchange) dataInterchange, P_INSTANCE(P_ELEMENTS(Atom)) types, P_INSTANCE(int) num_types) {
        Display *display = ((CrystalWindow_X11 *) dataInterchange->m_handle->crystal_window)->display;

        std::vector<Atom> atoms;
        bool unicode_text = false;
        for (auto* node = DataInterchange_FormatEnum(dataInterchange); node; node = DataInterchange_FormatEnumNext(node)) {
            utf8_string_struct format;
            DataInterchange_FormatEnumText(node, &format);
            Atom atom;
            if (!FormatToAtom(display, format, &atom))
                throw std::runtime_error("Unsupported format type");
            atoms.push_back(atom);
            unicode_text |= strcmp(format, "text/plain") == 0;
        }

        if (unicode_text && dataInterchange->selection_type == DataInterchange::E_CLIPBOARD) {
            for (auto alias : {"UTF8_STRING", "text/plain;charset=utf-8"}) {
                Atom atom = XInternAtom(display, alias, False);
                if (std::find(atoms.begin(), atoms.end(), atom) == atoms.end()) atoms.push_back(atom);
            }
        }
        *num_types = static_cast<int>(atoms.size());
        *types = new Atom[atoms.size()];
        std::copy(atoms.begin(), atoms.end(), *types);
    }





    // clipboard = AppX11->atoms.clipboard;
    // targets = AppX11->atoms.targets;
    // utf8_string = XInternAtom(display, "UTF8_STRING", False);

    P_INSTANCE(DataInterchange) CrystalWindow_ClipboardPaste(P_INSTANCE(WindowHandle) handle)
    {
        /*            XSynchronize(display, True);
            XSetErrorHandler([](Display* d, XErrorEvent* e) {
                char buf[256]; XGetErrorText(d, e->error_code, buf, sizeof buf);
                fprintf(stderr, "XError: %s (req=%u, res=0x%lx, minor=%u)\n",
                        buf, e->request_code, e->resourceid, e->minor_code);
                return 0;
            });
*/




        P_INSTANCE(DataInterchange) data = DataInterchange_Create();
        data->m_handle = handle;
        data->provide_chosen = DataInterchange::provide_for_clipboard;
        data->selection_type = DataInterchange::E_CLIPBOARD;

        auto* xwin = static_cast<CrystalWindow_X11*>(handle->crystal_window);
        if (NativeWaylandClipboard::TryPaste(data)) return data;
        if (UseWaylandClipboard("paste/show-avail", xwin)) {
            data->context = &waylandPasteContext;
            Clipboard_Wayland::Paste(handle, data);
            return data;
        }

        xwin->current_clipboard_receive_data = data;
        xwin->clipboard_pending = true;

        // Kick off: ask for TARGETS (list formats)
        Atom selection = AppX11->atoms.clipboard;
        Atom target    = AppX11->atoms.targets;

        XConvertSelection(xwin->display, selection, target, AppX11->atoms.selection_data, xwin->window, CurrentTime);
        XFlush(xwin->display);

        // Pump until handlers mark done (or timeout)
        XEvent ev;
        auto t0 = std::chrono::steady_clock::now();
        for (;;) {
            if (XPending(xwin->display)) {
                XNextEvent(xwin->display, &ev);
                static_cast<CrystalApplication_X11*>(TheApplication)->DispatchEvent(ev);
            } else {
                usleep(1000);
            }

            if (!xwin->clipboard_pending) break;

            // safety timeout (e.g., 5s)
            if (std::chrono::steady_clock::now() - t0 > std::chrono::seconds(5)) {
                xwin->clipboard_pending = false;
                handleDataInterchangeError(data->m_handle, data, "X11 clipboard paste timed out.");
                break;
            }
        }
        xwin->current_clipboard_receive_data = nullptr;
        return data;
    }

    void CrystalWindow_ClipboardCopy(P_INSTANCE(WindowHandle) handle, P_INSTANCE(DataInterchange) data)
    {
        data->m_handle = handle;
        CrystalWindow_X11 *xwin = ((CrystalWindow_X11 *)handle->crystal_window);
        data->selection_type = DataInterchange::E_CLIPBOARD;

        data->provide_chosen = DataInterchange::provide_for_clipboard;
        if (NativeWaylandClipboard::TryCopy(handle, data, false, xwin->waylandClipboardOwner)) return;
        if (UseWaylandClipboard("copy", xwin)) {
            Clipboard_Wayland::CopyPersist(handle, data);
            return;
        }

        XSetSelectionOwner(xwin->display, AppX11->atoms.clipboard, xwin->window, CurrentTime);
        XFlush(xwin->display);
        if (XGetSelectionOwner(xwin->display, AppX11->atoms.clipboard) != xwin->window) {
            handleDataInterchangeError(handle, data, "Failed to set clipboard owner.");
            return;
        }
        xwin->current_clipboard_provide_data = data;
        Atom *types;
        int num_types;

        DataImterchange_AtomArrayFromFormats(data, &types,&num_types);

        XChangeProperty(xwin->display, xwin->window, AppX11->atoms.targets, XA_ATOM, 32, PropModeReplace,
                            reinterpret_cast<const unsigned char*>(types), num_types);


        delete[] types;

        data->provide_chosen = DataInterchange::provide_for_clipboard;
    }

    void CrystalWindow_ClipboardCopyWithCallback(void (*provide)(P_INSTANCE(DataInterchange)  data), P_INSTANCE(DataInterchange) data)
    {
        /*
        DataInterchange_CreateContext(data);

        IDataObject* pDataObject = (IDataObject *)data->context;

        HRESULT hr = OleSetClipboard(pDataObject);
        if (FAILED(hr)) {
            std::cerr << "Failed to set clipboard data. HRESULT: " << std::hex << hr << std::endl;
        }

        pDataObject->Release();

        data->provide_chosen = provide;
        */
    }

    void CrystalWindow_ClipboardCopyPersist(P_INSTANCE(WindowHandle) handle, P_INSTANCE(DataInterchange) data)
    {
        if (!handle || !handle->crystal_window || !data) return;

        data->m_handle = handle;
        CrystalWindow_X11 *xwin = ((CrystalWindow_X11 *)handle->crystal_window);
        data->selection_type = DataInterchange::E_CLIPBOARD;
        data->provide_chosen = DataInterchange::provide_for_clipboard;

        if (NativeWaylandClipboard::TryCopy(handle, data, true, xwin->waylandClipboardOwner)) return;
        if (UseWaylandClipboard("copy-persist")) {
            Clipboard_Wayland::CopyPersist(handle, data);
            return;
        }

        Window manager = XGetSelectionOwner(xwin->display, AppX11->atoms.clipboard_manager);
        if (manager == None) {
            handleDataInterchangeError(handle, data, "Clipboard persistence failed: no clipboard manager running (CLIPBOARD_MANAGER owner is None).");
            return;
        }

        xwin->current_clipboard_provide_data = data;

        // 2. Acquire CLIPBOARD selection ownership
        XSetSelectionOwner(xwin->display, AppX11->atoms.clipboard, xwin->window, CurrentTime);
        if (XGetSelectionOwner(xwin->display, AppX11->atoms.clipboard) != xwin->window) {
            handleDataInterchangeError(handle, data, "Failed to acquire CLIPBOARD selection ownership.");
            return;
        }

        // 3. Set TARGETS property on window
        Atom *types = nullptr;
        int num_types = 0;
        DataImterchange_AtomArrayFromFormats(data, &types, &num_types);
        if (types && num_types > 0) {
            XChangeProperty(xwin->display, xwin->window, AppX11->atoms.targets, XA_ATOM, 32, PropModeReplace,
                            reinterpret_cast<const unsigned char*>(types), num_types);
        }

        // 4. Set SAVE_TARGETS property on window with targets to be saved
        XChangeProperty(xwin->display, xwin->window, AppX11->atoms.save_targets, XA_ATOM, 32, PropModeReplace,
                        reinterpret_cast<const unsigned char*>(types), num_types);
        if (types) delete[] types;

        // 5. Request SAVE_TARGETS conversion from CLIPBOARD_MANAGER
        xwin->clipboard_persist_pending = true;
        xwin->clipboard_persist_success = false;

        XConvertSelection(xwin->display, AppX11->atoms.clipboard_manager, AppX11->atoms.save_targets,
                          AppX11->atoms.save_targets, xwin->window, CurrentTime);
        XFlush(xwin->display);

        // 6. Pump events until SAVE_TARGETS completes or times out
        XEvent ev;
        auto t0 = std::chrono::steady_clock::now();
        while (xwin->clipboard_persist_pending) {
            if (XPending(xwin->display)) {
                XNextEvent(xwin->display, &ev);
                static_cast<CrystalApplication_X11*>(TheApplication)->DispatchEvent(ev);
            } else {
                usleep(1000); // 1ms sleep when waiting for events
            }

            if (std::chrono::steady_clock::now() - t0 > std::chrono::seconds(5)) {
                handleDataInterchangeError(handle, data, "Clipboard persistence timed out waiting for CLIPBOARD_MANAGER response.");
                xwin->clipboard_persist_pending = false;
                xwin->clipboard_persist_success = false;
                break;
            }
        }
    }

    void CrystalWindow_ClipboardClear()
    {
        if (NativeWaylandClipboard::TryClear()) return;
        if (UseWaylandClipboard("clear")) {
            Clipboard_Wayland::Clear();
            return;
        }

        Display *display = ((CrystalApplication_X11 *)TheApplication)->globalDisplay;

        Atom clipboard = AppX11->atoms.clipboard;
        Atom targets = AppX11->atoms.targets;

        Window selection_owner = XGetSelectionOwner(display, clipboard);
        if (selection_owner == None) {
            Application_DiagnosticMessage("No selection owner for clipboard to clear");
            return;
        }

        // Retrieve the list of available targets
        Atom actual_type;
        int actual_format;
        unsigned long nitems;
        unsigned long bytes_after;
        unsigned char* prop;

        XGetWindowProperty(display, selection_owner, targets, 0, ~0, False, XA_ATOM,
                           &actual_type, &actual_format, &nitems, &bytes_after, &prop);

        if (actual_type == XA_ATOM) {
            Atom* atoms = reinterpret_cast<Atom*>(prop);
            for (unsigned long i = 0; i < nitems; ++i) {
                XDeleteProperty(display, selection_owner, atoms[i]);
            }
        }
        XFree(prop);

        XDeleteProperty(display, selection_owner, targets);
        // Clear the selection owner
        XSetSelectionOwner(display, clipboard, None, CurrentTime);

        Application_DiagnosticMessage("Clipboard cleared");
        /*
        if (!OpenClipboard(nullptr)) {
            std::cerr << "Failed to open clipboard." << std::endl;
            return;
        }
        EmptyClipboard();
        CloseClipboard();
        */
    }

    /*
    void DataInterchange_Select(P_INSTANCE(DataInterchange) data, utf8_string_struct format)
    {
        CrystalWindow_X11 *xwin = ((CrystalWindow_X11 *)data->m_handle->crystal_window);

        if (data->selection_type != DataInterchange::ESELECTION::E_CLIPBOARD) {
            std::cerr << "ERROR DataInterchange_Select called during drag. This endpoint should be handled internally by dnd" << std::endl;
        }

        Atom ID =AppX11->atoms.clipboard;

        FormatToAtom(xwin->display,format,&((CrystalWindow_X11 *)data->m_handle->crystal_window)->selection_atom);

        Window owner = XGetSelectionOwner(xwin->display, AppX11->atoms.clipboard);
        if (owner == None) {
            // try PRIMARY, or report “clipboard empty” UI state
            std::cerr << "Clipboard owner=None checking primary" << std::endl;
            //ID =AppX11->atoms.primary;
        }


        XConvertSelection(xwin->display, ID, ((CrystalWindow_X11 *)data->m_handle->crystal_window)->selection_atom, ID, xwin->window, CurrentTime);

    }*/



    void DataInterchange_Select(DataInterchange* data, utf8_string_struct format) {
        if (NativeWaylandClipboard::IsPaste(data)) {
            NativeWaylandClipboard::Select(data, format);
            return;
        }
        if (data->context == &waylandPasteContext) {
            Clipboard_Wayland::Select(data, format);
            return;
        }
        auto* xwin = static_cast<CrystalWindow_X11*>(data->m_handle->crystal_window);
        xwin->current_clipboard_receive_data = data;

        Atom selection = AppX11->atoms.clipboard;

        Atom target = None;
        if (strcmp(format, "image/bmp") == 0) {
            for (Atom a : xwin->advertised_atoms) {
                utf8_string_struct aname = XGetAtomName_struct(xwin->display, a);
                if (strcmp(aname, "image/bmp") == 0) { target = a; break; }
            }
            if (target == None) {
                for (Atom a : xwin->advertised_atoms) {
                    utf8_string_struct aname = XGetAtomName_struct(xwin->display, a);
                    if (strcmp(aname, "image/x-bmp") == 0 || strcmp(aname, "image/x-MS-bmp") == 0) { target = a; break; }
                }
            }
            if (target == None) {
                FormatToAtom(xwin->display, format, &target);
            }
        } else {
            FormatToAtom(xwin->display, format, &target);
        }

        Atom property = AppX11->atoms.selection_data; // XInternAtom(..., "CRYSTAL_SELECTION", False) at init

        // Persist for fallback/retry
        xwin->target_atom   = target;
        xwin->property_atom = property;
        xwin->expected_selection = selection; // optional: track which selection we asked for

        // Start by asking for TARGETS on CLIPBOARD with property=None
        xwin->clipboard_pending = true;
        xwin->retry_with_property = false;   // add this bool in your window state
        xwin->tried_primary = false;         // add this too
        request_selection(xwin->display, xwin, AppX11->atoms.clipboard, target);


        //XConvertSelection(xwin->display, selection, target, None, xwin->window, CurrentTime);
        XFlush(xwin->display);

        // Pump until handlers mark done (or timeout)
        XEvent ev;
        auto t0 = std::chrono::steady_clock::now();
        for (;;) {
            if (XPending(xwin->display)) {
                XNextEvent(xwin->display, &ev);
                static_cast<CrystalApplication_X11*>(TheApplication)->DispatchEvent(ev);
            } else {
                usleep(1000);
            }

            if (!xwin->clipboard_pending) break;

            // safety timeout (e.g., 5s)
            if (std::chrono::steady_clock::now() - t0 > std::chrono::seconds(5)) {
                xwin->clipboard_pending = false;
                handleDataInterchangeError(data->m_handle, data, "X11 clipboard paste timed out.");
                break;
            }
        }
        xwin->current_clipboard_receive_data = nullptr;
    }

}