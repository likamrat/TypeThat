// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Security.Cryptography;
using System.Text;

namespace TypeThat.App;

internal sealed record LaunchOptions(string? DataDirectory, bool Background)
{
    // Activation for a separate library must not reopen the default editor.
    internal string InstanceKey
    {
        get
        {
            var root = DataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TypeThat");
            return "TypeThat." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToUpperInvariant())));
        }
    }

    internal static LaunchOptions? Parse(string[] arguments)
    {
        string? directory = null;
        var background = false;
        for (var i = 1; i < arguments.Length; i++)
        {
            switch (arguments[i])
            {
                case "--background" when !background:
                    background = true;
                    break;
                case "--data-directory" when directory is null && i + 1 < arguments.Length:
                    var path = arguments[++i];
                    if (!Path.IsPathFullyQualified(path) || path[1] != ':' || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    {
                        return null;
                    }

                    try
                    {
                        directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                    }
                    catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                    {
                        return null;
                    }

                    break;
                default:
                    return null;
            }
        }

        return new LaunchOptions(directory, background);
    }
}
