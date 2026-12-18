// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public interface IPlaybackOutput
    {
        void ValidateTarget(string text);

        // Implementations must revalidate the destination immediately before writing.
        void WriteTextElement(string textElement);
    }
}
