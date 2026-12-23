// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class TypeThatLog
    {
        public static string Event(string eventCode) => "TypeThat " + SafeEvent(eventCode);

        // Apply the same allowlist on write and export. Even a single word can be a saved title.
        private static string SafeEvent(string eventCode) => eventCode switch
        {
            "app.start" or "app.exit" or "app.start.refused" or
            "library.load" or "library.save" or "library.import" or "library.import.skip" or "library.export" or
            "logs.export" or "logs.export.reveal" or "operation.failed" or "operation.refused" or
            "settings.done" or "settings.save" or "shortcut.register" or "shortcut.failed" or "shortcut.conflict" or
            "picker.open" or "picker.failed" or "picker.state.failed" or "picker.library.failed" or
            "typing.start" or "typing.finish" or "typing.stop" or "typing.pause" or "typing.part" or
            "typing.refused" or "typing.failed" or
            "update.check" or "update.failed" => eventCode,
            _ => "event.redacted",
        };
    }
}
