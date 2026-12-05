// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.PowerToys.Settings.UI.Library;
using Microsoft.PowerToys.Settings.UI.Library.HotkeyConflicts;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;
using TypeThat.Windows;
using WinUIEx;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private int _shortcutCheck;
        private object _shortcutDescription;
        private object _typingOptionsDescription;

        private static TextShortcut ToTextShortcut(HotkeySettings shortcut) => shortcut is null || shortcut.Code == 0
            ? null
            : new TextShortcut(
                (shortcut.Alt ? 1u : 0) | (shortcut.Ctrl ? 2u : 0) | (shortcut.Shift ? 4u : 0) | (shortcut.Win ? 8u : 0),
                checked((uint)shortcut.Code));

        private static bool IsOtherUtility(ModuleHotkeyData conflict) =>
            !string.IsNullOrEmpty(conflict.ModuleName) &&
            !string.Equals(conflict.ModuleName, "System", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(conflict.ModuleName, TypeThatSettings.ModuleName, StringComparison.OrdinalIgnoreCase);

        // The estimate replaces the expander's description, where PowerToys shows a setting's current state. Without text,
        // the original description returns.
        private void UpdateTypingEstimate()
        {
            var content = ContentBox.Text;
            _typingOptionsDescription ??= TypingOptionsExpander.Description;
            if (KeyDrivenToggle.IsOn)
            {
                var partCount = TextParts.Split(content).Length;
                TypingOptionsExpander.Description = partCount > 1
                    ? string.Format(CultureInfo.CurrentCulture, GetString("TypingFollowsKeysParts"), partCount)
                    : GetString("TypingFollowsKeys");
                return;
            }

            if (content.Length == 0)
            {
                TypingOptionsExpander.Description = _typingOptionsDescription;
                return;
            }

            var delay = DelayBox.Value;
            delay = double.IsFinite(delay) ? Math.Clamp(delay, 0, 10) : 0;
            var speed = (int)Math.Clamp(SpeedSlider.Value, 20, SavedText.MaxWordsPerMinute);

            // Each part of a text in parts waits the delay before typing.
            var parts = TextParts.Split(content);
            var total = parts.Aggregate(TimeSpan.Zero, (sum, part) => sum + TypingPlan.EstimateTypingTime(part, speed, NaturalPausesToggle.IsOn) + TimeSpan.FromSeconds(delay));
            TypingOptionsExpander.Description = (parts.Length > 1, delay > 0) switch
            {
                (true, true) => string.Format(CultureInfo.CurrentCulture, GetString("TypingEstimatePartsWithDelay"), parts.Length, FormatDuration(total), delay),
                (true, false) => string.Format(CultureInfo.CurrentCulture, GetString("TypingEstimateParts"), parts.Length, FormatDuration(total)),
                (false, true) => string.Format(CultureInfo.CurrentCulture, GetString("TypingEstimateWithDelay"), FormatDuration(total), delay),
                _ => string.Format(CultureInfo.CurrentCulture, GetString("TypingEstimate"), FormatDuration(total)),
            };
        }

        // A finished preview reports its time in the status bar and keeps it in the preview card's description until the
        // next preview or an edit, so it can be compared with the estimate after the message fades.
        private void ShowPreviewFinished(TimeSpan typing, TimeSpan paused)
        {
            var time = FormatPreviewTime(typing, paused);
            ShowStatus(string.Format(CultureInfo.CurrentCulture, GetString("PreviewFinished"), time), InfoBarSeverity.Success, dismiss: true);
            ShowLastPreviewTime(string.Format(CultureInfo.CurrentCulture, GetString("LastPreview"), time));
        }

        private void ShowLastPreviewTime(string message)
        {
            _lastPreviewTime = message;
            UpdatePreviewDescription();
        }

        // While a preview plays or is paused, the card's description shows its keys instead of the last time.
        private void UpdatePreviewDescription()
        {
            _previewDescription ??= PreviewExpander.Description;
            PreviewExpander.Description = _previewKeyPresses is not null ? GetString("PreviewKeysDriven")
                : _preview is not null || _pausedPreview is not null ? GetString("PreviewKeys")
                : _lastPreviewTime ?? (KeyDrivenToggle.IsOn ? GetString("PreviewKeyDriven") : _previewDescription);
        }

        // Speed, natural pauses and the start delay don't apply when key presses drive typing.
        private void UpdateKeyDrivenOptions()
        {
            var timed = !KeyDrivenToggle.IsOn;
            SpeedCard.IsEnabled = timed;
            PausesCard.IsEnabled = timed;
            DelayCard.IsEnabled = timed;
            UpdatePreviewDescription();
        }

        private string FormatPreviewTime(TimeSpan typing, TimeSpan paused)
        {
            var hasDelay = _previewDelaySeconds > 0;
            var hasPause = paused.TotalSeconds >= 0.5;
            return (hasDelay, hasPause) switch
            {
                (true, true) => string.Format(CultureInfo.CurrentCulture, GetString("PreviewTimeWithDelayAndPause"), FormatDuration(typing), _previewDelaySeconds, FormatDuration(paused)),
                (true, false) => string.Format(CultureInfo.CurrentCulture, GetString("PreviewTimeWithDelay"), FormatDuration(typing), _previewDelaySeconds),
                (false, true) => string.Format(CultureInfo.CurrentCulture, GetString("PreviewTimeWithPause"), FormatDuration(typing), FormatDuration(paused)),
                _ => FormatDuration(typing),
            };
        }

        private string FormatDuration(TimeSpan duration)
        {
            var seconds = Math.Max(1, (long)Math.Round(duration.TotalSeconds, MidpointRounding.AwayFromZero));
            if (seconds < 60)
            {
                return FormatUnit(seconds, "Second");
            }

            if (seconds < 3600)
            {
                return seconds % 60 == 0
                    ? FormatUnit(seconds / 60, "Minute")
                    : string.Format(CultureInfo.CurrentCulture, GetString("DurationPair"), FormatUnit(seconds / 60, "Minute"), FormatUnit(seconds % 60, "Second"));
            }

            var minutes = (seconds + 30) / 60;
            return minutes % 60 == 0
                ? FormatUnit(minutes / 60, "Hour")
                : string.Format(CultureInfo.CurrentCulture, GetString("DurationPair"), FormatUnit(minutes / 60, "Hour"), FormatUnit(minutes % 60, "Minute"));
        }

        private string FormatUnit(long count, string unit) =>
            string.Format(CultureInfo.CurrentCulture, GetString("Duration" + unit + (count == 1 ? string.Empty : "s")), count);

        // Text shortcuts are registered by the TypeThat app rather than PowerToys Runner, so Runner's conflict
        // detection doesn't know them. Check the picker, other texts and Windows here, and ask Runner about
        // shortcuts that other PowerToys utilities use.
        private void UpdateShortcutConflict()
        {
            var check = ++_shortcutCheck;
            TextShortcut shortcut;
            try
            {
                shortcut = ReadShortcut();
            }
            catch (OverflowException)
            {
                shortcut = null;
            }

            if (shortcut is null)
            {
                ShowShortcutConflict(null);
                return;
            }

            TextShortcutConflict conflict = null;
            try
            {
                conflict = TextShortcutConflict.Find(Texts, _editingId, shortcut, ToTextShortcut(ViewModel.ActivationShortcut), IsShortcutAvailable);
            }
            catch (Exception exception) when (exception is ArgumentException or Win32Exception or OverflowException)
            {
                LogDiagnostic(exception, "ShortcutConflictCheckFailed");
            }

            ShowShortcutConflict(conflict);
            if (conflict?.Source is TextShortcutConflict.Kind.Picker or TextShortcutConflict.Kind.Text)
            {
                return;
            }

            var settings = TextShortcutControl.HotkeySettings;
            HotkeyConflictHelper.CheckHotkeyConflict(
                new HotkeySettings(settings.Win, settings.Ctrl, settings.Alt, settings.Shift, settings.Code),
                ShellPage.SendDefaultIPCMessage,
                (hasConflict, response) => DispatcherQueue.TryEnqueue(() =>
                {
                    if (check == _shortcutCheck && hasConflict && response.AllConflicts.Any(IsOtherUtility))
                    {
                        ShowShortcutConflict(new TextShortcutConflict(TextShortcutConflict.Kind.PowerToys));
                    }
                }));
        }

        private bool IsShortcutAvailable(TextShortcut shortcut)
        {
            if (_window is null)
            {
                return true;
            }

            using var probe = new TextShortcutRegistry(_window.GetWindowHandle());
            return probe.IsAvailable(shortcut);
        }

        private void ShowShortcutConflict(TextShortcutConflict conflict)
        {
            var message = conflict?.Source switch
            {
                TextShortcutConflict.Kind.Picker => GetString("ShortcutUsedByPicker"),
                TextShortcutConflict.Kind.Text => string.Format(CultureInfo.CurrentCulture, GetString("ShortcutUsedByText"), conflict.TextName),
                TextShortcutConflict.Kind.PowerToys => GetString("ShortcutUsedByUtility"),
                TextShortcutConflict.Kind.Windows => GetString("ShortcutUsedByWindows"),
                _ => null,
            };
            _shortcutDescription ??= TextShortcutCard.Description;
            TextShortcutCard.Description = message ?? _shortcutDescription;
            if (TextShortcutControl.HotkeySettings is HotkeySettings settings)
            {
                settings.ConflictDescription = message;
                settings.HasConflict = message is not null;
            }
        }
    }
}
