// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using TypeThat.Core;

namespace TypeThat.App.Picker
{
    internal static class PlaybackActivation
    {
        internal static PausedTyping? PauseAfterInterruption(SavedText text, int typed, int part, bool enabled, bool stopRequested)
        {
            if (!enabled || stopRequested)
            {
                return null;
            }

            // Key-driven mode can time out while still waiting for the very first key.
            return text.KeyDriven && typed == 0
                ? new PausedTyping(text.Id, text.Text, 0, part)
                : PausedTyping.After(text, typed, part);
        }

        internal static async Task WaitForReleaseAsync(uint key, Func<uint, bool> released, CancellationToken token)
        {
            for (var attempt = 0; attempt <= 100; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (released(key))
                {
                    return;
                }

                await Task.Delay(20, token);
            }

            throw new TypeThatProblemException(TypeThatProblemException.Kind.ReleaseShortcut);
        }

        // Some apps refocus asynchronously. Never substitute the first editable field.
        internal static async Task ConfirmFocusAsync(Func<bool> capturedFieldHasFocus, CancellationToken token)
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                if (await Task.Run(capturedFieldHasFocus, token))
                {
                    token.ThrowIfCancellationRequested();
                    return;
                }

                await Task.Delay(20, token);
            }

            throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
        }
    }
}
