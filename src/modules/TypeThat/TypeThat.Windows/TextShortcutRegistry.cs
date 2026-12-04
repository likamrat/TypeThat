// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using TypeThat.Core;

namespace TypeThat.Windows
{
    public sealed class TextShortcutRegistry(nint window) : IDisposable
    {
        private readonly Dictionary<TextShortcut, int> _registrations = [];
        private Dictionary<int, SavedText> _texts = [];
        private int _nextId = 100;

        public SavedText? Find(int id) => _texts.GetValueOrDefault(id);

        public int Count => _registrations.Count;

        public bool IsAvailable(TextShortcut shortcut)
        {
            ArgumentNullException.ThrowIfNull(shortcut);
            shortcut.Validate();
            var id = _nextId++;
            if (!TryRegister(shortcut, id))
            {
                const int HotkeyAlreadyRegistered = 1409;
                var error = Marshal.GetLastPInvokeError();
                return error == HotkeyAlreadyRegistered ? false : throw new Win32Exception(error);
            }

            Release(id);
            return true;
        }

        public void Apply(TextLibrary library)
        {
            ArgumentNullException.ThrowIfNull(library);
            library.Validate();
            var desired = library.Texts.Where(text => text.Shortcut is not null).ToDictionary(text => text.Shortcut!);
            var added = new Dictionary<TextShortcut, int>();
            try
            {
                foreach (var shortcut in desired.Keys.Where(shortcut => !_registrations.ContainsKey(shortcut)))
                {
                    var id = _nextId++;
                    if (!TryRegister(shortcut, id))
                    {
                        var error = Marshal.GetLastPInvokeError();
                        var diagnostic = new Win32Exception(error, $"Could not register {shortcut}.");
                        throw error == 1409 ? new TypeThatProblemException(TypeThatProblemException.Kind.ShortcutInUse, diagnostic) : diagnostic;
                    }

                    added.Add(shortcut, id);
                }
            }
            catch
            {
                foreach (var id in added.Values)
                {
                    Release(id);
                }

                throw;
            }

            foreach (var shortcut in _registrations.Keys.Where(shortcut => !desired.ContainsKey(shortcut)).ToArray())
            {
                Release(_registrations[shortcut]);
                _registrations.Remove(shortcut);
            }

            foreach (var registration in added)
            {
                _registrations.Add(registration.Key, registration.Value);
            }

            _texts = desired.ToDictionary(item => _registrations[item.Key], item => item.Value);
        }

        public void Dispose()
        {
            foreach (var id in _registrations.Values)
            {
                Release(id);
            }

            _registrations.Clear();
            _texts.Clear();
        }

        private bool TryRegister(TextShortcut shortcut, int id) =>
            NativeMethods.RegisterHotKey(window, id, shortcut.Modifiers | 0x4000, shortcut.Key);

        private void Release(int id)
        {
            if (NativeMethods.IsWindow(window) && !NativeMethods.UnregisterHotKey(window, id))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "A TypeThat text shortcut could not be released.");
            }
        }
    }
}
