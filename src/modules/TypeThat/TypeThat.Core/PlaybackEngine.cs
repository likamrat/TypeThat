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

        public async Task PlayAsync(SavedText text, IPlaybackOutput output, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(output);
            text.Validate();
            cancellationToken.ThrowIfCancellationRequested();

            if (Interlocked.CompareExchange(ref _isPlaying, 1, 0) != 0)
            {
                throw new InvalidOperationException("TypeThat is already typing.");
            }

            try
            {
                output.ValidateTarget(text.Text);
                if (text.StartDelayMilliseconds > 0)
                {
                    await _delay(TimeSpan.FromMilliseconds(text.StartDelayMilliseconds), cancellationToken).ConfigureAwait(false);
                }

                var elements = StringInfo.GetTextElementEnumerator(text.Text);
                string? previous = null;
                while (elements.MoveNext())
                {
                    if (previous is not null)
                    {
                        var milliseconds = 60000.0 / (text.WordsPerMinute * 5);
                        if (text.NaturalPauses)
                        {
                            milliseconds *= 0.75 + (_nextRandom() * 0.5);
                            if (previous is "." or "," or "!" or "?" or "\r" or "\n" or "\r\n")
                            {
                                milliseconds += 120000.0 / (text.WordsPerMinute * 5);
                            }
                        }

                        await _delay(TimeSpan.FromMilliseconds(milliseconds), cancellationToken).ConfigureAwait(false);
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    var element = elements.GetTextElement();
                    output.WriteTextElement(element);
                    previous = element;
                }
            }
            finally
            {
                Volatile.Write(ref _isPlaying, 0);
            }
        }
    }
}
