// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#include "Setup.h"
#include "SetupChecks.h"
#include <commctrl.h>
#include <dwmapi.h>
#include <richedit.h>
#include <shobjidl.h>
#include <wrl/client.h>
#include <algorithm>

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace setup
{
    namespace
    {
        const auto module = reinterpret_cast<HINSTANCE>(&__ImageBase);
        constexpr int Inset = 24, ButtonWidth = 128, ButtonHeight = 36, ButtonGap = 8, FooterGap = 12;
        constexpr int Width = 2 * Inset + 4 * ButtonWidth + 3 * FooterGap;
        constexpr int Footer = ButtonHeight + 2 * 16, Body = 200, ExpandedBody = 320;
        constexpr int IconSize = 56, FolderGlyph = 16, FieldInset = 12;
        constexpr COLORREF Paper = RGB(255, 255, 255), Frame = RGB(243, 243, 243), Line = RGB(222, 222, 222);
        constexpr COLORREF Ink = RGB(26, 26, 26), Muted = RGB(81, 86, 91), Blue = RGB(0, 103, 192);

        int Scale(int size, UINT dpi)
        {
            return MulDiv(size, dpi, 96);
        }

        RECT Bounds(HWND window, int id)
        {
            RECT area{};
            GetWindowRect(GetDlgItem(window, id), &area);
            MapWindowPoints(nullptr, window, reinterpret_cast<POINT*>(&area), 2);
            return area;
        }

        bool FooterButton(int id)
        {
            return id == Back || id == IDOK || id == IDCANCEL || id == CloseApp || id == ChangeFolder || id == License;
        }

        int DefaultAction(const Setup& run)
        {
            return run.mode == Mode::Uninstall && run.page == Page::Existing ? IDCANCEL : IDOK;
        }

        void Box(HDC dc, RECT area, COLORREF fill, COLORREF edge, int radius)
        {
            const auto brush = SelectObject(dc, GetStockObject(DC_BRUSH));
            const auto pen = SelectObject(dc, GetStockObject(DC_PEN));
            SetDCBrushColor(dc, fill);
            SetDCPenColor(dc, edge);
            RoundRect(dc, area.left, area.top, area.right, area.bottom, radius * 2, radius * 2);
            SelectObject(dc, brush);
            SelectObject(dc, pen);
        }

        // Keep native controls for keyboard input and accessibility.
        LRESULT CALLBACK PaintControl(HWND control, UINT msg, WPARAM wp, LPARAM lp, UINT_PTR, DWORD_PTR context)
        {
            auto& run = *reinterpret_cast<Setup*>(context);
            const auto id = GetDlgCtrlID(control);
            if (run.contrast) return DefSubclassProc(control, msg, wp, lp);
            const bool footer = FooterButton(id);
            if (msg == WM_MOUSEMOVE)
            {
                TRACKMOUSEEVENT track{ sizeof(track), TME_LEAVE, control, 0 };
                TrackMouseEvent(&track);
            }
            if (msg == WM_ERASEBKGND) return 1;
            if (msg != WM_PAINT && msg != WM_PRINTCLIENT)
            {
                const auto result = DefSubclassProc(control, msg, wp, lp);
                if ((footer || id == Browse) && (msg == WM_SETFOCUS || msg == WM_KILLFOCUS || msg == WM_UPDATEUISTATE))
                    InvalidateRect(run.window, nullptr, FALSE);
                if (msg == WM_MOUSELEAVE || msg == WM_MOUSEMOVE || msg == WM_SETFOCUS || msg == WM_KILLFOCUS ||
                    msg == WM_UPDATEUISTATE || msg == WM_ENABLE || msg == BM_SETSTATE || msg == BM_SETCHECK || msg == WM_LBUTTONUP ||
                    msg == WM_LBUTTONDOWN || msg == WM_KEYUP || msg == WM_KEYDOWN || msg == PBM_SETPOS)
                    InvalidateRect(control, nullptr, FALSE);
                return result;
            }
            PAINTSTRUCT paint{};
            const auto dc = msg == WM_PAINT ? BeginPaint(control, &paint) : reinterpret_cast<HDC>(wp);
            const int saved = SaveDC(dc);
            RECT area{};
            GetClientRect(control, &area);
            const auto px = [&](int n) { return Scale(n, run.dpi); };
            SetDCBrushColor(dc, footer ? Frame : Paper);
            FillRect(dc, &area, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            if (id == Bar)
            {
                Box(dc, area, Line, Line, px(3));
                area.right = MulDiv(area.right, run.percent, 100);
                if (area.right > 0) Box(dc, area, Blue, Blue, px(3));
            }
            else
            {
                const bool disabled = !IsWindowEnabled(control);
                const bool pressed = (SendMessageW(control, BM_GETSTATE, 0, 0) & BST_PUSHED) != 0;
                POINT mouse{};
                GetCursorPos(&mouse);
                ScreenToClient(control, &mouse);
                const bool hover = PtInRect(&area, mouse) != FALSE;
                const bool primary = id == DefaultAction(run);
                const COLORREF accent = pressed ? RGB(0, 91, 169) : hover ? RGB(25, 117, 197) : Blue;
                const COLORREF surface = pressed ? RGB(237, 237, 237) : hover ? Frame : Paper;
                SelectObject(dc, run.body);
                SetBkMode(dc, TRANSPARENT);
                SetTextColor(dc, disabled ? Muted : primary ? Paper : Ink);
                RECT label = area;
                const bool radio = id == KeepData || id == DeleteData;
                if (radio)
                {
                    const bool checked = IsDlgButtonChecked(run.window, id) == BST_CHECKED;
                    Box(dc, { px(2), px(6), px(22), px(26) }, checked ? accent : surface, checked ? accent : Muted, px(10));
                    if (checked) Box(dc, { px(8), px(12), px(16), px(20) }, Paper, Paper, px(4));
                    label.left = px(32);
                }
                else if (id == Open)
                {
                    const bool checked = IsDlgButtonChecked(run.window, Open) == BST_CHECKED;
                    RECT check{ px(2), px(6), px(22), px(26) };
                    Box(dc, check, checked ? accent : surface, checked ? accent : Muted, px(4));
                    if (checked)
                    {
                        auto pen = CreatePen(PS_SOLID, px(2), Paper);
                        const auto old = SelectObject(dc, pen);
                        POINT points[]{ { px(6), px(16) }, { px(10), px(20) }, { px(18), px(12) } };
                        Polyline(dc, points, ARRAYSIZE(points));
                        SelectObject(dc, old);
                        DeleteObject(pen);
                    }
                    label.left = px(32);
                }
                else
                {
                    Box(dc, area, disabled ? RGB(230, 230, 230) : primary ? accent : surface,
                        primary && !disabled ? accent : RGB(188, 195, 203), px(5));
                }
                wchar_t caption[64]{};
                GetWindowTextW(control, caption, ARRAYSIZE(caption));
                DrawTextW(dc, caption, -1, &label, DT_SINGLELINE | DT_VCENTER | (radio || id == Open ? DT_LEFT : DT_CENTER) |
                          ((SendMessageW(control, WM_QUERYUISTATE, 0, 0) & UISF_HIDEACCEL) ? DT_HIDEPREFIX : 0));
                if ((radio || id == Open) && GetFocus() == control && !(SendMessageW(control, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS))
                {
                    InflateRect(&area, -px(3), -px(3));
                    DrawFocusRect(dc, &area);
                }
            }
            RestoreDC(dc, saved);
            if (msg == WM_PAINT) EndPaint(control, &paint);
            return 0;
        }

        bool CreateControls(Setup& run)
        {
            auto add = [&](int id, const wchar_t* type, const wchar_t* caption, DWORD style)
            {
                const auto child = CreateWindowExW(0, type, caption, WS_CHILD | style, 0, 0, 1, 1, run.window,
                                                   reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)), module, nullptr);
                if (!child) return false;
                return (id != Bar && wcscmp(type, L"Button")) ||
                       SetWindowSubclass(child, PaintControl, 1, reinterpret_cast<DWORD_PTR>(&run));
            };
            if (!add(Title, L"Static", L"", SS_NOPREFIX) || !add(Intro, L"Static", L"", SS_NOPREFIX) ||
                !add(Notices, MSFTEDIT_CLASS, L"", WS_TABSTOP | ES_MULTILINE | ES_READONLY | WS_VSCROLL) ||
                !add(FolderLabel, L"Static", L"Installation &folder", 0) ||
                !add(Path, L"Edit", L"", WS_TABSTOP | ES_AUTOHSCROLL) ||
                !add(Browse, L"Button", L"B&rowse...", WS_TABSTOP) ||
                !add(Destination, L"Edit", L"", WS_TABSTOP | ES_MULTILINE | ES_READONLY) ||
                !add(Open, L"Button", L"&Open TypeThat", WS_TABSTOP | BS_AUTOCHECKBOX) ||
                !add(Hint, L"Static", L"", SS_NOPREFIX) ||
                !add(Bar, PROGRESS_CLASSW, L"Setup progress", PBS_SMOOTH) ||
                !add(ChangeFolder, L"Button", L"Change &folder", WS_TABSTOP) ||
                !add(License, L"Button", L"&License notices", WS_TABSTOP) ||
                !add(Back, L"Button", L"&Back", WS_TABSTOP) ||
                !add(CloseApp, L"Button", L"Close TypeThat", WS_TABSTOP) ||
                !add(KeepData, L"Button", L"&Keep data", WS_GROUP | WS_TABSTOP | BS_AUTORADIOBUTTON) ||
                !add(DeleteData, L"Button", L"&Delete data", BS_AUTORADIOBUTTON) ||
                !add(IDOK, L"Button", L"", WS_GROUP | WS_TABSTOP | BS_DEFPUSHBUTTON) ||
                !add(IDCANCEL, L"Button", L"Cancel", WS_TABSTOP)) return false;

            SendDlgItemMessageW(run.window, Path, EM_SETLIMITTEXT, MAX_PATH, 0);
            const auto resource = FindResourceW(module, MAKEINTRESOURCEW(102), MAKEINTRESOURCEW(10));
            const auto data = resource ? LoadResource(module, resource) : nullptr;
            if (!data) return false;
            std::string notices(static_cast<const char*>(LockResource(data)), SizeofResource(module, resource));
            SETTEXTEX options{ ST_DEFAULT, CP_ACP };
            return SendDlgItemMessageW(run.window, Notices, EM_SETTEXTEX, reinterpret_cast<WPARAM>(&options),
                                       reinterpret_cast<LPARAM>(notices.c_str())) != 0;
        }

        void BrowseFolder(HWND window)
        {
            Microsoft::WRL::ComPtr<IFileOpenDialog> picker;
            HRESULT result = CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&picker));
            if (SUCCEEDED(result)) result = picker->SetOptions(FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_DONTADDTORECENT);
            if (SUCCEEDED(result)) result = picker->SetOkButtonLabel(L"OK");
            if (SUCCEEDED(result)) result = picker->Show(window);
            if (result == HRESULT_FROM_WIN32(ERROR_CANCELLED)) return;
            Microsoft::WRL::ComPtr<IShellItem> selected;
            if (SUCCEEDED(result)) result = picker->GetResult(&selected);
            PWSTR path{};
            if (SUCCEEDED(result)) result = selected->GetDisplayName(SIGDN_FILESYSPATH, &path);
            if (SUCCEEDED(result)) SetDlgItemTextW(window, Path, path);
            else MessageBoxW(window, L"Couldn't open the folder. Enter its path instead.", L"TypeThat Setup", MB_ICONERROR);
            CoTaskMemFree(path);
        }

        void DrawBody(Setup& run, HDC output = nullptr)
        {
            PAINTSTRUCT paint{};
            const auto dc = output ? output : BeginPaint(run.window, &paint);
            const int saved = SaveDC(dc);
            RECT area{};
            GetClientRect(run.window, &area);
            const auto px = [&](int n) { return Scale(n, run.dpi); };
            SetDCBrushColor(dc, run.contrast ? GetSysColor(COLOR_WINDOW) : Paper);
            FillRect(dc, &area, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            area.top = area.bottom - px(Footer);
            SetDCBrushColor(dc, run.contrast ? GetSysColor(COLOR_BTNFACE) : Frame);
            FillRect(dc, &area, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            area.bottom = area.top + 1;
            SetDCBrushColor(dc, run.contrast ? GetSysColor(COLOR_WINDOWTEXT) : Line);
            FillRect(dc, &area, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            // Paint the keyboard cue in the gutter so focus never changes the button face.
            const auto focused = GetFocus();
            if (!run.contrast && focused && GetParent(focused) == run.window)
            {
                const int id = GetDlgCtrlID(focused);
                if ((FooterButton(id) || id == Browse) && !(SendMessageW(focused, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS))
                {
                    auto ring = Bounds(run.window, id);
                    InflateRect(&ring, px(3), px(3));
                    Box(dc, ring, Ink, Ink, px(8));
                    InflateRect(&ring, -px(2), -px(2));
                    const auto surface = id == Browse ? Paper : Frame;
                    Box(dc, ring, surface, surface, px(6));
                }
            }
            if (run.page == Page::Complete)
            {
                const int top = (Bounds(run.window, Title).top + Bounds(run.window, Intro).bottom - px(IconSize)) / 2;
                DrawIconEx(dc, px(Inset), top, run.icon, px(IconSize), px(IconSize), 0, nullptr, DI_NORMAL);
            }
            if (run.page == Page::About || run.page == Page::Folder)
            {
                const int id = run.page == Page::About ? Notices : Path;
                auto border = Bounds(run.window, id);
                InflateRect(&border, px(FieldInset), px(8));
                if (id == Path)
                {
                    const auto browse = Bounds(run.window, Browse);
                    border.top = browse.top;
                    border.bottom = browse.bottom;
                }
                const auto edge = run.contrast ? GetSysColor(COLOR_WINDOWTEXT) :
                    GetFocus() == GetDlgItem(run.window, id) ? Blue : RGB(188, 195, 203);
                Box(dc, border, run.contrast ? GetSysColor(COLOR_WINDOW) : Paper, edge, px(5));
            }
            const auto destination = GetDlgItem(run.window, Destination);
            if (GetWindowLongW(destination, GWL_STYLE) & WS_VISIBLE)
            {
                auto path = Bounds(run.window, Destination);
                if (GetFocus() == destination)
                {
                    auto focus = path;
                    InflateRect(&focus, px(3), px(3));
                    DrawFocusRect(dc, &focus);
                }
                const int lines = static_cast<int>(SendMessageW(destination, EM_GETLINECOUNT, 0, 0));
                path.bottom = path.top + (path.bottom - path.top) / lines;
                path.left = px(Inset);
                path.right = path.left + px(FolderGlyph);
                const auto glyph = CreateFontW(-px(FolderGlyph), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
                    OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe Fluent Icons");
                const auto previous = SelectObject(dc, glyph);
                SetBkMode(dc, TRANSPARENT);
                SetTextColor(dc, run.contrast ? GetSysColor(COLOR_WINDOWTEXT) : Muted);
                DrawTextW(dc, L"\xe8b7", 1, &path, DT_SINGLELINE | DT_VCENTER | DT_CENTER);
                SelectObject(dc, previous);
                DeleteObject(glyph);
            }
            RestoreDC(dc, saved);
            if (!output) EndPaint(run.window, &paint);
        }
    }

    UINT FitDpi(UINT dpi, int availableWidth, int availableHeight)
    {
        if (availableWidth <= 0 || availableHeight <= 0) return dpi;
        // Leave room for notices and wrapped destinations at the same scale as the other pages.
        return (std::min)({ dpi, static_cast<UINT>(availableWidth * 96 / Width),
                           static_cast<UINT>(availableHeight * 96 / (ExpandedBody + Footer)) });
    }

    void Setup::Layout()
    {
        HIGHCONTRASTW high{ sizeof(high) };
        contrast = SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof(high), &high, 0) && (high.dwFlags & HCF_HIGHCONTRASTON);
        const COLORREF caption = contrast ? DWMWA_COLOR_DEFAULT : Frame;
        DwmSetWindowAttribute(window, DWMWA_CAPTION_COLOR, &caption, sizeof(caption));
        MONITORINFO monitor{ sizeof(monitor) };
        GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &monitor);
        const auto& work = monitor.rcWork;
        RECT frame{};
        AdjustWindowRectExForDpi(&frame, GetWindowLongW(window, GWL_STYLE), FALSE,
                                 GetWindowLongW(window, GWL_EXSTYLE), GetDpiForWindow(window));
        const int frameWidth = frame.right - frame.left, frameHeight = frame.bottom - frame.top;
        const int availableWidth = work.right - work.left - frameWidth, availableHeight = work.bottom - work.top - frameHeight;
        dpi = FitDpi(dpi, availableWidth, availableHeight);
        const auto px = [&](int n) { return Scale(n, dpi); };
        auto font = [&](HFONT& handle, int size, int weight)
        {
            if (handle) DeleteObject(handle);
            handle = CreateFontW(-px(size), 0, 0, 0, weight, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                                 CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI Variable Text");
        };
        font(heading, 24, FW_SEMIBOLD);
        font(body, 14, FW_NORMAL);
        font(emphasis, 14, FW_SEMIBOLD);
        for (auto child = GetWindow(window, GW_CHILD); child; child = GetWindow(child, GW_HWNDNEXT))
        {
            const auto id = GetDlgCtrlID(child);
            if (id != Notices)
                SendMessageW(child, WM_SETFONT, reinterpret_cast<WPARAM>(id == Title ? heading : id == FolderLabel ? emphasis : body), FALSE);
        }
        const int left = px(Inset), right = px(Width) - left, inner = right - left;
        const int gap = px(12), buttonWidth = px(ButtonWidth), buttonHeight = px(ButtonHeight);
        const int last = right - buttonWidth;
        const bool complete = page == Page::Complete;
        const int headingLeft = complete ? left + px(IconSize + 16) : left;
        const auto visible = [&](int id) { return (GetWindowLongW(GetDlgItem(window, id), GWL_STYLE) & WS_VISIBLE) != 0; };
        const bool showPath = visible(Destination), showOpen = visible(Open), showChoices = visible(KeepData);
        const int hintLeft = showOpen ? left + px(32) : left;
        const auto dc = GetDC(window);
        const auto previous = SelectObject(dc, body);
        TEXTMETRICW metrics{};
        GetTextMetricsW(dc, &metrics);
        const auto measure = [&](int id, int width)
        {
            wchar_t text[512]{};
            GetDlgItemTextW(window, id, text, ARRAYSIZE(text));
            RECT area{ 0, 0, width, 0 };
            SelectObject(dc, reinterpret_cast<HFONT>(SendDlgItemMessageW(window, id, WM_GETFONT, 0, 0)));
            return DrawTextW(dc, text, -1, &area, DT_CALCRECT | DT_WORDBREAK | DT_NOPREFIX);
        };
        const int titleHeight = measure(Title, right - headingLeft);
        const int introHeight = measure(Intro, right - headingLeft);
        const int hintHeight = visible(Hint) ? measure(Hint, right - hintLeft) : 0;
        SelectObject(dc, previous);
        ReleaseDC(window, dc);

        const auto place = [&](int id, int x, int y, int w, int h)
        {
            SetWindowPos(GetDlgItem(window, id), nullptr, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        };
        const auto button = [&](int id, int x, int y) { place(id, x, y, buttonWidth, buttonHeight); };
        const int pathLeft = left + px(FolderGlyph) + px(8);
        int detailHeight = 0;
        if (showPath)
        {
            // Let the read-only edit wrap at its final width before measuring its lines.
            const auto destination = GetDlgItem(window, Destination);
            SendMessageW(destination, EM_SETMARGINS, EC_LEFTMARGIN | EC_RIGHTMARGIN, 0);
            SetWindowPos(destination, nullptr, 0, 0, right - pathLeft, metrics.tmHeight,
                         SWP_NOMOVE | SWP_NOREDRAW | SWP_NOZORDER | SWP_NOACTIVATE);
            detailHeight = static_cast<int>(SendMessageW(destination, EM_GETLINECOUNT, 0, 0)) * metrics.tmHeight;
        }
        else if (page == Page::Folder) detailHeight = metrics.tmHeight + px(8) + buttonHeight;
        else if (page == Page::About) detailHeight = px(160);
        else if (page == Page::Progress) detailHeight = px(6);
        else if (showOpen || showChoices) detailHeight = px(32);

        const int hintGap = showOpen ? px(4) : gap;
        const int headerHeight = titleHeight + gap + introHeight;
        const int content = headerHeight + (detailHeight ? gap + detailHeight : 0) + (hintHeight ? hintGap + hintHeight : 0);
        const int bodyHeight = (std::max)(px(Body), content + 2 * left);
        RECT old{};
        GetWindowRect(window, &old);
        const int width = px(Width) + frameWidth, height = bodyHeight + px(Footer) + frameHeight;
        // Halve the change, not the absolute center, so odd-sized page transitions round symmetrically.
        const auto x = std::clamp(old.left + (old.right - old.left - width) / 2, work.left, (std::max)(work.left, work.right - width));
        const auto y = std::clamp(old.top + (old.bottom - old.top - height) / 2, work.top, (std::max)(work.top, work.bottom - height));
        SetWindowPos(window, nullptr, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);

        const int top = (bodyHeight - content) / 2;
        const int detailTop = top + headerHeight + gap;
        place(Title, headingLeft, top, right - headingLeft, titleHeight);
        place(Intro, headingLeft, top + titleHeight + gap, right - headingLeft, introHeight);
        if (showPath) place(Destination, pathLeft, detailTop, right - pathLeft, detailHeight);
        if (page == Page::Folder)
        {
            const int row = detailTop + detailHeight - buttonHeight;
            place(FolderLabel, left, detailTop, inner, metrics.tmHeight);
            place(Path, left + px(FieldInset), row + (buttonHeight - metrics.tmHeight) / 2,
                  last - left - px(ButtonGap) - 2 * px(FieldInset), metrics.tmHeight);
            button(Browse, last, row);
        }
        if (page == Page::About) place(Notices, left + px(FieldInset), detailTop + px(8), inner - 2 * px(FieldInset), detailHeight - 2 * px(8));
        if (showOpen) place(Open, left, detailTop, px(320), detailHeight);
        if (showChoices)
        {
            place(KeepData, left, detailTop, buttonWidth, detailHeight);
            place(DeleteData, left + buttonWidth + px(ButtonGap), detailTop, buttonWidth, detailHeight);
        }
        if (page == Page::Progress) place(Bar, left, detailTop, inner, detailHeight);
        if (hintHeight) place(Hint, hintLeft, top + content - hintHeight, right - hintLeft, hintHeight);

        const int footerTop = bodyHeight + (px(Footer) - buttonHeight) / 2;
        // Divide the fitted span so fractional scaling leaves at most one extra pixel in the middle.
        const int step = MulDiv(last - left, 1, 3);
        button(ChangeFolder, left, footerTop);
        button(License, left + step, footerTop);
        button(Back, last - 2 * step, footerTop);
        button(CloseApp, last - 2 * step, footerTop);
        button(IDOK, visible(IDCANCEL) ? last - step : last, footerTop);
        button(IDCANCEL, last, footerTop);
        RedrawWindow(window, nullptr, nullptr, RDW_INVALIDATE | RDW_ALLCHILDREN);
    }

    void Setup::Show(Page next)
    {
        page = next;
        auto show = [&](int id, const wchar_t* text = nullptr)
        {
            if (text) SetDlgItemTextW(window, id, text);
            ShowWindow(GetDlgItem(window, id), SW_SHOWNA);
        };
        for (auto child = GetWindow(window, GW_CHILD); child; child = GetWindow(child, GW_HWNDNEXT)) ShowWindow(child, SW_HIDE);
        int focus = DefaultAction(*this);
        if (page != Page::Complete && page != Page::Error) show(IDCANCEL);
        switch (page)
        {
        case Page::Ready:
            show(Title, L"Ready to install TypeThat");
            show(Intro, L"Setup installs TypeThat in this folder just for you.");
            show(Destination, folder.c_str());
            show(Hint, L"TypeThat stores your saved texts and settings separately.");
            show(ChangeFolder);
            show(License);
            show(IDOK, L"&Install");
            break;
        case Page::About:
            show(Title, L"License notices");
            show(Intro, L"Save text once, then use a shortcut to type it in another app. Choose a speed or press a key for each character.");
            show(Notices);
            show(IDOK, L"&Back");
            focus = Notices;
            break;
        case Page::Folder:
            show(Title, L"Installation folder");
            show(Intro, L"Choose a folder for TypeThat. Setup adds a TypeThat subfolder unless the folder is already named TypeThat.");
            show(FolderLabel);
            show(Path, folder.c_str());
            show(Browse);
            show(Hint, L"Choose a writable local folder. The TypeThat subfolder must be new or empty. Your saved texts and settings stay separate.");
            show(Back);
            show(IDOK, L"&Use folder");
            focus = Path;
            break;
        case Page::Existing:
            if (mode == Mode::Uninstall)
            {
                show(Title, L"Uninstall TypeThat?");
                show(Intro, L"This removes TypeThat from your PC. Save any edits before continuing.");
                show(KeepData);
                show(DeleteData);
                CheckRadioButton(window, KeepData, DeleteData, KeepData);
                show(Hint, L"Delete data permanently removes your saved texts, folders, pins, recent list, settings and logs. Your exported backups stay on this PC.");
                show(IDOK, L"&Uninstall");
            }
            else if (mode == Mode::Repair)
            {
                show(Title, L"Repair TypeThat");
                show(Intro, L"TypeThat is already installed. Repair restores missing or damaged app files without changing your saved texts or settings.");
                show(IDOK, L"&Repair");
            }
            else
            {
                show(Title, mode == Mode::Update ? L"Update TypeThat" : L"Install TypeThat");
                show(Intro, mode == Mode::Update ? L"An older version of TypeThat is installed. The update keeps your saved texts and settings." :
                     L"This version of TypeThat is already installed. You can replace it with this copy and keep your saved texts and settings.");
                show(Destination, folder.c_str());
                show(IDOK, mode == Mode::Update ? L"&Update" : L"&Install");
            }
            break;
        case Page::Running:
            show(Title, L"TypeThat is running");
            show(Intro, L"Save your edits, then choose Close TypeThat to let setup close the app. Or choose Exit from the TypeThat tray menu, then Check again.");
            show(CloseApp);
            show(IDOK, L"Check &again");
            break;
        case Page::Progress:
            show(Title, mode == Mode::Uninstall ? L"Uninstalling TypeThat" : mode == Mode::Update ? L"Updating TypeThat" :
                 mode == Mode::Repair ? L"Repairing TypeThat" : L"Installing TypeThat");
            show(Intro, status);
            show(Bar);
            focus = IDCANCEL;
            break;
        case Page::Complete:
            if (mode == Mode::Uninstall)
            {
                show(Title, L"TypeThat was uninstalled");
                if (dataOutcome == DataOutcome::Incomplete)
                {
                    show(Intro, L"Some data could not be deleted.");
                    show(Hint, L"Check settings.json, updates.json and the Library and Logs folders in %LOCALAPPDATA%\\TypeThat.");
                    NotifyWinEvent(EVENT_SYSTEM_ALERT, GetDlgItem(window, Intro), OBJID_CLIENT, CHILDID_SELF);
                }
                else show(Intro, dataOutcome == DataOutcome::Deleted ?
                          L"Your saved texts, settings and logs were deleted." : L"Your saved texts, settings and logs were kept.");
                show(IDOK, L"&Finish");
                break;
            }
            show(Title, mode == Mode::Update ? L"TypeThat is updated" : L"TypeThat is installed");
            show(Intro, L"You can open TypeThat from the Start menu.");
            CheckDlgButton(window, Open, BST_UNCHECKED);
            show(Open);
            show(Hint, L"Open the app once when setup finishes. This doesn't change whether TypeThat starts when you sign in.");
            show(IDOK, L"&Finish");
            focus = Open;
            break;
        case Page::Error:
            show(Title, mode == Mode::Uninstall ? L"Setup couldn't confirm removal" :
                 !undone ? L"Setup couldn't confirm installation" : mode == Mode::Update ? L"TypeThat wasn't updated" :
                 mode == Mode::Replace ? L"TypeThat wasn't replaced" :
                 mode == Mode::Repair ? L"TypeThat wasn't repaired" : L"TypeThat wasn't installed");
            show(Intro, !undone ? L"Check Installed apps before trying again." :
                 mode == Mode::Update ? L"The version you had is still installed." :
                 mode == Mode::Fresh ? L"Setup left no app files on this PC." : L"The copy you had is still installed.");
            show(IDOK, L"Close");
            break;
        }
        Layout();
        // Hidden controls still respond to their Alt keys unless they're disabled. Leave Cancel alone, because Esc needs it
        // on pages that hide it, and Hint, which can appear later.
        for (auto child = GetWindow(window, GW_CHILD); child; child = GetWindow(child, GW_HWNDNEXT))
        {
            const int id = GetDlgCtrlID(child);
            if (id != IDCANCEL && id != Hint) EnableWindow(child, (GetWindowLongW(child, GWL_STYLE) & WS_VISIBLE) != 0);
        }
        if (mode == Mode::Uninstall)
            SendMessageW(window, DM_SETDEFID, DefaultAction(*this), 0);
        SendMessageW(window, WM_NEXTDLGCTL, reinterpret_cast<WPARAM>(GetDlgItem(window, focus)), TRUE);
        NotifyWinEvent(EVENT_SYSTEM_DIALOGSTART, window, OBJID_WINDOW, CHILDID_SELF);
    }

    void Setup::RefreshProgress()
    {
        if (page != Page::Progress) return;
        SetDlgItemTextW(window, Intro, cancel ? (mode == Mode::Uninstall ? L"Canceling uninstall..." : L"Canceling setup...") : status.load());
        SendDlgItemMessageW(window, Bar, PBM_SETPOS, percent, 0);
        EnableWindow(GetDlgItem(window, IDCANCEL), !cancel && canCancel);
    }

    void Setup::Command(int id)
    {
        if (id == IDCANCEL)
        {
            if (page == Page::Progress)
            {
                if (canCancel)
                {
                    cancel = true;
                    deleteData = false;
                }
                RefreshProgress();
                return;
            }
            cancel = page != Page::Complete && page != Page::Error;
            deleteData = false;
            EndDialog(window, IDCANCEL);
            return;
        }
        if (id == Browse && page == Page::Folder) { BrowseFolder(window); return; }
        if (page == Page::Ready && (id == ChangeFolder || id == License))
        {
            Show(id == ChangeFolder ? Page::Folder : Page::About);
            return;
        }
        if (id == Back && page == Page::Folder) { Show(Page::Ready); return; }
        if (id != IDOK && !(id == CloseApp && page == Page::Running)) return;
        if (mode == Mode::Fresh && (page == Page::Folder || page == Page::Ready || page == Page::Running))
        {
            std::wstring chosen = folder;
            if (page == Page::Folder)
            {
                wchar_t input[MAX_PATH + 1]{};
                GetDlgItemTextW(window, Path, input, ARRAYSIZE(input));
                chosen = input;
            }
            if (chosen.size() >= MAX_PATH || !AppFolder(chosen) || !WritableDestination(chosen, longest))
            {
                if (page != Page::Folder) Show(Page::Folder);
                SetDlgItemTextW(window, Hint, L"Choose a shorter, writable folder on a local drive, outside the TypeThat data folder. Don't use a link or a TypeThat folder that already contains files.");
                Layout();
                SetFocus(GetDlgItem(window, Path));
                NotifyWinEvent(EVENT_SYSTEM_ALERT, GetDlgItem(window, Hint), OBJID_CLIENT, CHILDID_SELF);
                return;
            }
            folder = chosen;
        }
        switch (page)
        {
        case Page::About:
        case Page::Folder: Show(Page::Ready); break;
        case Page::Existing:
            if (mode == Mode::Uninstall)
                deleteData = IsDlgButtonChecked(window, DeleteData) == BST_CHECKED &&
                             IsDlgButtonChecked(window, KeepData) == BST_UNCHECKED;
            [[fallthrough]];
        case Page::Ready:
        case Page::Running:
            if (!InstalledCopiesClosed((folder + L"TypeThat.exe").c_str(), id == CloseApp))
            {
                if (page != Page::Running) Show(Page::Running);
                else
                {
                    SetDlgItemTextW(window, Hint, L"TypeThat is still open. Save any unsaved changes in TypeThat, then try again.");
                    ShowWindow(GetDlgItem(window, Hint), SW_SHOWNA);
                    Layout();
                    NotifyWinEvent(EVENT_SYSTEM_ALERT, GetDlgItem(window, Hint), OBJID_CLIENT, CHILDID_SELF);
                }
                return;
            }
            Show(Page::Progress);
            if (!SetEvent(ready)) EndDialog(window, -1);
            break;
        case Page::Complete:
            launch = mode != Mode::Uninstall && IsDlgButtonChecked(window, Open) == BST_CHECKED;
            EndDialog(window, IDOK);
            break;
        case Page::Error: EndDialog(window, IDOK); break;
        case Page::Progress: break;
        }
    }

    INT_PTR CALLBACK Dialog(HWND window, UINT message, WPARAM wp, LPARAM lp)
    {
        auto run = reinterpret_cast<Setup*>(GetWindowLongPtrW(window, DWLP_USER));
        if (message == WM_INITDIALOG)
        {
            run = reinterpret_cast<Setup*>(lp);
            run->window = window;
            SetWindowLongPtrW(window, DWLP_USER, lp);
            SetDialogDpiChangeBehavior(window, DDC_DISABLE_ALL, DDC_DISABLE_ALL);
            run->dpi = GetDpiForWindow(window);
            run->icon = static_cast<HICON>(LoadImageW(module, MAKEINTRESOURCEW(101), IMAGE_ICON, 256, 256, LR_DEFAULTCOLOR));
            run->smallIcon = static_cast<HICON>(LoadImageW(module, MAKEINTRESOURCEW(101), IMAGE_ICON, 16, 16, LR_DEFAULTCOLOR));
            SendMessageW(window, WM_SETICON, ICON_SMALL, reinterpret_cast<LPARAM>(run->smallIcon));
            SendMessageW(window, WM_SETICON, ICON_BIG, reinterpret_cast<LPARAM>(run->icon));
            if (!run->icon || !CreateControls(*run)) { EndDialog(window, -1); return TRUE; }
            SendMessageW(window, DM_SETDEFID, IDOK, 0);
            if (run->mode != Mode::Fresh) run->Show(Page::Existing);
            else run->Show(AppFolder(run->folder) ? Page::Ready : Page::Folder);
            return FALSE;
        }
        if (!run) return FALSE;
        switch (message)
        {
        case WM_COMMAND:
            if (HIWORD(wp) == BN_CLICKED) run->Command(LOWORD(wp));
            if (HIWORD(wp) == EN_SETFOCUS || HIWORD(wp) == EN_KILLFOCUS) InvalidateRect(window, nullptr, FALSE);
            return TRUE;
        case WM_CLOSE: run->Command(IDCANCEL); return TRUE;
        case Refresh: run->RefreshProgress(); return TRUE;
        case EndSetup:
            if (!wp) run->deleteData = false;
            if (run->cancel || (wp && run->mode == Mode::Repair)) EndDialog(window, 0);
            else run->Show(wp ? Page::Complete : Page::Error);
            return TRUE;
        case WM_ERASEBKGND: return TRUE;
        case WM_PAINT: DrawBody(*run); return TRUE;
        case WM_PRINTCLIENT: DrawBody(*run, reinterpret_cast<HDC>(wp)); return TRUE;
        case WM_CTLCOLORSTATIC:
        case WM_CTLCOLOREDIT:
        {
            const auto dc = reinterpret_cast<HDC>(wp);
            const auto id = GetDlgCtrlID(reinterpret_cast<HWND>(lp));
            const auto paper = run->contrast ? GetSysColor(COLOR_WINDOW) : Paper;
            SetTextColor(dc, run->contrast ? GetSysColor(COLOR_WINDOWTEXT) :
                id == Hint || (id == Intro && run->page == Page::Complete) ? Muted : Ink);
            SetBkColor(dc, paper);
            SetDCBrushColor(dc, paper);
            return reinterpret_cast<INT_PTR>(GetStockObject(DC_BRUSH));
        }
        case WM_DPICHANGED:
        {
            const auto rect = reinterpret_cast<RECT*>(lp);
            SetWindowPos(window, nullptr, rect->left, rect->top, rect->right - rect->left, rect->bottom - rect->top, SWP_NOZORDER | SWP_NOACTIVATE);
            run->dpi = HIWORD(wp);
            run->Layout();
            return TRUE;
        }
        case WM_SETTINGCHANGE: run->dpi = GetDpiForWindow(window); run->Layout(); return TRUE;
        case WM_DESTROY:
            DeleteObject(run->heading);
            DeleteObject(run->body);
            DeleteObject(run->emphasis);
            DestroyIcon(run->icon);
            DestroyIcon(run->smallIcon);
            return TRUE;
        }
        return FALSE;
    }

    DWORD WINAPI RunWizard(void* context)
    {
        SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        const auto apartment = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        const auto richEdit = LoadLibraryExW(L"Msftedit.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        INITCOMMONCONTROLSEX controls{ sizeof(controls), ICC_PROGRESS_CLASS };
        if (SUCCEEDED(apartment) && richEdit && InitCommonControlsEx(&controls))
            DialogBoxParamW(module, MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(context));
        if (richEdit) FreeLibrary(richEdit);
        if (SUCCEEDED(apartment)) CoUninitialize();
        return 0;
    }
}
