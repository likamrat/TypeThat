// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // Counts text elements (user-perceived characters) of a saved text that the destination has accepted.
    public sealed class PlaybackProgress
    {
        public int TypedElements { get; set; }

        // Whether typing got past the first check of the field. A later problem interrupts typing rather than refusing it.
        public bool FieldAccepted { get; internal set; }
    }
}
