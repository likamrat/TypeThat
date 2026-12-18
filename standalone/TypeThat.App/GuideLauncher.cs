// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TypeThat.App;

internal static class GuideLauncher
{
    private const uint IgnoreUnknown = 0x400;
    private const int CommandString = 1;

    // Windows drops a #section when it opens a local file through its file association, so a section link
    // starts the program registered for .html with the full file URL instead.
    internal static void Open(string guide, string? section)
    {
        if (!string.IsNullOrEmpty(section) && HtmlCommand() is { } template &&
            Command(template, new Uri(guide).AbsoluteUri + "#" + section) is { } command)
        {
            try
            {
                Process.Start(new ProcessStartInfo(command.File, command.Arguments) { UseShellExecute = false })?.Dispose();
                return;
            }
            catch (Win32Exception)
            {
                // Fall back to opening the guide at the top.
            }
        }

        Process.Start(new ProcessStartInfo(guide) { UseShellExecute = true })?.Dispose();
    }

    internal static (string File, string Arguments)? Command(string? template, string url)
    {
        template = template?.Trim();
        if (string.IsNullOrEmpty(template))
        {
            return null;
        }

        string file, rest;
        if (template[0] == '"')
        {
            var end = template.IndexOf('"', 1);
            if (end < 2)
            {
                return null;
            }

            file = template[1..end];
            rest = template[(end + 1)..].Trim();
        }
        else
        {
            var space = template.IndexOf(' ');
            file = space < 0 ? template : template[..space];
            rest = space < 0 ? string.Empty : template[(space + 1)..].Trim();
        }

        if (!Path.IsPathFullyQualified(file) || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // An escaped file URL has no spaces or quotes, so it can replace %1 as is.
        rest = rest.Replace("%*", string.Empty, StringComparison.Ordinal).Trim();
        var arguments = rest.Contains("%1", StringComparison.Ordinal) || rest.Contains("%L", StringComparison.OrdinalIgnoreCase)
            ? rest.Replace("%1", url, StringComparison.Ordinal).Replace("%L", url, StringComparison.OrdinalIgnoreCase)
            : (rest + " " + url).Trim();
        return (file, arguments);
    }

    private static string? HtmlCommand()
    {
        uint length = 0;
        if (AssocQueryString(IgnoreUnknown, CommandString, ".html", "open", null, ref length) is not (0 or 1) || length == 0)
        {
            return null;
        }

        var buffer = new char[length];
        return AssocQueryString(IgnoreUnknown, CommandString, ".html", "open", buffer, ref length) == 0
            ? new string(buffer, 0, (int)Math.Max(0, length - 1))
            : null;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "AssocQueryStringW")]
    private static extern int AssocQueryString(uint flags, int str, string assoc, string? extra, [Out] char[]? output, ref uint length);
}
