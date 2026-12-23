// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#pragma once
#include <windows.h>
#include <msiquery.h>
#include <atomic>
#include <string>

namespace setup
{
    enum class Wizard { Internal, Install, Uninstall };
    enum class Mode { Fresh, Replace, Update, Repair, Newer, Uninstall };
    enum class Result { Unknown, Succeeded, Failed };
    enum class DataOutcome { Kept, Deleted, Incomplete };
    enum class Page { Ready, About, Folder, Existing, Running, Progress, Complete, Error };
    enum Control { Title = 100, Intro, Hint, Notices, Path, Browse, Destination, Open, Bar, Back, CloseApp, FolderLabel, ChangeFolder, License, KeepData, DeleteData };
    constexpr UINT Refresh = WM_APP + 1;
    constexpr UINT EndSetup = WM_APP + 2;

    Wizard ChooseWizard(DWORD level, const wchar_t* remove, bool reinstall, bool upgrading);
    Mode ChooseMode(const wchar_t* product, const wchar_t* installed, DWORD currentVersion, DWORD installedVersion);
    UINT FitDpi(UINT dpi, int availableWidth, int availableHeight);

    struct Progress
    {
        long long total{}, position{};
        int increment{}, direction{ 1 };
        void Change(int kind, int ticks, int flag);
        void ActionData();
        int Percent() const;
    };

    struct Setup
    {
        Mode mode{ Mode::Fresh };
        std::wstring product, folder;
        DWORD longest{};
        HANDLE ready{}, thread{};
        HWND window{};
        std::atomic<bool> cancel{ false }, canCancel{ true };
        std::atomic<int> percent{ 0 };
        std::atomic<const wchar_t*> status{ L"Preparing setup..." };
        Progress progress;
        Result result{ Result::Unknown };
        bool rolledBack{}, notInstalled{}, launch{};
        std::atomic<bool> deleteData{ false };
        DataOutcome dataOutcome{ DataOutcome::Kept };
        Page page{ Page::Ready };
        UINT dpi{ 96 };
        HFONT heading{}, body{}, emphasis{};
        HICON icon{}, smallIcon{};
        bool contrast{};

        int Message(UINT type, MSIHANDLE record);
        bool Confirmed(const std::wstring& registeredFolder, DWORD executableAttributes) const;
        bool NotInstalled(INSTALLSTATE state, DWORD shortcutError) const;
        bool FinishRemoval(INSTALLSTATE state, DWORD fileError, bool (*removeData)());
        void Show(Page next);
        void Layout();
        void Command(int id);
        void RefreshProgress();
    };

    INT_PTR CALLBACK Dialog(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    DWORD WINAPI RunWizard(void* context);
}
