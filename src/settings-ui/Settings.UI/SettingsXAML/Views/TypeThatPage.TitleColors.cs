// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.WinUI;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using TypeThat.Core;
using Windows.UI;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        public static readonly DependencyProperty TitleColorProperty = DependencyProperty.RegisterAttached(
            "TitleColor", typeof(string), typeof(TypeThatPage), new PropertyMetadata(null, UpdateTitleForeground));

        public static readonly DependencyProperty TitleContrastBackgroundProperty = DependencyProperty.RegisterAttached(
            "TitleContrastBackground", typeof(Color), typeof(TypeThatPage), new PropertyMetadata(default(Color), UpdateTitleForeground));

        public static string GetTitleColor(DependencyObject target) => (string)target.GetValue(TitleColorProperty);

        public static void SetTitleColor(DependencyObject target, string value) => target.SetValue(TitleColorProperty, value);

        public static Color GetTitleContrastBackground(DependencyObject target) => (Color)target.GetValue(TitleContrastBackgroundProperty);

        public static void SetTitleContrastBackground(DependencyObject target, Color value) => target.SetValue(TitleContrastBackgroundProperty, value);

        private static void UpdateTitleForeground(DependencyObject target, DependencyPropertyChangedEventArgs args)
        {
            if (target is not TextBlock title)
            {
                return;
            }

            var background = GetTitleContrastBackground(title);
            if (background.A == 0 || GetTitleColor(title) is not string hex)
            {
                // High Contrast and uncolored titles inherit the native foreground for the current state.
                title.ClearValue(TextBlock.ForegroundProperty);
                return;
            }

            title.Foreground = new SolidColorBrush(EnsureTitleContrast(ParseTitleColor(hex), background));
        }

        private static Color ParseTitleColor(string hex) => ToColor(TitleColor.Parse(hex));

        // The theme samples bound the neutral Library card and its native hover, pressed, and selected fills.
        private static Color EnsureTitleContrast(Color color, Color background) =>
            ToColor(new TitleColor(color.R, color.G, color.B).Readable(new TitleColor(background.R, background.G, background.B)));

        private static Color ToColor(TitleColor color) => Color.FromArgb(255, color.R, color.G, color.B);

        private static void TitleColorPicker_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is ColorPicker picker && picker.FindDescendant("ColorSpectrum") is ColorSpectrum spectrum)
            {
                picker.Loaded -= TitleColorPicker_Loaded;
                spectrum.RegisterPropertyChangedCallback(UIElement.FocusStateProperty, static (target, _) => UpdateColorNameTooltip((ColorSpectrum)target));
                UpdateColorNameTooltip(spectrum);
            }
        }

        private static void UpdateColorNameTooltip(ColorSpectrum spectrum)
        {
            // WinUI opens this template tooltip on pointer focus too; its automation value is independent.
            if (spectrum.FindDescendant("SelectionEllipse") is FrameworkElement selection &&
                ToolTipService.GetToolTip(selection) is ToolTip { Name: "ColorNameToolTip" } tooltip)
            {
                tooltip.Visibility = spectrum.FocusState == FocusState.Keyboard ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private async void ChangeFolderColor_Click(object sender, RoutedEventArgs e)
        {
            if (GetFolderRowMenuTarget() is TextFolder folder)
            {
                await ChangeTitleColorAsync(folder.Id, folder.Name, folder.TitleColor, inheritedColor: null, isFolder: true);
            }
        }

        private async void ChangeTextColor_Click(object sender, RoutedEventArgs e)
        {
            if (GetSavedTextRowMenuEntry() is { IsDraft: false, Text: SavedText text })
            {
                var folderColor = _library.Folders.FirstOrDefault(folder => folder.Id == text.FolderId)?.TitleColor;
                await ChangeTitleColorAsync(text.Id, text.Name, text.TitleColor, folderColor, isFolder: false);
            }
        }

        private async Task ChangeTitleColorAsync(Guid id, string name, string ownColor, string inheritedColor, bool isFolder)
        {
            if (!_ready || _saving || _confirmingDiscard)
            {
                return;
            }

            SetEditingBusy(true);
            try
            {
                var initialColor = ownColor ?? inheritedColor;
                var picker = new ColorPicker
                {
                    Color = initialColor is null ? Colors.RoyalBlue : ParseTitleColor(initialColor),
                    ColorSpectrumShape = ColorSpectrumShape.Ring,
                    IsAlphaEnabled = false,
                    IsColorChannelTextInputVisible = true,
                    IsColorPreviewVisible = true,
                    IsColorSliderVisible = true,
                    IsHexInputVisible = true,
                    IsMoreButtonVisible = false,
                    Orientation = Orientation.Horizontal,
                };
                picker.Loaded += TitleColorPicker_Loaded;
                AutomationProperties.SetName(picker, GetString("TitleColorPickerName"));
                AutomationProperties.SetAutomationId(picker, "TypeThatTitleColorPicker");

                var descriptionKey = ownColor is not null ? "OwnTitleColor" :
                    inheritedColor is not null ? "InheritedTitleColor" : "DefaultTitleColor";
                var content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = GetString(descriptionKey), TextWrapping = TextWrapping.Wrap },
                        picker,
                    },
                };
                var dialog = new ContentDialog
                {
                    XamlRoot = _window.Content.XamlRoot,
                    Title = GetString(isFolder ? "EditFolderTitleColor" : "EditTextTitleColor"),
                    Content = content,
                    PrimaryButtonText = GetString("ApplyTitleColor"),
                    SecondaryButtonText = ownColor is null ? string.Empty : GetString(inheritedColor is null ? "ResetTitleColor" : "InheritTitleColor"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Primary,
                };

                // The horizontal picker and its Red, Green and Blue labels are wider than the default 548 maximum. 640
                // still fits a 1366-pixel screen at 150% scaling.
                dialog.Resources["ContentDialogMaxWidth"] = 640.0;
                var result = await dialog.ShowAsync();
                if (result == ContentDialogResult.None)
                {
                    return;
                }

                var selected = picker.Color;
                var color = result == ContentDialogResult.Secondary ? null :
                    FormattableString.Invariant($"#{selected.R:X2}{selected.G:X2}{selected.B:X2}");
                if (string.Equals(color, ownColor, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var library = isFolder
                    ? _library with { Folders = _library.Folders.Select(folder => folder.Id == id ? folder with { TitleColor = color } : folder).ToArray() }
                    : _library with { Texts = Texts.Select(text => text.Id == id ? text with { TitleColor = color } : text).ToArray() };
                await SaveActiveLibraryAsync(library);
                if (!isFolder && _baseline?.Id == id)
                {
                    _baseline = _baseline with { TitleColor = color };
                }

                RefreshLibraryEntries();
                if (TryNotifyLibraryChanged())
                {
                    Confirm(color is null ? "TitleColorReset" : "TitleColorUpdated");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
                RestoreTitleColorFocus(id, isFolder);
            }
        }

        private void RestoreTitleColorFocus(Guid id, bool isFolder)
        {
            var entry = TextList.Items.OfType<TypeThatLibraryEntry>().FirstOrDefault(item => (isFolder ? item.Folder?.Id : item.Text?.Id) == id);
            if (entry is not null)
            {
                TextList.ScrollIntoView(entry);
                TextList.UpdateLayout();
                if (TextList.ContainerFromItem(entry) is ListViewItem row && row.Focus(FocusState.Programmatic))
                {
                    return;
                }
            }

            TextList.Focus(FocusState.Programmatic);
        }
    }
}
