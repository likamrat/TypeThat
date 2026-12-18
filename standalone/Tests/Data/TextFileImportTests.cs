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
            var bytes = new byte[TextFileImport.MaxFileBytes + 1];
            Array.Fill(bytes, (byte)'a');
            using var stream = new MemoryStream(bytes, 0, TextFileImport.MaxFileBytes, writable: false);
            var atLimit = await TextFileImport.ReadAsync(stream, "sample.txt");
            Assert.AreEqual(TextFileImport.MaxFileBytes, atLimit.Text.Length);
            var error = await Assert.ThrowsAsync<TextFileImport.FileReadException>(() => Import(bytes));
            Assert.AreEqual(TextFileImport.FailureReason.TooLarge, error.Reason);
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
            (byte[] Bytes, TextFileImport.FailureReason Reason)[] inputs =
            {
                ([], TextFileImport.FailureReason.Empty),
                ([0xEF, 0xBB, 0xBF], TextFileImport.FailureReason.Empty),
                ([0x48, 0xC3, 0x28], TextFileImport.FailureReason.InvalidEncoding),
                ([0xFF, 0xFE, 0x00, 0xD8], TextFileImport.FailureReason.InvalidEncoding),
                (Encoding.UTF8.GetBytes("bell\u0007"), TextFileImport.FailureReason.UnsupportedContent),
            };
            foreach (var (bytes, reason) in inputs)
            {
                var error = await Assert.ThrowsAsync<TextFileImport.FileReadException>(() => Import(bytes));
                Assert.AreEqual(reason, error.Reason);
            }
        }

        [TestMethod]
        public async Task DraftUsesOnlyTheLeafFileNameAndDefaultTiming()
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Hello"), writable: false);

            var draft = await TextFileImport.ReadAsync(stream, @"C:\Users\me\Docs\notes.md");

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
