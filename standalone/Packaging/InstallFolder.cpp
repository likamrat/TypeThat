// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#include <windows.h>
#include <msiquery.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <algorithm>
#include <string>
#include "SetupChecks.h"

namespace setup
{
    template<size_t N>
    bool Property(MSIHANDLE install, const wchar_t* name, wchar_t (&value)[N])
    {
        DWORD length = N;
        return MsiGetPropertyW(install, name, value, &length) == ERROR_SUCCESS;
    }

    bool AppFolder(std::wstring& path)
    {
        if (path.size() < 3 || !iswalpha(path[0]) || path[1] != L':' || path[2] != L'\\' ||
            path.find_first_of(L"<>:\"/|?*", 2) != std::wstring::npos)
        {
            return false;
        }
        if (path.back() != L'\\')
        {
            path += L'\\';
        }
        for (size_t begin = 3; begin < path.size();)
        {
            const auto end = path.find(L'\\', begin);
            if (end == begin || path[end - 1] == L'.' || path[end - 1] == L' ')
            {
                return false;
            }
            begin = end + 1;
        }
        const auto leaf = path.find_last_of(L'\\', path.size() - 2) + 1;
        if (_wcsicmp(path.c_str() + leaf, L"TypeThat\\") != 0)
        {
            path += L"TypeThat\\";
        }
        return true;
    }

    bool WritableDestination(const std::wstring& folder, size_t longestFile)
    {
        wchar_t local[MAX_PATH];
        if (folder.size() + longestFile >= MAX_PATH ||
            folder.size() + wcslen(L"\"TypeThat.exe\" --background") > 260 ||
            GetDriveTypeW(folder.substr(0, 3).c_str()) != DRIVE_FIXED ||
            SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA | CSIDL_FLAG_DONT_VERIFY, nullptr, SHGFP_TYPE_CURRENT, local) != S_OK)
        {
            return false;
        }

        const std::wstring data = std::wstring(local) + L"\\TypeThat\\";
        if (_wcsnicmp(folder.c_str(), data.c_str(), (std::min)(folder.size(), data.size())) == 0)
        {
            return false;
        }

        // Check the real parent without creating a folder or a probe file before Install.
        std::wstring parent = folder.substr(0, 3);
        for (size_t end = folder.find(L'\\', 3); end != std::wstring::npos; end = folder.find(L'\\', end + 1))
        {
            const auto candidate = folder.substr(0, end);
            const auto attributes = GetFileAttributesW(candidate.c_str());
            if (attributes == INVALID_FILE_ATTRIBUTES)
            {
                if (GetLastError() != ERROR_FILE_NOT_FOUND && GetLastError() != ERROR_PATH_NOT_FOUND)
                {
                    return false;
                }
                break;
            }
            if (!(attributes & FILE_ATTRIBUTE_DIRECTORY) || (attributes & FILE_ATTRIBUTE_REPARSE_POINT))
            {
                return false;
            }
            parent = candidate;
        }
        const bool exists = parent.size() + 1 == folder.size();
        if (exists && !PathIsDirectoryEmptyW(parent.c_str()))
        {
            return false;
        }
        const auto handle = CreateFileW(parent.c_str(), FILE_ADD_SUBDIRECTORY | (exists ? FILE_ADD_FILE : 0),
                                        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING,
                                        FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
        if (handle == INVALID_HANDLE_VALUE)
        {
            return false;
        }
        CloseHandle(handle);
        return true;
    }

    bool ChooseFolder(MSIHANDLE install)
    {
        wchar_t input[MAX_PATH]{};
        wchar_t longest[12]{};
        DWORD length = ARRAYSIZE(input);
        if (!Property(install, L"LongestFile", longest) || !*longest ||
            MsiGetTargetPathW(install, L"INSTALLFOLDER", input, &length) != ERROR_SUCCESS)
        {
            return false;
        }
        std::wstring folder(input);
        if (!AppFolder(folder) || !WritableDestination(folder, wcstoul(longest, nullptr, 10)))
        {
            return false;
        }
        return MsiSetTargetPathW(install, L"INSTALLFOLDER", folder.c_str()) == ERROR_SUCCESS;
    }
}

extern "C" __declspec(dllexport) UINT __stdcall ValidateFolder(MSIHANDLE install)
{
    if (setup::ChooseFolder(install))
    {
        return ERROR_SUCCESS;
    }
    PMSIHANDLE record = MsiCreateRecord(0);
    MsiRecordSetStringW(record, 0, L"Choose a writable local folder separate from your saved texts. The TypeThat folder must be new or empty.");
    MsiProcessMessage(install, INSTALLMESSAGE_ERROR, record);
    return ERROR_INSTALL_FAILURE;
}

// Resolve the registered location before either sequence costs files, including repair and removal.
extern "C" __declspec(dllexport) UINT __stdcall FindInstallation(MSIHANDLE install)
{
    const auto installed = MsiEvaluateConditionW(install, L"Installed");
    wchar_t product[39]{};
    wchar_t location[MAX_PATH]{};
    DWORD length = ARRAYSIZE(location);
    if ((installed != MSICONDITION_TRUE && installed != MSICONDITION_FALSE) ||
        !setup::Property(install, installed == MSICONDITION_TRUE ? L"ProductCode" : L"WIX_UPGRADE_DETECTED", product) ||
        !*product || MsiGetProductInfoW(product, L"InstallLocation", location, &length) != ERROR_SUCCESS || !length ||
        MsiSetPropertyW(install, L"INSTALLFOLDER", location) != ERROR_SUCCESS)
    {
        return ERROR_INSTALL_FAILURE;
    }
    return ERROR_SUCCESS;
}
