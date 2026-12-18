// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable enable

using System;
using System.Globalization;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;
using Windows.System;
using Windows.UI.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private TextShortcut? _textShortcut;
        private bool _capturingShortcut;

        private void ShowShortcut(Button button, TextShortcut? shortcut)
        {
            var picker = button == PickerShortcutControl;
            var header = EditorStrings.GetString(picker ? "TypeThat_PickerShortcutControl_Header" : "TypeThatLibrary_ShortcutControl_Header");
            var value = shortcut?.ToString() ?? GetString("UnassignedShortcut");
            AutomationProperties.SetName(button, string.Format(CultureInfo.CurrentCulture, GetString("ShortcutValue"), header, value));
            SetCommandHelp(button, picker ? "ChangePickerShortcutTip" : "ShortcutControl_Tooltip");

            var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            if (shortcut is null)
            {
                keys.Children.Add(new TextBlock { Text = value });
            }
            else
            {
                var template = (DataTemplate)Resources["ShortcutKeyTemplate"];
                foreach (var key in value.Split(" + ", StringSplitOptions.None))
                {
                    keys.Children.Add(new ContentPresenter { Content = key, ContentTemplate = template });
                }
            }

            keys.Children.Add(new FontIcon { Glyph = "\uE70F", FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
            button.Content = keys;
        }

        private async void ChangeShortcut_Click(object sender, RoutedEventArgs e)
        {
            if (!CanSave)
            {
                return;
            }

            var button = (Button)sender;
            var forPicker = button == PickerShortcutControl;
            _capturingShortcut = true;
            try
            {
                var prefix = forPicker ? "TypeThat_PickerShortcutControl_" : "TypeThatLibrary_ShortcutControl_";
                var selected = forPicker ? _data.PickerShortcut : _textShortcut;
                var value = new TextBlock { Text = selected?.ToString() ?? GetString("UnassignedShortcut") };
                var warning = new TextBlock { TextWrapping = TextWrapping.Wrap };
                AutomationProperties.SetLiveSetting(value, AutomationLiveSetting.Polite);
                AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Assertive);
                var dialog = new ContentDialog
                {
                    Title = EditorStrings.GetString(prefix + "Header"),
                    Content = new StackPanel
                    {
                        Spacing = 12,
                        Children =
                        {
                            new TextBlock { Text = EditorStrings.GetString(prefix + "CaptureDescription"), TextWrapping = TextWrapping.Wrap },
                            value,
                            warning,
                        },
                    },
                    IsPrimaryButtonEnabled = false,
                    PrimaryButtonText = GetString("SaveShortcut"),
                    SecondaryButtonText = forPicker ? string.Empty : GetString("ClearShortcut"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Primary,
                };

                dialog.PreviewKeyDown += (_, args) =>
                {
                    if (args.Key is VirtualKey.Tab or VirtualKey.Escape or VirtualKey.Enter or VirtualKey.Space or
                        VirtualKey.Control or VirtualKey.Menu or VirtualKey.Shift or VirtualKey.LeftWindows or VirtualKey.RightWindows or
                        VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftMenu or VirtualKey.RightMenu or
                        VirtualKey.LeftShift or VirtualKey.RightShift)
                    {
                        return;
                    }

                    args.Handled = true;
                    var candidate = new TextShortcut(Modifiers(), (uint)args.Key);
                    dialog.IsPrimaryButtonEnabled = false;
                    try
                    {
                        candidate.Validate();
                    }
                    catch (ArgumentException)
                    {
                        warning.Text = GetString("InvalidShortcut");
                        return;
                    }

                    selected = candidate;
                    value.Text = selected.ToString();
                    try
                    {
                        warning.Text = ShortcutConflict(selected, forPicker) ?? string.Empty;
                        dialog.IsPrimaryButtonEnabled = warning.Text.Length == 0;
                    }
                    catch (Exception exception) when (IsExpectedError(exception))
                    {
                        _data.Log("shortcut.failed");
                        warning.Text = GetString("ShortcutConflictCheckFailed");
                    }
                };

                ContentDialogResult result;
                using (_picker.SuspendShortcuts())
                {
                    result = await ShowEditorDialogAsync(dialog);
                }

                if (result == ContentDialogResult.None)
                {
                    return;
                }

                if (forPicker)
                {
                    if (selected is null || ShortcutConflict(selected, forPicker: true) is not null)
                    {
                        Report("PickerShortcutUnavailable", InfoBarSeverity.Warning);
                        return;
                    }

                    _data.SaveSettings(_data.Enabled, selected);
                    ShowShortcut(button, _data.PickerShortcut);
                    TryNotifyLibraryChanged();
                }
                else
                {
                    _textShortcut = result == ContentDialogResult.Secondary ? null : selected;
                    ShowShortcut(button, _textShortcut);
                    EnsureDraftRow();
                }

                UpdateShortcutConflict();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "SaveSettingsFailed");
            }
            finally
            {
                _capturingShortcut = false;
                button.Focus(FocusState.Programmatic);
            }
        }

        private static uint Modifiers()
        {
            static bool Down(VirtualKey key) =>
                (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

            return (Down(VirtualKey.Menu) ? 1u : 0) | (Down(VirtualKey.Control) ? 2u : 0) |
                (Down(VirtualKey.Shift) ? 4u : 0) | (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows) ? 8u : 0);
        }
    }
}
