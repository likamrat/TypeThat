// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

// From an x64 developer prompt: cl /W4 /WX /EHsc StartupCleanupTests.cpp msi.lib shell32.lib shlwapi.lib && StartupCleanupTests.exe
#include <windows.h>
#include <msiquery.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <cassert>
#include <cwchar>
#include <string>

namespace
{
    constexpr wchar_t command[] = L"\"C:\\User Apps\\TypeThat.exe\" --background";
    const wchar_t* value;
    bool writable;
    bool deleted;
    const wchar_t* installedVersion;
    std::wstring destination;

    UINT GetCommand(MSIHANDLE, LPCWSTR property, LPWSTR output, LPDWORD size)
    {
        assert(wcscmp(property, L"CustomActionData") == 0);
        wcscpy_s(output, *size, command);
        *size = ARRAYSIZE(command) - 1;
        return ERROR_SUCCESS;
    }

    LSTATUS OpenRunKey(HKEY, LPCWSTR, DWORD, REGSAM access, PHKEY)
    {
        return !writable && (access & KEY_SET_VALUE) ? ERROR_ACCESS_DENIED : ERROR_SUCCESS;
    }

    LSTATUS ReadValue(HKEY, LPCWSTR, LPCWSTR name, DWORD, LPDWORD, void* output, LPDWORD bytes)
    {
        assert(wcscmp(name, L"TypeThat") == 0);
        if (!value)
        {
            return ERROR_FILE_NOT_FOUND;
        }
        wcscpy_s(static_cast<wchar_t*>(output), *bytes / sizeof(wchar_t), value);
        *bytes = static_cast<DWORD>((wcslen(value) + 1) * sizeof(wchar_t));
        return ERROR_SUCCESS;
    }

    LSTATUS DeleteValue(HKEY, LPCWSTR name)
    {
        assert(wcscmp(name, L"TypeThat") == 0);
        deleted = writable;
        return writable ? ERROR_SUCCESS : ERROR_ACCESS_DENIED;
    }
}

// Exercise the installer entry points without changing Windows or contacting the installer service.
#define MsiGetPropertyW GetCommand
#define RegOpenCurrentUser(access, key) ERROR_SUCCESS
#define RegOpenKeyExW OpenRunKey
#define RegCloseKey(key) ((void)(key))
#define RegGetValueW ReadValue
#define RegDeleteValueW DeleteValue
#include "..\..\Packaging\StartupCleanup.cpp"
#undef MsiGetPropertyW

namespace
{
    UINT ReadProperty(MSIHANDLE, LPCWSTR name, LPWSTR output, LPDWORD size)
    {
        const auto text = wcscmp(name, L"ProductVersion") == 0 ? L"1.0.0" : L"previous";
        wcscpy_s(output, *size, text);
        return ERROR_SUCCESS;
    }

    UINT ProductInfo(LPCWSTR, LPCWSTR name, LPWSTR output, LPDWORD size)
    {
        if (!installedVersion)
        {
            return ERROR_UNKNOWN_PRODUCT;
        }
        wcscpy_s(output, *size, wcscmp(name, L"VersionString") == 0 ? installedVersion : L"C:\\Tools\\TypeThat\\");
        return ERROR_SUCCESS;
    }

    UINT SetProperty(MSIHANDLE, LPCWSTR name, LPCWSTR text)
    {
        if (wcscmp(name, L"INSTALLFOLDER") == 0)
        {
            destination = text;
        }
        return ERROR_SUCCESS;
    }
}

#define MsiGetPropertyW ReadProperty
#define MsiGetProductInfoW ProductInfo
#define MsiSetPropertyW SetProperty
#define MsiEvaluateConditionW(install, condition) MSICONDITION_FALSE
#include "..\..\Packaging\InstallFolder.cpp"

int main()
{
    using setup::AppFolder;
    assert(RemoveStartup(0) == ERROR_SUCCESS && !deleted);
    value = L"\"C:\\Other App\\TypeThat.exe\" --background";
    assert(RemoveStartup(0) == ERROR_SUCCESS && !deleted);
    writable = true;
    assert(RemoveStartup(0) == ERROR_SUCCESS && !deleted);
    value = command;
    writable = false;
    assert(RemoveStartup(0) == ERROR_INSTALL_FAILURE && !deleted);
    writable = true;
    assert(RemoveStartup(0) == ERROR_SUCCESS && deleted);

    std::wstring tools = L"C:\\Tools";
    assert(AppFolder(tools) && tools == L"C:\\Tools\\TypeThat\\");
    assert(AppFolder(tools) && tools == L"C:\\Tools\\TypeThat\\");
    std::wstring relative = L"C:\\Tools\\..\\";
    assert(!AppFolder(relative));

    assert(FindInstallation(0) == ERROR_INSTALL_FAILURE && destination.empty());
    installedVersion = L"1.0.0";
    assert(FindInstallation(0) == ERROR_SUCCESS && destination == tools);
}
