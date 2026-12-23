// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

namespace TypeThat.Windows
{
    // The full field check asks the app many questions, which takes seconds in a slow app, and focus can move meanwhile.
    // Windows reports the front window and the focused control without the app's help, so this notices the move just before
    // a key or line is sent. Fields without a window of their own, such as those in a web page, share one control, so a
    // move between them isn't noticed here.
    internal sealed class LastFocusCheck(Func<nint> readFrontWindow, Func<nint> readFocusedControl)
    {
        private nint _window;
        private nint _control;

        internal void Start()
        {
            _window = readFrontWindow();
            _control = readFocusedControl();
        }

        internal bool IsUnchanged() => readFrontWindow() == _window && readFocusedControl() == _control;
    }
}
