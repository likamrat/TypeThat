// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.FuzzTests
{
    [TestClass]
    public sealed class LibraryTransferFuzzTests
    {
        [TestMethod]
        public async Task MutatedBundlesThatImportCanBeImportedAgainWithoutChangingTheDestination()
        {
            var folder = new TextFolder(new Guid("41b045cf-a590-4b0d-a890-ce11256a1536"), "Demo");
            var text = new SavedText(new Guid("06847d23-80dc-4605-a7ae-d692f78ac181"), "Test", "Hi \U0001F44B", Shortcut: new TextShortcut(3, 0x31))
            {
                FolderId = folder.Id,
            };
            var source = new TextLibrary { Folders = [folder], Texts = [text] };
            var destination = source with { Texts = [text with { Text = "Existing", Shortcut = null }] };
            var seed = JsonSerializer.SerializeToUtf8Bytes(new { Format = "TypeThat.Library", Version = 1, Library = source });
            var random = new Random(9516);
            for (int iteration = 0; iteration < 1000; iteration++)
            {
                var input = seed.ToArray();
                for (int change = 0; change < iteration % 5; change++)
                {
                    input[random.Next(input.Length)] = (byte)random.Next(256);
                }

                TextLibrary bundle;
                try
                {
                    using var stream = new MemoryStream(input, writable: false);
                    bundle = await TextLibraryBundle.ReadAsync(stream);
                }
                catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
                {
                    continue;
                }

                var first = TextLibraryMerge.Merge(destination, bundle, null, _ => false, name => $"{name} (imported copy)");
                var second = TextLibraryMerge.Merge(first.Library, bundle, null, _ => false, name => $"{name} (imported copy)");
                CollectionAssert.AreEqual(first.Library.Texts, second.Library.Texts);
                CollectionAssert.AreEqual(first.Library.Folders, second.Library.Folders);
            }
        }
    }
}
