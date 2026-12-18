// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

// From the repository root: pwsh -NoProfile -File .\standalone\Packaging\Build-Installer.ps1 -TestSetup
#include "../../Packaging/Setup.h"
#include <cassert>
#include <commctrl.h>
#include <vector>

namespace
{
    void CheckLayout(HWND window)
    {
        RECT client{}, bounds{};
        GetClientRect(window, &client);
        GetWindowRect(window, &bounds);
        MONITORINFO monitor{ sizeof(monitor) };
        assert(GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &monitor));
        const auto& work = monitor.rcWork;
        assert(bounds.left >= work.left && bounds.top >= work.top && bounds.right <= work.right && bounds.bottom <= work.bottom);
        std::vector<RECT> controls;
        for (auto child = GetWindow(window, GW_CHILD); child; child = GetWindow(child, GW_HWNDNEXT))
        {
            if (!(GetWindowLongW(child, GWL_STYLE) & WS_VISIBLE)) continue;
            RECT area{};
            GetWindowRect(child, &area);
            MapWindowPoints(nullptr, window, reinterpret_cast<POINT*>(&area), 2);
            assert(area.left >= 0 && area.top >= 0 && area.right <= client.right && area.bottom <= client.bottom);
            for (auto other : controls)
            {
                RECT overlap{};
                assert(!IntersectRect(&overlap, &area, &other));
            }
            controls.push_back(area);
            wchar_t name[32]{}, text[512]{};
            GetClassNameW(child, name, ARRAYSIZE(name));
            if (_wcsicmp(name, L"Static") && _wcsicmp(name, L"Button")) continue;
            GetWindowTextW(child, text, ARRAYSIZE(text));
            auto dc = GetDC(child);
            auto previous = SelectObject(dc, reinterpret_cast<HFONT>(SendMessageW(child, WM_GETFONT, 0, 0)));
            RECT size = area;
            DrawTextW(dc, text, -1, &size, DT_CALCRECT | (!_wcsicmp(name, L"Static") ? DT_WORDBREAK : DT_SINGLELINE));
            SelectObject(dc, previous);
            ReleaseDC(child, dc);
            assert(size.right <= area.right && size.bottom <= area.bottom);
        }
        assert(!controls.empty());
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
        assert(!wcscmp(text, L"Uninstall TypeThat?") && visible(IDCANCEL) && !visible(DeleteData));
        CheckLayout(window);
        SendMessageW(window, WM_COMMAND, DeleteData, 0);
        assert(!run.deleteData && WaitForSingleObject(run.ready, 0) == WAIT_TIMEOUT);
        SendMessageW(window, WM_COMMAND, IDOK, 0);
        assert(run.page == Page::Progress && WaitForSingleObject(run.ready, 0) == WAIT_OBJECT_0);
        CheckLayout(window);
        PMSIHANDLE action = MsiCreateRecord(1);
        MsiRecordSetStringW(action, 1, L"RemoveFiles");
        run.Message(INSTALLMESSAGE_ACTIONSTART, action);
        MsiRecordSetStringW(action, 1, L"InstallFiles");
        run.Message(INSTALLMESSAGE_ACTIONSTART, action);
        SendMessageW(window, Refresh, 0, 0);
        GetDlgItemTextW(window, Intro, text, ARRAYSIZE(text));
        assert(!wcscmp(text, L"Removing TypeThat files...") && !visible(DeleteData));

        PMSIHANDLE end = MsiCreateRecord(3);
        MsiRecordSetStringW(end, 2, L"{other}");
        MsiRecordSetInteger(end, 3, 1);
        run.Message(INSTALLMESSAGE_INSTALLEND, end);
        assert(!run.RemovalConfirmed(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND));
        MsiRecordSetStringW(end, 2, run.product.c_str());
        run.Message(INSTALLMESSAGE_INSTALLEND, end);
        assert(!run.RemovalConfirmed(INSTALLSTATE_DEFAULT, ERROR_FILE_NOT_FOUND));
        assert(!run.RemovalConfirmed(INSTALLSTATE_UNKNOWN, ERROR_ACCESS_DENIED));
        assert(!run.RemovalConfirmed(INSTALLSTATE_UNKNOWN, ERROR_SUCCESS));
        SendMessageW(window, EndSetup, run.RemovalConfirmed(INSTALLSTATE_UNKNOWN, ERROR_PATH_NOT_FOUND), 0);
        assert(run.page == Page::Complete && visible(DeleteData) && !visible(Open) && !visible(IDCANCEL));
        GetDlgItemTextW(window, IDOK, text, ARRAYSIZE(text));
        assert(!wcscmp(text, L"&Keep data") && !run.deleteData && !run.launch);
        CheckLayout(window);
        const auto erase = GetDlgItem(window, DeleteData);
        SendMessageW(window, WM_NEXTDLGCTL, reinterpret_cast<WPARAM>(erase), TRUE);
        assert(LOWORD(SendMessageW(window, DM_GETDEFID, 0, 0)) == IDOK);
        assert(!(SendMessageW(erase, WM_GETDLGCODE, VK_RETURN, 0) & DLGC_DEFPUSHBUTTON));
        MSG enter{ erase, WM_KEYDOWN, VK_RETURN };
        assert(IsDialogMessageW(window, &enter));
        assert(!run.deleteData && !run.launch);
        DestroyWindow(window);
        CloseHandle(run.ready);

        // The hidden dialog records the choice only. Never invoke real data removal here.
        for (int choice : { static_cast<int>(DeleteData), IDCANCEL })
        {
            Setup completed;
            completed.mode = Mode::Uninstall;
            window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&completed));
            SendMessageW(window, EndSetup, TRUE, 0);
            if (choice == IDCANCEL) SendMessageW(window, WM_CLOSE, 0, 0);
            else SendDlgItemMessageW(window, DeleteData, BM_CLICK, 0, 0);
            assert(completed.deleteData == (choice == DeleteData) && !completed.launch);
            DestroyWindow(window);
        }
        Setup failed;
        failed.mode = Mode::Uninstall;
        failed.product = run.product;
        window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&failed));
        MsiRecordSetInteger(end, 3, 3);
        failed.Message(INSTALLMESSAGE_INSTALLEND, end);
        SendMessageW(window, EndSetup, failed.RemovalConfirmed(INSTALLSTATE_UNKNOWN, ERROR_FILE_NOT_FOUND), 0);
        assert(failed.page == Page::Error && !visible(DeleteData) && !visible(Open));
        CheckLayout(window);
        SendMessageW(window, WM_COMMAND, DeleteData, 0);
        assert(!failed.deleteData && !failed.launch);
        DestroyWindow(window);

        Setup canceled;
        canceled.mode = Mode::Uninstall;
        window = CreateDialogParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101), nullptr, Dialog, reinterpret_cast<LPARAM>(&canceled));
        SendMessageW(window, WM_COMMAND, IDCANCEL, 0);
        assert(canceled.cancel && !canceled.deleteData && !canceled.launch);
        DestroyWindow(window);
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
    const auto compact = FitDpi(192, 980, 600);
    assert(MulDiv(596, compact, 96) <= 980 && MulDiv(394, compact, 96) <= 600);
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

    const auto destination = GetDlgItem(window, Destination);
    run.folder = L"C:\\Users\\Sample\\AppData\\Local\\Programs\\TypeThat\\";
    run.Show(Page::Ready);
    CheckLayout(window);
    const auto style = GetWindowLongW(destination, GWL_STYLE);
    assert((style & ES_READONLY) && !(style & (WS_HSCROLL | WS_VSCROLL)));
    RECT compactPath{};
    GetClientRect(destination, &compactPath);
    assert(SendMessageW(destination, EM_GETLINECOUNT, 0, 0) == 1);
    assert(compactPath.bottom <= MulDiv(28, run.dpi, 96));
    run.folder = L"C:\\" + std::wstring(150, L'W') + L"\\TypeThat\\";
    run.Show(Page::Ready);
    CheckLayout(window);
    GetDlgItemTextW(window, Destination, saved, ARRAYSIZE(saved));
    assert(saved == run.folder && SendMessageW(destination, EM_GETFIRSTVISIBLELINE, 0, 0) == 0);
    const auto secondLine = SendMessageW(destination, EM_LINEINDEX, 1, 0);
    assert(secondLine > 0);
    const auto lineHeight = HIWORD(SendMessageW(destination, EM_POSFROMCHAR, secondLine, 0));
    const auto last = SendMessageW(destination, EM_POSFROMCHAR, run.folder.size() - 1, 0);
    RECT wrappedPath{};
    GetClientRect(destination, &wrappedPath);
    assert(last != -1 && lineHeight > 0 && HIWORD(last) + lineHeight <= wrappedPath.bottom);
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
    assert(aborted.cancel && !aborted.launch);
    DestroyWindow(window);
    FreeLibrary(richEdit);
}
