// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.FuzzTests
{
    [TestClass]
    public sealed class FuzzSmokeTests
    {
        [TestMethod]
        public void LibraryAndTextFileFuzzTargetsHandleSeededMutations()
        {
            var folder = new TextFolder(Guid.NewGuid(), "Demos");
            var seeds = new[]
            {
                "{}"u8.ToArray(),
                "{\"Version\":1,\"Texts\":[]}"u8.ToArray(),
                JsonSerializer.SerializeToUtf8Bytes(new TextLibrary
                {
                    Folders = [folder],
                    Texts = [new SavedText(Guid.NewGuid(), "Demo", "Hello \U0001F469\u200D\U0001F4BB\ne\u0301", Shortcut: new TextShortcut(3, 0x31)) { FolderId = folder.Id }],
                }),
            };
            foreach (var seed in seeds)
            {
                FuzzTargets.FuzzLibrary(seed);
            }

            var random = new Random(4681);
            for (var iteration = 0; iteration < 5000; iteration++)
            {
                var seed = seeds[iteration % seeds.Length];
                var mutation = seed.ToArray();
                for (var change = 0; change < 1 + (iteration % 8); change++)
                {
                    mutation[random.Next(mutation.Length)] = (byte)random.Next(256);
                }

                FuzzTargets.FuzzLibrary(mutation);
                var bytes = new byte[random.Next(512)];
                random.NextBytes(bytes);
                FuzzTargets.FuzzTextFile(bytes);
            }
        }
    }
}
