// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using TypeThat.Core;

namespace TypeThat.App.Picker
{
    internal static class PlaybackActivation
    {
        // Typing can be interrupted before its first character, during the start delay or while waiting for a key.
        internal static PausedTyping? PauseAfterInterruption(SavedText text, int typed, int part, bool closed, bool stopRequested) =>
            closed || stopRequested ? null : PausedTyping.After(text, typed, part);

        internal static bool IsInterruption(Exception exception, PlaybackProgress progress) =>
            exception is OperationCanceledException || (exception is TypeThatProblemException && progress.FieldAccepted);

        // A refused resume keeps its pause, including one before the first character. Starting over doesn't.
        internal static bool IsResuming(PausedTyping? paused, SavedText text, int resumeFrom) =>
            paused is not null && paused.TypedElements == resumeFrom && paused.CanResume(text);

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
