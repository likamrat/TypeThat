// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using TypeThat.App.Editor;
using TypeThat.Data;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinUIEx;
using WinUIEx.Messaging;

namespace TypeThat.App;

public sealed partial class MainWindow : WindowEx
{
    private static readonly uint CloseForUninstall = PInvoke.RegisterWindowMessage("TypeThat.CloseForUninstall");
    private readonly ResourceLoader _resources = new();
    private readonly TaskCompletionSource<bool> _setup = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _cancelCopy = new();
    private string? _destination;
    private bool _restoreMaximized;

    public MainWindow()
    {
        InitializeComponent();
        Title = "TypeThat";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "TypeThat.ico"));
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(WindowTitleBar);

        // By default the system-drawn window buttons keep the colors of the theme the app started in.
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        WindowStateChanged += (_, state) =>
        {
            if (state != WindowState.Minimized)
            {
                _restoreMaximized = state == WindowState.Maximized;
            }
        };

        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var scale = this.GetDpiForWindow() / 96d;
        this.CenterOnScreen(Math.Min(1200, workArea.Width * 0.94 / scale), Math.Min(900, workArea.Height * 0.94 / scale));
    }

    internal void SetEditor(TypeThatPage editor) => EditorHost.Content = editor;

    internal bool IsMinimized => AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    internal bool HasWarning => Status.IsOpen && Status.Severity == InfoBarSeverity.Warning;

    internal void AnnounceWarning(AppMessage message)
    {
        FrameworkElementAutomationPeer.CreatePeerForElement(Status)?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionAborted,
            AutomationNotificationProcessing.ImportantMostRecent,
            message.Text,
            "TypeThatWarning");
    }

    internal static bool IsUninstallRequest(uint messageId) => CloseForUninstall != 0 && messageId == CloseForUninstall;

    internal async Task<bool> ChooseLibraryAsync(string destination)
    {
        // The tray takes over after setup. Never interrupt the folder picker or a running copy.
        using var monitor = new WindowMessageMonitor(this);
        monitor.WindowMessageReceived += (_, args) =>
        {
            if (IsUninstallRequest(args.Message.MessageId) && CopyFolder.IsEnabled)
            {
                args.Handled = true;
                _setup.TrySetResult(false);
            }
        };

        _destination = destination;
        Welcome.Visibility = Visibility.Visible;
        AppWindow.Closing += CancelSetup;
        ShowEditor();
        FocusFirstChoice();
        var ready = await _setup.Task;
        AppWindow.Closing -= CancelSetup;
        Welcome.Visibility = Visibility.Collapsed;
        _cancelCopy.Dispose();
        return ready;
    }

    private void FocusFirstChoice()
    {
        // WinUI can assign title-bar focus after Activate returns. Wait for the first
        // layout, but never move focus back after input, deactivation or a choice.
        var interrupted = false;
        KeyEventHandler key = (_, _) => interrupted = true;
        PointerEventHandler pointer = (_, _) => interrupted = true;
        RootGrid.PreviewKeyDown += key;
        RootGrid.AddHandler(UIElement.PointerPressedEvent, pointer, handledEventsToo: true);
        Activated += OnActivation;

        if (CopyFolder.IsLoaded)
        {
            QueueFocus();
        }
        else
        {
            CopyFolder.Loaded += OnLoaded;
        }

        void OnActivation(object sender, WindowActivatedEventArgs args) =>
            interrupted |= args.WindowActivationState == WindowActivationState.Deactivated;

        void OnLoaded(object sender, RoutedEventArgs args)
        {
            CopyFolder.Loaded -= OnLoaded;
            QueueFocus();
        }

        void QueueFocus() => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            RootGrid.PreviewKeyDown -= key;
            RootGrid.RemoveHandler(UIElement.PointerPressedEvent, pointer);
            Activated -= OnActivation;
            if (!interrupted && !_setup.Task.IsCompleted && CopyFolder.IsLoaded && CopyFolder.IsEnabled &&
                PInvoke.GetForegroundWindow() == (HWND)this.GetWindowHandle() &&
                FocusManager.GetFocusedElement(CopyFolder.XamlRoot) is not Button)
            {
                CopyFolder.Focus(FocusState.Keyboard);
            }
        });
    }

    private void CancelSetup(AppWindow sender, AppWindowClosingEventArgs args)
    {
        args.Cancel = true;
        CancelSetup_Click(this, null);
    }

    private void CancelSetup_Click(object sender, RoutedEventArgs? args)
    {
        _cancelCopy.Cancel();
        if (CopyFolder.IsEnabled)
        {
            _setup.TrySetResult(false);
        }
    }

    private void StartFresh_Click(object sender, RoutedEventArgs args)
    {
        try
        {
            FirstRunLibrary.StartFresh(_destination!);
            _setup.TrySetResult(true);
        }
        catch (Exception exception) when (App.IsExpectedError(exception))
        {
            ReportSetup("StartFreshFailed", InfoBarSeverity.Error);
        }
    }

    private async void CopyFolder_Click(object sender, RoutedEventArgs args)
    {
        CopyFolder.IsEnabled = StartFresh.IsEnabled = false;
        try
        {
            var source = TypeThatFolderLocations.PickFolder(this.GetWindowHandle());
            if (source is null)
            {
                ReportSetup("CopyCanceled", InfoBarSeverity.Informational);
                return;
            }

            ReportSetup("Copying", InfoBarSeverity.Informational);
            var token = _cancelCopy.Token;
            await Task.Run(() => LibrarySnapshot.CopySelectedFolderAsync(source, _destination!, token), token);
            Status.Message = _resources.GetString("CopySucceeded");
            Status.Severity = InfoBarSeverity.Success;
            Status.IsOpen = true;
            _setup.TrySetResult(true);
        }
        catch (OperationCanceledException) when (_cancelCopy.IsCancellationRequested)
        {
            _setup.TrySetResult(false);
        }
        catch (Exception exception) when (App.IsExpectedError(exception))
        {
            ReportSetup("CopyFailed", InfoBarSeverity.Error);
        }
        finally
        {
            CopyFolder.IsEnabled = StartFresh.IsEnabled = true;
            if (_cancelCopy.IsCancellationRequested)
            {
                _setup.TrySetResult(false);
            }
        }
    }

    private void ReportSetup(string key, InfoBarSeverity severity)
    {
        CopyStatus.Message = _resources.GetString(key);
        CopyStatus.Severity = severity;
        CopyStatus.IsOpen = true;
        CopyStatus.StartBringIntoView();
    }

    internal void ShowEditor()
    {
        var maximize = _restoreMaximized;
        if (!AppWindow.IsVisible)
        {
            AppWindow.Show();
        }

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            if (maximize && presenter.State != OverlappedPresenterState.Maximized)
            {
                presenter.Maximize();
            }
            else if (presenter.State == OverlappedPresenterState.Minimized)
            {
                presenter.Restore();
            }
        }

        Activate();
        this.SetForegroundWindow();
    }

    internal void ShowWarning(string message)
    {
        Status.Severity = InfoBarSeverity.Warning;
        Status.Message = message;
        Status.IsOpen = true;
    }

    internal void ClearWarning(string message)
    {
        if (Status.Message == message)
        {
            Status.IsOpen = false;
        }
    }

    internal void ShowStartupError(string message)
    {
        Status.IsClosable = false;
        ShowWarning(message);
        Status.Severity = InfoBarSeverity.Error;
        ShowEditor();
    }
}
