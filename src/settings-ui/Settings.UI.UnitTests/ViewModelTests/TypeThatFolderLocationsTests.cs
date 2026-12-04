// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CommonLibTest
{
    [TestClass]
    public sealed class TypeThatFolderLocationsTests
    {
        [TestMethod]
        public void ShellLocationWorksWithoutAnyRegisteredRoots()
        {
            const string root = @"C:\Demo\Test Storage";
            var locations = TypeThatFolderLocations.MergeLocations([], root);

            Assert.AreEqual(new TypeThatFolderLocations.Location(root, "OneDrive"), locations.Single());
            Assert.AreEqual("OneDrive", TypeThatFolderLocations.FindProvider(root, locations)?.Provider);
            Assert.AreEqual("OneDrive", TypeThatFolderLocations.FindProvider(root + @"\Library\Nested", locations)?.Provider);
        }

        [TestMethod]
        public void SameRootAppearsOnceAndOtherRegisteredRootsArePreserved()
        {
            const string root = @"C:\Demo\Test Storage";
            const string dropbox = @"D:\Dropbox Fixture";
            var locations = TypeThatFolderLocations.MergeLocations(
                [
                    new TypeThatFolderLocations.Location(root + "\\", null),
                    new TypeThatFolderLocations.Location(dropbox, "Dropbox"),
                ],
                root.ToUpperInvariant());

            Assert.AreEqual(2, locations.Length);
            Assert.AreEqual("OneDrive", TypeThatFolderLocations.FindProvider(root, locations)?.Provider);
            Assert.AreEqual("Dropbox", TypeThatFolderLocations.FindProvider(dropbox, locations)?.Provider);

            var alreadyNamed = TypeThatFolderLocations.MergeLocations(
                [new TypeThatFolderLocations.Location(root, "OneDrive")], root);
            Assert.AreEqual(new TypeThatFolderLocations.Location(root, "OneDrive"), alreadyNamed.Single());
        }

        [TestMethod]
        public void UnrelatedPathsAreNotIdentifiedByPrefixOrFolderName()
        {
            const string root = @"C:\Demo\OneDrive";
            var locations = TypeThatFolderLocations.MergeLocations([], root);

            Assert.IsNull(TypeThatFolderLocations.FindProvider(@"C:\Demo\OneDrive Backup\Library", locations));
            Assert.IsNull(TypeThatFolderLocations.FindProvider(@"C:\Elsewhere\OneDrive\Library", locations));
            Assert.IsNull(TypeThatFolderLocations.FindProvider(@"D:\Demo\OneDrive\Library", locations));
            Assert.AreEqual(0, TypeThatFolderLocations.MergeLocations([], null).Length);
            Assert.AreEqual(0, TypeThatFolderLocations.MergeLocations([], "OneDrive").Length);
        }

        [TestMethod]
        public void ShellLookupReturnsNoFolderInsteadOfThrowing()
        {
            // On a PC where the OneDrive folder is a virtual Shell item, such as one with only a work account
            // signed in, asking for its path fails. The lookup must then report no OneDrive folder.
            var locations = TypeThatFolderLocations.DiscoverShellLocations(out var source);

            Assert.IsTrue(locations.All(location => System.IO.Directory.Exists(location.Path)));
            Assert.AreEqual(source != TypeThatFolderLocations.OneDriveSource.None, locations.Any(location => location.Provider == "OneDrive"));
        }

        [TestMethod]
        public void LaterOneDriveSourceIsUsedWhenEarlierOnesHaveNoFolder()
        {
            var folder = System.IO.Directory.CreateTempSubdirectory("TypeThatOneDrive").FullName;
            try
            {
                var found = TypeThatFolderLocations.FirstExistingFolder(new (TypeThatFolderLocations.OneDriveSource, Func<string>)[]
                {
                    (TypeThatFolderLocations.OneDriveSource.Shell, () => null),
                    (TypeThatFolderLocations.OneDriveSource.Environment, () => "relative\\OneDrive"),
                    (TypeThatFolderLocations.OneDriveSource.Environment, () => folder + "\\Missing"),
                    (TypeThatFolderLocations.OneDriveSource.Registry, () => folder),
                    (TypeThatFolderLocations.OneDriveSource.Registry, () => throw new AssertFailedException("Sources after the first folder must not be read.")),
                });

                Assert.AreEqual((folder, TypeThatFolderLocations.OneDriveSource.Registry), found);
                var empty = new (TypeThatFolderLocations.OneDriveSource, Func<string>)[]
                {
                    (TypeThatFolderLocations.OneDriveSource.Shell, () => null),
                    (TypeThatFolderLocations.OneDriveSource.Environment, () => string.Empty),
                };
                Assert.AreEqual(((string)null, TypeThatFolderLocations.OneDriveSource.None), TypeThatFolderLocations.FirstExistingFolder(empty));
            }
            finally
            {
                System.IO.Directory.Delete(folder);
            }
        }
    }
}
