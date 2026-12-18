// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#include <windows.h>
#include <msiquery.h>
#include <shlobj.h>
#include <tlhelp32.h>
#include <string>
#include "SetupChecks.h"

namespace setup
{
    int Message(MSIHANDLE install, UINT type, const wchar_t* text)
    {
        PMSIHANDLE record = MsiCreateRecord(0);
        if (!record || MsiRecordSetStringW(record, 0, text) != ERROR_SUCCESS)
        {
            return -1;
        }
        return MsiProcessMessage(install, static_cast<INSTALLMESSAGE>(type), record);
    }

    BOOL CALLBACK RequestExit(HWND window, LPARAM processId)
    {
        DWORD owner{};
        GetWindowThreadProcessId(window, &owner);
        if (owner == static_cast<DWORD>(processId))
        {
            static const auto message = RegisterWindowMessageW(L"TypeThat.CloseForUninstall");
            if (message)
            {
                SendMessageTimeoutW(window, message, 0, 0, SMTO_ABORTIFHUNG | SMTO_BLOCK, 1000, nullptr);
            }
        }
        return TRUE;
    }

    bool InstalledCopiesClosed(const wchar_t* executable, bool requestExit)
    {
        const auto snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == INVALID_HANDLE_VALUE)
        {
            return false;
        }

        PROCESSENTRY32W entry{};
        entry.dwSize = sizeof(entry);
        bool closed = true;
        for (BOOL found = Process32FirstW(snapshot, &entry); found; found = Process32NextW(snapshot, &entry))
        {
            if (_wcsicmp(entry.szExeFile, L"TypeThat.exe") != 0)
            {
                continue;
            }

            const auto process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, entry.th32ProcessID);
            if (!process)
            {
                if (GetLastError() == ERROR_INVALID_PARAMETER) // Exited after the snapshot.
                {
                    continue;
                }
                closed = false;
                break;
            }

            wchar_t path[32768];
            DWORD size = ARRAYSIZE(path);
            closed = QueryFullProcessImageNameW(process, 0, path, &size) != FALSE;
            if (closed && CompareStringOrdinal(path, -1, executable, -1, TRUE) == CSTR_EQUAL)
            {
                if (requestExit)
                {
                    // WM_CLOSE can just hide the window. Never force an exit over unsaved edits.
                    EnumWindows(RequestExit, entry.th32ProcessID);
                }
                closed = WaitForSingleObject(process, requestExit ? 5000 : 0) == WAIT_OBJECT_0;
            }
            CloseHandle(process);
            if (!closed)
            {
                break;
            }
        }
        const bool complete = closed && GetLastError() == ERROR_NO_MORE_FILES;
        CloseHandle(snapshot);
        return complete;
    }

    bool AppClosed(MSIHANDLE install, bool requestExit)
    {
        wchar_t executable[32768];
        DWORD length = ARRAYSIZE(executable);
        return MsiGetTargetPathW(install, L"INSTALLFOLDER", executable, &length) == ERROR_SUCCESS && length &&
               length <= ARRAYSIZE(executable) - ARRAYSIZE(L"TypeThat.exe") &&
               wcscat_s(executable, L"TypeThat.exe") == 0 && InstalledCopiesClosed(executable, requestExit);
    }

    bool IsAppLog(const wchar_t* name)
    {
        SYSTEMTIME date{};
        FILETIME time{};
        wchar_t expected[ARRAYSIZE(L"TypeThat_yyyy-MM-dd.log")];
        return swscanf_s(name, L"TypeThat_%4hu-%2hu-%2hu", &date.wYear, &date.wMonth, &date.wDay) == 3 &&
               SystemTimeToFileTime(&date, &time) &&
               swprintf_s(expected, L"TypeThat_%04u-%02u-%02u.log", date.wYear, date.wMonth, date.wDay) > 0 &&
               wcscmp(name, expected) == 0;
    }

    bool Missing(DWORD error)
    {
        return error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND;
    }

    bool RemoveIfEmpty(const std::wstring& folder)
    {
        return RemoveDirectoryW(folder.c_str()) || GetLastError() == ERROR_DIR_NOT_EMPTY;
    }

    bool RemoveOwnedFiles(const std::wstring& folder, bool logs)
    {
        const auto attributes = GetFileAttributesW(folder.c_str());
        if (attributes == INVALID_FILE_ATTRIBUTES)
        {
            return Missing(GetLastError());
        }
        if ((attributes & FILE_ATTRIBUTE_REPARSE_POINT) || !(attributes & FILE_ATTRIBUTE_DIRECTORY))
        {
            return false;
        }

        WIN32_FIND_DATAW file{};
        const auto search = FindFirstFileW((folder + L"\\*").c_str(), &file);
        if (search == INVALID_HANDLE_VALUE)
        {
            return Missing(GetLastError());
        }
        bool removed = true;
        do
        {
            const auto name = file.cFileName;
            const bool emptyLock = file.nFileSizeHigh == 0 && file.nFileSizeLow == 0 && wcscmp(name, L"library.lock") == 0;
            if (logs ? IsAppLog(name) : wcscmp(name, L"library.json") == 0 || wcscmp(name, L"picker.json") == 0 || emptyLock)
            {
                if ((file.dwFileAttributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) ||
                    !DeleteFileW((folder + L"\\" + name).c_str()))
                {
                    removed = false;
                }
            }
        } while (FindNextFileW(search, &file));
        const auto error = GetLastError();
        FindClose(search);
        return removed && error == ERROR_NO_MORE_FILES && RemoveIfEmpty(folder);
    }

    bool RemoveSettings(const std::wstring& root)
    {
        const auto path = root + L"\\settings.json";
        const auto attributes = GetFileAttributesW(path.c_str());
        if (attributes == INVALID_FILE_ATTRIBUTES)
        {
            return Missing(GetLastError());
        }
        return !(attributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) && DeleteFileW(path.c_str());
    }

    bool RemoveData()
    {
        wchar_t local[MAX_PATH];
        if (SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA | CSIDL_FLAG_DONT_VERIFY, nullptr, SHGFP_TYPE_CURRENT, local) != S_OK)
        {
            return false;
        }
        const auto root = std::wstring(local) + L"\\TypeThat";
        const auto attributes = GetFileAttributesW(root.c_str());
        if (attributes == INVALID_FILE_ATTRIBUTES)
        {
            return Missing(GetLastError());
        }
        if ((attributes & FILE_ATTRIBUTE_REPARSE_POINT) || !(attributes & FILE_ATTRIBUTE_DIRECTORY))
        {
            return false;
        }
        const bool library = RemoveOwnedFiles(root + L"\\Library", false);
        const bool logs = RemoveOwnedFiles(root + L"\\Logs", true);
        const bool settings = RemoveSettings(root);
        return library && logs && settings && RemoveIfEmpty(root);
    }
}

using namespace setup;

extern "C" __declspec(dllexport) UINT __stdcall CloseTypeThat(MSIHANDLE install)
{
    if (AppClosed(install, true))
    {
        return ERROR_SUCCESS;
    }

    Message(install, INSTALLMESSAGE_ERROR | MB_ICONWARNING,
            L"TypeThat is still running. Save your changes, choose Exit from the TypeThat tray menu, then try uninstalling again.");
    return ERROR_INSTALL_FAILURE;
}

extern "C" __declspec(dllexport) UINT __stdcall RequireClosed(MSIHANDLE install)
{
    if (AppClosed(install, false))
    {
        return ERROR_SUCCESS;
    }
    Message(install, INSTALLMESSAGE_ERROR | MB_ICONWARNING,
            L"Save your changes and choose Exit from the TypeThat tray menu before continuing setup.");
    return ERROR_INSTALL_FAILURE;
}

extern "C" __declspec(dllexport) UINT __stdcall OfferDataRemoval(MSIHANDLE install)
{
    if (Message(install, INSTALLMESSAGE_USER | MB_YESNO | MB_DEFBUTTON2 | MB_ICONWARNING,
                L"Permanently delete your saved texts, folders, pins, recent list, TypeThat settings and logs from this PC?\n\n"
                L"Your exported backups will stay on this PC.") == IDYES && !RemoveData())
    {
        Message(install, INSTALLMESSAGE_WARNING | MB_ICONWARNING,
                L"TypeThat was uninstalled, but some data could not be removed. Check settings.json and the Library and Logs folders in %LOCALAPPDATA%\\TypeThat.");
    }
    return ERROR_SUCCESS;
}
