// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App.Editor;

namespace TypeThat.Editor.Tests;

[TestClass]
public sealed class EditorFocusTests
{
    [DataTestMethod]
    [DataRow(783, 815, 679)] // A button the message would cover moves up just enough.
    [DataRow(809, 841, 705)] // Its edge was already cut off.
    [DataRow(820, 852, null)] // Mostly out of view before the message.
    [DataRow(600, 632, null)] // Still in view: the page stays where the reader left it.
    [DataRow(1423, 1455, null)] // Scrolled away on purpose.
    [DataRow(-40, 800, null)]
    [DataRow(10, 820, 649)] // Taller than what is left: keep its top.
    public void AMessageKeepsTheFocusedAreaInViewWithoutOtherwiseMovingThePage(int top, int bottom, int? expected) =>
        Assert.AreEqual((double?)expected, PageScroll.AfterShrinking(639, 828, 775, top, bottom));

    [DataTestMethod]
    [DataRow(783, 944, 755)] // The text below the preview buttons comes into view with them.
    [DataRow(100, 261, 639)]
    [DataRow(-30, 131, 609)]
    public void ShowingThePreviewScrollsNoFurtherThanNeeded(int top, int bottom, int expected) =>
        Assert.AreEqual(expected, PageScroll.ToShow(639, 828, top, bottom));

    [DataTestMethod]
    [DataRow(2, 3, 0, 3)]
    [DataRow(0, 4, 0, 2)]
    [DataRow(4, 5, 2, 3)]
    [DataRow(9, 0, 5, 0)]
    public void SavingATrimmedTitleKeepsTheSelectedCharacters(int start, int length, int expectedStart, int expectedLength)
    {
        var selection = new EditorSelection("  Alpha  ", start, length);
        Assert.AreEqual((expectedStart, expectedLength), selection.ForText("Alpha"));
    }

    [TestMethod]
    public void CancelKeepsOriginalWhitespaceAndSelection()
    {
        var selection = new EditorSelection("  Alpha  ", 3, 4);
        Assert.AreEqual((3, 4), selection.ForText("  Alpha  "));
    }

    [TestMethod]
    public void SaveDoesNotStealFocusAfterTheUserNavigatesAway()
    {
        var title = new object();
        var fallback = new object();
        var other = new object();
        var focus = new EditorFocus<object>(title, fallback);
        Assert.AreSame(title, focus.Target(fallback));
        Assert.IsNull(focus.Target(other));
        Assert.IsNull(focus.Target(other, invalidField: title));
    }

    [TestMethod]
    public void EditingIgnoresTheLateScrollToTheFallbackButNotLaterNavigation()
    {
        var row = new object();
        var exportLogs = new object();
        var scroll = new FallbackScroll();
        Assert.IsFalse(scroll.Ignores(exportLogs));

        var focus = EditorFocus<object>.Begin(row, () => exportLogs, null);
        scroll.Displaced(focus.Displaced);
        Assert.IsTrue(scroll.Ignores(exportLogs));

        // A dialog can close back to the fallback before the row has focus again.
        scroll.Focusing(exportLogs, busy: true);
        scroll.Focusing(focus.Target(exportLogs), busy: false);

        // WinUI can ask to show the fallback only after the row has focus again.
        Assert.IsTrue(scroll.Ignores(exportLogs));
        Assert.IsFalse(scroll.Ignores(row));

        scroll.Focusing(exportLogs, busy: false);
        Assert.IsFalse(scroll.Ignores(exportLogs), "Going to the control on purpose must scroll to it.");
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplacingAnOpenStatusDoesNotLookLikeUserNavigation(bool missingBody)
    {
        var title = new object();
        var body = new object();
        var closeStatus = new object();
        var exportLogs = new object();
        var statusEnabled = true;
        var current = title;

        // Model the tab order: editor, status Close button, Export logs.
        var focus = EditorFocus<object>.Begin(title,
            () => current = statusEnabled ? closeStatus : exportLogs,
            enabled => statusEnabled = enabled);
        Assert.IsTrue(statusEnabled, "The old message must stay interactive during the save.");
        if (current == closeStatus)
        {
            current = exportLogs;
        }

        var target = focus.Target(current, missingBody ? body : null);
        Assert.AreSame(missingBody ? body : title, target);
        Assert.IsNull(focus.Target(new object()), "A deliberate focus change still wins.");
    }

    [TestMethod]
    public void ValidationOverridesSaveButtonButCancellationReturnsToIt()
    {
        var save = new object();
        var fallback = new object();
        var body = new object();
        var focus = new EditorFocus<object>(save, fallback);
        Assert.AreSame(body, focus.Target(fallback, invalidField: body));
        Assert.AreSame(save, focus.Target(fallback));
    }

    [TestMethod]
    public void ModalDismissalCanReplaceTheFlyoutButLaterNavigationStillWins()
    {
        var owner = new object();
        var titleBar = new WindowFallback();
        var navigation = new object();
        var initial = new EditorFocus<object>(owner, new object());
        var returned = initial.AfterDismissal<WindowFallback>(titleBar);

        Assert.AreSame(owner, returned.Target(titleBar));
        Assert.IsNull(returned.Target(navigation));
        Assert.IsNull(initial.Target(titleBar), "An ordinary command has no modal return.");
    }

    [TestMethod]
    public void DialogReturnDoesNotAdoptAnUnrelatedControl()
    {
        var owner = new object();
        var original = new object();
        var navigation = new object();
        var focus = new EditorFocus<object>(owner, original);

        Assert.IsNull(focus.AfterDismissal<WindowFallback>(navigation).Target(navigation));
        Assert.AreSame(owner, focus.AfterDismissal<WindowFallback>(original).Target(original));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ImportDetailsCannotReclaimActionsAfterNavigation(bool navigated)
    {
        var actions = new object();
        var titleBar = new WindowFallback();
        var picker = new EditorFocus<object>(actions, new object()).AfterDismissal<WindowFallback>(titleBar);
        var details = picker.BeforeNextDialog(navigated ? new object() : titleBar);

        // Both the native picker and the details dialog can return to the same title bar.
        var returned = details.AfterDismissal<WindowFallback>(titleBar);
        Assert.AreSame(navigated ? null : actions, returned.Target(titleBar));
        Assert.IsNull(returned.Target(new object()));
    }

    private sealed class WindowFallback
    {
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task HidingDuringDismissalWinsEvenWhenClosedAlreadySignalled(bool closedFirst)
    {
        var dismissal = new MoveMenuDismissal();
        var pending = dismissal.WaitAsync();
        if (closedFirst)
        {
            dismissal.Closed();
        }

        dismissal.Interrupt();
        await pending;
        Assert.IsTrue(dismissal.Interrupted);
    }

    [TestMethod]
    public async Task LateCloseCannotResumeAnInterruptedMoveOrReleaseTheNextOne()
    {
        var previous = new MoveMenuDismissal();
        previous.Interrupt();
        var next = new MoveMenuDismissal();
        var pending = next.WaitAsync();

        previous.Closed();
        Assert.IsTrue(previous.Interrupted);
        Assert.IsFalse(pending.IsCompleted);

        next.Closed();
        await pending;
        Assert.IsFalse(next.Interrupted);
    }

    [TestMethod]
    public void DropKeepsTheSameEditorEvenWhenItsRowIsHiddenOrRecreated()
    {
        var field = new object();
        var fallback = new object();
        var edited = Guid.NewGuid();
        var focus = new EditorFocus<object>(field, fallback);

        Assert.AreSame(field, focus.DropTarget(fallback, edited, edited));
        Assert.IsNull(focus.DropTarget(fallback, edited, Guid.NewGuid()));
        Assert.IsNull(focus.DropTarget(new object(), edited, edited));
    }

    [TestMethod]
    public void DropLeavesListOriginsAndUndisplacedControlsAlone()
    {
        var listFallback = new object();
        var edited = Guid.NewGuid();
        var listOrigin = new EditorFocus<object>(null, listFallback);
        Assert.IsNull(listOrigin.DropTarget(listFallback, edited, edited));

        var unaffected = new object();
        var focus = new EditorFocus<object>(unaffected, unaffected);
        Assert.IsNull(focus.DropTarget(unaffected, edited, edited));
    }
}
