// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public static class TextLibraryJson
    {
        internal static JsonSerializerOptions Options { get; } = new()
        {
            WriteIndented = true,
            MaxDepth = 16,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };

        public static async Task<TextLibrary> DeserializeAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            return Validate(await JsonSerializer.DeserializeAsync<TextLibrary>(stream, Options, cancellationToken).ConfigureAwait(false));
        }

        internal static TextLibrary Validate(TextLibrary? library)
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
