// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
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

            await engine.PlayAsync(text, output);

            Assert.AreEqual(text.Text, string.Concat(output.Elements));
            Assert.Contains("\U0001F469\u200D\U0001F4BB", output.Elements);
            Assert.Contains("e\u0301", output.Elements);
            Assert.Contains("\r\n", output.Elements);
            Assert.AreEqual("]", output.Elements[^1]);
        }

        [TestMethod]
        public async Task CancellationDuringStartDelayDoesNotWriteAnything()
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

            await Assert.ThrowsAsync<OperationCanceledException>(() => engine.PlayAsync(CreateText("hello") with { StartDelayMilliseconds = 2000 }, output, cancellation.Token));

            Assert.IsEmpty(output.Elements);
        }

        [TestMethod]
        public async Task CancellationDuringPlaybackDoesNotWriteNextCharacter()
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

            await Assert.ThrowsAsync<OperationCanceledException>(() => engine.PlayAsync(CreateText("abc"), output, cancellation.Token));

            Assert.AreEqual("a", string.Concat(output.Elements));
        }

        [TestMethod]
        public async Task InvalidDestinationRejectsWholeTextBeforeWriting()
        {
            var output = new RecordingOutput { RejectMultiline = true };

            await Assert.ThrowsAsync<InvalidOperationException>(() => FastEngine().PlayAsync(CreateText("first\nsecond"), output));

            Assert.IsEmpty(output.Elements);
        }

        [TestMethod]
        public async Task ChangedTargetStopsWithoutContinuingInAnotherField()
        {
            var output = new RecordingOutput { FailAfter = 1 };
            var engine = FastEngine();

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(CreateText("abc"), output));

            Assert.AreEqual("a", string.Concat(output.Elements));
            output.FailAfter = int.MaxValue;
            await engine.PlayAsync(CreateText("z"), output);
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
            var first = engine.PlayAsync(CreateText("a") with { StartDelayMilliseconds = 1 }, output);
            await started.Task;

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(CreateText("b"), output));
            release.SetResult();
            await first;

            Assert.AreEqual("a", string.Concat(output.Elements));
        }

        [TestMethod]
        public async Task NewTextUsesTheDefaultHumanTypingPace()
        {
            var delays = new List<TimeSpan>();
            var engine = new PlaybackEngine(
                (delay, _) =>
                {
                    delays.Add(delay);
                    return Task.CompletedTask;
                },
                () => 0.5);

            await engine.PlayAsync(new SavedText(Guid.NewGuid(), "New text", "abc"), new RecordingOutput());

            CollectionAssert.AreEqual(
                new[] { TimeSpan.FromMilliseconds(2000), TimeSpan.FromMilliseconds(240), TimeSpan.FromMilliseconds(240) },
                delays);
        }

        [TestMethod]
        public async Task PacingUsesConfiguredSpeedStartDelayAndPunctuationPauses()
        {
            var delays = new List<TimeSpan>();
            var engine = new PlaybackEngine(
                (delay, _) =>
                {
                    delays.Add(delay);
                    return Task.CompletedTask;
                },
                () => 0.5);

            await engine.PlayAsync(CreateText("a.b") with { WordsPerMinute = 60, StartDelayMilliseconds = 1000 }, new RecordingOutput());

            CollectionAssert.AreEqual(new[] { TimeSpan.FromMilliseconds(1000), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(600) }, delays);
        }

        [TestMethod]
        public async Task SteadyPacingDoesNotAddNaturalPauses()
        {
            var delays = new List<TimeSpan>();
            var engine = new PlaybackEngine(
                (delay, _) =>
                {
                    delays.Add(delay);
                    return Task.CompletedTask;
                },
                () => throw new AssertFailedException("Steady pacing must not request randomness."));

            await engine.PlayAsync(CreateText("a.b") with { WordsPerMinute = 60, NaturalPauses = false }, new RecordingOutput());

            CollectionAssert.AreEqual(new[] { TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200) }, delays);
        }

        [TestMethod]
        public async Task InvalidUnicodeAndControlCharactersNeverReachOutput()
        {
            var output = new RecordingOutput();
            var engine = FastEngine();
            foreach (var content in new[] { "\uD800", "text\0", "\u001B[31m" })
            {
                await Assert.ThrowsAsync<ArgumentException>(() => engine.PlayAsync(CreateText(content), output));
            }

            Assert.IsEmpty(output.Elements);
        }

        private static PlaybackEngine FastEngine() => new((_, _) => Task.CompletedTask, () => 0.5);

        private static SavedText CreateText(string text) => new(Guid.NewGuid(), "Demo", text, StartDelayMilliseconds: 0);

        private sealed class RecordingOutput : IPlaybackOutput
        {
            public List<string> Elements { get; } = [];

            public bool RejectMultiline { get; init; }

            public int FailAfter { get; set; } = int.MaxValue;

            public void ValidateTarget(string text)
            {
                if (RejectMultiline && text.Contains('\n', StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("This destination accepts single-line text only.");
                }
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
