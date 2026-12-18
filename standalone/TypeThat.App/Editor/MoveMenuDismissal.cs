// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.App.Editor;

internal sealed class MoveMenuDismissal
{
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal bool Interrupted { get; private set; }

    internal void Closed() => _finished.TrySetResult();

    internal void Interrupt()
    {
        // The page may disappear after Closed but before its continuation runs.
        Interrupted = true;
        _finished.TrySetResult();
    }

    internal async Task WaitAsync()
    {
        try
        {
            await _finished.Task.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException("The row menu did not close. The move was not saved.", exception);
        }
    }
}
