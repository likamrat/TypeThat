// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Diagnostics;

namespace TypeThat.Core
{
    // Logs exceptions that end the process. WinUI stops the process with 0xC000027B, without raising
    // Application.UnhandledException, when an exception escapes an async void method. The runtime rethrows that exception
    // from Task.ThrowAsync, so a first-chance handler that sees that frame can log it before the process ends.
    public static class TypeThatUnhandled
    {
        private static readonly object Gate = new();
        private static Action<string>? _write;
        private static Func<Exception, bool> _filter = _ => true;
        private static Exception? _last;
        private static bool _hooked;

        [ThreadStatic]
        private static bool _handling;

        // filter limits which escaping async void exceptions are logged, for a process that hosts other code.
        public static void Install(Action<string> write, Func<Exception, bool>? filter = null)
        {
            ArgumentNullException.ThrowIfNull(write);
            lock (Gate)
            {
                _write = write;
                _filter = filter ?? (_ => true);
                if (!_hooked)
                {
                    AppDomain.CurrentDomain.FirstChanceException += (_, args) => OnFirstChance(args.Exception);
                    _hooked = true;
                }
            }
        }

        public static void Log(string source, Exception? exception)
        {
            // The same exception can reach more than one handler; log it once.
            if (_write is not { } write || (exception is not null && ReferenceEquals(Interlocked.Exchange(ref _last, exception), exception)))
            {
                return;
            }

            write(exception is null
                ? TypeThatLog.Event("app.unhandled", ("source", source))
                : TypeThatLog.Failure("app.unhandled", exception, ("source", source)));
        }

        public static bool IsAsyncVoidRethrow(StackTrace stack)
        {
            ArgumentNullException.ThrowIfNull(stack);
            foreach (var frame in stack.GetFrames())
            {
                if (frame.GetMethod() is { DeclaringType.DeclaringType: var owner, Name: var name } &&
                    owner == typeof(Task) && name.Contains("ThrowAsync", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static void OnFirstChance(Exception exception)
        {
            if (_handling)
            {
                return;
            }

            _handling = true;
            try
            {
                if (IsAsyncVoidRethrow(new StackTrace(false)) && _filter(exception))
                {
                    Log("async", exception);
                }
            }
            catch (Exception)
            {
                // Logging must never change how the original exception is handled.
            }
            finally
            {
                _handling = false;
            }
        }
    }
}
