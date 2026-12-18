// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.Win32;

namespace TypeThat.App;

public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "TypeThat";

    // Startup apps in Windows Settings and Task Manager keep the user's choice here. An odd first byte means
    // turned off, and Windows then skips the Run entry at sign-in.
    public static bool IsTurnedOffByWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return IsTurnedOff(key?.GetValue(ValueName));
        }
    }

    internal static bool IsTurnedOff(object? state) => state is byte[] { Length: > 0 } bytes && (bytes[0] & 1) != 0;

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return Matches(key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = enabled
            ? Registry.CurrentUser.CreateSubKey(RunKey)
            : Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null)
        {
            return;
        }

        var value = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is not null && !Matches(value))
        {
            throw new InvalidOperationException("Another installation already uses the TypeThat startup entry.");
        }

        if (enabled)
        {
            var command = Command;
            if (command.Length > 260)
            {
                throw new PathTooLongException("The TypeThat startup command exceeds the Windows Run key limit.");
            }

            key.SetValue(ValueName, command, RegistryValueKind.String);
        }
        else if (value is not null)
        {
            key.DeleteValue(ValueName);
        }

        if (IsEnabled != enabled)
        {
            throw new IOException("Windows did not save the TypeThat startup entry.");
        }
    }

    private static bool Matches(object? value) =>
        value is string command && string.Equals(command, Command, StringComparison.OrdinalIgnoreCase);

    private static string Command =>
        $"\"{Environment.ProcessPath ?? throw new InvalidOperationException("The TypeThat path is unavailable.")}\" --background";
}
