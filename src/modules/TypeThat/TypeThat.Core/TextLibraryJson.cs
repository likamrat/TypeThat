// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public static class TextLibraryJson
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            MaxDepth = 16,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };

        public static TextLibrary Deserialize(ReadOnlySpan<byte> json)
        {
            return Validate(JsonSerializer.Deserialize<TextLibrary>(json, Options));
        }

        public static async Task<TextLibrary> DeserializeAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            return Validate(await JsonSerializer.DeserializeAsync<TextLibrary>(stream, Options, cancellationToken).ConfigureAwait(false));
        }

        public static Task SerializeAsync(Stream stream, TextLibrary library, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(library);
            library.Validate();
            if (library.Version != TextLibrary.CurrentVersion)
            {
                throw new InvalidDataException("Only the current text library version can be saved.");
            }

            return JsonSerializer.SerializeAsync(stream, library, Options, cancellationToken);
        }

        // Validated version 1 libraries load as version 2 with every text unchanged; the next save writes version 2.
        private static TextLibrary Validate(TextLibrary? library)
        {
            if (library is null)
            {
                throw new InvalidDataException("The text library is empty.");
            }

            library.Validate();
            return library.Version == TextLibrary.CurrentVersion ? library : library with { Version = TextLibrary.CurrentVersion };
        }
    }
}
