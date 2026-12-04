// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TypeThatLogTests
    {
        [TestMethod]
        public void EventWritesNameAndFieldsAsSingleTokens()
        {
            var id = Guid.Parse("3f2a8c1e-0000-4000-8000-000000000001");

            var line = TypeThatLog.Event(
                "typing.pause",
                ("textId", id),
                ("typed", 1234),
                ("shared", true),
                ("reason", TypeThatProblemException.Kind.DestinationChanged),
                ("duration", TimeSpan.FromSeconds(1.5)),
                ("folder", null));

            Assert.AreEqual(
                "TypeThat typing.pause textId=3f2a8c1e-0000-4000-8000-000000000001 typed=1234 shared=true reason=DestinationChanged duration=1500ms folder=none",
                line);
        }

        [TestMethod]
        public void FreeTextValuesCannotBreakTheLineOrRunLong()
        {
            var line = TypeThatLog.Event("x", ("reason", "a b=c\r\nnext " + new string('z', 200)));

            Assert.IsFalse(line.Contains('\n', StringComparison.Ordinal));
            Assert.AreEqual(2, line.Split(' ').Length - 1);
            Assert.IsTrue(line.EndsWith("reason=a_b_c__next_" + new string('z', 52), StringComparison.Ordinal));
        }

        [TestMethod]
        public void FailureKeepsTypesCodesAndStacksButNotMessages()
        {
            Exception exception;
            try
            {
                throw new AggregateException(
                    new IOException(@"Could not find C:\Users\someone\secret plan.txt"),
                    new TypeThatProblemException(TypeThatProblemException.Kind.ReadOnly, new Win32Exception(5, "Secret text")));
            }
            catch (AggregateException caught)
            {
                exception = caught;
            }

            var log = TypeThatLog.Failure("operation.failed", exception, ("operation", "SaveTextFailed"));

            StringAssert.StartsWith(log, "TypeThat operation.failed operation=SaveTextFailed" + Environment.NewLine + "exception=System.AggregateException hresult=0x80131500");
            StringAssert.Contains(log, nameof(FailureKeepsTypesCodesAndStacksButNotMessages));
            StringAssert.Contains(log, "  exception=System.IO.IOException hresult=0x80131620");
            StringAssert.Contains(log, "  exception=TypeThat.Core.TypeThatProblemException hresult=0x80131509 reason=ReadOnly");
            StringAssert.Contains(log, "    exception=System.ComponentModel.Win32Exception hresult=0x80004005 native=5");
            Assert.IsFalse(log.Contains("secret", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(log.Contains("Users", StringComparison.Ordinal));
        }

        [TestMethod]
        public void AsyncVoidExceptionIsLoggedOnceWithItsStack()
        {
            var lines = new List<string>();
            TypeThatUnhandled.Install(lines.Add, exception => exception is NotSupportedException);
            var context = new CatchingContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                ThrowAfterAwait();
                context.RunAll();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }

            Assert.IsInstanceOfType<NotSupportedException>(context.Escaped);
            Assert.AreEqual(1, lines.Count);
            StringAssert.StartsWith(lines[0], "TypeThat app.unhandled source=async");
            StringAssert.Contains(lines[0], nameof(ThrowAfterAwait));
            Assert.IsFalse(lines[0].Contains("not logged", StringComparison.Ordinal));

            TypeThatUnhandled.Log("xaml", context.Escaped);
            Assert.AreEqual(1, lines.Count);
        }

        private static async void ThrowAfterAwait()
        {
            await Task.Yield();
            throw new NotSupportedException("not logged");
        }

        // Runs posted work on the test thread and keeps the exception WinUI would have ended the process with.
        private sealed class CatchingContext : SynchronizationContext
        {
            private readonly Queue<(SendOrPostCallback Callback, object? State)> _work = new();

            public Exception? Escaped { get; private set; }

            public override void Post(SendOrPostCallback d, object? state)
            {
                lock (_work)
                {
                    _work.Enqueue((d, state));
                }
            }

            public void RunAll()
            {
                for (var idle = 0; idle < 200; idle++)
                {
                    (SendOrPostCallback Callback, object? State) next;
                    lock (_work)
                    {
                        if (!_work.TryDequeue(out next))
                        {
                            next = default;
                        }
                    }

                    if (next.Callback is null)
                    {
                        Thread.Sleep(10);
                        continue;
                    }

                    try
                    {
                        next.Callback(next.State);
                    }
                    catch (NotSupportedException exception)
                    {
                        Escaped = exception;
                        return;
                    }
                }
            }
        }
    }
}
