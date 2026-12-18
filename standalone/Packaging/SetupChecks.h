// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#pragma once
#include <string>

namespace setup
{
    bool AppFolder(std::wstring& path);
    bool WritableDestination(const std::wstring& folder, size_t longestFile);
    bool InstalledCopiesClosed(const wchar_t* executable, bool requestExit);
    bool RemoveData();
    bool Missing(DWORD error);
    constexpr wchar_t DataRemovalWarning[] =
        L"TypeThat was uninstalled, but some data could not be removed. Check settings.json and the Library and Logs folders in %LOCALAPPDATA%\\TypeThat.";
}
