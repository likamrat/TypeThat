// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;

namespace TypeThat.Core
{
    // A title color as Settings saves it, "#RRGGBB". Settings and the picker both draw titles through Readable, so a
    // color shows the same shade in both.
    public readonly record struct TitleColor(byte R, byte G, byte B)
    {
        public static TitleColor Parse(string hex)
        {
            var rgb = uint.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new TitleColor((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
        }

        // Blends the color toward black on a light background, or white on a dark one, just enough for a 4.5:1
        // contrast ratio against the background.
        public TitleColor Readable(TitleColor background)
        {
            var color = this;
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

            TitleColor Blend(int amount) => new(Channel(color.R, amount), Channel(color.G, amount), Channel(color.B, amount));

            byte Channel(byte value, int amount) => (byte)(((value * (255 - amount)) + (neutral * amount)) / 255);

            bool HasContrast(TitleColor value)
            {
                var foreground = Luminance(value);
                return (Math.Max(foreground, backgroundLuminance) + 0.05) / (Math.Min(foreground, backgroundLuminance) + 0.05) >= 4.5;
            }

            static double Luminance(TitleColor value) => (0.2126 * Linear(value.R)) + (0.7152 * Linear(value.G)) + (0.0722 * Linear(value.B));

            static double Linear(byte value)
            {
                var channel = value / 255.0;
                return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
        }
    }
}
