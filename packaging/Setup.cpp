// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#include "Setup.h"
#include "SetupChecks.h"
#include <shlobj.h>
#include <algorithm>
#include <memory>

namespace setup
{
    Wizard ChooseWizard(DWORD level, const wchar_t* remove, bool reinstall, bool upgrading)
    {
        const auto ui = level & 0xf;
        if (reinstall || upgrading || (ui != INSTALLUILEVEL_FULL && ui != INSTALLUILEVEL_BASIC) ||
            (level & (INSTALLUILEVEL_PROGRESSONLY | INSTALLUILEVEL_HIDECANCEL)))
            return Wizard::Internal;
        if (!wcscmp(remove, L"ALL") || !wcscmp(remove, L"Application")) return Wizard::Uninstall;
        return !*remove && ui == INSTALLUILEVEL_FULL ? Wizard::Install : Wizard::Internal;
    }

    Mode ChooseMode(const wchar_t* product, const wchar_t* installed, DWORD currentVersion, DWORD installedVersion)
    {
        if (installedVersion > currentVersion) return Mode::Newer;
        if (_wcsicmp(product, installed) == 0) return Mode::Repair;
        return installedVersion == currentVersion ? Mode::Replace : Mode::Update;
    }

    void Progress::Change(int kind, int ticks, int flag)
    {
        if (ticks == MSI_NULL_INTEGER) return;
        switch (kind)
        {
        case 0:
            total = ticks;
            direction = flag == 1 ? -1 : 1;
            position = flag == 1 ? total : 0;
            increment = 0;
            break;
        case 1: increment = flag == 1 ? ticks : 0; break;
        case 2: position += direction * static_cast<long long>(ticks); break;
        case 3: total += ticks; break;
        }
    }

    void Progress::ActionData()
    {
        Change(2, increment, 0);
    }

    int Progress::Percent() const
    {
        return total > 0 ? static_cast<int>(std::clamp(position, 0LL, total) * 100 / total) : 0;
    }

    bool Setup::Confirmed(const std::wstring& registeredFolder, DWORD executableAttributes) const
    {
        if (mode == Mode::Uninstall || cancel || result == Result::Failed ||
            registeredFolder.empty() || _wcsicmp(registeredFolder.c_str(), folder.c_str()) ||
            executableAttributes == INVALID_FILE_ATTRIBUTES || (executableAttributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)))
            return false;
        // Only a repair had this product code installed before setup began.
        return result == Result::Succeeded || mode == Mode::Fresh || mode == Mode::Replace || mode == Mode::Update;
    }

    Files AppFiles(const std::wstring& folder)
    {
        Files files;
        std::error_code error;
        for (std::filesystem::recursive_directory_iterator entry(folder, error), end; !error && entry != end; entry.increment(error))
        {
            const bool directory = entry->is_directory(error);
            if (error) break;
            if (directory) continue;
            const auto size = entry->file_size(error);
            if (!error) files[entry->path().native()] = { size, entry->last_write_time(error) };
            if (error) break;
        }
        return error ? Files{} : files;
    }

    bool Setup::Undone(INSTALLSTATE state, DWORD shortcutError) const
    {
        // Rollback skips errors, so also check that the PC is as it was before setup.
        if (!rolledBack) return false;
        if (mode == Mode::Fresh)
            return (state == INSTALLSTATE_UNKNOWN || state == INSTALLSTATE_ABSENT) && Missing(shortcutError) &&
                   WritableDestination(folder, longest);
        return state == INSTALLSTATE_DEFAULT && before.count(folder + L"TypeThat.exe") && AppFiles(folder) == before;
    }

    bool Setup::FinishRemoval(INSTALLSTATE state, DWORD fileError, bool (*removeData)())
    {
        const bool requested = deleteData.exchange(false);
        if (mode != Mode::Uninstall || cancel || result != Result::Succeeded ||
            (state != INSTALLSTATE_UNKNOWN && state != INSTALLSTATE_ABSENT) || !Missing(fileError))
            return false;
        if (requested) dataOutcome = removeData() ? DataOutcome::Deleted : DataOutcome::Incomplete;
        return true;
    }

    int Setup::Message(UINT type, MSIHANDLE record)
    {
        const UINT kind = type & 0xff000000;
        wchar_t text[1024]{};
        DWORD length = ARRAYSIZE(text);
        switch (kind)
        {
        case INSTALLMESSAGE_INSTALLEND:
        {
            // Removing an older product during replacement also sends an end record.
            if (MsiRecordGetStringW(record, 2, text, &length) == ERROR_SUCCESS && _wcsicmp(text, product.c_str()) == 0)
            {
                if (MsiRecordGetFieldCount(record) >= 3 && !MsiRecordIsNull(record, 3))
                {
                    // INSTALLEND carries the INSTALL action result (1 = success), not the process exit code (0).
                    // Canceled (2) and failed (3) arrive only after Windows has finished rolling back.
                    const int outcome = MsiRecordGetInteger(record, 3);
                    rolledBack = outcome == 2 || outcome == 3;
                    if (result != Result::Failed) result = outcome == 1 ? Result::Succeeded : Result::Failed;
                }
                canCancel = false;
                if (window) PostMessageW(window, Refresh, 0, 0);
            }
            return IDOK;
        }
        case INSTALLMESSAGE_COMMONDATA:
            if (MsiRecordGetInteger(record, 1) == 2)
            {
                canCancel = MsiRecordGetInteger(record, 2) == 1;
                PostMessageW(window, Refresh, 0, 0);
            }
            return IDOK;
        case INSTALLMESSAGE_ACTIONSTART:
            progress.increment = 0;
            if (MsiRecordGetStringW(record, 1, text, &length) == ERROR_SUCCESS)
            {
                if (mode == Mode::Uninstall)
                {
                    if (!wcscmp(text, L"RemoveShortcuts")) status = L"Removing the Start menu shortcut...";
                    else if (!wcscmp(text, L"RemoveFiles")) status = L"Removing TypeThat files...";
                    else if (!wcscmp(text, L"InstallFinalize")) status = L"Finishing uninstall...";
                }
                else if (!wcscmp(text, L"InstallFiles")) status = L"Copying TypeThat files...";
                else if (!wcscmp(text, L"CreateShortcuts")) status = L"Updating the Start menu...";
                else if (!wcscmp(text, L"InstallFinalize")) status = L"Finishing setup...";
                else if ((mode == Mode::Replace || mode == Mode::Update) && !wcscmp(text, L"RemoveExistingProducts"))
                {
                    // The new copy is in place. Stopping now would leave both copies registered.
                    canCancel = false;
                    cancel = false;
                    status = L"Replacing the previous installation...";
                }
                PostMessageW(window, Refresh, 0, 0);
            }
            return IDOK;
        case INSTALLMESSAGE_ACTIONDATA:
            progress.ActionData();
            break;
        case INSTALLMESSAGE_PROGRESS:
            progress.Change(MsiRecordGetInteger(record, 1), MsiRecordGetInteger(record, 2), MsiRecordGetInteger(record, 3));
            break;
        case INSTALLMESSAGE_FILESINUSE:
        case INSTALLMESSAGE_RMFILESINUSE:
            return MessageBoxW(window, L"Close any apps using TypeThat files, then choose Retry.", L"TypeThat Setup",
                               MB_RETRYCANCEL | MB_ICONWARNING | MB_DEFBUTTON2);
        case INSTALLMESSAGE_FATALEXIT:
            result = Result::Failed;
            [[fallthrough]];
        case INSTALLMESSAGE_ERROR:
        case INSTALLMESSAGE_OUTOFDISKSPACE:
        case INSTALLMESSAGE_WARNING:
        case INSTALLMESSAGE_USER:
            if (!record || MsiFormatRecordW(0, record, text, &length) != ERROR_SUCCESS || !length)
            {
                return IDCANCEL;
            }
            return MessageBoxW(window, text, L"TypeThat Setup", type & (MB_TYPEMASK | MB_ICONMASK | MB_DEFMASK));
        default:
            return 0;
        }
        const int value = progress.Percent();
        if (percent.exchange(value) != value) PostMessageW(window, Refresh, 0, 0);
        return cancel ? IDCANCEL : IDOK;
    }
}

namespace
{
    using namespace setup;
    Setup* active{};

    template<size_t N>
    bool Read(MSIHANDLE session, const wchar_t* name, wchar_t (&value)[N])
    {
        DWORD size = N;
        return MsiGetPropertyW(session, name, value, &size) == ERROR_SUCCESS;
    }

    bool RegisteredFolder(const wchar_t* product, std::wstring& folder)
    {
        wchar_t path[MAX_PATH]{};
        DWORD length = ARRAYSIZE(path);
        if (MsiGetProductInfoW(product, L"InstallLocation", path, &length) != ERROR_SUCCESS || !length) return false;
        folder = path;
        if (folder.back() != L'\\') folder += L'\\';
        return true;
    }

    bool Resolve(MSIHANDLE session, Setup& run, Wizard wizard)
    {
        // Initialization precedes FindRelatedProducts and costing. Do not read their output properties here.
        wchar_t product[39]{}, upgrade[39]{}, previous[39]{}, version[64]{}, longest[12]{}, path[MAX_PATH]{};
        if (!Read(session, L"ProductCode", product) || !*product) return false;
        run.product = product;
        if (wizard == Wizard::Uninstall)
        {
            run.mode = Mode::Uninstall;
            run.status = L"Preparing to uninstall...";
            return RegisteredFolder(product, run.folder);
        }
        if (!Read(session, L"UpgradeCode", upgrade) || !*upgrade || !Read(session, L"ProductVersion", version) ||
            !Read(session, L"LongestFile", longest)) return false;
        run.longest = wcstoul(longest, nullptr, 10);
        if (!run.longest || run.longest >= MAX_PATH) return false;

        const auto result = MsiEnumRelatedProductsW(upgrade, 0, 0, previous);
        if (result == ERROR_NO_MORE_ITEMS)
        {
            if (!Read(session, L"INSTALLFOLDER", path)) return false;
            if (*path) run.folder = path;
            else
            {
                if (SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA | CSIDL_FLAG_DONT_VERIFY, nullptr, SHGFP_TYPE_CURRENT, path) != S_OK)
                    return false;
                run.folder = std::wstring(path) + L"\\Programs\\TypeThat";
            }
            return true;
        }
        wchar_t extra[39]{}, packed[16]{};
        DWORD size = ARRAYSIZE(packed);
        unsigned major{}, minor{}, build{};
        if (result != ERROR_SUCCESS || MsiEnumRelatedProductsW(upgrade, 0, 1, extra) != ERROR_NO_MORE_ITEMS ||
            MsiGetProductInfoW(previous, L"Version", packed, &size) != ERROR_SUCCESS || !size ||
            swscanf_s(version, L"%u.%u.%u", &major, &minor, &build) != 3)
            return false;
        run.mode = ChooseMode(product, previous, (major << 24) | (minor << 16) | build, wcstoul(packed, nullptr, 10));
        if (run.mode == Mode::Newer) return true;
        if (!RegisteredFolder(previous, run.folder)) return false;
        run.earlier = previous;
        run.before = AppFiles(run.folder);
        return true;
    }

    bool ConfirmInstallation(const Setup& run)
    {
        std::wstring folder;
        // InstallLocation is available only for an installed product, not an advertised one.
        return RegisteredFolder(run.product.c_str(), folder) &&
               run.Confirmed(folder, GetFileAttributesW((run.folder + L"TypeThat.exe").c_str()));
    }

    bool ConfirmUndone(const Setup& run)
    {
        wchar_t programs[MAX_PATH]{};
        if (SHGetFolderPathW(nullptr, CSIDL_PROGRAMS | CSIDL_FLAG_DONT_VERIFY, nullptr, SHGFP_TYPE_CURRENT, programs) != S_OK)
            return false;
        const auto attributes = GetFileAttributesW((std::wstring(programs) + L"\\TypeThat.lnk").c_str());
        const auto error = attributes == INVALID_FILE_ATTRIBUTES ? GetLastError() : ERROR_SUCCESS;
        return run.Undone(MsiQueryProductStateW((run.earlier.empty() ? run.product : run.earlier).c_str()), error);
    }

    bool FinishUninstall(Setup& run)
    {
        if (WaitForSingleObject(run.thread, 0) != WAIT_TIMEOUT) return false;
        const auto attributes = GetFileAttributesW((run.folder + L"TypeThat.exe").c_str());
        const auto error = attributes == INVALID_FILE_ATTRIBUTES ? GetLastError() : ERROR_SUCCESS;
        return run.FinishRemoval(MsiQueryProductStateW(run.product.c_str()), error, RemoveData);
    }

    void Stop(Setup& run, bool finished)
    {
        if (run.thread)
        {
            if (WaitForSingleObject(run.thread, 0) == WAIT_TIMEOUT)
            {
                SendMessageW(run.window, EndSetup, finished, 0);
                WaitForSingleObject(run.thread, INFINITE);
            }
            CloseHandle(run.thread);
        }
        if (run.ready) CloseHandle(run.ready);
    }
}

extern "C" __declspec(dllexport) UINT __stdcall InitializeEmbeddedUI(MSIHANDLE session, LPCWSTR, LPDWORD level)
{
    wchar_t remove[256]{}, reinstall[256]{}, upgrading[39]{};
    if (!Read(session, L"REMOVE", remove) || !Read(session, L"REINSTALL", reinstall) ||
        !Read(session, L"UPGRADINGPRODUCTCODE", upgrading)) return ERROR_INSTALL_FAILURE;
    const auto wizard = ChooseWizard(*level, remove, *reinstall != 0, *upgrading != 0);
    if (wizard == Wizard::Internal) return *level & 0xf;
    auto run = std::make_unique<setup::Setup>();
    if (!Resolve(session, *run, wizard))
    {
        MessageBoxW(nullptr, L"Setup couldn't verify the installation folder or installed version.", L"TypeThat Setup", MB_ICONERROR);
        return ERROR_INSTALL_FAILURE;
    }
    // Let the normal MajorUpgrade launch condition reject a downgrade without touching the app.
    if (run->mode == setup::Mode::Newer) return *level & 0xf;
    run->ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (run->ready) run->thread = CreateThread(nullptr, 0, setup::RunWizard, run.get(), 0, nullptr);
    if (!run->thread)
    {
        Stop(*run, false);
        return ERROR_INSTALL_FAILURE;
    }
    HANDLE wait[] = { run->thread, run->ready };
    const auto decision = WaitForMultipleObjects(ARRAYSIZE(wait), wait, FALSE, INFINITE);
    bool accepted = decision == WAIT_OBJECT_0 + 1;
    if (run->cancel)
    {
        // Initialization can't return ERROR_INSTALL_USEREXIT. Exit before the first execute action instead.
        Stop(*run, false);
        *level = INSTALLUILEVEL_NONE;
        return MsiSetPropertyW(session, L"TTCANCELLED", L"1") == ERROR_SUCCESS ? ERROR_SUCCESS : ERROR_INSTALL_FAILURE;
    }
    if (accepted && run->mode == Mode::Repair)
    {
        accepted = MsiSetPropertyW(session, L"REINSTALLMODE", L"amus") == ERROR_SUCCESS &&
                   MsiSetPropertyW(session, L"REINSTALL", L"ALL") == ERROR_SUCCESS;
    }
    if (accepted && run->mode == Mode::Uninstall)
    {
        // This identifies the UI, not consent to delete data. Consent stays in the wizard.
        accepted = MsiSetPropertyW(session, L"TTUNINSTALLUI", L"1") == ERROR_SUCCESS;
    }
    if (!accepted || MsiSetPropertyW(session, L"INSTALLFOLDER", run->folder.c_str()) != ERROR_SUCCESS)
    {
        Stop(*run, false);
        return ERROR_INSTALL_FAILURE;
    }
    *level = INSTALLUILEVEL_NONE | INSTALLUILEVEL_SOURCERESONLY;
    active = run.release();
    return ERROR_SUCCESS;
}

extern "C" __declspec(dllexport) int __stdcall EmbeddedUIHandler(UINT type, MSIHANDLE record)
{
    return active ? active->Message(type, record) : 0;
}

extern "C" __declspec(dllexport) DWORD __stdcall ShutdownEmbeddedUI()
{
    std::unique_ptr<setup::Setup> run(active);
    active = nullptr;
    if (!run) return ERROR_SUCCESS;
    if (run->mode == Mode::Uninstall)
    {
        Stop(*run, FinishUninstall(*run));
        return ERROR_SUCCESS;
    }
    const bool finished = ConfirmInstallation(*run);
    run->undone = !finished && ConfirmUndone(*run);
    Stop(*run, finished);
    if (finished && run->launch && run->mode != Mode::Repair && ConfirmInstallation(*run))
    {
        STARTUPINFOW startup{ sizeof(startup) };
        PROCESS_INFORMATION process{};
        const auto exe = run->folder + L"TypeThat.exe";
        if (CreateProcessW(exe.c_str(), nullptr, nullptr, nullptr, FALSE, 0, nullptr, run->folder.c_str(), &startup, &process))
        {
            CloseHandle(process.hThread);
            CloseHandle(process.hProcess);
        }
        else MessageBoxW(nullptr, L"TypeThat couldn't open. Open it from the Start menu.", L"TypeThat Setup", MB_ICONERROR);
    }
    return ERROR_SUCCESS;
}
