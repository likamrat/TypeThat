// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using TypeThat.Core;

namespace TypeThat.App.Picker
{
    internal sealed record ShortcutAction(TextShortcut Shortcut, SavedText? Text = null, bool Back = false);

    // One owner for picker, saved text and optional Back bindings. A collision must not
    // prevent opening the picker or typing an unrelated text.
    internal sealed class PickerShortcuts(Func<int, TextShortcut, bool> register, Action<int> release) : IDisposable
    {
        private readonly Dictionary<int, ShortcutAction> _active = [];
        private readonly HashSet<int> _pendingRelease = [];
        private int _nextId;
        private int _suspensions;
        private int _captures;

        internal bool Paused { get; set; }

        internal bool Suspended => _suspensions != 0;

        internal bool CanToggle(bool enabled, bool busy, bool pickerVisible) =>
            enabled && !busy && !pickerVisible && _captures == 0;

        internal IDisposable Suspend(bool forEditor, Action refresh)
        {
            if (!forEditor)
            {
                _captures++;
            }

            if (++_suspensions == 1)
            {
                refresh();
            }

            return new Suspension(this, forEditor, refresh);
        }

        private sealed class Suspension(PickerShortcuts owner, bool forEditor, Action refresh) : IDisposable
        {
            private bool _disposed;

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                if (!forEditor)
                {
                    owner._captures--;
                }

                if (--owner._suspensions == 0)
                {
                    refresh();
                }
            }
        }

        internal static PickerShortcuts ForWindow(nint window) => new(
            (id, shortcut) =>
            {
                const uint NoRepeat = 0x4000;
                if (RegisterHotKey(window, id, shortcut.Modifiers | NoRepeat, shortcut.Key))
                {
                    return true;
                }

                var error = Marshal.GetLastPInvokeError();
                return error == 1409 ? false : throw new Win32Exception(error);
            },
            id =>
            {
                if (IsWindow(window) && !UnregisterHotKey(window, id))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }
            });

        internal ShortcutAction? Find(int id) => Paused || Suspended ? null : _active.GetValueOrDefault(id);

        internal bool HasBackShortcut(Guid textId) => _active.Values.Any(action => action.Back && action.Text?.Id == textId);

        internal bool IsAvailable(TextShortcut shortcut)
        {
            shortcut.Validate();
            if (_active.Values.Any(action => action.Shortcut == shortcut))
            {
                return true;
            }

            var id = NextId();
            if (!register(id, shortcut))
            {
                return false;
            }

            _pendingRelease.Add(id);
            release(id);
            _pendingRelease.Remove(id);
            return true;
        }

        internal List<ShortcutAction> Apply(TextShortcut? picker, IEnumerable<SavedText> texts)
        {
            // The tray choice lasts for this session; neither an editor focus change nor
            // a library refresh should register a key while the switch is off.
            if (Paused || Suspended)
            {
                picker = null;
                texts = [];
            }

            var desired = new Dictionary<TextShortcut, ShortcutAction>();
            var conflicts = new List<ShortcutAction>();
            if (picker is not null)
            {
                picker.Validate();
                desired.Add(picker, new(picker));
            }

            foreach (var text in texts)
            {
                if (text.Shortcut is { } shortcut && !desired.TryAdd(shortcut, new(shortcut, text)))
                {
                    conflicts.Add(new(shortcut, text));
                }
            }

            foreach (var action in desired.Values.ToArray())
            {
                if (action.Text is { } text && TextParts.BackShortcut(text) is { } back)
                {
                    desired.TryAdd(back, new(back, text, Back: true));
                }
            }

            foreach (var (id, action) in _active.ToArray())
            {
                // Retire the old message ID even when a chord is reassigned to another text.
                if (desired.GetValueOrDefault(action.Shortcut) == action)
                {
                    desired.Remove(action.Shortcut);
                }
                else
                {
                    _active.Remove(id);
                    _pendingRelease.Add(id);
                }
            }

            // Retired IDs must never dispatch a queued action, even when Windows
            // refuses to release one of them. Retry failed releases on the next refresh.
            Win32Exception? failure = null;
            foreach (var id in _pendingRelease.ToArray())
            {
                try
                {
                    release(id);
                    _pendingRelease.Remove(id);
                }
                catch (Win32Exception exception)
                {
                    failure ??= exception;
                }
            }

            var unavailable = new HashSet<Guid>();
            foreach (var action in desired.Values.OrderBy(action => action.Back))
            {
                if (action.Back && unavailable.Contains(action.Text!.Id))
                {
                    continue;
                }

                var id = NextId();
                try
                {
                    if (register(id, action.Shortcut))
                    {
                        _active.Add(id, action);
                        continue;
                    }
                }
                catch (Win32Exception exception)
                {
                    failure ??= exception;
                }

                if (!action.Back)
                {
                    conflicts.Add(action);
                    if (action.Text is { } text)
                    {
                        unavailable.Add(text.Id);
                    }
                }
            }

            if (failure is not null)
            {
                throw failure;
            }

            return conflicts;
        }

        public void Dispose() => Apply(null, []);

        private int NextId()
        {
            do
            {
                _nextId = _nextId % 0xBFFF + 1;
            }
            while (_active.ContainsKey(_nextId) || _pendingRelease.Contains(_nextId));
            return _nextId;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(nint window, int id);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(nint window);
    }
}
