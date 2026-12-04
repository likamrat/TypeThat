// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#include <windows.h>
#include <atomic>
#include <cmath>
#include <mutex>
#include <stdexcept>
#include <string>
#include <common/SettingsAPI/settings_objects.h>
#include <common/logger/logger.h>
#include <common/utils/elevation.h>
#include <common/utils/EventWaiter.h>
#include <common/utils/json.h>
#include <common/utils/logger_helper.h>
#include <common/utils/process_path.h>
#include <interface/powertoy_module_interface.h>

namespace
{
    constexpr wchar_t ModuleName[] = L"TypeThat";
    constexpr wchar_t PickerEvent[] = L"Local\\PowerToys.TypeThat.ShowPicker";
    constexpr wchar_t EditorEvent[] = L"Local\\PowerToys.TypeThat.ShowEditor";
    constexpr wchar_t ShutdownEvent[] = L"Local\\PowerToys.TypeThat.Shutdown";
    constexpr wchar_t AppPickerEvent[] = L"Local\\PowerToys.TypeThat.App.ShowPicker";
    constexpr wchar_t AppLibraryChangedEvent[] = L"Local\\PowerToys.TypeThat.App.LibraryChanged";
    constexpr wchar_t InstanceMutex[] = L"Local\\PowerToys.TypeThat.Internal";
}

class TypeThatModule final : public PowertoyModuleIface
{
    std::atomic_bool m_enabled = false;
    Hotkey m_hotkey{ false, true, false, true, 'T' };
    wil::unique_handle m_picker;
    wil::unique_handle m_editor;
    wil::unique_handle m_shutdown;
    wil::unique_handle m_appPicker;
    wil::unique_handle m_appLibraryChanged;
    EventWaiter m_pickerWaiter;
    EventWaiter m_editorWaiter;
    std::mutex m_launchMutex;

    void open_settings()
    {
        const auto folder = get_module_folderpath();
        if (!RunNonElevatedEx(folder + L"\\PowerToys.exe", L"--open-settings=TypeThat", folder))
        {
            Logger::error(L"TypeThat operation.failed operation=OpenSettings");
        }
    }

    void dispatch_request(HANDLE request)
    {
        std::scoped_lock lock{ m_launchMutex };
        if (!m_enabled)
        {
            return;
        }
        wil::unique_handle instance{ OpenMutexW(SYNCHRONIZE, FALSE, InstanceMutex) };
        if (!instance)
        {
            if (GetLastError() != ERROR_FILE_NOT_FOUND)
            {
                Logger::error(L"TypeThat operation.failed operation=CheckInstance native={}", GetLastError());
                return;
            }
            auto folder = get_module_folderpath() + L"\\WinUI3Apps";
            auto executable = folder + L"\\PowerToys.TypeThat.exe";
            auto data = folder + L"\\TypeThat.LocalData";
            auto arguments = L"--background --data-directory \"" + data + L"\"";
            if (!RunNonElevatedEx(executable, arguments, folder))
            {
                Logger::error(L"TypeThat operation.failed operation=LaunchApp");
                return;
            }
            Logger::info(L"TypeThat app.launch");
        }
        if (request && m_enabled && !SetEvent(request))
        {
            Logger::error(L"TypeThat operation.failed operation=SignalApp native={}", GetLastError());
        }
    }

    bool has_text_shortcuts() const
    {
        const auto directory = get_module_folderpath() + L"\\WinUI3Apps\\TypeThat.LocalData\\";
        const auto connection = directory + L"connected-library.json";
        if (GetFileAttributesW(connection.c_str()) != INVALID_FILE_ATTRIBUTES)
        {
            const auto state = json::from_file(connection);
            try
            {
                // A shared library needs its own background refresh even before it has shortcuts.
                if (state && state->GetNamedBoolean(L"Active"))
                {
                    return true;
                }
            }
            catch (const winrt::hresult_error& error)
            {
                Logger::error(L"TypeThat operation.failed operation=ReadSharedSelection hresult={:#010x}", static_cast<uint32_t>(error.code().value));
                return true;
            }
        }

        const auto path = directory + L"library.json";
        if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES)
        {
            const auto error = GetLastError();
            if (error != ERROR_FILE_NOT_FOUND && error != ERROR_PATH_NOT_FOUND)
            {
                Logger::error(L"TypeThat operation.failed operation=AccessLibrary native={}", error);
            }
            return false;
        }
        const auto library = json::from_file(path);
        if (!library)
        {
            Logger::error(L"TypeThat operation.failed operation=ReadLibrary");
            return false;
        }
        try
        {
            for (const auto& value : library->GetNamedArray(L"Texts"))
            {
                const auto text = value.GetObject();
                if (text.HasKey(L"Shortcut") && text.GetNamedValue(L"Shortcut").ValueType() == json::JsonValueType::Object)
                {
                    return true;
                }
            }
        }
        catch (const winrt::hresult_error& error)
        {
            Logger::error(L"TypeThat operation.failed operation=ParseLibrary hresult={:#010x}", static_cast<uint32_t>(error.code().value));
        }
        return false;
    }

    Hotkey parse_hotkey(PowerToysSettings::PowerToyValues& values) const
    {
        if (auto property = values.get_json(L"activation_shortcut"))
        {
            auto value = *property;
            auto code = value.GetNamedNumber(L"code");
            if (!std::isfinite(code) || code < 0 || code > 255 || std::floor(code) != code)
            {
                throw std::invalid_argument("Invalid TypeThat shortcut key.");
            }
            Hotkey hotkey{
                value.GetNamedBoolean(L"win"),
                value.GetNamedBoolean(L"ctrl"),
                value.GetNamedBoolean(L"shift"),
                value.GetNamedBoolean(L"alt"),
                static_cast<unsigned char>(code)
            };
            if (code != 0 && !hotkey.win && !hotkey.ctrl && !hotkey.alt)
            {
                throw std::invalid_argument("TypeThat requires a shortcut modifier.");
            }
            return hotkey;
        }
        return m_hotkey;
    }

public:
    TypeThatModule()
    {
        LoggerHelpers::init_logger(ModuleName, L"ModuleInterface", "TypeThat");
        Logger::info(L"TypeThat module.load version={}", get_product_version());
        try
        {
            auto values = PowerToysSettings::PowerToyValues::load_from_settings_file(ModuleName);
            m_hotkey = parse_hotkey(values);
        }
        catch (const winrt::hresult_error& error)
        {
            Logger::warn(L"TypeThat operation.failed operation=LoadSettings hresult={:#010x}", static_cast<uint32_t>(error.code().value));
        }
        catch (const std::exception& error)
        {
            Logger::warn("TypeThat operation.failed operation=LoadSettings reason=\"{}\"", error.what());
        }
    }

    const wchar_t* get_name() override { return ModuleName; }
    const wchar_t* get_key() override { return ModuleName; }
    bool is_enabled_by_default() const override { return false; }
    bool is_enabled() override { return m_enabled; }

    bool get_config(wchar_t* buffer, int* size) override
    {
        PowerToysSettings::Settings settings(nullptr, ModuleName);
        return settings.serialize_to_buffer(buffer, size);
    }

    void set_config(const wchar_t* config) override
    {
        try
        {
            auto values = PowerToysSettings::PowerToyValues::from_json_string(config, ModuleName);
            const auto hotkey = parse_hotkey(values);
            values.save_to_settings_file();
            m_hotkey = hotkey;
            Logger::info(L"TypeThat shortcut.set kind=picker enabled={}", hotkey.key != 0);
        }
        catch (const winrt::hresult_error& error)
        {
            Logger::error(L"TypeThat operation.refused operation=SetConfig hresult={:#010x}", static_cast<uint32_t>(error.code().value));
        }
        catch (const std::exception& error)
        {
            Logger::error("TypeThat operation.refused operation=SetConfig reason=\"{}\"", error.what());
        }
    }

    std::optional<HotkeyEx> GetHotkeyEx() override
    {
        if (m_hotkey.key == 0)
        {
            return std::nullopt;
        }
        const auto modifiers = static_cast<WORD>(
            (m_hotkey.win ? MOD_WIN : 0) |
            (m_hotkey.ctrl ? MOD_CONTROL : 0) |
            (m_hotkey.shift ? MOD_SHIFT : 0) |
            (m_hotkey.alt ? MOD_ALT : 0));
        return HotkeyEx{ modifiers, m_hotkey.key, 0 };
    }

    void OnHotkeyEx() override
    {
        if (m_enabled && !SetEvent(m_picker.get()))
        {
            Logger::error(L"TypeThat operation.failed operation=SignalPicker native={}", GetLastError());
        }
    }

    void call_custom_action(const wchar_t* action) override
    {
        try
        {
            auto values = PowerToysSettings::CustomActionObject::from_json_string(action);
            if (m_enabled && values.get_name() == L"LibraryChanged")
            {
                wil::unique_handle instance{ OpenMutexW(SYNCHRONIZE, FALSE, InstanceMutex) };
                if (instance || has_text_shortcuts())
                {
                    dispatch_request(m_appLibraryChanged.get());
                }
            }
        }
        catch (const winrt::hresult_error& error)
        {
            Logger::error(L"TypeThat operation.refused operation=CustomAction hresult={:#010x}", static_cast<uint32_t>(error.code().value));
        }
    }

    void enable() override
    {
        if (m_enabled)
        {
            return;
        }
        m_picker.reset(CreateDefaultEvent(PickerEvent));
        m_editor.reset(CreateDefaultEvent(EditorEvent));
        m_shutdown.reset(CreateDefaultEvent(ShutdownEvent));
        m_appPicker.reset(CreateDefaultEvent(AppPickerEvent));
        m_appLibraryChanged.reset(CreateDefaultEvent(AppLibraryChangedEvent));
        if (!m_picker || !m_editor || !m_shutdown || !m_appPicker || !m_appLibraryChanged)
        {
            Logger::error(L"TypeThat operation.failed operation=CreateEvents native={}", GetLastError());
            return;
        }
        ResetEvent(m_shutdown.get());
        ResetEvent(m_picker.get());
        ResetEvent(m_editor.get());
        ResetEvent(m_appPicker.get());
        ResetEvent(m_appLibraryChanged.get());
        m_enabled = true;
        const auto listen = [this](HANDLE request, DWORD error) {
            if (error == ERROR_SUCCESS)
            {
                dispatch_request(request);
            }
            else
            {
                Logger::error(L"TypeThat operation.failed operation=PickerListener native={}", error);
            }
        };
        if (!m_pickerWaiter.start(PickerEvent, [this, listen](DWORD error) { listen(m_appPicker.get(), error); }) ||
            !m_editorWaiter.start(EditorEvent, [this](DWORD error) {
                if (error == ERROR_SUCCESS && m_enabled)
                {
                    open_settings();
                }
                else if (error != ERROR_SUCCESS)
                {
                    Logger::error(L"TypeThat operation.failed operation=SettingsListener native={}", error);
                }
            }))
        {
            m_enabled = false;
            m_pickerWaiter.stop();
            m_editorWaiter.stop();
            Logger::error(L"TypeThat operation.failed operation=StartListeners");
            return;
        }
        Logger::info(L"TypeThat module.enable");
        if (has_text_shortcuts())
        {
            dispatch_request(nullptr);
        }
    }

    void disable() override
    {
        const bool wasEnabled = m_enabled.exchange(false);
        m_pickerWaiter.stop();
        m_editorWaiter.stop();
        if (wasEnabled)
        {
            Logger::info(L"TypeThat module.disable");
        }
        if (wasEnabled && !SetEvent(m_shutdown.get()))
        {
            Logger::error(L"TypeThat operation.failed operation=SignalShutdown native={}", GetLastError());
        }
    }

    void destroy() override
    {
        disable();
        delete this;
    }
};

extern "C" __declspec(dllexport) PowertoyModuleIface* __cdecl powertoy_create()
{
    return new TypeThatModule();
}
