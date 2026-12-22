// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

namespace TypeThat.Windows
{
    // Tells AltGr from the Ctrl and Alt keys of a shortcut. On layouts with AltGr, Windows reports it as left Ctrl and right
    // Alt, but marks that Ctrl press as simulated. Without the mark, right Alt is a plain Alt.
    internal sealed class CommandModifiers(Func<int, bool> isDown)
    {
        internal static readonly TimeSpan ReleaseLimit = TimeSpan.FromSeconds(5);

        private const uint SimulatedScanCode = 0x200;
        private bool _altGrControl;
        private bool _leftControl;

        internal bool Held
        {
            get
            {
                var altGr = _altGrControl && !_leftControl && isDown(0xA2) && isDown(0xA5);
                return altGr ? isDown(0x5B) || isDown(0x5C) || isDown(0xA3) || isDown(0xA4) : AnyDown(isDown);
            }
        }

        // Call from the keyboard hook for each key, before Windows updates the key's state.
        internal void Track(uint virtualKey, uint scanCode, bool down)
        {
            if (virtualKey is not (0x11 or 0xA2))
            {
                return;
            }

            if ((scanCode & SimulatedScanCode) == 0)
            {
                _leftControl = down;
                return;
            }

            // Left Ctrl can already be held when AltGr goes down, even from before the hook started.
            if (down && !_altGrControl)
            {
                _leftControl |= isDown(0xA2);
            }

            _altGrControl = down;
        }

        // Waits until Ctrl, Alt and Windows are up, then checks the field, so that a typed line break can't arrive as
        // Ctrl+Enter. The field check can take a while, so a key pressed during it starts another wait. Returns false when a
        // key stays down for too long.
        internal static bool WaitForRelease(Func<int, bool> isDown, Action checkWhileWaiting, Action checkField, Action wait, TimeProvider time)
        {
            var startedAt = time.GetTimestamp();
            do
            {
                while (AnyDown(isDown))
                {
                    checkWhileWaiting();
                    if (time.GetElapsedTime(startedAt) >= ReleaseLimit)
                    {
                        return false;
                    }

                    wait();
                }

                checkField();
            }
            while (AnyDown(isDown));
            return true;
        }

        private static bool AnyDown(Func<int, bool> isDown) => isDown(0x11) || isDown(0x12) || isDown(0x5B) || isDown(0x5C);
    }
}