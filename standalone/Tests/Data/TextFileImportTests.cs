// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.Data.Tests
{
    [TestClass]
    public sealed class TextFileImportTests
    {
        [TestMethod]
        public async Task ExactSizeLimitIsAcceptedAndOneMoreByteIsRejected()
        {
            var atLimit = await Import(Enumerable.Repeat((byte)'a', TextFileImport.MaxFileBytes).ToArray());

            Assert.AreEqual(TextFileImport.MaxFileBytes, atLimit.Text.Length);
            await Assert.ThrowsAsync<InvalidDataException>(() => Import(Enumerable.Repeat((byte)'a', TextFileImport.MaxFileBytes + 1).ToArray()));
        }

        [TestMethod]
        public async Task ByteOrderMarksSelectTheEncodingAndUtf8IsTheDefault()
        {
            const string text = "Héllo \U0001F44B\r\nline two";
            var encodings = new Encoding[] { new UTF8Encoding(true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true), new UTF32Encoding(false, true), new UTF32Encoding(true, true) };
            foreach (var encoding in encodings)
            {
                var draft = await Import([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);
                Assert.AreEqual(text, draft.Text, encoding.WebName);
            }

            Assert.AreEqual(text, (await Import(Encoding.UTF8.GetBytes(text))).Text);
        }

        [TestMethod]
        public async Task InvalidOrEmptyFilesAreReportedInsteadOfReplaced()
        {
            var inputs = new byte[][]
            {
                [],
                [0xEF, 0xBB, 0xBF],
                [0x48, 0xC3, 0x28],
                [0xFF, 0xFE, 0x00, 0xD8],
                Encoding.UTF8.GetBytes("bell\u0007"),
            };
            foreach (var input in inputs)
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => Import(input));
            }
        }

        [TestMethod]
        public async Task DraftUsesOnlyTheLeafFileNameAndDefaultTiming()
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Hello"), writable: false);

            var draft = await TextFileImport.ReadAsync(stream, @"C:\Users\me\Docs\notes.md");

            Assert.AreEqual("notes", draft.Name);
            Assert.AreEqual("notes.md", draft.SourceFileName);
            Assert.AreEqual(new SavedText(draft.Id, "notes", "Hello", SourceFileName: "notes.md"), draft);
            Assert.AreNotEqual(Guid.Empty, draft.Id);
        }

        private static async Task<SavedText> Import(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return await TextFileImport.ReadAsync(stream, "sample.txt");
        }
    }
}
