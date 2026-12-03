// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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

        internal sealed record Location(string Path, string Provider);

        internal static Location[] Discover()
        {
            var registered = StorageProviderSyncRootManager.GetCurrentSyncRoots()
                .Select(root => new Location(root.Path?.Path, ProviderName(root.Id)));
            return MergeLocations(registered, GetOneDriveShellPath());
        }

        internal static Location[] DiscoverShellLocations() => MergeLocations([], GetOneDriveShellPath());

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

        private static string GetOneDriveShellPath()
        {
            // Use the current user's OneDrive namespace, never a guessed folder name or default path.
            var itemId = typeof(IShellItem).GUID;
            if (SHGetKnownFolderItem(in OneDriveKnownFolderId, 0, 0, in itemId, out var item) < 0)
            {
                return null;
            }

            try
            {
                var path = GetFileSystemPath(item);
                return Directory.Exists(path) ? path : null;
            }
            catch (COMException)
            {
                // A virtual Shell item need not have a filesystem path.
                return null;
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }

        private static string GetFileSystemPath(IShellItem item)
        {
            item.GetDisplayName(FileSystemPath, out var path);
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

            void GetDisplayName(uint displayName, out nint name);
        }
    }
}
