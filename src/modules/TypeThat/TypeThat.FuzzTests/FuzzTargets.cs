// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using TypeThat.Core;

namespace TypeThat.FuzzTests
{
    public static class FuzzTargets
    {
        public static void FuzzLibrary(ReadOnlySpan<byte> input)
        {
            TextLibrary library;
            try
            {
                library = TextLibraryJson.Deserialize(input);
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
            {
                // Malformed input is expected. Unexpected exceptions still fail the fuzz target.
                return;
            }

            var restored = TextLibraryJson.Deserialize(JsonSerializer.SerializeToUtf8Bytes(library));
            if (!library.Texts.SequenceEqual(restored.Texts))
            {
                throw new InvalidOperationException("Accepted library input did not round-trip.");
            }
        }

        public static void FuzzTextFile(byte[] input)
        {
            SavedText draft;
            try
            {
                draft = TextFileImport.ReadAsync(new MemoryStream(input, writable: false), "fuzz.txt").GetAwaiter().GetResult();
            }
            catch (InvalidDataException)
            {
                return;
            }

            draft.Validate();
            if (draft.SourceFileName != "fuzz.txt")
            {
                throw new InvalidOperationException("Imported text lost its source file name.");
            }
        }

        public static void FuzzText(ReadOnlySpan<byte> input)
        {
            var text = new string(MemoryMarshal.Cast<byte, char>(input[..(input.Length & ~1)]));
            var savedText = new SavedText(Guid.NewGuid(), "Fuzz text", text);
            try
            {
                savedText.Validate();
            }
            catch (ArgumentException)
            {
                return;
            }

            var reconstructed = new StringBuilder();
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                reconstructed.Append(elements.GetTextElement());
            }

            if (!text.Equals(reconstructed.ToString(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Accepted Unicode text changed during segmentation.");
            }
        }
    }
}
