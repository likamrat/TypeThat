// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Globalization;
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

        private MenuFlyout FolderRowMenu => (MenuFlyout)Resources["FolderRowMenu"];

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

        private static Color ParseTitleColor(string hex)
        {
            var rgb = uint.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb(255, (byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
        }

        private static Color EnsureTitleContrast(Color color, Color background)
        {
            // The theme samples bound the neutral Library card and its native hover, pressed, and selected fills.
            var backgroundLuminance = Luminance(background);
            var neutral = backgroundLuminance > 0.5 ? 0 : 255;
            if (HasContrast(color))
            {
                return color;
            }

            var lower = 1;
            var upper = 255;
            while (lower < upper)
            {
                var middle = (lower + upper) / 2;
                if (HasContrast(Blend(middle)))
                {
                    upper = middle;
                }
                else
                {
                    lower = middle + 1;
                }
            }

            return Blend(lower);

            Color Blend(int amount) => Color.FromArgb(255, Channel(color.R, amount), Channel(color.G, amount), Channel(color.B, amount));

            byte Channel(byte value, int amount) => (byte)(((value * (255 - amount)) + (neutral * amount)) / 255);

            bool HasContrast(Color value)
            {
                var foreground = Luminance(value);
                return (Math.Max(foreground, backgroundLuminance) + 0.05) / (Math.Min(foreground, backgroundLuminance) + 0.05) >= 4.5;
            }

            static double Luminance(Color value) => (0.2126 * Linear(value.R)) + (0.7152 * Linear(value.G)) + (0.0722 * Linear(value.B));

            static double Linear(byte value)
            {
                var channel = value / 255.0;
                return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
        }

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
            var fromActions = ReferenceEquals(sender, ColorSelectedFolder);
            var id = fromActions ? ActiveFolderId :
                FolderRowMenu.Target is ListViewItem row && TextList.ItemFromContainer(row) is TypeThatLibraryEntry entry ? entry.Folder?.Id : null;
            if (_library.Folders.FirstOrDefault(folder => folder.Id == id) is TextFolder folder)
            {
                await ChangeTitleColorAsync(folder.Id, folder.Name, folder.TitleColor, inheritedColor: null, isFolder: true, fromActions: fromActions);
            }
        }

        private async void ChangeTextColor_Click(object sender, RoutedEventArgs e)
        {
            if (SavedTextRowMenu.Target is ListViewItem row &&
                TextList.ItemFromContainer(row) is TypeThatLibraryEntry { Text: SavedText text })
            {
                var folderColor = _library.Folders.FirstOrDefault(folder => folder.Id == text.FolderId)?.TitleColor;
                await ChangeTitleColorAsync(text.Id, text.Name, text.TitleColor, folderColor, isFolder: false, fromActions: false);
            }
        }

        private async Task ChangeTitleColorAsync(Guid id, string name, string ownColor, string inheritedColor, bool isFolder, bool fromActions)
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
                };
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
                await _store.SaveAsync(library);
                _library = library;
                if (!isFolder && _baseline?.Id == id)
                {
                    _baseline = _baseline with { TitleColor = color };
                }

                RefreshLibraryEntries();
                ViewModel.NotifyLibraryChanged();
                Report(color is null ? "TitleColorReset" : "TitleColorUpdated");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
                RestoreTitleColorFocus(id, isFolder, fromActions);
            }
        }

        private void RestoreTitleColorFocus(Guid id, bool isFolder, bool fromActions)
        {
            if (fromActions)
            {
                LibraryActionsButton.Focus(FocusState.Programmatic);
                return;
            }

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
