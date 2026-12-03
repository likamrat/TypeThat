// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public sealed class TypeThatProblemException(TypeThatProblemException.Kind problem, Exception? inner = null)
        : InvalidOperationException(problem.ToString(), inner)
    {
        public enum Kind
        {
            InvalidDelay,
            MissingTitle,
            MissingText,
            InvalidText,
            ShortcutInUse,
            Tabs,
            SingleLineOnly,
            NoTextField,
            ReadOnly,
            AdministratorWindow,
            DestinationChanged,
            ReleaseShortcut,
            CheckSharedFolder,
            SharedSaveIncomplete,
            SharedConnectionIncomplete,
            InvalidSourceFolderName,
            TextImportTooLarge,
            TooManyTextFiles,
        }

        public Kind Problem { get; } = problem;

        public string ResourceKey => $"Problem{Problem}";
    }
}
