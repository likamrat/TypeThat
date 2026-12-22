// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace TypeThat.Core
{
    public sealed class TypeThatUnhandled(Action<string> write)
    {
        private Exception? _last;

        [ThreadStatic]
        private static bool _handling;

        public void Log(Exception? exception)
        {
            // The same exception can reach more than one handler; log it once.
            if (exception is not null && ReferenceEquals(Interlocked.Exchange(ref _last, exception), exception))
            {
                return;
            }

            write("operation.failed");
        }

        private static bool IsAsyncVoidRethrow()
        {
            foreach (var frame in new StackTrace(false).GetFrames())
            {
                if (frame.GetMethod() is { DeclaringType.DeclaringType: var owner, Name: var name } &&
                    owner == typeof(Task) && name.Contains("ThrowAsync", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // WinUI can terminate on an async void exception without raising UnhandledException.
        // The runtime rethrows it from Task.ThrowAsync before the process exits.
        public void OnFirstChance(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (_handling)
            {
                return;
            }

            _handling = true;
            try
            {
                if (IsAsyncVoidRethrow())
                {
                    Log(args.Exception);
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
