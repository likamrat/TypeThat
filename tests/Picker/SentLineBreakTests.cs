// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using System.ComponentModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Windows;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class SentLineBreakTests
    {
        [TestMethod]
        [DataRow(0, DisplayName = "Field that keeps up")]
        [DataRow(40, DisplayName = "Field that lags behind")]
        public void ALineIsAddedOnlyAfterEveryTypedCharacterArrives(int waitsPerCharacter)
        {
            var field = new SlowField { WaitsPerCharacter = waitsPerCharacter };

            field.Type("ab\n\n\U0001F600c\n");
            field.Arrive();

            Assert.AreEqual("ab\n\n\U0001F600c\n", field.Text);
        }

        [TestMethod]
        public void TypingReplacesTheSelectionAndContinuesInTheMiddle()
        {
            var field = new SlowField { Text = "wxyz", Selection = (1, 3), WaitsPerCharacter = 3 };

            field.Type("ab\nc");
            field.Arrive();

            Assert.AreEqual("wab\ncz", field.Text);
        }

        [TestMethod]
        [DataRow(false, DisplayName = "Typed characters don't arrive")]
        [DataRow(true, DisplayName = "Control doesn't answer")]
        public void WithoutConfirmationNoLineIsAdded(bool silent)
        {
            var field = new SlowField { WaitsPerCharacter = int.MaxValue };
            field.Type("ab");
            field.Silent = silent;

            Assert.IsFalse(field.TryBreak());

            Assert.AreEqual(SentLineBreak.ArrivalLimit, field.Time.Elapsed);
            Assert.AreEqual(0, field.Inserts);
        }

        [TestMethod]
        public void AnInterruptionEndsTheWaitWithoutAddingALine()
        {
            var field = new SlowField { WaitsPerCharacter = int.MaxValue };
            field.Type("ab");
            field.Interrupted = true;

            Assert.Throws<OperationCanceledException>(() => field.TryBreak());

            Assert.AreEqual(0, field.Inserts);
        }

        [TestMethod]
        public void TheFieldIsCheckedAfterTheWaitAndBeforeTheLine()
        {
            var field = new SlowField { WaitsPerCharacter = 3, FieldChanged = true };
            field.Type("ab");

            Assert.Throws<InvalidOperationException>(() => field.TryBreak());

            Assert.AreEqual("ab", field.Text);
            Assert.AreEqual(0, field.Inserts);
        }

        [TestMethod]
        public void TheSlowFieldCheckRunsOncePerLine()
        {
            var field = new SlowField { WaitsPerCharacter = 3 };

            field.Type("ab\n\nc\n");

            Assert.AreEqual(3, field.FieldChecks);
        }

        [TestMethod]
        public void AHeldModifierDelaysTheLine()
        {
            var field = new SlowField { Down = 0x11, WaitsPerCharacter = 1 };
            field.Type("ab");

            Assert.IsFalse(field.TryBreak());
            Assert.AreEqual(0, field.Inserts);

            field.Down = 0;
            Assert.IsTrue(field.TryBreak());
        }

        [TestMethod]
        [DataRow(false, DisplayName = "While earlier characters arrive")]
        [DataRow(true, DisplayName = "During the field check")]
        public void AModifierPressedBeforeTheLineIsWaitedFor(bool duringFieldCheck)
        {
            var field = new SlowField { WaitsPerCharacter = 3 };
            field.Type("ab");
            var heldWaits = 0;
            field.Waiting = () =>
            {
                if (field.Down != 0 && ++heldWaits == 10)
                {
                    field.Down = 0;
                }
                else if (!duringFieldCheck && heldWaits == 0)
                {
                    field.Down = 0x11;
                }
            };
            field.Checking = checks => field.Down = duringFieldCheck && checks == 1 ? 0x11 : field.Down;

            Assert.IsTrue(field.TryBreak());

            Assert.AreEqual(10, heldWaits);
            Assert.AreEqual("ab\n", field.Text);
        }

        [TestMethod]
        public void FocusThatMovesDuringTheFieldCheckIsCheckedAgainBeforeTheLine()
        {
            var returned = new SlowField { FocusMoves = 1, WaitsPerCharacter = 1 };
            returned.Type("ab");
            Assert.IsTrue(returned.TryBreak());
            Assert.AreEqual((2, "ab\n"), (returned.FieldChecks, returned.Text));

            var moved = new SlowField { FocusMoves = 1, WaitsPerCharacter = 1 };
            moved.Type("ab");
            moved.Checking = checks => _ = checks == 2 ? throw new InvalidOperationException() : 0;
            Assert.Throws<InvalidOperationException>(() => moved.TryBreak());
            Assert.AreEqual("ab", moved.Text);
        }

        [TestMethod]
        public void AFullFieldPausesAndAnUncertainResultStops()
        {
            var full = new SlowField { Full = true };
            full.Type("ab");
            Assert.IsFalse(full.TryBreak());

            var unanswered = new SlowField { InsertTimesOut = true };
            unanswered.Type("ab");
            Assert.Throws<Win32Exception>(() => unanswered.TryBreak());
        }

        // Typed characters queue until the field gets to them, but a message is handled at once, as in Windows.
        private sealed class SlowField
        {
            private readonly Queue<char> _queue = new();
            private readonly SentLineBreak _lineBreak;
            private int _waits;

            internal SlowField() => _lineBreak = new(() => Silent ? null : Selection, Insert);

            internal string Text { get; set; } = "";

            internal (int Start, int End) Selection { get; set; }

            internal int WaitsPerCharacter { get; init; }

            internal bool Silent { get; set; }

            internal bool Interrupted { get; set; }

            internal bool FieldChanged { get; init; }

            internal bool Full { get; init; }

            internal bool InsertTimesOut { get; init; }

            internal int Inserts { get; private set; }

            internal int FieldChecks { get; private set; }

            internal int Down { get; set; }

            internal int FocusMoves { get; set; }

            internal Action? Waiting { get; set; }

            internal Action<int>? Checking { get; set; }

            internal ManualTime Time { get; } = new();

            internal void Type(string text)
            {
                foreach (var character in text)
                {
                    if (character == '\n')
                    {
                        Assert.IsTrue(TryBreak());
                        continue;
                    }

                    Assert.IsTrue(_lineBreak.TryTrackTyping(1, Check, Wait, Time));
                    _queue.Enqueue(character);
                    if (WaitsPerCharacter == 0)
                    {
                        Arrive();
                    }
                }
            }

            internal bool TryBreak() => _lineBreak.TryInsert(key => Down == key, () => FocusMoves-- <= 0, Check, CheckField, Wait, Time);

            internal void Arrive()
            {
                while (_queue.TryDequeue(out var character))
                {
                    Replace(character);
                }
            }

            private bool Insert()
            {
                Assert.AreEqual(0, Down);
                Inserts++;
                if (!Full && !InsertTimesOut)
                {
                    Replace('\n');
                }

                return !InsertTimesOut;
            }

            private void Replace(char character)
            {
                Text = Text[..Selection.Start] + character + Text[Selection.End..];
                Selection = (Selection.Start + 1, Selection.Start + 1);
            }

            private void Check()
            {
                if (Interrupted)
                {
                    throw new OperationCanceledException();
                }
            }

            private void CheckField()
            {
                FieldChecks++;
                Assert.AreEqual(0, _queue.Count);
                Checking?.Invoke(FieldChecks);
                if (FieldChanged)
                {
                    throw new InvalidOperationException();
                }
            }

            private void Wait()
            {
                Time.Elapsed += TimeSpan.FromMilliseconds(5);
                Waiting?.Invoke();
                if (++_waits % WaitsPerCharacter == 0 && _queue.TryDequeue(out var character))
                {
                    Replace(character);
                }
            }
        }
    }
}
