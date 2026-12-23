// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;
using TypeThat.Windows;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class CommandModifiersTests
    {
        // Windows presses a simulated left Ctrl (scan code 0x21D) before right Alt on layouts with AltGr.
        [TestMethod]
        [DataRow("AltGr", false, DisplayName = "AltGr")]
        [DataRow("AltGr AltGr", false, DisplayName = "AltGr repeating while held")]
        [DataRow("Shift AltGr", false, DisplayName = "Shift, then AltGr")]
        [DataRow("AltGr Shift", false, DisplayName = "AltGr, then Shift")]
        [DataRow("LeftCtrl RightAlt", true, DisplayName = "Left Ctrl and right Alt without AltGr")]
        [DataRow("LeftCtrl AltGr", true, DisplayName = "Left Ctrl, then AltGr")]
        [DataRow("AltGr LeftCtrl", true, DisplayName = "AltGr, then left Ctrl")]
        [DataRow("AltGr LeftCtrl -LeftCtrl", true, DisplayName = "Only right Alt still down")]
        [DataRow("InjectedCtrl RightAlt", true, DisplayName = "Injected Ctrl without a scan code")]
        [DataRow("RightAlt", true, DisplayName = "Right Alt without AltGr")]
        [DataRow("LeftCtrl", true, DisplayName = "Left Ctrl")]
        [DataRow("RightCtrl AltGr", true, DisplayName = "Right Ctrl and AltGr")]
        [DataRow("LeftAlt AltGr", true, DisplayName = "Left Alt and AltGr")]
        [DataRow("Win AltGr", true, DisplayName = "Win and AltGr")]
        [DataRow("AltGr -AltGr", false, DisplayName = "AltGr released")]
        [DataRow("AltGr -AltGr LeftCtrl", true, DisplayName = "Left Ctrl after AltGr")]
        [DataRow("AltGr -AltGr RightAlt", true, DisplayName = "Right Alt after the layout changed")]
        public void OnlyAltGrTypesWhileCtrlAndAltAreDown(string keys, bool commandModifierHeld)
        {
            var down = new HashSet<int>();
            var modifiers = new CommandModifiers(down.Contains);
            void Send(int key, uint scanCode, bool press)
            {
                // The hook sees each key before Windows updates its state.
                modifiers.Track((uint)key, scanCode, press);
                _ = press ? down.Add(key) : down.Remove(key);
                foreach (var (either, left, right) in new[] { (0x10, 0xA0, 0xA1), (0x11, 0xA2, 0xA3), (0x12, 0xA4, 0xA5) })
                {
                    _ = down.Contains(left) || down.Contains(right) ? down.Add(either) : down.Remove(either);
                }
            }

            foreach (var name in keys.Split(' '))
            {
                var press = name[0] != '-';
                switch (name.TrimStart('-'))
                {
                    case "AltGr":
                        Send(0xA2, 0x21D, press);
                        Send(0xA5, 0x38, press);
                        break;
                    case "LeftCtrl":
                        Send(0xA2, 0x1D, press);
                        break;
                    case "InjectedCtrl":
                        Send(0xA2, 0, press);
                        break;
                    case var other:
                        Send(other switch { "RightAlt" => 0xA5, "RightCtrl" => 0xA3, "LeftAlt" => 0xA4, "Shift" => 0xA0, _ => 0x5B }, 0, press);
                        break;
                }
            }

            Assert.AreEqual(commandModifierHeld, modifiers.Held);
            Assert.AreEqual(
                commandModifierHeld ? InputInterruptionMonitor.KeyRole.Interrupt : InputInterruptionMonitor.KeyRole.Advance,
                InputInterruptionMonitor.Classify(0x51, modifiers.Held));
        }

        [TestMethod]
        public async Task KeysPressedWhileAltGrIsHeldTypeOnceAfterItIsReleased()
        {
            var down = new HashSet<int>();
            var keyPresses = new SemaphoreSlim(0);
            var output = new HeldKeyOutput(down);

            // AltGr stays down for three keys. The second and third arrive while the first waits.
            down.UnionWith([0x11, 0x12]);
            keyPresses.Release();
            output.Waiting = waits =>
            {
                if (waits <= 2)
                {
                    keyPresses.Release();
                }
                else
                {
                    down.Clear();
                }
            };
            var text = new SavedText(Guid.NewGuid(), "Keys", "a\nb") { KeyDriven = true };
            await new PlaybackEngine().PlayAsync(text, output, new PlaybackProgress(), keyPresses.WaitAsync);

            Assert.AreEqual("a\nb", string.Concat(output.Elements));
            Assert.AreEqual(0, keyPresses.CurrentCount);
        }

        [TestMethod]
        [DataRow(0x11, DisplayName = "Ctrl")]
        [DataRow(0x12, DisplayName = "Alt")]
        [DataRow(0x5B, DisplayName = "Left Win")]
        [DataRow(0x5C, DisplayName = "Right Win")]
        public void AModifierPressedDuringTheFieldCheckIsWaitedFor(int key)
        {
            var down = new HashSet<int>();
            var output = new HeldKeyOutput(down) { Waiting = _ => down.Clear() };
            output.Checking = checks => _ = checks == 1 && down.Add(key);

            output.WriteTextElement("\n");

            Assert.AreEqual(2, output.Checks);
            Assert.AreEqual("\n", output.Elements.Single());
        }

        [TestMethod]
        public void AModifierThatStaysDownEndsTheWaitWithoutTyping()
        {
            var output = new HeldKeyOutput([0x11]);

            Assert.ThrowsException<OperationCanceledException>(() => output.WriteTextElement("\n"));

            Assert.AreEqual(CommandModifiers.ReleaseLimit, output.Time.Elapsed);
            Assert.AreEqual(0, output.Elements.Count);
        }

        [TestMethod]
        public void AnInterruptionEndsTheWaitForAModifier()
        {
            var output = new HeldKeyOutput([0x11]);
            output.Waiting = _ => output.Interrupted = true;

            Assert.ThrowsException<OperationCanceledException>(() => output.WriteTextElement("a"));

            Assert.AreEqual(1, output.Waits);
            Assert.AreEqual(0, output.Elements.Count);
        }

        [TestMethod]
        public void FocusThatMovesAwayDuringTheFieldCheckGetsNoCharacter()
        {
            var output = new HeldKeyOutput([]) { FocusAway = [TimeSpan.MaxValue] };
            output.Checking = checks => _ = checks == 2 ? throw new InvalidOperationException() : 0;

            Assert.ThrowsException<InvalidOperationException>(() => output.WriteTextElement("a"));

            Assert.AreEqual(CommandModifiers.FocusReturnLimit, output.Time.Elapsed);
            Assert.AreEqual(0, output.Elements.Count);
        }

        [TestMethod]
        [DataRow("a")]
        [DataRow("\n")]
        public void FocusThatMovesAndReturnsDoesNotPause(string textElement)
        {
            var output = new HeldKeyOutput([]) { FocusAway = [TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(10)] };

            output.WriteTextElement(textElement);

            Assert.AreEqual(3, output.Checks);
            Assert.AreEqual(8, output.Waits);
            Assert.AreEqual(textElement, output.Elements.Single());
        }

        [TestMethod]
        public void AWindowThatComesToTheFrontWhileFocusIsAwayPausesAtOnce()
        {
            var output = new HeldKeyOutput([]) { FocusAway = [TimeSpan.MaxValue] };
            output.Waiting = _ => output.Interrupted = true;

            Assert.ThrowsException<OperationCanceledException>(() => output.WriteTextElement("a"));

            Assert.AreEqual((1, 1), (output.Checks, output.Waits));
            Assert.AreEqual(0, output.Elements.Count);
        }

        [TestMethod]
        public void FocusThatKeepsMovingPausesWithoutTyping()
        {
            var output = new HeldKeyOutput([]) { FocusAway = [.. Enumerable.Repeat(TimeSpan.FromMilliseconds(5), CommandModifiers.FieldCheckLimit)] };

            Assert.ThrowsException<OperationCanceledException>(() => output.WriteTextElement("a"));

            Assert.AreEqual(CommandModifiers.FieldCheckLimit, output.Checks);
            Assert.AreEqual(0, output.Elements.Count);
        }

        [TestMethod]
        public void TypingWithoutAModifierNeverWaits()
        {
            var output = new HeldKeyOutput([0x10]);

            output.WriteTextElement("a");

            Assert.AreEqual(0, output.Waits);
            Assert.AreEqual(1, output.Checks);
            Assert.AreEqual("a", output.Elements.Single());
        }

        private sealed class HeldKeyOutput(HashSet<int> down) : IPlaybackOutput
        {
            private TimeSpan _checkedAt;

            internal List<string> Elements { get; } = [];

            internal ManualTime Time { get; } = new();

            internal Action<int>? Waiting { get; set; }

            internal Action<int>? Checking { get; set; }

            internal bool Interrupted { get; set; }

            // How long focus stays elsewhere after each of the first field checks.
            internal TimeSpan[] FocusAway { get; init; } = [];

            internal int Waits { get; private set; }

            internal int Checks { get; private set; }

            public void ValidateTarget(string text)
            {
            }

            public void WriteTextElement(string textElement)
            {
                if (!CommandModifiers.WaitForRelease(down.Contains, IsFocusUnchanged, CheckInterrupted, CheckField, Wait, Time))
                {
                    throw new OperationCanceledException();
                }

                Assert.IsFalse(down.Overlaps([0x11, 0x12, 0x5B, 0x5C]));
                Elements.Add(textElement);
            }

            private void CheckInterrupted()
            {
                if (Interrupted)
                {
                    throw new OperationCanceledException();
                }
            }

            private bool IsFocusUnchanged() => Checks > FocusAway.Length || Time.Elapsed - _checkedAt >= FocusAway[Checks - 1];

            private void CheckField()
            {
                Checks++;
                _checkedAt = Time.Elapsed;
                Checking?.Invoke(Checks);
            }

            private void Wait()
            {
                Waits++;
                Time.Elapsed += TimeSpan.FromMilliseconds(5);
                Waiting?.Invoke(Waits);
            }
        }
    }
}
