// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using ManagedCommon;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using TypeThat.Core;
using WinUIEx;

namespace TypeThat.UI
{
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Application lifetime owns the instance mutex; it is released when the main native window closes.")]
    public partial class App : Application
    {
        private readonly List<EventWaitHandle> _events = [];
        private readonly List<RegisteredWaitHandle> _waits = [];
        private MainWindow? _window;
        private Mutex? _instance;

        public App()
        {
            Logger.InitializeLogger("\\TypeThat\\Logs");
            TypeThatUnhandled.Install(message => Logger.LogError(message));
            UnhandledException += (_, args) => TypeThatUnhandled.Log("xaml", args.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, args) => TypeThatUnhandled.Log("domain", args.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, args) => TypeThatUnhandled.Log("task", args.Exception);
            InitializeComponent();
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            var arguments = Environment.GetCommandLineArgs();
            var directory = Path.Combine(AppContext.BaseDirectory, "TypeThat.LocalData");
            var background = false;
            var minimized = false;
            for (var index = 1; index < arguments.Length; index++)
            {
                if (arguments[index] == "--data-directory" && index + 1 < arguments.Length)
                {
                    directory = Path.GetFullPath(arguments[++index]);
                }
                else if (arguments[index] == "--background")
                {
                    background = true;
                }
                else if (arguments[index] == "--minimized")
                {
                    minimized = true;
                }
                else
                {
                    Logger.LogError(TypeThatLog.Event("app.start.refused", ("reason", "InvalidArguments"), ("count", arguments.Length - 1)));
                    throw new ArgumentException("Expected --background, --minimized, or --data-directory followed by a local directory.");
                }
            }

            _instance = new Mutex(true, @"Local\PowerToys.TypeThat.Internal", out var ownsInstance);
            if (!ownsInstance)
            {
                if (!background && !minimized)
                {
                    using var showEditor = EventWaitHandle.OpenExisting(TypeThatEvents.ShowEditor);
                    showEditor.Set();
                }

                _instance.Dispose();
                _instance = null;
                Exit();
                return;
            }

            Logger.LogInfo(TypeThatLog.Event(
                "app.start",
                ("version", Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version),
                ("pid", Environment.ProcessId),
                ("background", background),
                ("minimized", minimized),
                ("defaultData", string.Equals(directory, Path.Combine(AppContext.BaseDirectory, "TypeThat.LocalData"), StringComparison.OrdinalIgnoreCase))));
            Directory.CreateDirectory(directory);
            _window = new MainWindow(directory, background);
            await _window.InitializeAsync();
            var dispatcher = _window.DispatcherQueue;
            RegisterEvent(TypeThatEvents.ShowPicker, () => dispatcher.TryEnqueue(_window.OpenPicker));
            RegisterEvent(TypeThatEvents.ShowEditor, () => dispatcher.TryEnqueue(_window.ShowEditor));
            RegisterEvent(TypeThatEvents.LibraryChanged, () => dispatcher.TryEnqueue(async () => await _window.ReloadLibraryAsync()));
            RegisterEvent(TypeThatEvents.Shutdown, () => dispatcher.TryEnqueue(_window.Shutdown));
            _window.Closed += (_, _) =>
            {
                Logger.LogInfo(TypeThatLog.Event("app.exit", ("pid", Environment.ProcessId)));
                foreach (var wait in _waits)
                {
                    wait.Unregister(null);
                }

                foreach (var handle in _events)
                {
                    handle.Dispose();
                }

                _instance.ReleaseMutex();
                _instance.Dispose();
            };
            if (minimized)
            {
                ((OverlappedPresenter)_window.AppWindow.Presenter).Minimize(activateWindow: false);
                _window.AppWindow.Show(activateWindow: false);
            }
            else if (!background)
            {
                _window.Activate();
            }
        }

        private void RegisterEvent(string name, Action callback)
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            _events.Add(handle);
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, false));
        }
    }
}
