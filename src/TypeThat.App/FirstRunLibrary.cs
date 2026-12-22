// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.App;

internal static class FirstRunLibrary
{
    internal static bool NeedsSetup(string destination)
    {
        // Directory.Exists also returns false for an inaccessible folder or a blocking file.
        try
        {
            if ((File.GetAttributes(destination) & FileAttributes.Directory) == 0)
            {
                throw new IOException("A file occupies the TypeThat library folder.");
            }

            return false;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
    }

    internal static void StartFresh(string destination)
    {
        if (!NeedsSetup(destination))
        {
            throw new IOException("The TypeThat library folder already exists.");
        }

        Directory.CreateDirectory(destination);
    }
}
