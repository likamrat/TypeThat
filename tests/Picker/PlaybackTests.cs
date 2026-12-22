// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App.Picker;
using TypeThat.Core;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class PlaybackTests
    {
        [TestMethod]
        public async Task PlaybackPreservesUnicodeTextElementsAndDoesNotAppendEnter()
        {
            var output = new RecordingOutput();
            var engine = FastEngine();
            var text = CreateText("A\U0001F469\u200D\U0001F4BB e\u0301\r\n[end]");

            await engine.PlayAsync(text, output, new PlaybackProgress());

            Assert.AreEqual(text.Text, string.Concat(output.Elements));
            Assert.Contains("\U0001F469\u200D\U0001F4BB", output.Elements);
            Assert.Contains("e\u0301", output.Elements);
            Assert.Contains("\r\n", output.Elements);
            Assert.AreEqual("]", output.Elements[^1]);
        }

        [TestMethod]
        [DataRow(2000, "")]
        [DataRow(0, "a")]
        public async Task CancellationDuringFirstDelayStopsBeforeTheNextElement(int startDelay, string expected)
        {
            using var cancellation = new CancellationTokenSource();
            var output = new RecordingOutput();
            var engine = new PlaybackEngine(
                (_, token) =>
                {
                    cancellation.Cancel();
                    return Task.FromCanceled(token);
                },
                () => 0.5);

            var text = CreateText("abc") with { StartDelayMilliseconds = startDelay };
            await Assert.ThrowsAsync<OperationCanceledException>(() => engine.PlayAsync(text, output, new PlaybackProgress(), cancellationToken: cancellation.Token));
            Assert.AreEqual(expected.Length, output.Elements.Count);
            Assert.AreEqual(expected, string.Concat(output.Elements));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task CancellationWhenWaitCompletesSuccessfullyLeavesTheNextElementForResume(bool keyDriven)
        {
            using var cancellation = new CancellationTokenSource();
            var text = CreateText("e\u0301bc") with { KeyDriven = keyDriven };
            var output = new RecordingOutput();
            var progress = new PlaybackProgress();

            Task Wait(CancellationToken _)
            {
                if (output.Elements.Count == 1)
                {
                    cancellation.Cancel();
                }

                return Task.CompletedTask;
            }

            var engine = new PlaybackEngine((_, token) => Wait(token), () => 0.5);
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                engine.PlayAsync(text, output, progress, keyDriven ? Wait : null, cancellation.Token));

            CollectionAssert.AreEqual(new[] { "e\u0301" }, output.Elements);
            Assert.AreEqual(1, progress.TypedElements);
            var paused = PlaybackActivation.PauseAfterInterruption(text, progress.TypedElements, 0, closed: false, stopRequested: false);
            Assert.IsNotNull(paused);
            Assert.IsTrue(paused.CanResume(text));

            var resumed = new RecordingOutput();
            var resumedProgress = new PlaybackProgress { TypedElements = paused.TypedElements };
            await FastEngine().PlayAsync(text, resumed, resumedProgress, keyDriven ? _ => Task.CompletedTask : null);

            Assert.AreEqual("bc", resumed.ValidatedText);
            CollectionAssert.AreEqual(new[] { "b", "c" }, resumed.Elements);
            Assert.AreEqual(3, resumedProgress.TypedElements);
        }

        [TestMethod]
        public async Task OutputFailureStopsPlaybackAndAllowsANewRun()
        {
            var output = new RecordingOutput { FailAfter = 1 };
            var engine = FastEngine();

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(CreateText("abc"), output, new PlaybackProgress()));

            Assert.AreEqual("a", string.Concat(output.Elements));
            output.FailAfter = int.MaxValue;
            await engine.PlayAsync(CreateText("z"), output, new PlaybackProgress());
            Assert.AreEqual("az", string.Concat(output.Elements));
        }

        [TestMethod]
        public async Task ConcurrentActivationIsRejectedRatherThanQueued()
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var engine = new PlaybackEngine(
                (_, _) =>
                {
                    started.SetResult();
                    return release.Task;
                },
                () => 0.5);
            var output = new RecordingOutput();
            var first = engine.PlayAsync(CreateText("a") with { StartDelayMilliseconds = 1 }, output, new PlaybackProgress());
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(CreateText("b"), output, new PlaybackProgress()).WaitAsync(TimeSpan.FromSeconds(5)));
            release.SetResult();
            await first;

            Assert.AreEqual("a", string.Concat(output.Elements));
        }

        [TestMethod]
        public async Task NewTextUsesTheDefaultHumanTypingPace()
        {
            var delays = new List<TimeSpan>();
            await FastEngine(delays).PlayAsync(new SavedText(Guid.NewGuid(), "New text", "abc"), new RecordingOutput(), new PlaybackProgress());

            CollectionAssert.AreEqual(
                new[] { TimeSpan.FromMilliseconds(2000), TimeSpan.FromMilliseconds(240), TimeSpan.FromMilliseconds(240) },
                delays);
        }

        [TestMethod]
        public async Task PacingUsesConfiguredSpeedStartDelayAndPunctuationPauses()
        {
            var delays = new List<TimeSpan>();
            var text = CreateText("a.b") with { WordsPerMinute = 60, StartDelayMilliseconds = 1000 };
            await FastEngine(delays).PlayAsync(text, new RecordingOutput(), new PlaybackProgress());

            CollectionAssert.AreEqual(new[] { TimeSpan.FromMilliseconds(1000), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(600) }, delays);
        }

        [TestMethod]
        [DataRow(60, 200)]
        [DataRow(1000, 12)]
        public async Task SteadyPacingDoesNotAddNaturalPauses(int wordsPerMinute, int expectedDelayMilliseconds)
        {
            var delays = new List<TimeSpan>();
            var engine = new PlaybackEngine(
                (delay, _) =>
                {
                    delays.Add(delay);
                    return Task.CompletedTask;
                },
                () => throw new AssertFailedException("Steady pacing must not request randomness."));

            var output = new RecordingOutput();
            await engine.PlayAsync(CreateText("a.b") with { WordsPerMinute = wordsPerMinute, NaturalPauses = false }, output, new PlaybackProgress());

            CollectionAssert.AreEqual(new[] { TimeSpan.FromMilliseconds(expectedDelayMilliseconds), TimeSpan.FromMilliseconds(expectedDelayMilliseconds) }, delays);
            Assert.AreEqual("a.b", string.Concat(output.Elements));
            Assert.AreEqual(3, output.Elements.Count);
        }

        [TestMethod]
        public async Task TabsAreTypedAsSpacesAndTheTargetChecksTheTypedText()
        {
            var output = new RecordingOutput();
            await FastEngine().PlayAsync(CreateText("if (x)\r\n\treturn;\t// done"), output, new PlaybackProgress());

            Assert.AreEqual("if (x)\r\n    return;    // done", string.Concat(output.Elements));
            Assert.AreEqual("if (x)\r\n    return;    // done", output.ValidatedText);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task EstimateMatchesTheAverageTypingDelays(bool naturalPauses)
        {
            var delays = new List<TimeSpan>();
            var text = CreateText("Hi, there!\r\n\tA\U0001F469\u200D\U0001F4BB.") with { WordsPerMinute = 73, NaturalPauses = naturalPauses };

            await FastEngine(delays).PlayAsync(text, new RecordingOutput(), new PlaybackProgress());

            var expected = TimeSpan.FromTicks(delays.Sum(delay => delay.Ticks));
            var estimate = TypingPlan.EstimateTypingTime(text.Text, text.WordsPerMinute, text.NaturalPauses);
            Assert.AreEqual(expected.TotalMilliseconds, estimate.TotalMilliseconds, 1);
        }

        [TestMethod]
        public void EstimateOfASingleCharacterIsZero()
        {
            Assert.AreEqual(TimeSpan.Zero, TypingPlan.EstimateTypingTime("a", 50, true));
        }

        [TestMethod]
        public async Task InvalidUnicodeAndControlCharactersNeverReachOutput()
        {
            var output = new RecordingOutput();
            var engine = FastEngine();
            foreach (var content in new[] { "\uD800", "text\0", "\u001B[31m" })
            {
                await Assert.ThrowsAsync<ArgumentException>(() => engine.PlayAsync(CreateText(content), output, new PlaybackProgress()));
            }

            Assert.IsEmpty(output.Elements);
        }

        [TestMethod]
        public async Task InterruptedPlaybackResumesAfterTheTypedTextElements()
        {
            var text = CreateText("ab\r\ne\u0301z") with { StartDelayMilliseconds = 500 };
            var output = new RecordingOutput { FailAfter = 3 };
            var progress = new PlaybackProgress();
            var engine = FastEngine();

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(text, output, progress));
            Assert.AreEqual(3, progress.TypedElements);

            var resumed = new RecordingOutput();
            var delays = new List<TimeSpan>();
            await FastEngine(delays).PlayAsync(text, resumed, progress);

            Assert.AreEqual("e\u0301z", resumed.ValidatedText);
            Assert.AreEqual("e\u0301z", string.Concat(resumed.Elements));
            Assert.AreEqual(2, resumed.Elements.Count);
            Assert.AreEqual(5, progress.TypedElements);
            Assert.AreEqual(TimeSpan.FromMilliseconds(500), delays[0]);
        }

        [TestMethod]
        public async Task InterruptedPlaybackInsideATabResumesInItsSpaces()
        {
            var text = CreateText("a\tb");
            var progress = new PlaybackProgress();
            var engine = FastEngine();

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(text, new RecordingOutput { FailAfter = 3 }, progress));
            var paused = PausedTyping.After(text, progress.TypedElements)!;
            Assert.AreEqual(6, paused.TotalElements);

            var resumed = new RecordingOutput();
            await engine.PlayAsync(text, resumed, new PlaybackProgress { TypedElements = paused.TypedElements });

            Assert.AreEqual("  b", resumed.ValidatedText);
            Assert.AreEqual("  b", string.Concat(resumed.Elements));
            Assert.IsNull(PausedTyping.After(text, 6));
        }

        [TestMethod]
        [DataRow(-1)]
        [DataRow(3)]
        public async Task ResumePositionMustBeInsideTheText(int typedElements)
        {
            var output = new RecordingOutput();

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FastEngine().PlayAsync(CreateText("abc"), output, new PlaybackProgress { TypedElements = typedElements }));

            Assert.IsNull(output.ValidatedText);
        }

        [TestMethod]
        public void PausedTypingResumesOnlyUnchangedUnfinishedContent()
        {
            var text = CreateText("abc");

            Assert.AreEqual(0, PausedTyping.After(text, 0)!.TypedElements);
            Assert.IsNull(PausedTyping.After(text, 3));
            var paused = PausedTyping.After(text, 2)!;
            Assert.AreEqual(3, paused.TotalElements);
            Assert.IsTrue(paused.CanResume(text with { Name = "Renamed", WordsPerMinute = 90, KeyDriven = true }));
            Assert.IsFalse(paused.CanResume(text with { Text = "abd" }));
            Assert.IsFalse(paused.CanResume(text with { Id = Guid.NewGuid() }));
            Assert.IsFalse(paused.CanResume(null));
        }

        [TestMethod]
        public async Task KeyDrivenTypingTypesOneElementPerKeyPressWithoutDelays()
        {
            var delays = new List<TimeSpan>();
            var output = new RecordingOutput();
            var typedAtPress = new List<int>();
            var text = CreateText("a\tb.") with { KeyDriven = true, StartDelayMilliseconds = 2000 };

            await FastEngine(delays).PlayAsync(text, output, new PlaybackProgress(), _ =>
            {
                typedAtPress.Add(output.Elements.Count);
                return Task.CompletedTask;
            });

            Assert.AreEqual("a    b.", string.Concat(output.Elements));
            CollectionAssert.AreEqual(new List<int> { 0, 1, 5, 6 }, typedAtPress);
            Assert.IsEmpty(delays);
        }

        [TestMethod]
        public async Task KeyDrivenTypingResumedInsideATabNeedsOneKeyPress()
        {
            var output = new RecordingOutput();
            var presses = 0;
            var text = CreateText("a\tb") with { KeyDriven = true };

            await FastEngine().PlayAsync(text, output, new PlaybackProgress { TypedElements = 2 }, _ =>
            {
                presses++;
                return Task.CompletedTask;
            });

            Assert.AreEqual("   b", string.Concat(output.Elements));
            Assert.AreEqual(2, presses);
        }

        [TestMethod]
        public async Task KeyDrivenTypingStopsWhenWaitingForAKeyIsCanceled()
        {
            using var cancellation = new CancellationTokenSource();
            var output = new RecordingOutput();
            var progress = new PlaybackProgress();
            var text = CreateText("abc") with { KeyDriven = true };

            Task NextKeyPress(CancellationToken token)
            {
                if (output.Elements.Count == 1)
                {
                    cancellation.Cancel();
                }

                return Task.Delay(TimeSpan.Zero, token);
            }

            await Assert.ThrowsAsync<OperationCanceledException>(() => FastEngine().PlayAsync(text, output, progress, NextKeyPress, cancellation.Token));

            Assert.AreEqual("a", string.Concat(output.Elements));
            Assert.AreEqual(1, progress.TypedElements);
            await Assert.ThrowsAsync<ArgumentException>(() => FastEngine().PlayAsync(text, output, new PlaybackProgress()));
        }

        private static PlaybackEngine FastEngine(List<TimeSpan>? delays = null) => new(
            (delay, _) =>
            {
                delays?.Add(delay);
                return Task.CompletedTask;
            },
            () => 0.5);

        private static SavedText CreateText(string text) => new(Guid.NewGuid(), "Demo", text, StartDelayMilliseconds: 0);

        private sealed class RecordingOutput : IPlaybackOutput
        {
            public List<string> Elements { get; } = [];

            public int FailAfter { get; set; } = int.MaxValue;

            public string? ValidatedText { get; private set; }

            public void ValidateTarget(string text)
            {
                ValidatedText = text;
            }

            public void WriteTextElement(string textElement)
            {
                if (Elements.Count >= FailAfter)
                {
                    throw new InvalidOperationException("The destination changed.");
                }

                Elements.Add(textElement);
            }
        }
    }
}
