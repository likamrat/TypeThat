// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.App.Editor;

// Disabling a focused control moves focus before the operation awaits storage.
// Later navigation takes precedence over both restoration and validation.
internal readonly record struct EditorFocus<T>(T? Origin, object? Displaced) where T : class
{
    internal static EditorFocus<T> Begin(T? origin, Func<object?> disableEditor, Action<bool>? setStatusEnabled)
    {
        // A previous message's Close or action button disappears when the next status replaces it.
        // Exclude it only during synchronous focus transfer, not while waiting for the operation.
        setStatusEnabled?.Invoke(false);
        try
        {
            return new(origin, disableEditor());
        }
        finally
        {
            setStatusEnabled?.Invoke(true);
        }
    }

    internal T? Target(object? current, T? invalidField = null) =>
        ReferenceEquals(current, Displaced) ? invalidField ?? Origin : null;

    // A dismissed popup can return to the window instead of the now-disabled command owner.
    // Only adopt that fallback at dismissal, never when the later storage operation completes.
    internal EditorFocus<T> AfterDismissal<TFallback>(object? current) where TFallback : class =>
        current is TFallback ? this with { Displaced = current } : this;

    // A second dialog can return to the same fallback even if the user moved on between dialogs.
    internal EditorFocus<T> BeforeNextDialog(object? current) =>
        ReferenceEquals(current, Displaced) ? this : default;

    internal T? DropTarget(object? current, Guid? editedBefore, Guid? editedNow) =>
        editedBefore.HasValue && editedBefore == editedNow && !ReferenceEquals(Origin, Displaced)
            ? Target(current) : null;
}

// WinUI scrolls to the control that takes focus when an operation disables the editor, sometimes only
// after focus has been restored. Ignore that scroll until something focuses the control afresh.
internal sealed class FallbackScroll
{
    private object? _fallback;

    internal void Displaced(object? fallback) => _fallback = fallback;

    internal void Focusing(object? next, bool busy)
    {
        // While busy, a closing dialog can hand focus back to the same control.
        if (!busy && ReferenceEquals(next, _fallback))
        {
            _fallback = null;
        }
    }

    internal bool Ignores(object? target) => target is not null && ReferenceEquals(target, _fallback);
}

// Scroll positions for the editor page. Top and bottom are relative to the visible part of the page.
internal static class PageScroll
{
    // The shortest scroll that shows the whole area, or its top when it is taller than the page.
    internal static double ToShow(double offset, double height, double top, double bottom) =>
        top < 0 || bottom - top > height ? offset + top
        : bottom > height ? offset + bottom - height
        : offset;

    // Less than half a button. Starting the preview moves its buttons down a little, and positions are rarely whole.
    private const double Cut = 14;

    // An opening message makes the page shorter. Move only an area that was in view and no longer is, never one
    // the user scrolled away from.
    internal static double? AfterShrinking(double offset, double before, double after, double top, double bottom) =>
        top >= -Cut && bottom <= before + Cut && bottom > after ? ToShow(offset, after, top, bottom) : null;
}

internal readonly record struct EditorSelection(string Text, int Start, int Length)
{
    internal (int Start, int Length) ForText(string current)
    {
        // Only the saved title is trimmed. A cancelled replacement keeps the original whitespace.
        var removed = current.Length < Text.Length && Text.AsSpan().Trim().SequenceEqual(current)
            ? Text.Length - Text.AsSpan().TrimStart().Length : 0;
        var start = Math.Clamp(Start - removed, 0, current.Length);
        var end = Math.Clamp(Start + Length - removed, start, current.Length);
        return (start, end - start);
    }
}
