// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using Windows.Storage.Provider;

namespace Microsoft.PowerToys.Settings.UI.Helpers
{
    internal static partial class TypeThatFolderLocations
    {
        private const uint PickFolders = 0x20;
        private const uint ForceFileSystem = 0x40;
        private const uint FileSystemPath = 0x80058000;
        private const int Canceled = unchecked((int)0x800704C7);

        private static readonly Guid OneDriveKnownFolderId = new("A52BBA46-E9E1-435F-B3D9-28DAA648C0F6");

        internal enum OneDriveSource
        {
            None,
            Shell,
            Environment,
            Registry,
        }

        internal sealed record Location(string Path, string Provider);

        internal static Location[] Discover(out OneDriveSource oneDrive)
        {
            var registered = StorageProviderSyncRootManager.GetCurrentSyncRoots()
                .Select(root => new Location(root.Path?.Path, ProviderName(root.Id)));
            (var path, oneDrive) = GetOneDriveShellPath();
            return MergeLocations(registered, path);
        }

        internal static Location[] DiscoverShellLocations(out OneDriveSource oneDrive)
        {
            (var path, oneDrive) = GetOneDriveShellPath();
            return MergeLocations([], path);
        }

        internal static Location[] MergeLocations(IEnumerable<Location> registered, string shellOneDrivePath)
        {
            // The Shell shortcut can supply a missing identity, but must not override a named registration.
            var locations = registered.Where(root => root.Provider is not null);
            if (Path.IsPathFullyQualified(shellOneDrivePath ?? string.Empty))
            {
                locations = locations.Append(new Location(shellOneDrivePath, "OneDrive"));
            }

            return locations.Concat(registered.Where(root => root.Provider is null))
                .Where(root => !string.IsNullOrEmpty(root.Path))
                .Select(root => root with { Path = Path.TrimEndingDirectorySeparator(root.Path) })
                .DistinctBy(root => root.Path, StringComparer.OrdinalIgnoreCase)
                .OrderBy(root => root.Provider, StringComparer.Ordinal)
                .ThenBy(root => root.Path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        internal static Location FindProvider(string path, IEnumerable<Location> locations) =>
            locations.Where(root =>
            {
                var relative = Path.GetRelativePath(root.Path, path);
                return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
            }).OrderByDescending(root => root.Path.Length).FirstOrDefault();

        internal static string PickFolder(nint owner)
        {
            var dialog = (IFileDialog)new FileOpenDialog();
            try
            {
                dialog.GetOptions(out var options);
                dialog.SetOptions(options | PickFolders | ForceFileSystem);
                var result = dialog.Show(owner);
                if (result == Canceled)
                {
                    return null;
                }

                Marshal.ThrowExceptionForHR(result);
                dialog.GetResult(out var item);
                try
                {
                    return GetFileSystemPath(item);
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        private static (string Path, OneDriveSource Source) GetOneDriveShellPath() =>
            FirstExistingFolder(
                [
                    (OneDriveSource.Shell, GetOneDriveShellItemPath),
                    (OneDriveSource.Environment, () => Environment.GetEnvironmentVariable("OneDrive")),
                    (OneDriveSource.Environment, () => Environment.GetEnvironmentVariable("OneDriveConsumer")),
                    (OneDriveSource.Environment, () => Environment.GetEnvironmentVariable("OneDriveCommercial")),
                    .. GetOneDriveRegistryFolders().Select(read => (OneDriveSource.Registry, read)),
                ]);

        // After the Shell, use only folders the OneDrive app records for the signed-in accounts. The known folder's
        // default path isn't used: it can name a leftover folder while the account syncs somewhere else.
        internal static (string Path, OneDriveSource Source) FirstExistingFolder((OneDriveSource Source, Func<string> Read)[] candidates)
        {
            foreach (var (source, read) in candidates)
            {
                var path = read();
                if (Path.IsPathFullyQualified(path ?? string.Empty) && Directory.Exists(path))
                {
                    return (path, source);
                }
            }

            return (null, OneDriveSource.None);
        }

        private static string GetOneDriveShellItemPath()
        {
            // Use the current user's OneDrive namespace, never a guessed folder name or default path.
            var itemId = typeof(IShellItem).GUID;
            if (SHGetKnownFolderItem(in OneDriveKnownFolderId, 0, 0, in itemId, out var item) < 0)
            {
                return null;
            }

            try
            {
                // The Shell can return a virtual OneDrive item with no folder on disk. Asking for its path then
                // fails, often with E_INVALIDARG, which .NET would otherwise raise as an ArgumentException.
                return TryGetFileSystemPath(item, out var path) ? path : null;
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }

        private static IEnumerable<Func<string>> GetOneDriveRegistryFolders()
        {
            const string OneDriveKey = @"Software\Microsoft\OneDrive";
            yield return () => ReadUserFolder(OneDriveKey);

            string[] accounts;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(OneDriveKey + @"\Accounts");
                accounts = key?.GetSubKeyNames() ?? [];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                accounts = [];
            }

            // A personal account comes first, then work or school accounts in order.
            foreach (var account in accounts.OrderBy(name => name != "Personal").ThenBy(name => name, StringComparer.OrdinalIgnoreCase))
            {
                yield return () => ReadUserFolder($@"{OneDriveKey}\Accounts\{account}");
            }
        }

        private static string ReadUserFolder(string subKey)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(subKey);
                return key?.GetValue("UserFolder") as string;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                return null;
            }
        }

        private static string GetFileSystemPath(IShellItem item)
        {
            var hr = item.GetDisplayName(FileSystemPath, out var path);
            Marshal.ThrowExceptionForHR(hr);
            return ReadAndFree(path);
        }

        private static bool TryGetFileSystemPath(IShellItem item, out string path)
        {
            path = item.GetDisplayName(FileSystemPath, out var name) >= 0 ? ReadAndFree(name) : null;
            return path is not null;
        }

        private static string ReadAndFree(nint path)
        {
            try
            {
                return Marshal.PtrToStringUni(path);
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }

        private static string ProviderName(string id)
        {
            // Windows sync-root IDs begin with a provider key, followed by user and account segments.
            var separator = id?.IndexOf('!') ?? -1;
            if (separator <= 0)
            {
                return null;
            }

            var key = id.AsSpan(0, separator);
            if (key.Equals("OneDrive", StringComparison.OrdinalIgnoreCase))
            {
                return "OneDrive";
            }

            return key.Equals("Dropbox", StringComparison.OrdinalIgnoreCase) ? "Dropbox" : null;
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int SHGetKnownFolderItem(in Guid folderId, uint flags, nint token, in Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport]
        [Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialog
        {
        }

        [ComImport]
        [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig]
            int Show(nint parent);

            void SetFileTypes(uint count, nint fileTypes);

            void SetFileTypeIndex(uint index);

            void GetFileTypeIndex(out uint index);

            void Advise(nint events, out uint cookie);

            void Unadvise(uint cookie);

            void SetOptions(uint options);

            void GetOptions(out uint options);

            void SetDefaultFolder(IShellItem folder);

            void SetFolder(IShellItem folder);

            void GetFolder(out IShellItem folder);

            void GetCurrentSelection(out IShellItem item);

            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);

            void GetFileName(out nint name);

            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

            void GetResult(out IShellItem item);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(nint bindContext, in Guid handler, in Guid riid, out nint result);

            void GetParent(out IShellItem parent);

            [PreserveSig]
            int GetDisplayName(uint displayName, out nint name);
        }
    }
}
