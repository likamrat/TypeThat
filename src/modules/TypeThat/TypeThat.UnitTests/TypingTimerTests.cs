// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TypingTimerTests
    {
        private static readonly (TimeSpan, TimeSpan) TwentyTwoTyping = (TimeSpan.FromSeconds(22), TimeSpan.Zero);

        [TestMethod]
        public void WithoutPausesAllTimeIsTyping()
        {
            var clock = new ManualClock();
            var timer = new TypingTimer(clock);
            timer.Start();
            clock.Advance(2);
            timer.Continue();
            clock.Advance(20);

            Assert.AreEqual(TwentyTwoTyping, timer.Finish());
        }

        [TestMethod]
        public void APauseLastsUntilTypingContinuesAfterTheDelay()
        {
            var clock = new ManualClock();
            var timer = new TypingTimer(clock);
            timer.Start();
            clock.Advance(10);
            timer.Pause();
            clock.Advance(8);

            // Resume preview waits the 2-second delay again before typing continues.
            clock.Advance(2);
            timer.Continue();
            clock.Advance(12);

            Assert.AreEqual((TimeSpan.FromSeconds(22), TimeSpan.FromSeconds(10)), timer.Finish());
        }

        [TestMethod]
        public void PausesAddUp()
        {
            var clock = new ManualClock();
            var timer = new TypingTimer(clock);
            timer.Start();
            clock.Advance(6);
            timer.Pause();
            clock.Advance(5 + 2);
            timer.Continue();
            clock.Advance(7);
            timer.Pause();
            clock.Advance(10 + 2);
            timer.Continue();
            clock.Advance(9);

            Assert.AreEqual((TimeSpan.FromSeconds(22), TimeSpan.FromSeconds(19)), timer.Finish());
        }

        [TestMethod]
        public void PausingDuringTheDelayAfterResumingExtendsThePause()
        {
            var clock = new ManualClock();
            var timer = new TypingTimer(clock);
            timer.Start();
            clock.Advance(5);
            timer.Pause();
            clock.Advance(4);
            timer.Pause();
            clock.Advance(3);
            timer.Continue();
            clock.Advance(17);

            Assert.AreEqual(TwentyTwoTyping with { Item2 = TimeSpan.FromSeconds(7) }, timer.Finish());
        }

        [TestMethod]
        public void AStoppedRunHasNoResult()
        {
            var clock = new ManualClock();
            var timer = new TypingTimer(clock);
            timer.Start();
            clock.Advance(3);
            timer.Pause();
            timer.Stop();

            Assert.IsNull(timer.Finish());
            Assert.IsFalse(timer.IsRunning);
        }

        [TestMethod]
        public void StartingAgainClearsEarlierPauses()
        {
            var clock = new ManualClock();
            var timer = new TypingTimer(clock);
            timer.Start();
            timer.Pause();
            clock.Advance(9);
            timer.Start();
            clock.Advance(22);

            Assert.AreEqual(TwentyTwoTyping, timer.Finish());
        }

        private sealed class ManualClock : TimeProvider
        {
            private long _ticks;

            public override long TimestampFrequency => TimeSpan.TicksPerSecond;

            public override long GetTimestamp() => _ticks;

            public void Advance(int seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;
        }
    }
}
