// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App;

namespace TypeThat.Host.Tests;

[TestClass]
public sealed class HostTests
{
    private DirectoryInfo? _root;

    [TestCleanup]
    public void Cleanup() => _root?.Delete(recursive: true);

    [TestMethod]
    public void StartingFreshIsRememberedButABlockedDestinationIsNotANewLibrary()
    {
        _root = Directory.CreateTempSubdirectory("TypeThatHost-");
        var destination = Path.Combine(_root.FullName, "Library");
        Assert.IsTrue(FirstRunLibrary.NeedsSetup(destination));
        Assert.IsFalse(Path.Exists(destination));
        File.WriteAllText(destination, "existing");
        Assert.Throws<IOException>(() => FirstRunLibrary.NeedsSetup(destination));
        Assert.AreEqual("existing", File.ReadAllText(destination));
        File.Delete(destination);
        FirstRunLibrary.StartFresh(destination);
        Assert.IsFalse(FirstRunLibrary.NeedsSetup(destination));
        Assert.Throws<IOException>(() => FirstRunLibrary.StartFresh(destination));
    }

    [TestMethod]
    public void WindowsStartupAppsChoiceTurnsSignInOff()
    {
        Assert.IsFalse(StartupRegistration.IsTurnedOff(null));
        Assert.IsFalse(StartupRegistration.IsTurnedOff(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.IsFalse(StartupRegistration.IsTurnedOff(new byte[] { 6, 0, 0, 0 }));
        Assert.IsTrue(StartupRegistration.IsTurnedOff(new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }));
        Assert.IsTrue(StartupRegistration.IsTurnedOff(new byte[] { 7 }));
        Assert.IsFalse(StartupRegistration.IsTurnedOff(Array.Empty<byte>()));
        Assert.IsFalse(StartupRegistration.IsTurnedOff("3"));
    }

    [TestMethod]
    public void BrowserCommandPreservesTheEscapedGuideUrlAndSection()
    {
        const string guide = "file:///C:/Users/Sample%20User/AppData/Local/Programs/TypeThat/Docs/guide.html#what-gets-typed";

        var edge = GuideLauncher.Command("\"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe\" --single-argument %1", guide)!.Value;
        Assert.AreEqual(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", edge.File);
        Assert.AreEqual("--single-argument " + guide, edge.Arguments);

        var firefox = GuideLauncher.Command("\"C:\\Program Files\\Mozilla Firefox\\firefox.exe\" -osint -url \"%1\"", guide)!.Value;
        Assert.AreEqual("-osint -url \"" + guide + "\"", firefox.Arguments);

        Assert.AreEqual(guide, GuideLauncher.Command(@"C:\Tools\browser.exe", guide)!.Value.Arguments);
        Assert.AreEqual(guide, GuideLauncher.Command(@"C:\Tools\browser.exe %1 %*", guide)!.Value.Arguments);
        Assert.IsNull(GuideLauncher.Command(null, guide));
        Assert.IsNull(GuideLauncher.Command("browser.exe %1", guide));
        Assert.IsNull(GuideLauncher.Command("\"C:\\Tools\\open.cmd\" %1", guide));
        Assert.IsNull(GuideLauncher.Command("\"unterminated %1", guide));
    }

    [TestMethod]
    public void SignInAndNormalLaunchShareOneInstancePerLibrary()
    {
        var foreground = LaunchOptions.Parse(["app", "--data-directory", @"C:\Sample Library"])!;
        var background = LaunchOptions.Parse(["app", "--background", "--data-directory", @"C:\SAMPLE LIBRARY\"])!;
        Assert.IsTrue(background.Background);
        Assert.IsFalse(foreground.Background);
        Assert.AreEqual(foreground.InstanceKey, background.InstanceKey);
        Assert.AreNotEqual(foreground.InstanceKey, LaunchOptions.Parse(["app"])!.InstanceKey);
        Assert.AreEqual(LaunchOptions.Parse(["app"])!.InstanceKey, LaunchOptions.Parse(["app", "--background"])!.InstanceKey);
        Assert.IsNull(LaunchOptions.Parse(["app", "--data-directory", "relative", "--background"]));
        Assert.IsNull(LaunchOptions.Parse(["app", "--data-directory"]));
    }
}
