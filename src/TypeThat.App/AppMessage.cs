// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using System.Globalization;
using TypeThat.Core;

namespace TypeThat.App;

// A message that can leave the app in a Windows notification. No saved text, title, file path or other user content
// may reach one, so it's built only from the app's own strings and a shortcut's keys, never from an exception's text.
internal sealed class AppMessage
{
    // Windows allows 256 characters, including the one that ends the text.
    private const int NotificationLimit = 255;

    private AppMessage(string text) => Text = text;

    internal string Text { get; }

    internal string NotificationText => Text.Length <= NotificationLimit
        ? Text
        : Text[..(char.IsHighSurrogate(Text[NotificationLimit - 1]) ? NotificationLimit - 1 : NotificationLimit)];

    internal static AppMessage Fixed(Func<string, string> strings, string key) => new(strings(key));

    internal static AppMessage ForShortcut(Func<string, string> strings, string key, TextShortcut shortcut) =>
        new(string.Format(CultureInfo.CurrentCulture, strings(key), shortcut));

    // The version is only numbers, whatever GitHub answered.
    internal static AppMessage ForVersion(Func<string, string> strings, string key, Version version) =>
        new(string.Format(CultureInfo.CurrentCulture, strings(key), version));

    // Problems that only the editor reports have no text here.
    internal static AppMessage ForError(Func<string, string> strings, Exception exception, string fallback) =>
        exception is TypeThatProblemException problem && strings(problem.ResourceKey) is { Length: > 0 } reason
            ? new(reason)
            : Fixed(strings, fallback);
}
