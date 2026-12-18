// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;

namespace TypeThat.Core
{
    public sealed class PlaybackEngine
    {
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;
        private readonly Func<double> _nextRandom;
        private int _isPlaying;

        public PlaybackEngine()
            : this(Task.Delay, Random.Shared.NextDouble)
        {
        }

        public PlaybackEngine(Func<TimeSpan, CancellationToken, Task> delay, Func<double> nextRandom)
        {
            ArgumentNullException.ThrowIfNull(delay);
            ArgumentNullException.ThrowIfNull(nextRandom);
            _delay = delay;
            _nextRandom = nextRandom;
        }

        public Task PlayAsync(SavedText text, IPlaybackOutput output, CancellationToken cancellationToken = default) =>
            PlayAsync(text, output, new PlaybackProgress(), cancellationToken);

        // Starts after progress.TypedElements text elements and advances it after each element the output accepts,
        // so a stopped run can be resumed where it left off.
        public Task PlayAsync(SavedText text, IPlaybackOutput output, PlaybackProgress progress, CancellationToken cancellationToken = default) =>
            PlayAsync(text, output, progress, null, cancellationToken);

        // A key-driven text waits for nextKeyPress before each text element instead of pacing itself, and has no start
        // delay. The rest of a tab's spaces follow its first space without another key press.
        public async Task PlayAsync(
            SavedText text,
            IPlaybackOutput output,
            PlaybackProgress progress,
            Func<CancellationToken, Task>? nextKeyPress,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(progress);
            text.Validate();
            if (text.KeyDriven && nextKeyPress is null)
            {
                throw new ArgumentException("A text typed by key presses needs a source of key presses.", nameof(nextKeyPress));
            }

            var typed = TypingPlan.GetTypedText(text.Text);
            var starts = StringInfo.ParseCombiningCharacters(typed);
            ArgumentOutOfRangeException.ThrowIfNegative(progress.TypedElements);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(progress.TypedElements, starts.Length);
            cancellationToken.ThrowIfCancellationRequested();

            if (Interlocked.CompareExchange(ref _isPlaying, 1, 0) != 0)
            {
                throw new InvalidOperationException("TypeThat is already typing.");
            }

            try
            {
                var remaining = typed[starts[progress.TypedElements]..];
                output.ValidateTarget(remaining);
                if (text.KeyDriven)
                {
                    await PlayByKeyPressesAsync(text, remaining, output, progress, nextKeyPress!, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (text.StartDelayMilliseconds > 0)
                {
                    await _delay(TimeSpan.FromMilliseconds(text.StartDelayMilliseconds), cancellationToken).ConfigureAwait(false);
                }

                var characterMilliseconds = TypingPlan.GetCharacterMilliseconds(text.WordsPerMinute);
                var elements = StringInfo.GetTextElementEnumerator(remaining);
                string? previous = null;
                while (elements.MoveNext())
                {
                    if (previous is not null)
                    {
                        var milliseconds = characterMilliseconds;
                        if (text.NaturalPauses)
                        {
                            milliseconds *= 0.75 + (_nextRandom() * 0.5);
                            if (TypingPlan.PausesAfter(previous))
                            {
                                milliseconds += 2 * characterMilliseconds;
                            }
                        }

                        await _delay(TimeSpan.FromMilliseconds(milliseconds), cancellationToken).ConfigureAwait(false);
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    var element = elements.GetTextElement();
                    output.WriteTextElement(element);
                    progress.TypedElements++;
                    previous = element;
                }
            }
            finally
            {
                Volatile.Write(ref _isPlaying, 0);
            }
        }

        private static async Task PlayByKeyPressesAsync(
            SavedText text,
            string remaining,
            IPlaybackOutput output,
            PlaybackProgress progress,
            Func<CancellationToken, Task> nextKeyPress,
            CancellationToken cancellationToken)
        {
            var continuations = TypingPlan.GetTabContinuations(text.Text);
            var elements = StringInfo.GetTextElementEnumerator(remaining);
            var first = true;
            while (elements.MoveNext())
            {
                if (first || !continuations[progress.TypedElements])
                {
                    await nextKeyPress(cancellationToken).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
                output.WriteTextElement(elements.GetTextElement());
                progress.TypedElements++;
                first = false;
            }
        }
    }
}
