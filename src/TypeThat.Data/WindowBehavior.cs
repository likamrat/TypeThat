// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace TypeThat.Data;

public enum WindowAction
{
    MinimizeToTaskbar,
    HideInTray,
    Exit,
}

[method: JsonConstructor]
public readonly record struct WindowBehavior(bool MinimizeToTray, bool ExitOnClose)
{
    public WindowAction OnMinimize(bool trayAvailable) =>
        MinimizeToTray && trayAvailable ? WindowAction.HideInTray : WindowAction.MinimizeToTaskbar;

    public WindowAction OnClose(bool trayAvailable) =>
        ExitOnClose || !trayAvailable ? WindowAction.Exit : WindowAction.HideInTray;
}
