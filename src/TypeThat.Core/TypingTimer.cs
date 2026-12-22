// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // Measures how long a typing run took and how long it was paused. A pause lasts from Pause until typing continues,
    // so it includes the delay before resumed typing. Typing time includes the start delay once and compares with the
    // estimate, and typing time plus paused time is the whole run.
    public sealed class TypingTimer(TimeProvider timeProvider)
    {
        private long _startedAt;
        private long? _pausedAt;
        private TimeSpan _paused;

        public TypingTimer()
            : this(TimeProvider.System)
        {
        }

        public bool IsRunning { get; private set; }

        public void Start()
        {
            _startedAt = timeProvider.GetTimestamp();
            _pausedAt = null;
            _paused = TimeSpan.Zero;
            IsRunning = true;
        }

        // Pausing again before typing continues, for example during the delay after resuming, extends the same pause.
        public void Pause()
        {
            if (IsRunning && _pausedAt is null)
            {
                _pausedAt = timeProvider.GetTimestamp();
            }
        }

        // Typing picks up again, after the start delay or the delay that follows resuming.
        public void Continue()
        {
            if (_pausedAt is long pausedAt)
            {
                _paused += timeProvider.GetElapsedTime(pausedAt);
                _pausedAt = null;
            }
        }

        public void Stop() => IsRunning = false;

        // Returns the time spent typing, including the start delay, and the time spent paused, or null if the timer isn't running.
        public (TimeSpan Typing, TimeSpan Paused)? Finish()
        {
            if (!IsRunning)
            {
                return null;
            }

            Continue();
            IsRunning = false;
            return (timeProvider.GetElapsedTime(_startedAt) - _paused, _paused);
        }
    }
}
