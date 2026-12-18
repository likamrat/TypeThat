// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System;
using System.Globalization;
using System.Linq;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private object _shortcutDescription;
        private object _typingOptionsDescription;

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
            var speed = (int)Math.Clamp(SpeedSlider.Value, SavedText.MinWordsPerMinute, SavedText.MaxWordsPerMinute);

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

        private void UpdateShortcutConflict()
        {
            _shortcutDescription ??= TextShortcutCard.Description;
            try
            {
                var message = ShortcutConflict(_textShortcut, forPicker: false);
                TextShortcutCard.Description = message ?? _shortcutDescription;
                AutomationProperties.SetHelpText(TextShortcutControl, message ?? GetString("ShortcutControl_Tooltip"));
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "ShortcutConflictCheckFailed");
            }
        }

        private string ShortcutConflict(TextShortcut shortcut, bool forPicker)
        {
            if (shortcut is null)
            {
                return null;
            }

            if (!forPicker && shortcut == new TextShortcut(3, 0x54))
            {
                return GetString("DefaultShortcutReserved");
            }

            var conflict = TextShortcutConflict.Find(Texts, forPicker ? null : _editingId, shortcut,
                forPicker ? null : _data.PickerShortcut, _picker.IsShortcutAvailable);
            return conflict?.Source switch
            {
                TextShortcutConflict.Kind.Picker => GetString("ShortcutUsedByPicker"),
                TextShortcutConflict.Kind.Text => string.Format(CultureInfo.CurrentCulture, GetString(forPicker ? "PickerShortcutUsedByText" : "ShortcutUsedByText"), conflict.TextName),
                TextShortcutConflict.Kind.Windows => GetString(forPicker ? "PickerShortcutUsedByWindows" : "ShortcutUsedByWindows"),
                _ => null,
            };
        }
    }
}
