// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using System.ComponentModel;

namespace TypeThat.Windows
{
    // Adds a line to a rich edit control with a message to that control, for controls where no key or character is safe. A
    // message can overtake typed characters that are still queued, so it's sent only once the caret shows they all arrived.
    internal sealed class SentLineBreak(Func<(int Start, int End)?> readSelection, Func<bool> insertLine)
    {
        internal static readonly TimeSpan ArrivalLimit = TimeSpan.FromSeconds(5);

        private int? _expectedCaret;

        internal static SentLineBreak For(nint control) => new(
            () => NativeMethods.SendMessageTimeout(control, 0x00B0, out var start, out var end, 0x0002, 1000, out _) != 0 ? (start, end) : null,

            // Lets the user undo it. Rich edit 1.0 stores both characters, and later versions make them one paragraph mark.
            () => NativeMethods.SendMessageTimeout(control, 0x00C2, 1, "\r\n", 0, 5000, out _) != 0);

        // Call before typing each text element. Returns false when the control doesn't answer in time.
        internal bool TryTrackTyping(int length, Action check, Action wait, TimeProvider time)
        {
            if (_expectedCaret is null)
            {
                if (WaitForSelection(_ => true, check, wait, time) is not { } selection)
                {
                    return false;
                }

                // Typing replaces the selection.
                _expectedCaret = selection.Start;
            }

            _expectedCaret += length;
            return true;
        }

        // Returns false without adding a line when a modifier stays down, focus keeps moving, the typed characters don't arrive
        // in time or the control takes no more text. The full field check is slow in a busy app, so it runs just before the
        // line, and again only if a modifier went down or focus moved meanwhile.
        internal bool TryInsert(
            Func<int, bool> isDown, Func<bool> isFocusUnchanged, Action checkWhileWaiting, Action checkField, Action wait, TimeProvider time)
        {
            var expected = _expectedCaret;
            if (WaitForSelection(
                selection => expected is null || selection == (expected, expected), checkWhileWaiting, wait, time) is not { } before)
            {
                return false;
            }

            if (!CommandModifiers.WaitForRelease(isDown, isFocusUnchanged, checkWhileWaiting, checkField, wait, time))
            {
                return false;
            }

            if (!insertLine() || readSelection() is not { } after)
            {
                throw new Win32Exception(1460, "The field stopped responding, so the line break may or may not have been added.");
            }

            if (after == before)
            {
                return false;
            }

            if (after.Start != after.End || after.Start - before.Start is not (1 or 2))
            {
                throw new Win32Exception(13, "The field changed the line break.");
            }

            _expectedCaret = after.Start;
            return true;
        }

        private (int Start, int End)? WaitForSelection(Func<(int Start, int End), bool> ready, Action check, Action wait, TimeProvider time)
        {
            var startedAt = time.GetTimestamp();
            while (true)
            {
                if (readSelection() is { } selection && ready(selection))
                {
                    return selection;
                }

                check();
                if (time.GetElapsedTime(startedAt) >= ArrivalLimit)
                {
                    return null;
                }

                wait();
            }
        }
    }
}
