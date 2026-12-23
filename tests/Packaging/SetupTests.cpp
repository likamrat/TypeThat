// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

// From the repository root: pwsh -NoProfile -File .\packaging\Build-Installer.ps1 -TestSetup
#include "../../packaging/Setup.h"
#include "../../packaging/SetupChecks.h"
#include <cassert>
#include <commctrl.h>
#include <cstdio>
#include <cstdlib>
#include <memory>
#include <vector>

namespace
{
    RECT Bounds(HWND window, int id)
    {
        RECT area{};
        assert(GetWindowRect(GetDlgItem(window, id), &area));
        MapWindowPoints(nullptr, window, reinterpret_cast<POINT*>(&area), 2);
        return area;
    }

    void CheckLayout(HWND window)
    {
        RECT client{}, bounds{};
        GetClientRect(window, &client);
        GetWindowRect(window, &bounds);
        const auto cancel = Bounds(window, IDCANCEL);
        const auto& run = *reinterpret_cast<setup::Setup*>(GetWindowLongPtrW(window, DWLP_USER));
        const auto px = [&](int n) { return MulDiv(n, run.dpi, 96); };
        MONITORINFO monitor{ sizeof(monitor) };
        assert(GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &monitor));
        const auto& work = monitor.rcWork;
        assert(bounds.left >= work.left && bounds.top >= work.top && bounds.right <= work.right && bounds.bottom <= work.bottom);
        std::vector<RECT> controls;
        RECT previousAction{};
        for (auto child = GetWindow(window, GW_CHILD); child; child = GetWindow(child, GW_HWNDNEXT))
        {
            if (!(GetWindowLongW(child, GWL_STYLE) & WS_VISIBLE)) continue;
            const int id = GetDlgCtrlID(child);
            RECT area = Bounds(window, id);
            wchar_t name[32]{}, text[512]{};
            GetClassNameW(child, name, ARRAYSIZE(name));
            const bool button = !_wcsicmp(name, L"Button");
            const bool choice = id == setup::Open || id == setup::KeepData || id == setup::DeleteData;
            auto outer = area;
            if (button && !choice) InflateRect(&outer, px(3), px(3));
            assert(outer.left >= 0 && outer.top >= 0 && outer.right <= client.right && outer.bottom <= client.bottom);
            for (auto other : controls)
            {
                RECT overlap{};
                assert(!IntersectRect(&overlap, &outer, &other));
            }
            controls.push_back(outer);
            if (!button && _wcsicmp(name, L"Static")) continue;
            if (button && !choice)
            {
                assert(area.right - area.left == cancel.right - cancel.left && area.bottom - area.top == cancel.bottom - cancel.top);
                if (id == setup::Browse) assert(area.right == cancel.right);
                else
                {
                    assert(area.top == cancel.top);
                    if (previousAction.right)
                        assert(std::abs(area.left - previousAction.right - px(12)) <= 1);
                    previousAction = area;
                }
                InflateRect(&area, -px(8), -px(4));
            }
            if (choice) area.left += px(32);
            GetWindowTextW(child, text, ARRAYSIZE(text));
            auto dc = GetDC(child);
            auto previous = SelectObject(dc, reinterpret_cast<HFONT>(SendMessageW(child, WM_GETFONT, 0, 0)));
            RECT size = area;
            DrawTextW(dc, text, -1, &size, DT_CALCRECT | (button ? DT_SINGLELINE : DT_WORDBREAK));
            SelectObject(dc, previous);
            ReleaseDC(child, dc);
            assert(size.right <= area.right && size.bottom <= area.bottom);
        }
        assert(!controls.empty());
    }

    void CheckActionPaint(const setup::Setup& run, int id, int defaultId)
    {
        if (run.contrast) return; // Windows paints the native buttons in contrast themes.
        const auto button = GetDlgItem(run.window, id);
        const auto area = Bounds(run.window, id);
        const int margin = MulDiv(6, run.dpi, 96);
        const int middle = (area.right - area.left) / 2;
        const auto source = GetDC(button);
        const auto dc = CreateCompatibleDC(source);
        const auto bitmap = CreateCompatibleBitmap(source, area.right - area.left, area.bottom - area.top + margin);
        assert(dc && bitmap);
        const auto previous = SelectObject(dc, bitmap);
        SetViewportOrgEx(dc, -area.left, margin - area.top, nullptr);
        SendMessageW(run.window, WM_PRINTCLIENT, reinterpret_cast<WPARAM>(dc), PRF_CLIENT);
        SetViewportOrgEx(dc, 0, margin, nullptr);
        SendMessageW(button, WM_PRINTCLIENT, reinterpret_cast<WPARAM>(dc), PRF_CLIENT);
        // Check the gutter, the gap behind the ring and the uninterrupted top padding.
        const auto surface = GetPixel(dc, middle, -margin);
        const auto cue = GetPixel(dc, middle, -MulDiv(2, run.dpi, 96));
        assert(surface != CLR_INVALID && GetRValue(surface) > 200 && GetPixel(dc, middle, -1) == surface);
        assert(GetFocus() == button ? GetRValue(cue) < 64 : cue == surface);
        const auto fill = GetPixel(dc, middle, margin);
        assert(fill != CLR_INVALID && (GetBValue(fill) > GetRValue(fill)) == (id == defaultId));
        for (int y = 1; y < margin; ++y)
            assert(GetPixel(dc, middle, y) == fill && GetPixel(dc, middle + 1, y) == fill);
        SelectObject(dc, previous);
        DeleteObject(bitmap);
        DeleteDC(dc);
        ReleaseDC(button, source);
    }

    void CheckDestination(const setup::Setup& run, bool wrapped)
    {
        using namespace setup;
        const auto window = run.window;
        const auto destination = GetDlgItem(window, Destination);
        const auto style = GetWindowLongW(destination, GWL_STYLE);
        assert((style & WS_VISIBLE) && (style & ES_READONLY) && (style & ES_MULTILINE) && (style & WS_TABSTOP));
        assert(!(style & (WS_HSCROLL | WS_VSCROLL | WS_BORDER | ES_AUTOHSCROLL)));
        wchar_t text[MAX_PATH]{};
        GetWindowTextW(destination, text, ARRAYSIZE(text));
        assert(run.folder == text && SendMessageW(destination, EM_GETFIRSTVISIBLELINE, 0, 0) == 0);
        const auto area = Bounds(window, Destination);
        const auto intro = Bounds(window, Intro);
        assert(area.top > intro.bottom && area.top - intro.bottom <= MulDiv(16, run.dpi, 96));
        const auto lines = SendMessageW(destination, EM_GETLINECOUNT, 0, 0);
        if (wrapped) assert(lines > 1);
        else assert(lines == 1 && area.bottom - area.top <= MulDiv(24, run.dpi, 96));
        const auto dc = GetDC(destination);
        const auto previous = SelectObject(dc, reinterpret_cast<HFONT>(SendMessageW(destination, WM_GETFONT, 0, 0)));
        for (int line = 0; line < lines; ++line)
        {
            const auto first = SendMessageW(destination, EM_LINEINDEX, line, 0);
            assert(first >= 0 && static_cast<size_t>(first) < run.folder.size());
            const int length = static_cast<int>(SendMessageW(destination, EM_LINELENGTH, first, 0));
            SIZE size{};
            assert(GetTextExtentPoint32W(dc, text + first, length, &size));
            const auto position = SendMessageW(destination, EM_POSFROMCHAR, first, 0);
            assert(position != -1 && LOWORD(position) + size.cx <= area.right - area.left);
            assert(HIWORD(position) + size.cy <= area.bottom - area.top);
        }
        SendMessageW(window, WM_CTLCOLORSTATIC, reinterpret_cast<WPARAM>(dc), reinterpret_cast<LPARAM>(GetDlgItem(window, Intro)));
        const auto paper = GetBkColor(dc);
        SendMessageW(window, WM_CTLCOLORSTATIC, reinterpret_cast<WPARAM>(dc), reinterpret_cast<LPARAM>(destination));
        assert(GetBkColor(dc) == paper && GetDCBrushColor(dc) == paper);
        SelectObject(dc, previous);
        ReleaseDC(destination, dc);
        SendMessageW(destination, EM_SETSEL, 0, -1);
        assert(HIWORD(SendMessageW(destination, EM_GETSEL, 0, 0)) == run.folder.size());
    }

    void CheckPages(setup::Setup& run)
    {
        using namespace setup;
        const auto window = run.window;
        const std::wstring shortPath = L"C:\\Users\\Sample\\AppData\\Local\\Programs\\TypeThat\\";
        const std::wstring longPath = L"C:\\" + std::wstring(246, L'W') + L"\\TypeThat\\";
        MONITORINFO monitor{ sizeof(monitor) };
        assert(GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &monitor));
        RECT frame{};
        assert(AdjustWindowRectExForDpi(&frame, GetWindowLongW(window, GWL_STYLE), FALSE,
                                       GetWindowLongW(window, GWL_EXSTYLE), GetDpiForWindow(window)));
        const auto work = monitor.rcWork;
        for (UINT dpi : { 96u, 120u, 144u, 192u })
        {
            RECT suggested{};
            GetWindowRect(window, &suggested);
            SendMessageW(window, WM_DPICHANGED, MAKELONG(dpi, dpi), reinterpret_cast<LPARAM>(&suggested));
            const auto fitted = FitDpi(dpi, work.right - work.left - (frame.right - frame.left),
                                       work.bottom - work.top - (frame.bottom - frame.top));
            const auto px = [&](int n) { return MulDiv(n, run.dpi, 96); };
            const auto cancel = Bounds(window, IDCANCEL);
            std::printf("Wizard: %u DPI requested, %u DPI fitted, %ld x %ld buttons\n",
                        dpi, run.dpi, cancel.right - cancel.left, cancel.bottom - cancel.top);
            auto check = [&](HWND dialog)
            {
                CheckLayout(dialog);
                const auto action = Bounds(dialog, IDCANCEL);
                assert(action.left == cancel.left && action.right == cancel.right && action.bottom - action.top == cancel.bottom - cancel.top);
            };
            for (auto mode : { Mode::Replace, Mode::Update })
            {
                Setup existing;
                existing.mode = mode;
                existing.folder = shortPath;
                const auto other = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr,
                                                      Dialog, reinterpret_cast<LPARAM>(&existing));
                assert(other && !IsWindowVisible(other) && existing.page == Page::Existing);
                SendMessageW(other, WM_DPICHANGED, MAKELONG(dpi, dpi), reinterpret_cast<LPARAM>(&suggested));
                assert(existing.dpi == fitted);
                check(other);
                CheckDestination(existing, false);
                existing.folder = longPath;
                existing.Show(Page::Existing);
                check(other);
                CheckDestination(existing, true);
                DestroyWindow(other);
            }
            run.mode = Mode::Fresh;
            run.folder = longPath;
            run.Show(Page::Ready);
            check(window);
            CheckDestination(run, true);
            run.folder = shortPath;
            run.Show(Page::Ready);
            check(window);
            assert(run.dpi == fitted && GetFocus() == GetDlgItem(window, IDOK));
            SendMessageW(window, WM_CHANGEUISTATE, MAKEWPARAM(UIS_CLEAR, UISF_HIDEFOCUS), 0);
            CheckActionPaint(run, IDOK, IDOK);
            CheckDestination(run, false);
            assert(cancel.right - cancel.left == px(128) && cancel.bottom - cancel.top == px(36));
            const auto change = Bounds(window, ChangeFolder), license = Bounds(window, License), install = Bounds(window, IDOK);
            const auto gap = license.left - change.right;
            assert(gap == cancel.left - install.right && std::abs(install.left - license.right - gap) <= 1);
            assert(change.left == Bounds(window, Intro).left && cancel.right == Bounds(window, Intro).right);
            auto tab = GetDlgItem(window, Destination);
            const int actions[]{ ChangeFolder, License, IDOK, IDCANCEL };
            for (int id : actions)
            {
                tab = GetNextDlgTabItem(window, tab, FALSE);
                assert(tab == GetDlgItem(window, id));
            }
            const auto ready = Bounds(window, IDCANCEL);
            for (auto page : { Page::Folder, Page::About })
            {
                run.Show(page);
                check(window);
                if (page == Page::Folder)
                {
                    const auto path = GetDlgItem(window, Path);
                    assert(GetFocus() == path && !(GetWindowLongW(path, GWL_STYLE) & ES_READONLY));
                    assert(GetNextDlgTabItem(window, path, FALSE) == GetDlgItem(window, Browse));
                    const auto field = Bounds(window, Path), browse = Bounds(window, Browse);
                    assert(std::abs(field.top + field.bottom - browse.top - browse.bottom) <= 1);
                    SendMessageW(window, WM_NEXTDLGCTL, reinterpret_cast<WPARAM>(GetDlgItem(window, Browse)), TRUE);
                    assert(GetFocus() == GetDlgItem(window, Browse));
                    CheckActionPaint(run, Browse, IDOK);
                    SetWindowTextW(path, L"relative");
                    SendMessageW(window, WM_COMMAND, IDOK, 0);
                    assert(run.page == Page::Folder && GetFocus() == path);
                    check(window);
                }
                run.Show(Page::Ready);
                RECT before{}, after{};
                GetWindowRect(window, &before);
                run.Show(page);
                run.Show(Page::Ready);
                GetWindowRect(window, &after);
                assert(EqualRect(&before, &after));
            }
            for (auto page : { Page::Running, Page::Progress, Page::Complete, Page::Error })
            {
                run.Show(page);
                check(window);
                assert(Bounds(window, IDCANCEL).top == ready.top);
            }
            run.notInstalled = true;
            run.Show(Page::Error);
            check(window);
            assert(Bounds(window, IDCANCEL).top == ready.top);
            run.notInstalled = false;
            run.mode = Mode::Repair;
            run.Show(Page::Existing);
            check(window);
            run.mode = Mode::Uninstall;
            run.Show(Page::Existing);
            check(window);
            assert(GetFocus() == GetDlgItem(window, IDCANCEL));
            CheckActionPaint(run, IDCANCEL, IDCANCEL);
            CheckActionPaint(run, IDOK, IDCANCEL);
            SendMessageW(window, WM_NEXTDLGCTL, reinterpret_cast<WPARAM>(GetDlgItem(window, IDOK)), TRUE);
            assert(GetFocus() == GetDlgItem(window, IDOK));
            CheckActionPaint(run, IDCANCEL, IDCANCEL);
            CheckActionPaint(run, IDOK, IDCANCEL);
            const auto keep = Bounds(window, KeepData), erase = Bounds(window, DeleteData);
            assert(keep.left == Bounds(window, Intro).left && keep.top == erase.top && erase.left > keep.right);
            assert(keep.top > Bounds(window, Intro).bottom && keep.top - Bounds(window, Intro).bottom <= px(16));
            assert(Bounds(window, Hint).top > erase.bottom && Bounds(window, Hint).bottom < Bounds(window, IDOK).top);
            run.Show(Page::Complete);
            check(window);
            assert(GetFocus() == GetDlgItem(window, IDOK) && !run.deleteData);
        }

        const auto compact = FitDpi(192, 980, 600);
        RECT suggested{};
        GetWindowRect(window, &suggested);
        SendMessageW(window, WM_DPICHANGED, MAKELONG(compact, compact), reinterpret_cast<LPARAM>(&suggested));
        run.mode = Mode::Fresh;
        run.folder = longPath;
        for (auto page : { Page::Ready, Page::About, Page::Folder })
        {
            run.Show(page);
            CheckLayout(window);
            if (page == Page::Ready)
            {
                CheckActionPaint(run, IDOK, IDOK);
                CheckDestination(run, true);
            }
            RECT client{};
            GetClientRect(window, &client);
            assert(client.right <= 980 && client.bottom <= 600);
        }
    }

    int pressed;

    // Records what a key would do without letting the wizard act on it.
    LRESULT CALLBACK RecordCommand(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
    {
        if (message != WM_COMMAND || HIWORD(wParam) != BN_CLICKED) return DefSubclassProc(window, message, wParam, lParam);
        pressed = LOWORD(wParam);
        return TRUE;
    }

    void PressAlt(HWND window, wchar_t key)
    {
        MSG press{ GetFocus(), WM_SYSCHAR, static_cast<WPARAM>(key), 1 << 29 };
        IsDialogMessageW(window, &press);
    }

    void CheckKeys(const std::wstring& folder)
    {
        using namespace setup;
        struct Key { wchar_t letter; int control; };
        struct View { Mode mode; Page page; std::vector<Key> keys; };
        // The underlined letters on each page. Every other letter must do nothing.
        const View views[]{
            { Mode::Fresh, Page::Ready, { { L'f', ChangeFolder }, { L'l', License }, { L'i', IDOK } } },
            { Mode::Fresh, Page::About, { { L'b', IDOK } } },
            { Mode::Fresh, Page::Folder, { { L'f', Path }, { L'r', Browse }, { L'b', Back }, { L'u', IDOK } } },
            { Mode::Replace, Page::Existing, { { L'i', IDOK } } },
            { Mode::Update, Page::Existing, { { L'u', IDOK } } },
            { Mode::Repair, Page::Existing, { { L'r', IDOK } } },
            { Mode::Uninstall, Page::Existing, { { L'k', KeepData }, { L'd', DeleteData }, { L'u', IDOK } } },
            { Mode::Fresh, Page::Running, { { L'a', IDOK } } },
            { Mode::Fresh, Page::Progress, {} },
            { Mode::Fresh, Page::Complete, { { L'o', Open }, { L'f', IDOK } } },
            { Mode::Uninstall, Page::Complete, { { L'f', IDOK } } },
            { Mode::Fresh, Page::Error, {} },
        };
        Setup run;
        run.folder = folder;
        auto window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&run));
        assert(window && SetWindowSubclass(window, RecordCommand, 1, 0));
        // The second round proves that a page's buttons work again after another page hid them.
        for (int round = 0; round < 2; ++round)
        {
            for (const auto& view : views)
            {
                run.mode = view.mode;
                for (wchar_t letter = L'a'; letter <= L'z'; ++letter)
                {
                    run.Show(view.page);
                    const auto focus = GetFocus();
                    int expected = 0;
                    for (const auto& key : view.keys) if (key.letter == letter) expected = key.control;
                    pressed = 0;
                    PressAlt(window, letter);
                    const int reached = pressed ? pressed : GetFocus() == focus ? 0 : GetDlgCtrlID(GetFocus());
                    const bool alreadyThere = expected && !pressed && focus == GetDlgItem(window, expected);
                    if (reached != expected && !alreadyThere)
                    {
                        std::fprintf(stderr, "Alt+%lc on page %d in mode %d reached control %d instead of %d\n", letter,
                                     static_cast<int>(view.page), static_cast<int>(view.mode), reached, expected);
                        assert(false);
                    }
                }
                // The hint can appear after its page opens, so it must never look disabled.
                run.Show(view.page);
                assert(IsWindowEnabled(GetDlgItem(window, Hint)));
                // Cancel is hidden on the last pages, but Esc must still close them. The notices box handles Esc itself.
                if (view.page == Page::About) continue;
                pressed = 0;
                MSG escape{ GetFocus(), WM_KEYDOWN, VK_ESCAPE };
                assert(IsDialogMessageW(window, &escape) && pressed == IDCANCEL);
            }
        }
        DestroyWindow(window);

        Setup repair;
        repair.mode = Mode::Repair;
        repair.folder = folder;
        repair.ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        assert(repair.ready);
        window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&repair));
        assert(window && repair.page == Page::Existing);
        PressAlt(window, L'r');
        assert(repair.page == Page::Progress && WaitForSingleObject(repair.ready, 0) == WAIT_OBJECT_0);
        DestroyWindow(window);
        CloseHandle(repair.ready);
    }

    void CheckUninstall(const std::wstring& folder)
    {
        using namespace setup;
        for (DWORD level : { INSTALLUILEVEL_BASIC, INSTALLUILEVEL_FULL })
        {
            assert(ChooseWizard(level, L"ALL", false, false) == Wizard::Uninstall);
            assert(ChooseWizard(level, L"Application", false, false) == Wizard::Uninstall);
            assert(ChooseWizard(level, L"ALL", true, false) == Wizard::Internal);
            assert(ChooseWizard(level, L"ALL", false, true) == Wizard::Internal);
        }
        assert(ChooseWizard(INSTALLUILEVEL_BASIC, L"", false, false) == Wizard::Internal);
        assert(ChooseWizard(INSTALLUILEVEL_FULL, L"", false, false) == Wizard::Install);
        assert(ChooseWizard(INSTALLUILEVEL_FULL, L"", true, false) == Wizard::Internal);
        assert(ChooseWizard(INSTALLUILEVEL_NONE, L"ALL", false, false) == Wizard::Internal);
        assert(ChooseWizard(INSTALLUILEVEL_REDUCED, L"ALL", false, false) == Wizard::Internal);
        assert(ChooseWizard(INSTALLUILEVEL_BASIC | INSTALLUILEVEL_PROGRESSONLY, L"ALL", false, false) == Wizard::Internal);
        assert(ChooseWizard(INSTALLUILEVEL_BASIC | INSTALLUILEVEL_HIDECANCEL, L"ALL", false, false) == Wizard::Internal);

        Setup run;
        run.mode = Mode::Uninstall;
        run.product = L"{current}";
        run.folder = folder;
        run.ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        assert(run.ready);
        auto window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&run));
        assert(window && !IsWindowVisible(window));
        auto visible = [&](int id) { return (GetWindowLongW(GetDlgItem(window, id), GWL_STYLE) & WS_VISIBLE) != 0; };
        wchar_t text[256]{};
        GetDlgItemTextW(window, Title, text, ARRAYSIZE(text));
        assert(!wcscmp(text, L"Uninstall TypeThat?") && visible(IDCANCEL) && visible(KeepData) && visible(DeleteData));
        assert(IsDlgButtonChecked(window, KeepData) == BST_CHECKED && !IsDlgButtonChecked(window, DeleteData));
        assert(GetNextDlgTabItem(window, GetDlgItem(window, IDCANCEL), FALSE) == GetDlgItem(window, KeepData));
        assert(LOWORD(SendMessageW(window, DM_GETDEFID, 0, 0)) == IDCANCEL);
        GetDlgItemTextW(window, Hint, text, ARRAYSIZE(text));
        assert(wcsstr(text, L"permanently") && wcsstr(text, L"exported backups"));
        CheckLayout(window);
        SendMessageW(window, WM_NEXTDLGCTL, reinterpret_cast<WPARAM>(GetDlgItem(window, KeepData)), TRUE);
        MSG right{ GetDlgItem(window, KeepData), WM_KEYDOWN, VK_RIGHT };
        assert(IsDialogMessageW(window, &right));
        assert(!IsDlgButtonChecked(window, KeepData) && IsDlgButtonChecked(window, DeleteData) == BST_CHECKED);
        assert(LOWORD(SendMessageW(window, DM_GETDEFID, 0, 0)) == IDCANCEL);
        assert(!run.deleteData && WaitForSingleObject(run.ready, 0) == WAIT_TIMEOUT);
        SendDlgItemMessageW(window, KeepData, BM_CLICK, 0, 0);
        assert(IsDlgButtonChecked(window, KeepData) == BST_CHECKED && !IsDlgButtonChecked(window, DeleteData));
        SendMessageW(window, WM_COMMAND, IDOK, 0);
        assert(run.page == Page::Progress && !run.deleteData && WaitForSingleObject(run.ready, 0) == WAIT_OBJECT_0);
        CheckLayout(window);
        PMSIHANDLE action = MsiCreateRecord(1);
        MsiRecordSetStringW(action, 1, L"RemoveFiles");
        run.Message(INSTALLMESSAGE_ACTIONSTART, action);
        MsiRecordSetStringW(action, 1, L"InstallFiles");
        run.Message(INSTALLMESSAGE_ACTIONSTART, action);
        SendMessageW(window, Refresh, 0, 0);
        GetDlgItemTextW(window, Intro, text, ARRAYSIZE(text));
        assert(!wcscmp(text, L"Removing TypeThat files...") && !visible(KeepData) && !visible(DeleteData));

        // Only count cleanup requests; never access the user's data from these tests.
        static int calls{};
        const auto cleanup = [] { ++calls; return true; };
        PMSIHANDLE end = MsiCreateRecord(3);
        MsiRecordSetStringW(end, 2, L"{other}");
        MsiRecordSetInteger(end, 3, 1);
        run.Message(INSTALLMESSAGE_INSTALLEND, end);
        assert(!run.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND, cleanup));
        MsiRecordSetStringW(end, 2, run.product.c_str());
        run.Message(INSTALLMESSAGE_INSTALLEND, end);
        SendMessageW(window, EndSetup, run.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_PATH_NOT_FOUND, cleanup), 0);
        assert(run.page == Page::Complete && !visible(KeepData) && !visible(DeleteData) && !visible(Open) && !visible(IDCANCEL));
        GetDlgItemTextW(window, IDOK, text, ARRAYSIZE(text));
        assert(!wcscmp(text, L"&Finish") && !run.deleteData && !run.launch && !calls);
        GetDlgItemTextW(window, Intro, text, ARRAYSIZE(text));
        assert(wcsstr(text, L"were kept"));
        CheckLayout(window);
        assert(LOWORD(SendMessageW(window, DM_GETDEFID, 0, 0)) == IDOK);
        SendMessageW(window, WM_COMMAND, IDOK, 0);
        assert(!run.launch && !calls);
        DestroyWindow(window);
        CloseHandle(run.ready);

        Setup unconfirmed;
        unconfirmed.result = Result::Succeeded;
        for (auto mode : { Mode::Fresh, Mode::Replace, Mode::Update, Mode::Repair })
        {
            unconfirmed.mode = mode;
            unconfirmed.deleteData = true;
            assert(!unconfirmed.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND, cleanup));
            assert(!unconfirmed.deleteData && !calls);
        }
        unconfirmed.mode = Mode::Uninstall;
        unconfirmed.deleteData = true;
        assert(!unconfirmed.FinishRemoval(INSTALLSTATE_DEFAULT, ERROR_FILE_NOT_FOUND, cleanup));
        unconfirmed.deleteData = true;
        assert(!unconfirmed.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_ACCESS_DENIED, cleanup));
        unconfirmed.deleteData = true;
        assert(!unconfirmed.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_SUCCESS, cleanup));
        assert(!unconfirmed.deleteData && !calls);

        for (bool partial : { false, true })
        {
            Setup completed;
            completed.mode = Mode::Uninstall;
            completed.product = run.product;
            completed.folder = folder;
            completed.ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
            assert(completed.ready);
            window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&completed));
            SendDlgItemMessageW(window, DeleteData, BM_CLICK, 0, 0);
            assert(!completed.deleteData);
            SendMessageW(window, WM_COMMAND, IDOK, 0);
            assert(completed.deleteData && completed.page == Page::Progress);
            completed.Show(Page::Running);
            SendMessageW(window, WM_COMMAND, IDOK, 0);
            assert(completed.deleteData && completed.page == Page::Progress);
            completed.Message(INSTALLMESSAGE_INSTALLEND, end);
            const auto before = calls;
            bool (*removeData)() = cleanup;
            if (partial) removeData = [] { ++calls; return false; };
            assert(completed.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND, removeData));
            assert(calls == before + 1 && !completed.deleteData);
            SendMessageW(window, EndSetup, TRUE, 0);
            GetDlgItemTextW(window, Intro, text, ARRAYSIZE(text));
            assert(wcsstr(text, partial ? L"could not be deleted" : L"were deleted"));
            assert(visible(Hint) == partial && !visible(KeepData) && !visible(DeleteData));
            CheckLayout(window);
            SendMessageW(window, WM_CLOSE, 0, 0);
            assert(!completed.launch && calls == before + 1);
            DestroyWindow(window);
            CloseHandle(completed.ready);
        }
        Setup failed;
        failed.mode = Mode::Uninstall;
        failed.product = run.product;
        window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&failed));
        failed.deleteData = true;
        MsiRecordSetInteger(end, 3, 3);
        failed.Message(INSTALLMESSAGE_INSTALLEND, end);
        SendMessageW(window, EndSetup, failed.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND, cleanup), 0);
        assert(failed.page == Page::Error && !visible(KeepData) && !visible(DeleteData) && !visible(Open));
        CheckLayout(window);
        SendMessageW(window, WM_COMMAND, DeleteData, 0);
        assert(!failed.deleteData && !failed.launch && calls == 2);
        DestroyWindow(window);

        for (auto page : { Page::Existing, Page::Running, Page::Progress })
        {
            Setup canceled;
            canceled.mode = Mode::Uninstall;
            window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&canceled));
            SendDlgItemMessageW(window, DeleteData, BM_CLICK, 0, 0);
            if (page != Page::Existing)
            {
                canceled.deleteData = true;
                canceled.Show(page);
            }
            SendMessageW(window, WM_COMMAND, IDCANCEL, 0);
            assert(canceled.cancel && !canceled.deleteData && !canceled.launch);
            canceled.result = Result::Succeeded;
            assert(!canceled.FinishRemoval(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND, cleanup) && calls == 2);
            DestroyWindow(window);
        }
    }

    void CheckFailedInstall(const std::wstring& parent)
    {
        using namespace setup;
        const auto folder = parent + L"\\TypeThat\\", leftover = folder + L"TypeThat.exe";
        const auto shown = [](Setup& run, INSTALLSTATE state, DWORD shortcutError)
        {
            // Setup confirms the outcome, then shows the last page.
            run.notInstalled = run.NotInstalled(state, shortcutError);
            const auto window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&run));
            assert(window && !IsWindowVisible(window));
            SendMessageW(window, EndSetup, FALSE, 0);
            assert(run.page == Page::Error && GetFocus() == GetDlgItem(window, IDOK));
            CheckLayout(window);
            wchar_t title[128]{}, intro[128]{}, close[16]{};
            GetDlgItemTextW(window, Title, title, ARRAYSIZE(title));
            GetDlgItemTextW(window, Intro, intro, ARRAYSIZE(intro));
            GetDlgItemTextW(window, IDOK, close, ARRAYSIZE(close));
            assert(!wcscmp(close, L"Close"));
            DestroyWindow(window);
            return std::wstring(title) + L"|" + intro;
        };
        const std::wstring none = L"TypeThat wasn't installed|Setup left no app files on this PC.";
        const std::wstring unsure = L"Setup couldn't confirm installation|Check Installed apps before trying again.";
        const auto end = [](Setup& run, const wchar_t* product, int outcome)
        {
            PMSIHANDLE record = MsiCreateRecord(3);
            MsiRecordSetStringW(record, 2, product);
            if (outcome != MSI_NULL_INTEGER) MsiRecordSetInteger(record, 3, outcome);
            run.Message(INSTALLMESSAGE_INSTALLEND, record);
        };
        const auto start = [&](Mode mode)
        {
            auto run = std::make_unique<Setup>();
            run->mode = mode;
            run->product = L"{current}";
            run->folder = folder;
            run->longest = 20;
            return run;
        };
        for (int outcome : { 2, 3 })
        {
            auto run = start(Mode::Fresh);
            end(*run, L"{current}", outcome);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == none);
            assert(shown(*run, INSTALLSTATE_ABSENT, ERROR_PATH_NOT_FOUND) == none);
            // Windows still lists the app, or the shortcut is there or can't be checked.
            assert(shown(*run, INSTALLSTATE_DEFAULT, ERROR_FILE_NOT_FOUND) == unsure);
            assert(shown(*run, INSTALLSTATE_BADCONFIG, ERROR_FILE_NOT_FOUND) == unsure);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_SUCCESS) == unsure);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_ACCESS_DENIED) == unsure);
            // A file that rollback couldn't remove. An empty folder that was there before setup is fine.
            assert(CreateDirectoryW(parent.c_str(), nullptr) && CreateDirectoryW(folder.c_str(), nullptr));
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == none);
            const auto file = CreateFileW(leftover.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_FLAG_DELETE_ON_CLOSE, nullptr);
            assert(file != INVALID_HANDLE_VALUE);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);
            assert(CloseHandle(file) && RemoveDirectoryW(folder.c_str()) && RemoveDirectoryW(parent.c_str()));
            // A later success contradicts the rollback.
            end(*run, L"{current}", 1);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);

            // The earlier copy is still there after an update, replacement or repair rolls back.
            for (auto mode : { Mode::Replace, Mode::Update, Mode::Repair })
            {
                run = start(mode);
                end(*run, L"{current}", outcome);
                assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);
            }
            run = start(Mode::Fresh);
            end(*run, L"{other}", outcome);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);
        }
        // No result, not started, succeeded, suspended until a restart, or ended early: none of these is a finished rollback.
        for (int outcome : { static_cast<int>(MSI_NULL_INTEGER), 0, 1, 4 })
        {
            auto run = start(Mode::Fresh);
            end(*run, L"{current}", outcome);
            assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);
        }
        auto run = start(Mode::Fresh);
        assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);
        run->Message(INSTALLMESSAGE_FATALEXIT, 0);
        assert(shown(*run, INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND) == unsure);
    }
}

int main()
{
    using namespace setup;
    _set_error_mode(_OUT_TO_STDERR);
    assert(ChooseMode(L"{current}", L"{current}", 1, 1) == Mode::Repair);
    assert(ChooseMode(L"{current}", L"{old}", 1, 1) == Mode::Replace);
    assert(ChooseMode(L"{current}", L"{old}", 2, 1) == Mode::Update);
    assert(ChooseMode(L"{current}", L"{old}", 1, 2) == Mode::Newer);
    assert(FitDpi(144, 1600, 900) == 144);

    Progress progress;
    progress.Change(0, 200, 0);
    progress.Change(1, 10, 1);
    progress.ActionData();
    progress.Change(2, 90, 0);
    assert(progress.Percent() == 50);
    progress.Change(3, 200, 0);
    assert(progress.Percent() == 25);
    progress.Change(0, 100, 1);
    progress.Change(2, 30, 0);
    assert(progress.Percent() == 70);

    Setup repair;
    repair.product = L"{current}";
    repair.mode = Mode::Repair;
    // A new registration proves installation even without a matching end record.
    // The unchanged registration of a repair proves nothing about its outcome.
    Setup run;
    run.product = L"{current}";
    const std::wstring registered = L"C:\\Tools\\TypeThat\\";
    run.folder = repair.folder = registered;
    assert(run.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE) && !run.Confirmed({}, FILE_ATTRIBUTE_ARCHIVE));
    assert(!repair.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));

    PMSIHANDLE end = MsiCreateRecord(3);
    MsiRecordSetStringW(end, 1, L"TypeThat");
    MsiRecordSetStringW(end, 2, L"{current}");
    run.Message(INSTALLMESSAGE_INSTALLEND, end);
    repair.Message(INSTALLMESSAGE_INSTALLEND, end);
    assert(run.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE) && !repair.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));

    // Only the current product's result counts, not a previous product's removal.
    MsiRecordSetStringW(end, 2, L"{old}");
    MsiRecordSetInteger(end, 3, 1);
    repair.Message(INSTALLMESSAGE_INSTALLEND, end);
    assert(!repair.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));
    MsiRecordSetStringW(end, 2, L"{current}");
    run.Message(INSTALLMESSAGE_INSTALLEND, end);
    assert(run.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));
    assert(!run.Confirmed(L"C:\\Other\\TypeThat\\", FILE_ATTRIBUTE_ARCHIVE));
    assert(!run.Confirmed(registered, INVALID_FILE_ATTRIBUTES));
    assert(!run.Confirmed(registered, FILE_ATTRIBUTE_DIRECTORY));
    assert(!run.Confirmed(registered, FILE_ATTRIBUTE_REPARSE_POINT));
    repair.Message(INSTALLMESSAGE_INSTALLEND, end);
    assert(repair.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));

    // Not executed, canceled, failed or suspended. A later success must not erase a failure.
    for (int error : { 0, 2, 3, 4 })
    {
        Setup failed;
        failed.product = L"{current}";
        failed.folder = registered;
        MsiRecordSetInteger(end, 3, error);
        failed.Message(INSTALLMESSAGE_INSTALLEND, end);
        assert(!failed.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));
        MsiRecordSetInteger(end, 3, 1);
        failed.Message(INSTALLMESSAGE_INSTALLEND, end);
        assert(!failed.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE));
    }

    // Use the real dialog resource and controls without showing a window or starting MSI.
    const auto richEdit = LoadLibraryExW(L"Msftedit.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    INITCOMMONCONTROLSEX controls{ sizeof(controls), ICC_PROGRESS_CLASS };
    assert(richEdit && InitCommonControlsEx(&controls));
    wchar_t current[MAX_PATH]{}, saved[MAX_PATH]{};
    const auto length = GetCurrentDirectoryW(ARRAYSIZE(current), current);
    assert(length && length < MAX_PATH);
    const auto defaultFolder = std::wstring(current) + L"\\Programs\\TypeThat";
    CheckUninstall(defaultFolder + L"\\");
    CheckKeys(defaultFolder + L"\\");
    CheckFailedInstall(std::wstring(current) + L"\\Failed");
    Setup fresh;
    fresh.folder = defaultFolder;
    fresh.ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    assert(fresh.ready);
    auto window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&fresh));
    assert(window && !IsWindowVisible(window));
    assert(fresh.page == Page::Ready && LOWORD(SendMessageW(window, DM_GETDEFID, 0, 0)) == IDOK);
    GetDlgItemTextW(window, Destination, saved, ARRAYSIZE(saved));
    assert(saved == defaultFolder + L"\\");
    const int actions[]{ ChangeFolder, License, IDOK, IDCANCEL };
    for (int id : actions)
    {
        const auto style = GetWindowLongW(GetDlgItem(window, id), GWL_STYLE);
        assert((style & WS_VISIBLE) && (style & WS_TABSTOP));
    }
    CheckLayout(window);
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    assert(fresh.page == Page::Progress && WaitForSingleObject(fresh.ready, 0) == WAIT_OBJECT_0);
    PMSIHANDLE action = MsiCreateRecord(1);
    auto checkProgress = [&](const wchar_t* name, const wchar_t* expected)
    {
        assert(MsiRecordSetStringW(action, 1, name) == ERROR_SUCCESS);
        fresh.Message(INSTALLMESSAGE_ACTIONSTART, action);
        MSG refresh{};
        assert(PeekMessageW(&refresh, window, Refresh, Refresh, PM_REMOVE));
        DispatchMessageW(&refresh);
        GetDlgItemTextW(window, Intro, saved, ARRAYSIZE(saved));
        assert(!wcscmp(saved, expected));
    };
    checkProgress(L"RemoveExistingProducts", L"Preparing setup...");
    checkProgress(L"InstallFiles", L"Copying TypeThat files...");
    fresh.mode = Mode::Repair;
    checkProgress(L"RemoveExistingProducts", L"Copying TypeThat files...");
    for (auto mode : { Mode::Replace, Mode::Update })
    {
        fresh.mode = mode;
        checkProgress(L"RemoveExistingProducts", L"Replacing the previous installation...");
        checkProgress(L"InstallFiles", L"Copying TypeThat files...");
    }
    DestroyWindow(window);
    CloseHandle(fresh.ready);

    run.ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    assert(run.ready);
    run.folder = std::wstring(current) + L"\\Setup.res\\TypeThat";
    window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&run));
    assert(window && run.page == Page::Ready);
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    assert(run.page == Page::Folder && WaitForSingleObject(run.ready, 0) == WAIT_TIMEOUT);
    SendMessageW(window, WM_COMMAND, Back, 0);
    assert(run.page == Page::Ready);
    SendMessageW(window, WM_COMMAND, License, 0);
    assert(run.page == Page::About && GetWindowTextLengthW(GetDlgItem(window, Notices)) > 2000);
    CheckLayout(window);
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    assert(run.page == Page::Ready);
    SendMessageW(window, WM_COMMAND, ChangeFolder, 0);
    assert(run.page == Page::Folder);
    wchar_t normal[256]{}, warning[256]{};
    GetDlgItemTextW(window, Hint, normal, ARRAYSIZE(normal));
    SetDlgItemTextW(window, Path, L"relative");
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    GetDlgItemTextW(window, Hint, warning, ARRAYSIZE(warning));
    assert(run.page == Page::Folder && *warning && wcscmp(normal, warning));
    CheckLayout(window);
    const auto parent = std::wstring(current) + L"\\Tools";
    SetDlgItemTextW(window, Path, parent.c_str());
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    assert(run.page == Page::Ready);
    CheckLayout(window);
    GetDlgItemTextW(window, Destination, saved, ARRAYSIZE(saved));
    assert(saved == parent + L"\\TypeThat\\" && GetFileAttributesW(saved) == INVALID_FILE_ATTRIBUTES);
    SendMessageW(window, WM_COMMAND, ChangeFolder, 0);
    SetDlgItemTextW(window, Path, defaultFolder.c_str());
    SendMessageW(window, WM_COMMAND, Back, 0);
    assert(run.page == Page::Ready && run.folder == parent + L"\\TypeThat\\");
    SendMessageW(window, WM_COMMAND, ChangeFolder, 0);
    GetDlgItemTextW(window, Path, saved, ARRAYSIZE(saved));
    assert(saved == run.folder);
    SendMessageW(window, WM_COMMAND, Back, 0);

    // A destination can become unusable between choosing it and pressing Install.
    const auto obstruction = CreateFileW(parent.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_FLAG_DELETE_ON_CLOSE, nullptr);
    assert(obstruction != INVALID_HANDLE_VALUE);
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    assert(run.page == Page::Folder && WaitForSingleObject(run.ready, 0) == WAIT_TIMEOUT);
    assert(CloseHandle(obstruction));
    CloseHandle(run.ready);
    run.ready = nullptr;

    CheckPages(run);
    run.folder = parent + L"\\TypeThat\\";
    for (auto mode : { Mode::Repair, Mode::Replace, Mode::Update })
    {
        run.mode = mode;
        run.Show(Page::Existing);
        CheckLayout(window);
    }
    run.Show(Page::Running);
    CheckLayout(window);
    run.Show(Page::Progress);
    CheckLayout(window);
    run.canCancel = false;
    SendMessageW(window, WM_CLOSE, 0, 0);
    assert(!run.cancel);
    run.canCancel = true;
    SendMessageW(window, WM_COMMAND, IDCANCEL, 0);
    assert(run.cancel && run.Message(INSTALLMESSAGE_PROGRESS, end) == IDCANCEL);
    assert(!run.Confirmed(run.folder, FILE_ATTRIBUTE_ARCHIVE));
    run.cancel = false;
    run.mode = Mode::Fresh;
    SendMessageW(window, EndSetup, run.Confirmed(registered, FILE_ATTRIBUTE_ARCHIVE), 0);
    assert(run.page == Page::Error);
    SendMessageW(window, EndSetup, run.Confirmed(run.folder, FILE_ATTRIBUTE_ARCHIVE), 0);
    assert(run.page == Page::Complete);
    CheckLayout(window);
    assert(!IsDlgButtonChecked(window, Open));
    CheckDlgButton(window, Open, BST_CHECKED);
    SendMessageW(window, WM_CLOSE, 0, 0);
    assert(!run.launch);
    DestroyWindow(window);
    Setup optedIn;
    window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&optedIn));
    optedIn.Show(Page::Complete);
    CheckDlgButton(window, Open, BST_CHECKED);
    SendMessageW(window, WM_COMMAND, IDOK, 0);
    assert(optedIn.launch);
    DestroyWindow(window);
    Setup aborted;
    aborted.folder = defaultFolder;
    window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&aborted));
    SendMessageW(window, WM_COMMAND, IDCANCEL, 0);
    assert(aborted.cancel && !aborted.launch && aborted.page == Page::Ready);
    DestroyWindow(window);
    FreeLibrary(richEdit);
}
