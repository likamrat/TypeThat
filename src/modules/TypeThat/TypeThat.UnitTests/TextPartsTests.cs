// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TextPartsTests
    {
        [TestMethod]
        public void MarkerLinesSplitTheTextAndKeepTheLineBreakBeforeThem()
        {
            Assert.AreEqual("Hello\r\n|First point\n|Second point", Parts("Hello\r\n[end]\r\nFirst point\n  [END]\t\nSecond point"));
        }

        [TestMethod]
        public void MarkersAddNoEmptyParts()
        {
            Assert.AreEqual("A\n|B\n", Parts("[end]\nA\n[end]\n[end]\nB\n[end]\n"));
            Assert.AreEqual("A\r\n|\r\n|B\r\n", Parts("A\r\n[end]\r\n\r\n[end]\r\nB\r\n[end]"));
        }

        [TestMethod]
        [DataRow("One paragraph.\n\nAnother paragraph.")]
        [DataRow("Say [end] when done.\n[end]x\n[ end ]")]
        [DataRow("[end]")]
        [DataRow("[end]\n[end]")]
        public void TextWithoutAMarkerLineIsOnePart(string text)
        {
            Assert.AreEqual(text, Parts(text));
        }

        [TestMethod]
        public void WithoutMarkersJoinsThePartsAsOneRun()
        {
            Assert.AreEqual("a\nb\n", TextParts.WithoutMarkers("a\n[end]\nb\n[end]\n"));
        }

        [TestMethod]
        public void PositionAdvancesGoesBackAndEndsAfterTheLastPart()
        {
            var text = CreateText("a\n[end]\nb\n[end]\nc");

            var next = PartPosition.After(text, 0)!;
            Assert.AreEqual(1, next.Next);
            Assert.AreEqual(3, next.Count);
            Assert.AreEqual(0, next.Back().Back().Next);
            Assert.IsNull(PartPosition.After(text, 2));
            Assert.IsNull(PartPosition.After(CreateText("no parts"), 0));
            Assert.IsTrue(next.CanContinue(text with { WordsPerMinute = 90 }));
            Assert.IsFalse(next.CanContinue(text with { Text = "a\n[end]\nb\n[end]\nc!" }));
            Assert.IsFalse(next.CanContinue(text with { Text = "a\nb\nc" }));
            Assert.IsFalse(next.CanContinue(null));
        }

        [TestMethod]
        public void PauseCountsCharactersOfThePausedPartOnly()
        {
            var text = CreateText("abc\n[end]\nde");

            Assert.AreEqual(4, PausedTyping.After(text, 1)!.TotalElements);
            Assert.AreEqual(2, PausedTyping.After(text, 1, part: 1)!.TotalElements);
            Assert.IsNull(PausedTyping.After(text, 2, part: 1));
        }

        [TestMethod]
        public async Task EachPartTypesOnItsOwn()
        {
            var text = CreateText("Intro\n[end]\nDemo");
            var typed = new List<string>();
            var engine = new PlaybackEngine((_, _) => Task.CompletedTask, () => 0.5);

            foreach (var part in TextParts.Split(text.Text))
            {
                var output = new Output();
                await engine.PlayAsync(text with { Text = part }, output);
                typed.Add(output.Typed);
            }

            Assert.AreEqual("Intro\n|Demo", string.Join("|", typed));
        }

        [TestMethod]
        public async Task KeyDrivenPartTypesOnlyThatPartOneKeyPressPerCharacterWithoutDelay()
        {
            var text = CreateText("ab\n[end]\ncd") with { KeyDriven = true, StartDelayMilliseconds = 2000 };
            var engine = new PlaybackEngine((_, _) => throw new AssertFailedException("A key-driven part must not wait."), () => 0.5);
            var typed = new List<string>();
            var presses = new List<int>();

            foreach (var part in TextParts.Split(text.Text))
            {
                var output = new Output();
                var count = 0;
                await engine.PlayAsync(text with { Text = part }, output, new PlaybackProgress(), _ =>
                {
                    count++;
                    return Task.CompletedTask;
                });
                typed.Add(output.Typed);
                presses.Add(count);
            }

            Assert.AreEqual("ab\n|cd", string.Join("|", typed));
            CollectionAssert.AreEqual(new List<int> { 3, 2 }, presses);
            Assert.AreEqual(1, PartPosition.After(text, 0)!.Next);
            Assert.IsNull(PartPosition.After(text, 1));
        }

        [TestMethod]
        public async Task PausedKeyDrivenPartResumesTheRestOfThatPartWithKeyPresses()
        {
            var text = CreateText("ab\n[end]\ncde") with { KeyDriven = true };
            var paused = PausedTyping.After(text, 1, part: 1)!;
            var output = new Output();
            var presses = 0;

            Assert.IsTrue(paused.CanResume(text with { KeyDriven = false }));
            await new PlaybackEngine((_, _) => Task.CompletedTask, () => 0.5).PlayAsync(
                text with { Text = TextParts.Split(text.Text)[paused.Part] },
                output,
                new PlaybackProgress { TypedElements = paused.TypedElements },
                _ =>
                {
                    presses++;
                    return Task.CompletedTask;
                });

            Assert.AreEqual("de", output.Typed);
            Assert.AreEqual(2, presses);
        }

        [TestMethod]
        public void BackShortcutAddsShiftOnlyForTextsInPartsWithoutShift()
        {
            var parts = CreateText("a\n[end]\nb") with { Shortcut = new TextShortcut(3, 0x31) };

            Assert.AreEqual(new TextShortcut(7, 0x31), TextParts.BackShortcut(parts));
            Assert.IsNull(TextParts.BackShortcut(parts with { Shortcut = new TextShortcut(7, 0x31) }));
            Assert.IsNull(TextParts.BackShortcut(parts with { Shortcut = null }));
            Assert.IsNull(TextParts.BackShortcut(parts with { Text = "a\nb" }));
        }

        [TestMethod]
        public void ATextCanTakeAnotherTextsBackShortcut()
        {
            var parts = CreateText("a\n[end]\nb") with { Shortcut = new TextShortcut(3, 0x31) };
            Func<TextShortcut, bool> taken = _ => throw new AssertFailedException("Windows must not be asked.");

            Assert.IsNull(TextShortcutConflict.Find([parts], Guid.NewGuid(), new TextShortcut(7, 0x31), null, taken));
        }

        private static string Parts(string text) => string.Join("|", TextParts.Split(text));

        private static SavedText CreateText(string text) => new(Guid.NewGuid(), "Demo", text, StartDelayMilliseconds: 0);

        private sealed class Output : IPlaybackOutput
        {
            public string Typed { get; private set; } = string.Empty;

            public void ValidateTarget(string text)
            {
            }

            public void WriteTextElement(string textElement) => Typed += textElement;
        }
    }
}
