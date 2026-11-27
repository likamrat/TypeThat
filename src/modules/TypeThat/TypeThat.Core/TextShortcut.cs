// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public sealed record TextShortcut(uint Modifiers, uint Key)
    {
        public void Validate()
        {
            if ((Modifiers & ~15u) != 0 || (Modifiers & 11) == 0)
            {
                throw new ArgumentException("A keyboard shortcut must include Ctrl, Alt, or the Windows key.");
            }

            if (Key is not (>= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0x70 and <= 0x87))
            {
                throw new ArgumentException("Choose a letter, number, or function key for the shortcut.");
            }
        }

        public override string ToString()
        {
            var parts = new List<string>();
            if ((Modifiers & 8) != 0)
            {
                parts.Add("Win");
            }

            if ((Modifiers & 2) != 0)
            {
                parts.Add("Ctrl");
            }

            if ((Modifiers & 1) != 0)
            {
                parts.Add("Alt");
            }

            if ((Modifiers & 4) != 0)
            {
                parts.Add("Shift");
            }

            parts.Add(Key >= 0x70 ? $"F{Key - 0x6F}" : ((char)Key).ToString());
            return string.Join(" + ", parts);
        }
    }
}
