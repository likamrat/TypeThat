// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App.Picker;
using TypeThat.Core;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class PickerTests
    {
        private static readonly TextShortcut Picker = new(3, 0x54);
        private static readonly TextShortcut First = new(3, 0x31);
        private static readonly TextShortcut Second = new(3, 0x32);
        private static readonly SavedText Sample = new(Guid.NewGuid(), "Sample", "one\r\n[end]\ntwo", Shortcut: First);

        [TestMethod]
        public void AConflictDoesNotDisableOtherShortcutsOrMutateSavedTexts()
        {
            var keys = new FakeKeys();
            keys.InUse.Add(Second);
            using var registry = keys.CreateRegistry();
            var other = Sample with { Id = Guid.NewGuid(), Shortcut = Second };
            var conflicts = registry.Apply(Picker, [Sample, other]);

            Assert.AreEqual(other, conflicts.Single().Text);
            Assert.AreEqual(Second, other.Shortcut);
            Assert.IsTrue(keys.Registered.ContainsValue(Picker));
            Assert.AreEqual(Sample, registry.Find(keys.IdOf(First))!.Text);
            Assert.IsFalse(registry.IsAvailable(Second));
            Assert.IsTrue(registry.IsAvailable(First));
            Assert.IsTrue(registry.IsAvailable(TextParts.BackShortcut(Sample)!));
            Assert.IsTrue(registry.IsAvailable(new(3, 0x33)));
            Assert.IsFalse(registry.HasBackShortcut(other.Id));
            Assert.AreEqual(3, keys.Registered.Count);

            keys.InUse.Clear();
            Assert.AreEqual(0, registry.Apply(Picker, [Sample, other]).Count);
            Assert.AreEqual(other, registry.Find(keys.IdOf(Second))!.Text);
        }

        [TestMethod]
        public void PickerAndDirectShortcutsTakePriorityOverOptionalBack()
        {
            var keys = new FakeKeys();
            using var registry = keys.CreateRegistry();
            var back = TextParts.BackShortcut(Sample)!;
            registry.Apply(Picker, [Sample]);
            var oldBack = keys.IdOf(back);
            Assert.IsTrue(registry.HasBackShortcut(Sample.Id));
            var other = Sample with { Id = Guid.NewGuid(), Shortcut = back };
            registry.Apply(Picker, [Sample, other]);
            Assert.IsNull(registry.Find(oldBack));
            Assert.IsFalse(registry.HasBackShortcut(Sample.Id));
            Assert.AreEqual(other, registry.Find(keys.IdOf(back))!.Text);

            registry.Apply(back, [Sample]);
            Assert.IsNull(registry.Find(keys.IdOf(back))!.Text);
            Assert.IsFalse(registry.HasBackShortcut(Sample.Id));
            Assert.IsFalse(keys.Registered.ContainsValue(Picker));
            Assert.AreEqual(Sample, registry.Apply(First, [Sample]).Single().Text);
            Assert.IsNull(registry.Find(keys.IdOf(First))!.Text);
        }

        [TestMethod]
        public void TrayPauseSurvivesNestedEditorFocusCaptureAndReloadWithoutResurrectingQueuedKeys()
        {
            var keys = new FakeKeys();
            using var registry = keys.CreateRegistry();
            var text = Sample;
            void Reload() => registry.Apply(Picker, [text]);

            Reload();
            var queue = keys.Registered.Keys.ToArray();
            Assert.AreEqual(3, queue.Length);
            registry.Paused = true;
            Reload();
            Assert.AreEqual(0, keys.Registered.Count);
            using (registry.Suspend(forEditor: true, Reload))
            {
                Assert.IsTrue(registry.CanToggle(busy: false, pickerVisible: false));
                using (registry.Suspend(forEditor: false, Reload))
                {
                    Assert.IsFalse(registry.CanToggle(busy: false, pickerVisible: false));
                    Assert.IsTrue(registry.IsAvailable(Second));
                    text = text with { Shortcut = Second };
                    Reload();
                }

                Assert.IsTrue(registry.CanToggle(busy: false, pickerVisible: false));
                Assert.AreEqual(0, keys.Registered.Count);
            }

            registry.Apply(null, []);
            Reload();
            Assert.IsTrue(registry.Paused);
            Assert.AreEqual(0, keys.Registered.Count);
            using (registry.Suspend(forEditor: true, Reload))
            {
                registry.Paused = false;
                Reload();
                Assert.AreEqual(0, keys.Registered.Count);
            }

            Assert.IsTrue(queue.All(id => registry.Find(id) is null));
            Assert.IsFalse(keys.Registered.ContainsValue(First));
            Assert.AreEqual(text, registry.Find(keys.IdOf(Second))!.Text);
            Assert.IsTrue(registry.HasBackShortcut(text.Id));
            Assert.IsTrue(keys.Registered.ContainsValue(Picker));
        }

        [TestMethod]
        public void TrayResumptionReportsConflictAndCanPauseRemainingRegistrations()
        {
            var keys = new FakeKeys();
            using var registry = keys.CreateRegistry();
            registry.Paused = true;
            registry.Apply(Picker, [Sample]);
            keys.InUse.Add(Picker);
            registry.Paused = false;
            var conflicts = registry.Apply(Picker, [Sample]);
            Assert.AreEqual(Picker, conflicts.Single().Shortcut);
            Assert.IsTrue(keys.Registered.ContainsValue(First));
            Assert.IsTrue(registry.CanToggle(busy: false, pickerVisible: false));
            Assert.IsFalse(registry.CanToggle(busy: true, pickerVisible: false));
            Assert.IsFalse(registry.CanToggle(busy: false, pickerVisible: true));
            registry.Paused = true;
            registry.Apply(Picker, [Sample]);
            Assert.AreEqual(0, keys.Registered.Count);
            using var restarted = keys.CreateRegistry();
            Assert.IsFalse(restarted.Paused);
        }

        [TestMethod]
        public void FailedUnregisterCannotReviveQueuedMessagesOrLeaveOtherKeysBound()
        {
            var keys = new FakeKeys();
            using var registry = keys.CreateRegistry();
            registry.Apply(Picker, [Sample]);
            var original = keys.IdOf(Picker);
            keys.FailRelease = original;
            registry.Paused = true;
            Assert.ThrowsException<Win32Exception>(() => registry.Apply(Picker, [Sample]));
            Assert.IsNull(registry.Find(original));
            Assert.AreEqual(1, keys.Registered.Count);
            registry.Paused = false;
            registry.Apply(Picker, [Sample]);
            Assert.IsNull(registry.Find(original));
            Assert.AreNotEqual(original, keys.IdOf(Picker));
        }

        [TestMethod]
        public void ChangedTextAndCaptureSuspensionRetireQueuedMessages()
        {
            var keys = new FakeKeys();
            using var registry = keys.CreateRegistry();
            registry.Apply(Picker, [Sample]);
            var original = keys.IdOf(First);
            registry.Apply(Picker, [Sample with { Text = "changed" }]);
            Assert.IsNull(registry.Find(original));
            var changed = keys.IdOf(First);
            registry.Apply(null, []);
            Assert.AreEqual(0, keys.Registered.Count);
            registry.Apply(Picker, [Sample]);
            Assert.IsNull(registry.Find(changed));
            Assert.AreEqual(Sample, registry.Find(keys.IdOf(First))!.Text);
        }

        [TestMethod]
        [DataRow(0x0D)]
        [DataRow(0x77)]
        public async Task WaitsUntilTheActivationKeyIsReleased(int activationKey)
        {
            var checks = 0;
            await PlaybackActivation.WaitForReleaseAsync((uint)activationKey, key =>
            {
                Assert.AreEqual((uint)activationKey, key);
                return ++checks > 1;
            }, CancellationToken.None);
            Assert.IsTrue(checks > 1, "The first check reported that the key was still held.");
        }

        [TestMethod]
        public async Task RetriesUntilTheCapturedFieldReportsFocus()
        {
            var attempts = 0;
            await PlaybackActivation.ConfirmFocusAsync(() => ++attempts > 1, CancellationToken.None);
            Assert.IsTrue(attempts > 1, "The first check reported that focus had not returned.");
        }

        [TestMethod]
        public async Task HeldShortcutTimesOutInsteadOfStartingTyping()
        {
            var problem = await Assert.ThrowsExceptionAsync<TypeThatProblemException>(() =>
                PlaybackActivation.WaitForReleaseAsync(First.Key, _ => false, CancellationToken.None));
            Assert.AreEqual(TypeThatProblemException.Kind.ReleaseShortcut, problem.Problem);
        }

        [TestMethod]
        public async Task FocusNeverRestoredRefusesPlayback()
        {
            var problem = await Assert.ThrowsExceptionAsync<TypeThatProblemException>(() =>
                PlaybackActivation.ConfirmFocusAsync(() => false, CancellationToken.None));
            Assert.AreEqual(TypeThatProblemException.Kind.DestinationChanged, problem.Problem);
        }

        [TestMethod]
        public async Task CancellationWhileCheckingFocusCannotAuthorizePlayback()
        {
            using var cancellation = new CancellationTokenSource();
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
                PlaybackActivation.ConfirmFocusAsync(() =>
                {
                    cancellation.Cancel();
                    return true;
                }, cancellation.Token));
        }

        [TestMethod]
        public async Task InterruptedTimedPartResumesInAnotherFieldWithoutRepeatingText()
        {
            var original = new RecordingField();
            var part = Sample with { Text = TextParts.Split(Sample.Text)[1], StartDelayMilliseconds = 0 };
            var progress = new PlaybackProgress();
            var engine = new PlaybackEngine((_, _) => throw new OperationCanceledException(), () => 0.5);
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => engine.PlayAsync(part, original, progress));
            var paused = PlaybackActivation.PauseAfterInterruption(Sample, progress.TypedElements, 1, closed: false, stopRequested: false);
            Assert.IsNotNull(paused);
            Assert.AreEqual(1, paused.Part);
            Assert.IsFalse(paused.CanResume(Sample with { Text = "edited" }));
            Assert.IsTrue(paused.CanResume(Sample));

            var chosen = new RecordingField();
            await new PlaybackEngine((_, _) => Task.CompletedTask, () => 0.5)
                .PlayAsync(part, chosen, new PlaybackProgress { TypedElements = paused.TypedElements });
            Assert.AreEqual("t", string.Concat(original.Elements));
            Assert.AreEqual("wo", string.Concat(chosen.Elements));
        }

        [TestMethod]
        public async Task InterruptedFirstDelayResumesFromTheStartInTheChosenField()
        {
            var original = new RecordingField();
            var part = Sample with { Text = TextParts.Split(Sample.Text)[1], StartDelayMilliseconds = 2000 };
            var progress = new PlaybackProgress();
            var interrupted = new OperationCanceledException();
            var error = await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
                new PlaybackEngine((_, _) => throw interrupted, () => 0.5).PlayAsync(part, original, progress));
            Assert.IsTrue(PlaybackActivation.IsInterruption(error, progress));
            var paused = PlaybackActivation.PauseAfterInterruption(Sample, progress.TypedElements, 1, closed: false, stopRequested: false);
            Assert.IsNotNull(paused);
            Assert.AreEqual(0, paused.TypedElements);
            Assert.AreEqual(1, paused.Part);
            Assert.IsFalse(paused.CanResume(Sample with { Text = "edited" }));

            var chosen = new RecordingField();
            var delays = new List<TimeSpan>();
            await new PlaybackEngine((delay, _) => { delays.Add(delay); return Task.CompletedTask; }, () => 0.5)
                .PlayAsync(part, chosen, new PlaybackProgress { TypedElements = paused.TypedElements });
            Assert.AreEqual(0, original.Elements.Count);
            Assert.AreEqual("two", string.Concat(chosen.Elements));
            Assert.AreEqual(TimeSpan.FromSeconds(2), delays[0]);
        }

        [TestMethod]
        [DataRow(TypeThatProblemException.Kind.DestinationChanged)]
        [DataRow(TypeThatProblemException.Kind.ReadOnly)]
        public async Task LosingTheFieldAfterTheFirstDelayPausesButARefusedFieldDoesNot(TypeThatProblemException.Kind problem)
        {
            var part = Sample with { Text = "one", StartDelayMilliseconds = 2000 };
            var field = new RecordingField { Problem = problem };
            var refused = new PlaybackProgress();
            var error = await Assert.ThrowsExceptionAsync<TypeThatProblemException>(() =>
                new PlaybackEngine((_, _) => throw new AssertFailedException("Unexpected delay"), () => 0.5).PlayAsync(part, field, refused));
            Assert.IsFalse(PlaybackActivation.IsInterruption(error, refused));

            field.Problem = null;
            var lost = new PlaybackProgress();
            error = await Assert.ThrowsExceptionAsync<TypeThatProblemException>(() =>
                new PlaybackEngine((_, _) => { field.Problem = problem; return Task.CompletedTask; }, () => 0.5).PlayAsync(part, field, lost));
            Assert.IsTrue(PlaybackActivation.IsInterruption(error, lost));
            Assert.AreEqual(0, field.Elements.Count);
        }

        [TestMethod]
        public void OnlyResumingTheSameTextKeepsAnEarlierPauseWhileItStarts()
        {
            var atStart = new PausedTyping(Sample.Id, Sample.Text, 0);
            Assert.IsTrue(PlaybackActivation.IsResuming(atStart, Sample, 0));
            Assert.IsTrue(PlaybackActivation.IsResuming(atStart with { TypedElements = 2 }, Sample, 2));

            Assert.IsFalse(PlaybackActivation.IsResuming(null, Sample, 0));
            Assert.IsFalse(PlaybackActivation.IsResuming(atStart with { TypedElements = 2 }, Sample, 0));
            Assert.IsFalse(PlaybackActivation.IsResuming(atStart, Sample with { Id = Guid.NewGuid() }, 0));
            Assert.IsFalse(PlaybackActivation.IsResuming(atStart, Sample with { Text = "edited" }, 0));
        }

        [TestMethod]
        public async Task IdleBeforeFirstKeyKeepsPartAndWaitsForAKeyOnResume()
        {
            var text = Sample with { KeyDriven = true };
            var part = text with { Text = TextParts.Split(text.Text)[1] };
            var output = new RecordingField();
            var progress = new PlaybackProgress();
            var engine = new PlaybackEngine((_, _) => throw new AssertFailedException("Unexpected delay"), () => 0.5);
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
                engine.PlayAsync(part, output, progress, _ => throw new OperationCanceledException()));
            var paused = PlaybackActivation.PauseAfterInterruption(text, progress.TypedElements, 1, closed: false, stopRequested: false);
            Assert.IsNotNull(paused);
            Assert.AreEqual(0, paused.TypedElements);
            Assert.AreEqual(1, paused.Part);
            Assert.AreEqual(3, paused.TotalElements);
            var key = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = engine.PlayAsync(part, output, progress, _ => key.Task);
            Assert.AreEqual(0, output.Elements.Count);
            key.SetResult();
            await resume;
            Assert.AreEqual("two", string.Concat(output.Elements));
        }

        [TestMethod]
        [DataRow(false, true)]
        [DataRow(true, false)]
        public void EscapeOrClosingDoesNotKeepAPause(bool closed, bool stopRequested)
        {
            var text = Sample with { KeyDriven = true };
            Assert.IsNull(PlaybackActivation.PauseAfterInterruption(text, 0, 0, closed, stopRequested));
            Assert.IsNull(PlaybackActivation.PauseAfterInterruption(text, 1, 1, closed, stopRequested));
            Assert.IsNull(PlaybackActivation.PauseAfterInterruption(Sample, 0, 0, closed, stopRequested));
            Assert.IsNull(PlaybackActivation.PauseAfterInterruption(Sample, 1, 0, closed, stopRequested));
        }

        [TestMethod]
        public async Task PinnedSamplePlaysByElementAndResumesWithoutRepeatingOrSubmitting()
        {
            var sample = Sample with { Text = "e\u0301\U0001F600\t\r\n[end]\nnext", KeyDriven = true };
            var state = new PickerState().Pin(sample.Id);
            var selected = PickerLayout.Build(state, [sample], [], "").Single().Rows.Single();
            Assert.IsTrue(selected.IsPinned);
            Assert.AreEqual(1, selected.Number);
            var text = selected.Text!;
            var part = text with { Text = TextParts.Split(text.Text)[0] };
            var progress = new PlaybackProgress();
            var output = new RecordingField();
            var engine = new PlaybackEngine((_, _) => throw new AssertFailedException("Unexpected delay"), () => 0.5);
            var presses = 0;
            Task NextKey(CancellationToken _) => ++presses == 3 ? throw new OperationCanceledException() : Task.CompletedTask;
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => engine.PlayAsync(part, output, progress, NextKey));
            var paused = PausedTyping.After(text, progress.TypedElements)!;
            Assert.AreEqual(2, paused.TypedElements);
            Assert.IsFalse(paused.CanResume(text with { Text = "replaced" }));
            Assert.IsTrue(paused.CanResume(text));
            await engine.PlayAsync(part, output, progress, NextKey);
            Assert.AreEqual(5, presses);
            CollectionAssert.AreEqual(new[] { "e\u0301", "\U0001F600", " ", " ", " ", " ", "\r\n" }, output.Elements);
            Assert.AreEqual(1, PartPosition.After(text, 0)!.Next);
            Assert.IsNull(PartPosition.After(text, 1));
        }

        private sealed class RecordingField : IPlaybackOutput
        {
            internal List<string> Elements { get; } = [];

            internal TypeThatProblemException.Kind? Problem { get; set; }

            public void ValidateTarget(string text)
            {
                Check();
                DestinationInputPolicy.Validate(text, TextDestinationKind.MultilineEditor);
            }

            public void WriteTextElement(string textElement)
            {
                Check();
                Elements.Add(textElement);
            }

            private void Check()
            {
                if (Problem is { } problem)
                {
                    throw new TypeThatProblemException(problem);
                }
            }
        }

        private sealed class FakeKeys
        {
            internal Dictionary<int, TextShortcut> Registered { get; } = [];

            internal HashSet<TextShortcut> InUse { get; } = [];

            internal int? FailRelease { get; set; }

            internal int IdOf(TextShortcut shortcut) => Registered.Single(pair => pair.Value == shortcut).Key;

            internal PickerShortcuts CreateRegistry() => new(
                (id, shortcut) => !InUse.Contains(shortcut) && !Registered.ContainsValue(shortcut) && Registered.TryAdd(id, shortcut),
                id =>
                {
                    if (FailRelease == id)
                    {
                        FailRelease = null;
                        throw new Win32Exception(5);
                    }

                    Assert.IsTrue(Registered.Remove(id));
                });
        }
    }
}
