// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public static class TextLibraryBundle
    {
        public const string FileExtension = ".typethat";
        public const int MaxFileBytes = 64 * 1024 * 1024;
        public const int MaxTextCount = 10_000;
        public const int MaxFolderCount = 10_000;

        private const string Format = "TypeThat.Library";
        private const int Version = 1;
        private static readonly JsonSerializerOptions Options = new(TextLibraryJson.Options)
        {
            AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true,
        };

        public static async Task<TextLibrary> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            using var bounded = new BoundedStream(stream);
            var bundle = await JsonSerializer.DeserializeAsync<Bundle>(bounded, Options, cancellationToken).ConfigureAwait(false);
            if (bundle is null || bundle.Format != Format)
            {
                throw new InvalidDataException("This file is not a TypeThat library export.");
            }

            if (bundle.Version != Version)
            {
                throw new InvalidDataException("This TypeThat library export version is not supported.");
            }

            var library = TextLibraryJson.Validate(bundle.Library);
            CheckTransferLimits(library);
            return library;
        }

        public static async Task ExportAsync(string path, TextLibrary library, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            ArgumentNullException.ThrowIfNull(library);
            path = Path.GetFullPath(path);
            if (!string.Equals(Path.GetExtension(path), FileExtension, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new ArgumentException("Choose a filename with the .typethat extension.", nameof(path));
            }

            library = TextLibraryJson.Validate(library);
            CheckTransferLimits(library);
            cancellationToken.ThrowIfCancellationRequested();

            var temporaryPath = Path.Combine(Path.GetDirectoryName(path)!, $".typethat-export-{Guid.NewGuid():N}.tmp");
            var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            try
            {
                await using (stream.ConfigureAwait(false))
                {
                    using var bounded = new BoundedStream(stream);
                    await JsonSerializer.SerializeAsync(bounded, new Bundle(Format, Version, library with { Version = library.RequiredVersion }), Options, cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporaryPath, path);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        private static void CheckTransferLimits(TextLibrary library)
        {
            if (library.Texts.Length > MaxTextCount)
            {
                throw new InvalidDataException("A TypeThat library export can contain at most 10,000 saved texts.");
            }

            if (library.Folders.Length > MaxFolderCount)
            {
                throw new InvalidDataException("A TypeThat library export can contain at most 10,000 folders.");
            }

            // Reject strings that cannot fit even before the encoder allocates space for UTF-8 and escapes.
            if (library.Texts.Sum(text => (long)text.Name.Length + text.Text.Length) > MaxFileBytes)
            {
                throw FileTooLarge();
            }
        }

        private static InvalidDataException FileTooLarge() => new("A TypeThat library export cannot be larger than 64 MB.");

        private sealed record Bundle(string Format, int Version, TextLibrary Library);

        private sealed class BoundedStream(Stream stream) : Stream
        {
            private int _remaining = MaxFileBytes;

            public override bool CanRead => stream.CanRead;

            public override bool CanSeek => false;

            public override bool CanWrite => stream.CanWrite;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                int read = await stream.ReadAsync(buffer[..Math.Min(buffer.Length, _remaining + 1)], cancellationToken).ConfigureAwait(false);
                Consume(read);
                return read;
            }

            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                Consume(buffer.Length);
                return stream.WriteAsync(buffer, cancellationToken);
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override void Flush() => stream.Flush();

            public override Task FlushAsync(CancellationToken cancellationToken) => stream.FlushAsync(cancellationToken);

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            private void Consume(int count)
            {
                if (count > _remaining)
                {
                    throw FileTooLarge();
                }

                _remaining -= count;
            }
        }
    }
}
