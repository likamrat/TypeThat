// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace TypeThat.UI
{
    // Draws a title in its saved color, in the readable shade Settings uses. A transparent contrast background, as in
    // High Contrast, keeps the native foreground.
    public sealed partial class PickerTitle : DependencyObject
    {
        public static readonly DependencyProperty ColorProperty = DependencyProperty.RegisterAttached(
            "Color", typeof(string), typeof(PickerTitle), new PropertyMetadata(null, UpdateForeground));

        public static readonly DependencyProperty ContrastBackgroundProperty = DependencyProperty.RegisterAttached(
            "ContrastBackground", typeof(Color), typeof(PickerTitle), new PropertyMetadata(default(Color), UpdateForeground));

        public static string? GetColor(DependencyObject target) => (string?)target.GetValue(ColorProperty);

        public static void SetColor(DependencyObject target, string? value) => target.SetValue(ColorProperty, value);

        public static Color GetContrastBackground(DependencyObject target) => (Color)target.GetValue(ContrastBackgroundProperty);

        public static void SetContrastBackground(DependencyObject target, Color value) => target.SetValue(ContrastBackgroundProperty, value);

        private static void UpdateForeground(DependencyObject target, DependencyPropertyChangedEventArgs args)
        {
            if (target is not TextBlock title)
            {
                return;
            }

            var background = GetContrastBackground(title);
            if (background.A == 0 || GetColor(title) is not string hex)
            {
                title.ClearValue(TextBlock.ForegroundProperty);
                return;
            }

            var color = Core.TitleColor.Parse(hex).Readable(new Core.TitleColor(background.R, background.G, background.B));
            title.Foreground = new SolidColorBrush(Color.FromArgb(255, color.R, color.G, color.B));
        }
    }
}
