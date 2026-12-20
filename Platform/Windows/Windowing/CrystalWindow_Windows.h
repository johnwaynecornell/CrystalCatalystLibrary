// MIT License
// Copyright (c) 2024 John W. Cornell
// See LICENSE file in the project root for full license information.
#ifndef CRYSTALCATALYST_WINDOWS_CRYSTALWINDOW_H
#define CRYSTALCATALYST_WINDOWS_CRYSTALWINDOW_H

#include "CrystalCatalystLibrary/CrystalCatalystLibrary.h"
#include "../Platform.h"

using namespace JWCEssentials;

namespace NewAge {

class CrystalWindow_Windows : public CrystalWindow, public IDropTarget , public IDropSource
{
private:
    LONG m_cRef;

public:
    CrystalWindow_Windows();
    ~CrystalWindow_Windows() override;
    HWND hwnd;
    HINSTANCE hInstance;
    HGLRC gl_context;

    P_INSTANCE(DragDropData) current_drag_data = nullptr;

    HICON current_hIcon = nullptr;
    HCURSOR current_hCursor = nullptr;
    HDC paint_hdc = nullptr;
    bool owns_cursor = false;
    bool mouse_tracked = false;

    void PresentImage(utf8_string_struct pixformat, P_ELEMENTS(void)  pixdata, size_t pixdata_length, int32_t width, int32_t height) override;
    void QueueRedraw() override;

    void MouseCapture() override;
    void MouseRelease() override;
    bool GLInitAdvanced(const GLOptions& options) override;
    void GLGetVersion(int32_t& major, int32_t& minor) override;
    void GLMakeCurrent() override;
    void GLPresent() override;
    void* GLGetProcAddress(const char* name) override;
    void Show(bool restore) override;

    void Close() override;
    void PostClose() override;

    void SetSize(int32_t width, int32_t height) override;
    void GetSize(int32_t& width, int32_t& height) override;
    void SetLocation(int32_t x, int32_t y) override;
    void GetLocation(int32_t& x, int32_t& y) override;

    void SetCursor(utf8_string_struct pixformat, P_ELEMENTS(void) pixdata, size_t pixdata_length, int32_t width, int32_t height, int32_t hot_x, int32_t hot_y) override;
    void SetStandardCursor(CrystalCursor cursor_enum) override;
    void SetIcon(utf8_string_struct pixformat, P_ELEMENTS(void) pixdata, size_t pixdata_length, int32_t width, int32_t height) override;
    void SetTitle(utf8_string_struct title) override;
    void GetTitle(P_OUT(utf8_string_struct) title) override;

    void RegisterDragTarget() override;
    void DragStart(P_INSTANCE(DragDropData) data, int32_t x, int32_t y) override;

    void Activate() override;

    /* INTERNAL */
    HRESULT __stdcall QueryInterface(REFIID iid, P_ELEMENTS(void) * ppvObject) override;
    ULONG __stdcall AddRef() override;
    ULONG __stdcall Release() override;

    /* IDropTarget */
    HRESULT __stdcall DragEnter(IDataObject* pDataObject, DWORD grfKeyState, POINTL pt, DWORD* pdwEffect) override;
    HRESULT __stdcall DragOver(DWORD grfKeyState, POINTL pt, DWORD* pdwEffect) override;
    HRESULT __stdcall DragLeave() override;
    HRESULT __stdcall Drop(IDataObject* pDataObject, DWORD grfKeyState, POINTL pt, DWORD* pdwEffect) override;

    /* IDropSource */
    HRESULT __stdcall QueryContinueDrag(BOOL fEscapePressed, DWORD grfKeyState) override;
    HRESULT __stdcall GiveFeedback(DWORD dwEffect) override;
};
}
#endif //CRYSTALCATALYST_WINDOWS_CRYSTALWINDOW_H
