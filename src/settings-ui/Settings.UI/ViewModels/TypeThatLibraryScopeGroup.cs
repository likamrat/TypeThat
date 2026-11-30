// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Collections;
using System.Collections.Generic;

namespace Microsoft.PowerToys.Settings.UI.ViewModels
{
    public sealed class TypeThatLibraryScopeGroup(string title, TypeThatLibraryScope[] items) : IEnumerable<TypeThatLibraryScope>
    {
        public string Title { get; } = title;

        public IEnumerator<TypeThatLibraryScope> GetEnumerator() => ((IEnumerable<TypeThatLibraryScope>)items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
