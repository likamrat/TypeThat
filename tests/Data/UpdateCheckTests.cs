// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.Data.Tests
{
    [TestClass]
    public sealed class UpdateCheckTests
    {
        private readonly Clock _clock = new();
        private readonly List<string> _requests = [];
        private readonly List<string> _shown = [];
        private string _root = null!;
        private Func<CancellationToken, Task<HttpResponseMessage>> _answer = null!;

        [TestInitialize]
        public void Initialize()
        {
            _root = Directory.CreateTempSubdirectory("TypeThatUpdate-").FullName;
            Answer(Release("v1.10.0"));
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_root, recursive: true);

        [TestMethod]
        public async Task ANewerVersionIsAnnouncedOnceAndStaysInSettings()
        {
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            Assert.AreEqual(new Version(1, 10, 0), updates.Available);
            Assert.AreEqual("GET https://api.github.com/repos/likamrat/TypeThat/releases/latest | User-Agent: TypeThat", _requests.Single());

            updates.Announce(busy: true, Show);
            Assert.IsEmpty(_shown);
            updates.Announce(busy: false, _ => false);
            updates.Announce(busy: false, Show);
            updates.Announce(busy: false, Show);

            updates = await OpenAsync("1.9.0");
            _clock.Now += TimeSpan.FromDays(2);
            await updates.CheckAsync();
            updates.Announce(busy: false, Show);
            Assert.AreEqual("1.10.0", _shown.Single());
            Assert.AreEqual(new Version(1, 10, 0), updates.Available);

            _clock.Now += TimeSpan.FromDays(2);
            Answer(Release("v2.0.0"));
            await updates.CheckAsync();
            updates.Announce(busy: false, Show);
            CollectionAssert.AreEqual(new[] { "1.10.0", "2.0.0" }, _shown);
            Assert.IsNull((await OpenAsync("2.0.0")).Available);
        }

        [TestMethod]
        [DataRow("""{"tag_name":"v1.9.0","draft":false,"prerelease":false}""")]
        [DataRow("""{"tag_name":"v1.8.9","draft":false,"prerelease":false}""")]
        [DataRow("""{"tag_name":"v2.0.0","draft":false,"prerelease":true}""")]
        [DataRow("""{"tag_name":"v2.0.0","draft":true,"prerelease":false}""")]
        [DataRow("""{"tag_name":"v2.0.0"}""")]
        [DataRow("""{"tag_name":"v2.0.0-beta","draft":false,"prerelease":false}""")]
        [DataRow("""{"tag_name":"2.0.0","draft":false,"prerelease":false}""")]
        [DataRow("""{"tag_name":"v2.0.0\n","draft":false,"prerelease":false}""")]
        [DataRow("""{"tag_name":"v99999999999.0.0","draft":false,"prerelease":false}""")]
        [DataRow("""{"tag_name":2,"draft":false,"prerelease":false}""")]
        [DataRow("""["v2.0.0"]""")]
        [DataRow("""{"tag_name":"v2.0.0",""")]
        [DataRow("<html>Sign in to continue</html>")]
        [DataRow("")]
        public async Task AnyOtherAnswerIsIgnoredUntilTheNextDay(string answer)
        {
            Answer(answer);
            await AssertIgnoredForADayAsync();
        }

        [TestMethod]
        [DataRow(HttpStatusCode.Forbidden)]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.TooManyRequests)]
        [DataRow(HttpStatusCode.InternalServerError)]
        public async Task ARefusalIsIgnoredUntilTheNextDay(HttpStatusCode status)
        {
            Answer(Release("v2.0.0"), status);
            await AssertIgnoredForADayAsync();
        }

        [TestMethod]
        public async Task AnOversizedAnswerIsIgnoredUntilTheNextDay()
        {
            Answer(Release("v2.0.0") + new string(' ', 1024 * 1024));
            await AssertIgnoredForADayAsync();
        }

        [TestMethod]
        public async Task WithoutAConnectionTheNextCheckTriesAgain()
        {
            var updates = await OpenAsync("1.9.0");
            _answer = _ => throw new HttpRequestException("offline");
            await updates.CheckAsync();
            Assert.IsNull(updates.Available);

            Answer(Release("v1.10.0"));
            await updates.CheckAsync();
            Assert.IsNotNull(updates.Available);
            Assert.HasCount(2, _requests);
        }

        [TestMethod]
        public async Task AClockThatWasWrongDoesNotStopLaterChecks()
        {
            var now = _clock.Now;
            _clock.Now = now.AddYears(5);
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            _clock.Now = now;
            await updates.CheckAsync();
            Assert.HasCount(2, _requests);
        }

        [TestMethod]
        public async Task TurnedOffItAsksNothingAndShowsNothingUntilTurnedOn()
        {
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            updates.SetEnabled(false);
            Assert.IsNull(updates.Available);

            updates = await OpenAsync("1.9.0");
            _clock.Now += TimeSpan.FromDays(30);
            await updates.CheckAsync();
            updates.Announce(busy: false, Show);
            Assert.IsFalse(updates.Enabled);
            Assert.HasCount(1, _requests);
            Assert.IsEmpty(_shown);

            updates.SetEnabled(true);
            await updates.CheckAsync();
            Assert.HasCount(2, _requests);
        }

        [TestMethod]
        public async Task TurningItOffDuringARequestDropsTheAnswer()
        {
            var updates = await OpenAsync("1.9.0");
            var asked = new TaskCompletionSource();
            _answer = async token =>
            {
                asked.SetResult();
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException();
            };
            var check = updates.CheckAsync();
            await asked.Task;
            updates.SetEnabled(false);
            await check.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.IsFalse((await OpenAsync("1.9.0")).Enabled);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("null")]
        [DataRow("{}")]
        [DataRow("""{"Enabled":fal""")]
        [DataRow("""{"Enabled":true,"Latest":"newest"}""")]
        [DataRow("""{"Enabled":false,"Enabled":true}""")]
        public async Task ADamagedFileKeepsTheCheckOffAndIsLeftAlone(string damaged)
        {
            var path = Path.Combine(_root, "updates.json");
            File.WriteAllText(path, damaged);
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            Assert.IsFalse(updates.Enabled);
            Assert.IsEmpty(_requests);
            Assert.AreEqual(damaged, File.ReadAllText(path));

            updates.SetEnabled(true);
            Assert.IsTrue((await OpenAsync("1.9.0")).Enabled);
        }

        [TestMethod]
        public async Task AFileThatCannotBeWrittenNeverRepeatsAnAnnouncementOrPretendsToTurnOff()
        {
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            using (File.OpenRead(Path.Combine(_root, "updates.json")))
            {
                updates.Announce(busy: false, Show);
                var error = Assert.Throws<Exception>(() => updates.SetEnabled(false));
                Assert.IsTrue(error is IOException or UnauthorizedAccessException);
                Assert.IsTrue(updates.Enabled);
            }

            Assert.IsEmpty(_shown);
        }

        [TestMethod]
        public async Task EarlierVersionsCanStillReadTheirSettings()
        {
            var data = await AppData.OpenAsync(_root);
            data.SavePickerShortcut(new TextShortcut(6, 0x58));
            var path = Path.Combine(_root, "settings.json");
            var before = File.ReadAllText(path);
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            updates.Announce(busy: false, Show);
            updates.SetEnabled(false);
            Assert.AreEqual(before, File.ReadAllText(path));

            // The setup program deletes only the files that it knows.
            CollectionAssert.AreEquivalent(new[] { "Logs", "settings.json", "updates.json" },
                Directory.GetFileSystemEntries(_root).Select(Path.GetFileName).ToArray());
        }

        private async Task AssertIgnoredForADayAsync()
        {
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            Assert.IsNull(updates.Available);

            updates = await OpenAsync("1.9.0");
            _clock.Now += TimeSpan.FromDays(1) - TimeSpan.FromMinutes(1);
            await updates.CheckAsync();
            Assert.HasCount(1, _requests);

            _clock.Now += TimeSpan.FromMinutes(1);
            await updates.CheckAsync();
            Assert.HasCount(2, _requests);
        }

        private static string Release(string tag) => $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,"html_url":"https://example.com/"}""";

        private void Answer(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            _answer = _ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });

        private bool Show(Version version)
        {
            _shown.Add(version.ToString());
            return true;
        }

        private async Task<UpdateCheck> OpenAsync(string current) =>
            new(await AppData.OpenAsync(_root), Version.Parse(current), () => new Handler(this), _clock);

        private sealed class Handler(UpdateCheckTests test) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                test._requests.Add($"{request.Method} {request.RequestUri} | {string.Join("; ", request.Headers.Select(header => $"{header.Key}: {string.Join(' ', header.Value)}"))}");
                return test._answer(cancellationToken);
            }
        }

        private sealed class Clock : TimeProvider
        {
            internal DateTimeOffset Now { get; set; } = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow() => Now;
        }
    }
}
