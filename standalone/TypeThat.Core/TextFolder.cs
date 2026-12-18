// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public sealed record TextFolder(Guid Id, string Name)
    {
        public const int MaxNameLength = 80;

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TitleColor { get; init; }

        public static bool IsValidName(string? name) =>
            !string.IsNullOrWhiteSpace(name) &&
            name.Length <= MaxNameLength &&
            name == name.Trim() &&
            !name.Any(char.IsControl);
    }
}
