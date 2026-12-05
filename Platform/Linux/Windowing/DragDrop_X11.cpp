// MIT License
// Copyright (c) 2024 John W. Cornell
// See LICENSE file in the project root for full license information.
#include "DragDrop_X11.h"
#include <algorithm>
#include <iostream>
#include <X11/Xatom.h>
#include <X11/Xlib.h>
#include <string.h>
#include <locale>
#include <codecvt>
#include <iomanip>
#include <sstream>
#include <string>
#include <unistd.h>

#include "../CrystalApplication_X11.h"
#include "DragProvide_X11.h"
#include "Clipboard_X11.h"
#include "FileUri_Linux.h"

#ifdef mod_header
#undef mod_header
#endif

#define mod_header() "DragDrop_X11:"

using namespace JWCEssentials;

namespace NewAge {
    // Function to get callbacks associated with a window handle
    P_INSTANCE(WindowCallbacks)  get_callbacks(P_INSTANCE(WindowHandle) handle);

    // CrystalWindow_X11.cpp (or a private X11 translation unit)

    struct X11IncrState {
        bool active = false;

        // Who/where the owner will stream chunks
        Window requestor = 0;
        Atom   property  = None;

        // First non-empty chunk’s type decides final format (e.g., UTF8_STRING, text/html)
        Atom   first_chunk_type = None;

        // Optional size hint from initial INCR property (uint32)
        uint32_t size_hint = 0;

        // Channel separation (handy when same class is used for both)
        bool is_clipboard = false;

        // Accumulator
        std::vector<uint8_t> buffer;

        // (Optional) safety
        Time started = 0;
    };

    static void DI_X11_IncrFree(void* p) {
        delete static_cast<X11IncrState*>(p);
    }

    // Helper: ensure DI has an X11IncrState
    static X11IncrState* DI_X11_get_incr(NewAge::DataInterchange* di) {
        if (!di->os_specific) {
            di->os_specific = new X11IncrState();
            di->os_specific_free = &DI_X11_IncrFree;
        }
        return static_cast<X11IncrState*>(di->os_specific);
    }


    // Function to convert DragActions to X11 int64_t
    int64_t drag_actions_to_xint64_t(DragActions actions, P_INSTANCE(Display)  display) {
        int64_t result = 0;

        if (actions & DRAG_OPERATION_COPY) {
            result |= AppX11->atoms.xdnd.action.copy;
        } else if (actions & DRAG_OPERATION_MOVE) {
            result |= AppX11->atoms.xdnd.action.move;
        } else if (actions & DRAG_OPERATION_LINK) {
            result |= AppX11->atoms.xdnd.action.link;
        }

        return result;
    }

    // Function to convert X11 int64_t to DragActions
    DragActions xint64_t_to_drag_actions(int64_t xint64_t, P_INSTANCE(Display)  display) {
        DragActions actions = DRAG_OPERATION_NONE;

        // Translate XdndActions to DragActions
        int64_t actions_none = (xint64_t & AppX11->atoms.xdnd.action.none);
        int64_t actions_and_copy = (xint64_t & AppX11->atoms.xdnd.action.copy ^ actions_none);
        int64_t actions_and_move = (xint64_t & AppX11->atoms.xdnd.action.move ^ actions_none);
        int64_t actions_and_link = (xint64_t & AppX11->atoms.xdnd.action.link ^ actions_none);

        // Initialize supported operat
        // Assign supported actions based on the action masks
        if (actions_and_copy) actions = (DragActions) (actions | DRAG_OPERATION_COPY);
        if (actions_and_move) actions = (DragActions) (actions | DRAG_OPERATION_MOVE);
        if (actions_and_link) actions = (DragActions) (actions | DRAG_OPERATION_LINK);

        return actions;
    }

    // Function to register the window as a drag target
    void CrystalWindow_X11::RegisterDragTarget() {
        Atom XdndAware = AppX11->atoms.xdnd.aware;

        // Set the XdndAware property on the window to indicate it supports drag-and-drop
        int64_t version = 5; // Xdnd version
        XChangeProperty(display, window, XdndAware, XA_ATOM, 32, PropModeReplace, (P_ELEMENTS(uint8_t) )&version, 1);
        {
            std::ostringstream oss;
            oss << mod_header() << "Window registered as drag target with XdndAware version " << version;
            Application_DiagnosticMessage(oss.str().c_str());
        }
    }

    // Function to send XdndStatus message
    void send_xdnd_status(P_INSTANCE(Display)  display, Window target_window, Window source_window, const DragStatus status) {
        XEvent reply;
        memset(&reply, 0, sizeof(reply));
        reply.type = ClientMessage;
        reply.xclient.display = display;
        reply.xclient.window = target_window;
        reply.xclient.message_type = AppX11->atoms.xdnd.msg.status;
        reply.xclient.format = 32;
        reply.xclient.data.l[0] = source_window;
        reply.xclient.data.l[1] = status.accept ? 1 : 0; // Accept the drop
        reply.xclient.data.l[2] = 0; // No rectangle
        reply.xclient.data.l[3] = 0; // No rectangle

        reply.xclient.data.l[4] = drag_actions_to_xint64_t(status.action, display);

        /*
        if (status.actions & DRAG_OPERATION_COPY) {
            reply.xclient.data.l[4] = AppX11->atoms.xdnd.action.copy;
        } else if (status.actions & DRAG_OPERATION_MOVE) {
            reply.xclient.data.l[4] = AppX11->atoms.xdnd.action.move;
        } else if (status.actions & DRAG_OPERATION_LINK) {
            reply.xclient.data.l[4] = AppX11->atoms.xdnd.action.link;
        } else {
            reply.xclient.data.l[4] = AppX11->atoms.xdnd.action.none;
        }*/

        XSendEvent(display, target_window, False, NoEventMask, &reply);
        std::string status_message;

        if (status.accept) {
            status_message = "accept " + DragDropData_DragActionsString(status.action);
        } else status_message = "reject";

        {
            std::ostringstream oss;
            oss << mod_header() << "XdndStatus event sent to provide feedback to " << status_message;
            Application_DiagnosticMessage(oss.str().c_str());
        }
    }

    // Function to send XdndFinished message
    void send_xdnd_finished(P_INSTANCE(Display)  display, Window source_window, Window target_window, bool success) {
        XEvent reply;
        memset(&reply, 0, sizeof(reply));
        reply.type = ClientMessage;
        reply.xclient.display = display;
        reply.xclient.window = target_window;
        reply.xclient.message_type = AppX11->atoms.xdnd.msg.finished;
        reply.xclient.format = 32;
        reply.xclient.data.l[0] = source_window;
        reply.xclient.data.l[1] = success ? 1 : 0; // Drop completed successfully or not
        reply.xclient.data.l[2] = AppX11->atoms.xdnd.action.copy; // Action

        XSendEvent(display, target_window, False, NoEventMask, &reply);
        {
            std::ostringstream oss;
            oss << mod_header() << "XdndFinished message sent";
            Application_DiagnosticMessage(oss.str().c_str());
        }
    }

    // Function to handle XdndEnter message
    bool CrystalWindow_X11::handle_xdnd_enter(P_INSTANCE(XEvent)  event) {
        if (event->type != ClientMessage) return false;
        if (event->xclient.message_type != AppX11->atoms.xdnd.msg.enter) return false;

        {
            std::ostringstream oss;
            oss << mod_header() << "XdndEnter event received";
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (callbacks.on_drag_receive_enter) {
            // Enumerate drop types present in XdndEnter
            P_ELEMENTS(Atom) drop_types = nullptr;

            int32_t num_types = 0;
            bool has_more_than_3_types = event->xclient.data.l[1] & 1;

            if (has_more_than_3_types) {
                {
                    std::ostringstream oss;
                    oss << mod_header() << "More than 3 types in XdndEnter";
                    Application_DiagnosticMessage(oss.str().c_str());
                }
                Atom XdndTypeList = AppX11->atoms.xdnd.type_list;
                Atom actual_type;
                int32_t actual_format;
                uint64_t nitems, bytes_after;
                P_ELEMENTS(uint8_t) prop;

                if (XGetWindowProperty(display,
                    event->xclient.data.l[0], XdndTypeList, 0, (~0L), False, XA_ATOM,
                    &actual_type, &actual_format, &nitems, &bytes_after, &prop) == Success) {
                    drop_types = (P_ELEMENTS(Atom))prop;
                    num_types = (int32_t) nitems;
                    }
            } else {
                drop_types = new Atom[3];
                drop_types[0] = event->xclient.data.l[2];
                drop_types[1] = event->xclient.data.l[3];
                drop_types[2] = event->xclient.data.l[4];
                num_types = 3;
                while (num_types > 0 && drop_types[num_types - 1] == None) num_types--;
            }

            // Create DragDropData and associate it with the window_handle
            if (current_drag_receive_data) {
                DataInterchange_Free(current_drag_receive_data);
            }
            current_drag_receive_data = DragDropData_Create();
            current_drag_receive_data->selection_type = DataInterchange::E_DND;

            {
                std::ostringstream oss;
                oss << mod_header() << "DragDropData created";
                Application_DiagnosticMessage(oss.str().c_str());
            }

            // Store drop types in DragDropData
            for (int32_t i = 0; i < num_types; ++i) {
                if (drop_types[i] != None) {
                    utf8_string_struct type_name = XGetAtomName_struct(display, drop_types[i]);
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Format: " << type_name;
                        Application_DiagnosticMessage(oss.str().c_str());
                    }

                    if (strcmp(type_name, "text/plain") == 0) {
                        DataInterchange_FormatAdd(current_drag_receive_data, "text/plain");
                    } else if (strcmp(type_name, "text/html") == 0) {
                        DataInterchange_FormatAdd(current_drag_receive_data, "text/html");
                    } else if (strcmp(type_name, "text/uri-list") == 0) {
                        DataInterchange_FormatAdd(current_drag_receive_data, "text/file-uri");
                    } else if (strcmp(type_name, "image/png") == 0) {
                        DataInterchange_FormatAdd(current_drag_receive_data, "image/png");
                    } else if (strcmp(type_name, "image/bmp") == 0 || strcmp(type_name, "image/x-bmp") == 0 || strcmp(type_name, "image/x-MS-bmp") == 0) {
                        if (!DataInterchange_FormatExists(current_drag_receive_data, "image/bmp"))
                            DataInterchange_FormatAdd(current_drag_receive_data, "image/bmp");
                    } else {
                        DataInterchange_FormatAdd(current_drag_receive_data, type_name);
                    }
                }
            }

            if (drop_types && has_more_than_3_types) {
                XFree(drop_types);
            } else {
                delete[] drop_types;
            }

            // Read the supported actions from the property if there are fewer than three types
            //if (!has_more_than_3_types)
            {
                Atom XdndSupportedActions = AppX11->atoms.xdnd.supported_actions;
                Atom actual_type;
                int32_t actual_format;
                uint64_t nitems, bytes_after;
                P_ELEMENTS(uint8_t) prop;

                if (XGetWindowProperty(display,
                    event->xclient.data.l[0], XdndSupportedActions, 0, (~0L), False, XA_ATOM,
                    &actual_type, &actual_format, &nitems, &bytes_after, &prop) == Success)
                    {
                        if (prop != nullptr) {
                            int64_t actions = *(P_ELEMENTS(int64_t))prop;
                            current_drag_receive_data->action_selections = xint64_t_to_drag_actions(actions, display);
                            XFree(prop);
                    }
                }
            }

            callbacks.on_drag_receive_enter(myHandle, current_drag_receive_data);
            {
                std::ostringstream oss;
                oss << mod_header() << "Drag enter event";
                Application_DiagnosticMessage(oss.str().c_str());
            }

            return true;
        }

        return false;
    }

    bool CrystalWindow_X11::handle_xdnd_position(P_INSTANCE(XEvent)  event) {
        if (event->type != ClientMessage) return false;
        if (event->xclient.message_type != AppX11->atoms.xdnd.msg.position) return false;

        uint64_t val = (uint64_t) event->xclient.data.l[2];

        int32_t x = ( val >> 16) & 0xFFFF;
        int32_t y = val & 0xFFFF;

        CoordsFromRoot(x, y);

        {
            std::ostringstream oss;
            oss << mod_header() << "XdndPosition event received. x="<<x<<" y="<< y
                << " l[0]=" << std::hex << std::setw(8) << std::setfill('0') << event->xclient.data.l[0] << std::dec
                << " l[1]=" << std::hex << std::setw(8) << std::setfill('0') << event->xclient.data.l[1] << std::dec
                << " l[3]=" << std::hex << std::setw(8) << std::setfill('0') << event->xclient.data.l[3] << std::dec
                << " l[4]=" << std::hex << std::setw(8) << std::setfill('0') << event->xclient.data.l[4] << std::dec;
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (!current_drag_receive_data) return false;
        current_drag_receive_data->status.action = xint64_t_to_drag_actions(event->xclient.data.l[4], display);

        if (callbacks.on_drag_receive_motion) {

            // Extract pointer position from l[2]

            // Extract key state from l[1]
            // Note: Currently, l[1] is used for CurrentTime, not key state. This needs further clarification.

            // Call the drag receive motion callback

            callbacks.on_drag_receive_motion(myHandle, current_drag_receive_data, x, y, 0 /* key_state is not available here */);
            current_drag_receive_data->has_status = true;

            // Send the status response
            send_xdnd_status(display, event->xclient.data.l[0], window, current_drag_receive_data->status);
            return true;
        }

        return false;
    }

    // Function to handle XdndLeave message
    bool CrystalWindow_X11::handle_xdnd_leave(P_INSTANCE(XEvent)  event) {
        if (event->type != ClientMessage) return false;
        if (event->xclient.message_type != AppX11->atoms.xdnd.msg.leave) return false;

        {
            std::ostringstream oss;
            oss << mod_header() << "XdndLeave event received";
            Application_DiagnosticMessage(oss.str().c_str());
        }
        if (callbacks.on_drag_receive_leave) {
            callbacks.on_drag_receive_leave(myHandle, current_drag_receive_data);
            if (current_drag_receive_data) {
                DataInterchange_Free(current_drag_receive_data);
                current_drag_receive_data = nullptr;
            }
            return true;
        }

        return false;
    }

    // Function to handle XdndDrop message
    bool CrystalWindow_X11::handle_xdnd_drop(P_INSTANCE(XEvent)  event) {
        if (event->type != ClientMessage) return false;
        if (event->xclient.message_type != AppX11->atoms.xdnd.msg.drop) return false;

        {
            std::ostringstream oss;
            oss << mod_header() << "XdndDrop event received";
            Application_DiagnosticMessage(oss.str().c_str());
        }
        if (callbacks.on_drag_receive_select && current_drag_receive_data) {
            utf8_string_struct format = nullptr;
            format = callbacks.on_drag_receive_select(myHandle, current_drag_receive_data);

            utf8_string_struct xformat = nullptr;

            if (strcmp(format, "text/plain") == 0) {
                // Store type as text/plain
                xformat = "text/plain";
            } else if (strcmp(format, "text/html") == 0) {
                // Store type as text/html
                xformat = "text/html";
            } else if (strcmp(format, "text/file-uri") == 0) {
                // Store type as text/uri-list
                xformat = "text/uri-list";
            } else {
                xformat = format;
            }

            {
                std::ostringstream oss;
                oss << mod_header() << "Selected format: " << xformat;
                Application_DiagnosticMessage(oss.str().c_str());
            }

            Atom XdndSelection = AppX11->atoms.xdnd.selection;
            Atom target = XInternAtom(display, xformat, False);

            XConvertSelection(display, XdndSelection, target, XdndSelection, window, last_user_time);
            {
                std::ostringstream oss;
                oss << mod_header() << "XConvertSelection called with target: " << xformat;
                Application_DiagnosticMessage(oss.str().c_str());
            }
            return true;
        }

        return false;
    }

    // Compile-time toggle to test both INCR styles.
    // true  -> Style A: XGetWindowProperty(delete=false) + XDeleteProperty() after each chunk
    // false -> Style B: XGetWindowProperty(delete=true)  + NO XDeleteProperty()
    static constexpr bool INCR_STYLE_A = true; // start with A; if stuck, flip to false and test B


    // Function to handle SelectionNotify events
    bool CrystalWindow_X11::handle_selection_notify(P_INSTANCE(XEvent)  event) {
        if (event->type != SelectionNotify) return false;

        {
            std::ostringstream oss;
            oss << mod_header() << "SelectionNotify event received";
            Application_DiagnosticMessage(oss.str().c_str());
        }

        auto log_atom = [&](Display* dpy, Atom a, const char* label){
            char* n;
            bool fr = false;
            if (a == None) n="NONE"; else { n= XGetAtomName(dpy, a); fr = true; }
            {
                std::ostringstream oss;
                oss << mod_header() << label << ": " << (n ? n : "<null>");
                Application_DiagnosticMessage(oss.str().c_str());
            }
            if (n && fr) XFree(n);
        };
        log_atom(event->xselection.display, event->xselection.selection, "selection");
        log_atom(event->xselection.display, event->xselection.target,    "target");
        log_atom(event->xselection.display, event->xselection.property,  "property");

        bool have_selection = false;
        bool is_dnd = false;
        bool is_clipboard = false;

        Atom sel = event->xselection.selection;
        char* sel_name = XGetAtomName(event->xselection.display, sel);
        {
            std::ostringstream oss;
            oss << "Selection is: " << (sel_name ? sel_name : "<null>");
            Application_DiagnosticMessage(oss.str().c_str());
        }
        if (sel_name) XFree(sel_name);

        if (sel == AppX11->atoms.clipboard_manager) {
            if (event->xselection.target == AppX11->atoms.save_targets) {
                if (event->xselection.property == None) {
                    std::cerr << mod_header() << "SAVE_TARGETS failed (property=None)" << std::endl;
                    handleDataInterchangeError(myHandle, current_clipboard_provide_data, "Clipboard manager refused SAVE_TARGETS request.");
                    this->clipboard_persist_success = false;
                } else {
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "SAVE_TARGETS succeeded";
                        Application_DiagnosticMessage(oss.str().c_str());
                    }
                    this->clipboard_persist_success = true;
                }
                this->clipboard_persist_pending = false;
                return true;
            }
        }

        DataInterchange * current_data = nullptr;

        if (sel == AppX11->atoms.clipboard || sel == AppX11->atoms.primary) {
            is_clipboard = true;  have_selection = true;
            current_data = this->current_clipboard_receive_data;
        } else if (sel == AppX11->atoms.xdnd.selection) {
            is_dnd = true; have_selection = true;
            current_data = this->current_drag_receive_data;
        }

        // A clipboard owner can reply after the synchronous request has timed out.
        if (is_clipboard && !current_data) return true;

        if (!have_selection || !current_data) {
            // Unknown selection: don’t run DnD tail; just stop here.
            handleDataInterchangeError(myHandle, current_data, ((std::string) mod_header() + "Unknown selection").c_str());

            return true;
        }

        if (event->xselection.property == None) {

            handleDataInterchangeError(myHandle, current_data, ((std::string) mod_header() + "Selection conversion failed (property=None)").c_str());

            // Null out pending receive pointers on error
            if (is_clipboard) this->current_clipboard_receive_data = nullptr;
            if (is_dnd) this->current_drag_receive_data = nullptr;

            if (false) {
                // First refusal on CLIPBOARD? Retry same selection/target with property=target
                if (sel == AppX11->atoms.clipboard && !this->retry_with_property) {
                    this->retry_with_property = true;
                    request_selection(event->xselection.display,
                                      this,
                                      AppX11->atoms.clipboard,
                                      event->xselection.target  // same target as request (TARGETS here)
                                      );
                    return true;
                }

                // Still refused? Now try PRIMARY with UTF8_STRING (property=None first)
                if (!this->tried_primary) {
                    this->tried_primary = true;
                    this->retry_with_property = false; // reset for the new selection
                    request_selection(event->xselection.display,
                                      this,
                                      AppX11->atoms.primary,
                                      AppX11->atoms.utf8_string  // make sure you intern UTF8_STRING at init
                                      );
                    return true;
                }

                // PRIMARY refused with property=None? final retry using property=target
                if (this->tried_primary && !this->retry_with_property) {
                    this->retry_with_property = true;
                    request_selection(event->xselection.display,
                                      this,
                                      AppX11->atoms.primary,
                                      AppX11->atoms.utf8_string
                                      );
                    return true;
                }
            }

            // All attempts refused. Quietly give up; do NOT call callbacks with nullptr.
            this->clipboard_pending = false;
            return true;
        }









  /*
        // early in handle_selection_notify, after classifying sel...
        if (event->xselection.property == None) {
            std::cerr << mod_header() << "Selection conversion failed (property=None)\n";

            XSynchronize(display, True);
            XSetErrorHandler([](Display* d, XErrorEvent* e) {
                char buf[256]; XGetErrorText(d, e->error_code, buf, sizeof buf);
                fprintf(stderr, "XError: %s (req=%u, res=0x%lx, minor=%u)\n",
                        buf, e->request_code, e->resourceid, e->minor_code);
                return 0;
            });

            if (sel == AppX11->atoms.clipboard) {
                auto* xwin = this;
                if (xwin->target_atom == None)
                    xwin->target_atom = XInternAtom(xwin->display, "UTF8_STRING", False); // or your desired
                if (xwin->property_atom == None)
                    xwin->property_atom = XInternAtom(xwin->display, "CRYSTAL_SELECTION", False);

                XConvertSelection(xwin->display,
                                  AppX11->atoms.primary,
                                  xwin->target_atom,
                                  None,
                                  xwin->window,
                                  CurrentTime);
                XFlush(xwin->display);
                return true; // and DO NOT fire any callbacks here
            }

            return true;
        }
*/
        if (event->xselection.property != None)  {

            retry_with_property = false;   // add this bool in your window state
            tried_primary = false;         // add this too

            Atom actual_type;
            int actual_format;
            unsigned long nitems, bytes_after;
            unsigned char* prop;

            {
                std::ostringstream oss;
                oss << mod_header() << "SelectionNotify marker 'has prop'  " << XGetAtomName_struct(display, event->xselection.property);
                Application_DiagnosticMessage(oss.str().c_str());
            }

            XFlush(event->xselection.display);

            if (XGetWindowProperty(event->xselection.display, event->xselection.requestor, event->xselection.property, 0, 0L , False, AnyPropertyType,
                &actual_type, &actual_format, &nitems, &bytes_after, &prop) == Success) {

                Atom INCR = XInternAtom(event->xselection.display, "INCR", False);

                //
                if (actual_type == INCR) {
                    if (prop) XFree(prop);  // free the first peek buffer

                    auto* incr = DI_X11_get_incr(current_data);
                    incr->active           = true;
                    incr->requestor        = event->xselection.requestor;
                    incr->property         = event->xselection.property;
                    incr->first_chunk_type = None;
                    incr->size_hint        = 0; // unknown in style A
                    incr->is_clipboard     = is_clipboard;
                    incr->buffer.clear();


                    XWindowAttributes attr;
                    XGetWindowAttributes(this->display, this->window, &attr);
                    XSelectInput(this->display,
                                 this->window,
                                 attr.your_event_mask | PropertyChangeMask);

                    /*
                    XGetWindowAttributes(event->xselection.display, incr->requestor, &attr);
                    long new_mask = attr.your_event_mask | PropertyChangeMask;
                    XSelectInput(event->xselection.display, incr->requestor, new_mask);
                    */

                    // INCR handshake
                    if (INCR_STYLE_A) {
                        // Style A: explicit delete as readiness signal
                        XDeleteProperty(event->xselection.display,
                                        event->xselection.requestor,
                                        event->xselection.property);
                        XFlush(event->xselection.display);
                        return true;
                    } else {
                        // Style B: re-read header with delete=True (ack)
                        Atom t; int f; unsigned long n, ba; unsigned char* d = nullptr;
                        if (XGetWindowProperty(event->xselection.display,
                                               event->xselection.requestor,
                                               event->xselection.property,
                                               0, (~0L), True, AnyPropertyType,
                                               &t, &f, &n, &ba, &d) == Success) {
                            uint32_t hint = (d && f == 32 && n == 1) ? *(uint32_t*)d : 0;
                            if (d) XFree(d);

                            XFlush(event->xselection.display);
                            return true;
                                               } else {
                                                   handleDataInterchangeError(myHandle, current_data, ((std::string) mod_header() + "Property read error").c_str());
                                               }
                    }
                }

                if (prop) XFree(prop);  // free the first peek buffer

                if (XGetWindowProperty(event->xselection.display, event->xselection.requestor, event->xselection.property, 0, (~0L) , False, AnyPropertyType,
                                &actual_type, &actual_format, &nitems, &bytes_after, &prop) != Success) {
                    handleDataInterchangeError(myHandle, current_data, ((std::string) mod_header() + "Property data read error").c_str());
                    //std::cerr << mod_header() << "Property data read error"  << std::endl;
                    return true;
                }


                /*
                }

            if (XGetWindowProperty(event->xselection.display, event->xselection.requestor, event->xselection.property, 0, (~0L), False, AnyPropertyType, &actual_type, &actual_format, &nitems, &bytes_after, &prop) == Success) {
    */
                utf8_string_struct format = XGetAtomName_struct(event->xselection.display, actual_type);
                {
                    std::ostringstream oss;
                    oss << mod_header() << "SelectionNotify format: " << format;
                    Application_DiagnosticMessage(oss.str().c_str());
                }

                if (strcmp("ATOM", format) == 0) {
                    current_data->selected_format = format;
                    Atom* atoms = reinterpret_cast<Atom*>(prop);
                    DataImterchange_FormatsFromAtomArray(current_data, atoms, nitems);
                    XFree(prop);
                    clipboard_pending = false;
                    return true;

                } else if (strcmp("text/html", format) == 0) {
                    std::string text_data;

                    try {
                        if (nitems >= 2 && prop[0] == 0xFF && prop[1] == 0xFE) {
                            std::u16string utf16_data(reinterpret_cast<P_ELEMENTS(const char16_t)>(prop + 2), (nitems - 2) / 2);
                            std::wstring_convert<std::codecvt_utf8_utf16<char16_t>, char16_t> convert;
                            text_data = convert.to_bytes(utf16_data);
                        } else if (nitems >= 4 && (prop[0] >= ' ' && prop[2] >= ' ') && (prop[1] == 0 && prop[3] == 0)) {
                            std::u16string utf16_data(reinterpret_cast<P_ELEMENTS(const char16_t)>(prop), (nitems) / 2);
                            std::wstring_convert<std::codecvt_utf8_utf16<char16_t>, char16_t> convert;
                            text_data = convert.to_bytes(utf16_data);
                        } else {
                            text_data = std::string((char *)prop, nitems);
                        }
                    } catch (const std::range_error&) {
                        XFree(prop);
                        clipboard_pending = false;
                        handleDataInterchangeError(myHandle, current_data, "Clipboard HTML contains invalid UTF-16.");
                        return true;
                    }

                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Setting selection for text/html";
                        Application_DiagnosticMessage(oss.str().c_str());
                    }

                    DataInterchange_SelectionSet(current_data, format, (void *) text_data.c_str(), text_data.length());
                    XFree(prop);
                } else if (strcmp("text/plain", format) == 0) {
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Setting selection for text/plain";
                        Application_DiagnosticMessage(oss.str().c_str());
                    }
                    DataInterchange_SelectionSet(current_data, format, prop, nitems);
                    XFree(prop);
                } else if (strcmp("text/uri-list", format) == 0) {
                    std::string local_paths = UriListToLocalPaths((const char*)prop, nitems);
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Setting selection for text/uri-list: " << local_paths;
                        Application_DiagnosticMessage(oss.str().c_str());
                    }
                    DataInterchange_SelectionSet(current_data, "text/file-uri", (void*)local_paths.data(), local_paths.size());
                    XFree(prop);
                } else if (strcmp("image/png", format) == 0) {
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Setting selection for image/png";
                        Application_DiagnosticMessage(oss.str().c_str());
                    }
                    DataInterchange_SelectionSet(current_data, "image/png", prop, nitems);
                    XFree(prop);
                } else if (strcmp("image/bmp", format) == 0 || strcmp("image/x-bmp", format) == 0 || strcmp("image/x-MS-bmp", format) == 0) {
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Setting selection for image/bmp";
                        Application_DiagnosticMessage(oss.str().c_str());
                    }
                    DataInterchange_SelectionSet(current_data, "image/bmp", prop, nitems);
                    XFree(prop);
                } else {
                    // Unknown but successfully requested X11 target.
                    // Preserve its actual format and raw payload.
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "Setting raw selection for " << format;
                        Application_DiagnosticMessage(oss.str().c_str());
                    }

                    if (actual_format == 8) {

                        DataInterchange_SelectionSet(
                            current_data,
                            format,
                            prop,
                            nitems);

                    } else if (actual_format == 16) {

                        DataInterchange_SelectionSet(
                            current_data,
                            format,
                            prop,
                            nitems * sizeof(uint16_t));

                    } else if (actual_format == 32) {

                        auto* source = reinterpret_cast<unsigned long*>(prop);

                        std::vector<uint32_t> packed;
                        packed.reserve(nitems);

                        for (unsigned long i = 0; i < nitems; ++i) {
                            packed.push_back(static_cast<uint32_t>(source[i]));
                        }

                        DataInterchange_SelectionSet(
                            current_data,
                            format,
                            packed.data(),
                            packed.size() * sizeof(uint32_t));
                    }

                    XFree(prop);
                }

                XDeleteProperty(event->xselection.display, event->xselection.requestor, event->xselection.property);
            } else {
                handleDataInterchangeError(myHandle, current_data, ((std::string) mod_header() + "Selection conversion failed.").c_str());
                if (is_clipboard) this->current_clipboard_receive_data = nullptr;
                if (is_dnd) this->current_drag_receive_data = nullptr;

                if (is_dnd) {
                    if (callbacks.on_drag_receive_drop)
                        callbacks.on_drag_receive_drop(myHandle, nullptr);
                } else { // clipboard/primary
                    if (callbacks.on_clipboard_receive_data)
                        callbacks.on_clipboard_receive_data(myHandle, nullptr);
                }

                return true;
            }

            if (is_dnd) {
                this->current_drag_receive_data = nullptr;
                if (callbacks.on_drag_receive_drop)
                    callbacks.on_drag_receive_drop(myHandle, (DragDropData*)current_data);
                send_xdnd_finished(event->xselection.display, window,
                                   event->xselection.requestor,
                                   ((DragDropData*)current_data)->status.accept);
            } else { // clipboard/primary
                this->current_clipboard_receive_data = nullptr;
                this->clipboard_pending = false;
                if (callbacks.on_clipboard_receive_data)
                    callbacks.on_clipboard_receive_data(myHandle, current_data);
            }

        } else {

            handleDataInterchangeError(myHandle, current_data, ((std::string) mod_header() + "Selection conversion failed.").c_str());
            if (is_clipboard) this->current_clipboard_receive_data = nullptr;
            if (is_dnd) this->current_drag_receive_data = nullptr;

            if (callbacks.on_drag_receive_drop) {
                callbacks.on_drag_receive_drop(myHandle, nullptr);
            }

            //send_xdnd_finished(event->xselection.display, window, event->xselection.requestor, false);

            if (current_drag_receive_data) {
                DataInterchange_Free(current_drag_receive_data);
                current_drag_receive_data = nullptr;
            }

            return true;
        }

        return false;
    }


   bool CrystalWindow_X11::handle_property_notify(XEvent* ev) {
       if (ev->type != PropertyNotify) return false;

       DataInterchange* di = nullptr;
       X11IncrState* in = nullptr;
       auto pick = [&](DataInterchange* cand){
           if ((!cand) || (!cand->os_specific)) return false;
           auto* s = static_cast<X11IncrState*>(cand->os_specific);
           if (!s->active) return false;
           if (ev->xproperty.window == s->requestor && ev->xproperty.atom == s->property) {
               di = cand; in = s; return true;
           }
           return false;
       };

       if (!pick(this->current_clipboard_receive_data) &&
           !pick(this->current_drag_receive_data)) return false;

       // Debug: see what we’re getting
       auto state_str = [&](int st){ return st==PropertyNewValue ? "NewValue" :
                                            st==PropertyDelete   ? "Delete" : "Other"; };
       auto name = [&](Atom a){ if (a==None) return std::string("<None>");
           char* n = XGetAtomName(ev->xproperty.display, a);
           std::string s = n ? n : "<null>"; if (n) XFree(n); return s; };

       {
           std::ostringstream oss;
           oss << mod_header() << "[PropNotify] state=" << state_str(ev->xproperty.state)
               << " atom=" << name(ev->xproperty.atom)
               << " win=0x" << std::hex << ev->xproperty.window << std::dec;
           Application_DiagnosticMessage(oss.str().c_str());
       }

       if (ev->xproperty.state == PropertyDelete) return true;          // ignore
       if (ev->xproperty.state != PropertyNewValue) return false;

       Display* dpy = ev->xproperty.display;
       Atom type; int format; unsigned long nitems, bytes_after; unsigned char* data = nullptr;

        XFlush(dpy);

       // INCR pacing read
       if (INCR_STYLE_A) {
           if (XGetWindowProperty(dpy, in->requestor, in->property,
                                  0, (~0L), False, AnyPropertyType,
                                  &type, &format, &nitems, &bytes_after, &data) != Success) {
               handleDataInterchangeError(myHandle, di, ((std::string) mod_header() + "Property read failed.").c_str());
               if (in->is_clipboard) this->current_clipboard_receive_data = nullptr;
               else this->current_drag_receive_data = nullptr;

               return true;
                                  }
       } else {
           if (XGetWindowProperty(dpy, in->requestor, in->property,
                                  0, (~0L), True, AnyPropertyType,
                                  &type, &format, &nitems, &bytes_after, &data) != Success) {
               handleDataInterchangeError(myHandle, di, ((std::string) mod_header() + "Property read failed.").c_str());
               if (in->is_clipboard) this->current_clipboard_receive_data = nullptr;
               else this->current_drag_receive_data = nullptr;
               return true;
                                  }
       }


       if (nitems == 0) {
           // End-of-stream
           in->active = false;

           this->clipboard_pending = false;

           if (in->first_chunk_type != None) {
               utf8_string_struct final_fmt = XGetAtomName_struct(dpy, in->first_chunk_type);
               if (strcmp(final_fmt, "image/x-bmp") == 0 || strcmp(final_fmt, "image/x-MS-bmp") == 0) {
                   final_fmt = "image/bmp";
               }
               di->selected_format = final_fmt;
               DataInterchange_SelectionSet(di, final_fmt, in->buffer.data(), in->buffer.size());
           }

           if (in->is_clipboard) {
               this->current_clipboard_receive_data = nullptr;
               if (callbacks.on_clipboard_receive_data) callbacks.on_clipboard_receive_data(myHandle, di);
           } else {
               this->current_drag_receive_data = nullptr;
               if (callbacks.on_drag_receive_drop) callbacks.on_drag_receive_drop(myHandle, (DragDropData*)di);
               send_xdnd_finished(dpy, window, in->requestor, ((DragDropData*)di)->status.accept);
           }

           if (data) XFree(data);
           return true;
       }

       if (in->first_chunk_type == None) in->first_chunk_type = type;

       size_t bytes = nitems * (size_t)(format / 8);
       in->buffer.insert(in->buffer.end(), data, data + bytes);
       if (data) XFree(data);

       if (INCR_STYLE_A)
       {
           XDeleteProperty(dpy, in->requestor, in->property);
           XFlush(dpy);
       }

       return true;
   }




    bool CrystalWindow_X11::handle_selection_request(P_INSTANCE(XEvent) event) {
        if (event->type != SelectionRequest) return false;

        {
            std::ostringstream oss;
            oss << mod_header() << "SelectionRequest event received";
            Application_DiagnosticMessage(oss.str().c_str());
        }
        XSelectionRequestEvent *req = &event->xselectionrequest;
        XSelectionEvent ev = {0};
        ev.type = SelectionNotify;
        ev.display = req->display;
        ev.requestor = req->requestor;
        ev.selection = req->selection;
        ev.target = req->target;
        ev.time = req->time;
        ev.property = (req->property == None) ? req->target : req->property;

        DataInterchange *drag_data = nullptr;

        if (req->selection == AppX11->atoms.clipboard) {
            Application_DiagnosticMessage("Handling clipboard selection request");
            drag_data = current_clipboard_provide_data;
            // Handle clipboard-specific logic if necessary
        } else if (req->selection == AppX11->atoms.xdnd.selection) {
            Application_DiagnosticMessage("Handling drag-and-drop selection request");
            if (drag_provide) drag_data = drag_provide->drag_data;
            // Handle drag-and-drop-specific logic if necessary
        } else {
            ev.property = None;
            XSendEvent(req->display, req->requestor, False, 0, (P_INSTANCE(XEvent) )&ev);
            return true;
        }

        utf8_string_struct target = XGetAtomName_struct(req->display, req->target);

        {
            std::ostringstream oss;
            oss << mod_header() << "SelectionRequest for target: " << target;
            Application_DiagnosticMessage(oss.str().c_str());
        }

        if (req->target == AppX11->atoms.targets) {
            if (drag_data != nullptr) {
                Atom *types = nullptr;
                int num_types = 0;

                DataImterchange_AtomArrayFromFormats(drag_data, &types, &num_types);

                XChangeProperty(req->display, req->requestor, ev.property, XA_ATOM, 32, PropModeReplace, (P_ELEMENTS(uint8_t) )types, num_types);
                if (types) delete[] types;
            } else {
                ev.property = None;
            }
        } else if (drag_data != nullptr) {
            utf8_string_struct format = nullptr;

            if (!ClipboardTargetWasAdvertised(req->display, drag_data, req->target, &format)) {
                {
                    std::ostringstream oss;
                    oss << mod_header() << "SelectionRequest target " << (target.c_str ? target.c_str : "(null)") << " rejected: not advertised";
                    Application_DiagnosticMessage(oss.str().c_str());
                }
                ev.property = None;
            } else {
                {
                    std::ostringstream oss;
                    oss << mod_header() << "Chosen format: " << format;
                    Application_DiagnosticMessage(oss.str().c_str());
                }

                if (drag_data->provide_chosen) {
                    drag_data->selected_format = nullptr;
                    drag_data->provide_chosen(drag_data, format);
                }

                utf8_string_struct supplied;
                P_INSTANCE(void) d = nullptr;
                size_t sz = 0;
                DataInterchange_SelectionReveal(drag_data, &supplied, &d, &sz);

                if (!supplied.c_str || strcmp(supplied, format) != 0 || !d) {
                    ev.property = None;
                } else {
                    std::string converted;
                    if (strcmp(format, "text/file-uri") == 0) {
                        converted = LocalPathsToUriList((const char*)d, sz);
                        d = (void*)converted.data();
                        sz = converted.size();
                    } else if (strcmp(format, "text/plain") == 0 && req->target == XA_STRING) {
                        try {
                            const char* start = static_cast<const char*>(d);
                            std::wstring_convert<std::codecvt_utf8<char32_t>, char32_t> decode;
                            auto characters = decode.from_bytes(start, start + sz);
                            for (char32_t character : characters) {
                                if (character > 0xff) throw std::range_error("Not Latin-1");
                                converted.push_back(static_cast<char>(character));
                            }
                            d = (void*)converted.data();
                            sz = converted.size();
                        } catch (const std::range_error&) {
                            ev.property = None;
                        }
                    }

                    // One selection property can contain more data than a single X11 request.
                    // Append bounded chunks before notifying the requestor that it is ready.
                    const size_t chunk_limit = (XMaxRequestSize(req->display) - 6) * 4;
                    const auto* bytes = static_cast<const unsigned char*>(d);
                    int mode = PropModeReplace;
                    while (ev.property != None) {
                        const size_t chunk = std::min(sz, chunk_limit);
                        XChangeProperty(req->display, req->requestor, ev.property, req->target,
                                        8, mode, bytes, static_cast<int>(chunk));
                        bytes += chunk;
                        sz -= chunk;
                        if (sz == 0) break;
                        mode = PropModeAppend;
                    }
                }
            }
        } else {
            std::ostringstream oss;
            oss << mod_header() << "No current_drag_provide_data / clipboard data available";
            Application_DiagnosticMessage(oss.str().c_str());
            ev.property = None;
        }
        XSendEvent(req->display, req->requestor, False, 0, (P_INSTANCE(XEvent) )&ev);
        XFlush(req->display);

        return true;
    }

    // Function to handle ClientMessage events
    bool CrystalWindow_X11::handle_client_message(P_INSTANCE(XEvent)  event) {

        if (handle_xdnd_enter(event) || handle_xdnd_position(event) || handle_xdnd_leave(event) ||handle_xdnd_drop(event)) return true;
        return false;
    }

    // Function to handle X events related to drag and drop
    bool CrystalWindow_X11::handle_drop_xevents(P_INSTANCE(XEvent)  event) {

        if (handle_client_message(event)) return true;
        if (handle_selection_notify(event)) return true;
        if (handle_property_notify(event)) return true;
        return false;
    }

    void CrystalWindow_X11::DragStart(P_INSTANCE(DragDropData)  data, int32_t x, int32_t y) {
        // Store the DragDropData for later use in SelectionRequest
        if (!drag_provide) { drag_provide = new DragProvide_X11(this); }
        data->m_handle = myHandle;
        data->provide_chosen = DataInterchange::provide_for_drag;

        drag_provide->StartDrag(data, x, y);

    }
}