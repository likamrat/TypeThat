// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using TypeThat.Core;

namespace TypeThat.Windows
{
    internal static class KeyboardInputEncoder
    {
        private const uint KeyUp = 0x0002;

        internal static NativeMethods.Input[] Unicode(string text)
        {
            ArgumentException.ThrowIfNullOrEmpty(text);
            var inputs = new NativeMethods.Input[checked(text.Length * 2)];
            for (var index = 0; index < text.Length; index++)
            {
                inputs[index * 2] = UnicodeKey(text[index], keyUp: false);
                inputs[(index * 2) + 1] = UnicodeKey(text[index], keyUp: true);
            }

            return inputs;
        }

        internal static NativeMethods.Input[] LineBreak(TextDestinationKind destination) => destination switch
        {
            // Enter can press the window's default button instead of starting a line, and nothing the control reports
            // says which. A typed line feed always starts a line. Rich edit controls ignore it, but turn a typed
            // paragraph separator into the same paragraph mark as Enter.
            TextDestinationKind.MultilineEditBox => Unicode("\n"),
            TextDestinationKind.MultilineRichEdit => Unicode("\u2029"),
            TextDestinationKind.MultilineEditor => [VirtualKey(0x0D, false), VirtualKey(0x0D, true)],
            TextDestinationKind.MultilinePrompt => [VirtualKey(0x10, false), VirtualKey(0x0D, false), VirtualKey(0x0D, true), VirtualKey(0x10, true)],
            _ => throw new ArgumentOutOfRangeException(nameof(destination)),
        };

        internal static NativeMethods.Input[] PendingKeyReleases(ReadOnlySpan<NativeMethods.Input> acceptedInputs)
        {
            // Both encoders pair keys in reverse press order, including Shift+Enter.
            List<NativeMethods.Input> releases = [];
            var matchedReleases = 0;
            for (var index = acceptedInputs.Length - 1; index >= 0; index--)
            {
                var input = acceptedInputs[index];
                if ((input.Keyboard.Flags & KeyUp) != 0)
                {
                    matchedReleases++;
                }
                else if (matchedReleases > 0)
                {
                    matchedReleases--;
                }
                else
                {
                    input.Keyboard.Flags |= KeyUp;
                    releases.Add(input);
                }
            }

            return [.. releases];
        }

        private static NativeMethods.Input UnicodeKey(char character, bool keyUp) => new()
        {
            Type = 1,
            Keyboard = new NativeMethods.KeyboardInput
            {
                ScanCode = character,
                Flags = 0x0004u | (keyUp ? KeyUp : 0),
                ExtraInfo = NativeMethods.InputTag,
            },
        };

        private static NativeMethods.Input VirtualKey(ushort key, bool keyUp) => new()
        {
            Type = 1,
            Keyboard = new NativeMethods.KeyboardInput
            {
                VirtualKey = key,
                Flags = keyUp ? KeyUp : 0,
                ExtraInfo = NativeMethods.InputTag,
            },
        };
    }
}
