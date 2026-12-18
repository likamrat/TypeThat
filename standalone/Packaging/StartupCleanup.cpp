// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#include <windows.h>
#include <msiquery.h>

extern "C" __declspec(dllexport) UINT __stdcall CancelSetup(MSIHANDLE)
{
    return ERROR_INSTALL_USEREXIT;
}

extern "C" __declspec(dllexport) UINT __stdcall RemoveStartup(MSIHANDLE install)
{
    // StartupRegistration caps the complete command at 260 characters.
    wchar_t expected[261]{};
    DWORD length = ARRAYSIZE(expected);
    const auto result = MsiGetPropertyW(install, L"CustomActionData", expected, &length);
    if (result == ERROR_MORE_DATA)
    {
        return ERROR_SUCCESS;
    }
    if (result != ERROR_SUCCESS || !length)
    {
        return ERROR_INSTALL_FAILURE;
    }

    HKEY user{};
    if (RegOpenCurrentUser(KEY_READ, &user) != ERROR_SUCCESS)
    {
        return ERROR_INSTALL_FAILURE;
    }
    HKEY run{};
    auto status = RegOpenKeyExW(user, L"Software\\Microsoft\\Windows\\CurrentVersion\\Run", 0,
                                KEY_QUERY_VALUE | KEY_SET_VALUE | KEY_WOW64_64KEY, &run);
    if (status == ERROR_ACCESS_DENIED)
    {
        // A read-only Run key should not block removal when there is nothing of ours to delete.
        status = RegOpenKeyExW(user, L"Software\\Microsoft\\Windows\\CurrentVersion\\Run", 0,
                               KEY_QUERY_VALUE | KEY_WOW64_64KEY, &run);
    }
    RegCloseKey(user);
    if (status != ERROR_SUCCESS)
    {
        return status == ERROR_FILE_NOT_FOUND ? ERROR_SUCCESS : ERROR_INSTALL_FAILURE;
    }

    wchar_t actual[ARRAYSIZE(expected)]{};
    DWORD bytes = sizeof(actual);
    status = RegGetValueW(run, nullptr, L"TypeThat", RRF_RT_REG_SZ | RRF_NOEXPAND, nullptr, actual, &bytes);
    if (status == ERROR_SUCCESS && bytes == (length + 1) * sizeof(wchar_t) &&
        CompareStringOrdinal(actual, length, expected, length, TRUE) == CSTR_EQUAL)
    {
        status = RegDeleteValueW(run, L"TypeThat");
    }
    RegCloseKey(run);
    return status == ERROR_SUCCESS || status == ERROR_FILE_NOT_FOUND || status == ERROR_MORE_DATA ||
                   status == ERROR_UNSUPPORTED_TYPE
               ? ERROR_SUCCESS
               : ERROR_INSTALL_FAILURE;
}
