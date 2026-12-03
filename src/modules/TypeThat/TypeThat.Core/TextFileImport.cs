// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text;

namespace TypeThat.Core
{
    public static class TextFileImport
    {
        public const int MaxFileBytes = 1024 * 1024;

        public enum FailureReason
        {
            Unreadable,
            Empty,
            TooLarge,
            InvalidEncoding,
            UnsupportedContent,
            Link,
        }

        public sealed class FileReadException(FailureReason reason, Exception? inner = null) : IOException(reason.ToString(), inner)
        {
            public FailureReason Reason { get; } = reason;
        }

        /// <summary>
        /// Reads a text file into an unsaved, editable draft without changing the file.
        /// A byte order mark selects UTF-8, UTF-16 or UTF-32; otherwise the file must be UTF-8.
        /// Invalid bytes are reported instead of being replaced.
        /// </summary>
        public static async Task<SavedText> ReadAsync(Stream stream, string fileName, CancellationToken cancellationToken = default)
        {
            try
            {
                return await ReadWithFailureReasonAsync(stream, fileName, cancellationToken).ConfigureAwait(false);
            }
            catch (FileReadException exception)
            {
                throw new InvalidDataException(exception.Message, exception);
            }
        }

        public static async Task<SavedText> ReadWithFailureReasonAsync(Stream stream, string fileName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            var leaf = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(leaf))
            {
                throw new FileReadException(FailureReason.Unreadable);
            }

            var bytes = await ReadLimitedAsync(stream, cancellationToken).ConfigureAwait(false);
            var (encoding, preamble) = DetectEncoding(bytes);
            string text;
            try
            {
                text = encoding.GetString(bytes, preamble, bytes.Length - preamble);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FileReadException(FailureReason.InvalidEncoding, exception);
            }

            if (text.Length == 0)
            {
                throw new FileReadException(FailureReason.Empty);
            }

            var name = Path.GetFileNameWithoutExtension(leaf);
            var draft = new SavedText(Guid.NewGuid(), string.IsNullOrWhiteSpace(name) ? leaf : name, text, SourceFileName: leaf);
            try
            {
                draft.Validate();
            }
            catch (ArgumentException exception)
            {
                throw new FileReadException(FailureReason.UnsupportedContent, exception);
            }

            return draft;
        }

        private static async Task<byte[]> ReadLimitedAsync(Stream stream, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxFileBytes)
                {
                    throw new FileReadException(FailureReason.TooLarge);
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }

        private static (Encoding Encoding, int Preamble) DetectEncoding(ReadOnlySpan<byte> bytes) => bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (new UTF8Encoding(false, true), 3),
            [0xFF, 0xFE, 0x00, 0x00, ..] => (new UTF32Encoding(false, false, true), 4),
            [0x00, 0x00, 0xFE, 0xFF, ..] => (new UTF32Encoding(true, false, true), 4),
            [0xFF, 0xFE, ..] => (new UnicodeEncoding(false, false, true), 2),
            [0xFE, 0xFF, ..] => (new UnicodeEncoding(true, false, true), 2),
            _ => (new UTF8Encoding(false, true), 0),
        };
    }
}
