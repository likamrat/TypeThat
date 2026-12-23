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
        private Func<HttpResponseMessage> _answer = null!;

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
        [DataRow("""{"tag_name":"v1.9.0","draft":false,"prerelease":false}""", HttpStatusCode.OK)]
        [DataRow("""{"tag_name":"v2.0.0","draft":false,"prerelease":true}""", HttpStatusCode.OK)]
        [DataRow("<html>Sign in to continue</html>", HttpStatusCode.OK)]
        [DataRow("""{"tag_name":"v2.0.0","draft":false,"prerelease":false}""", HttpStatusCode.Forbidden)]
        public async Task AnyOtherAnswerIsIgnoredUntilTheNextDay(string answer, HttpStatusCode status)
        {
            Answer(answer, status);
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            await updates.CheckAsync();
            Assert.IsNull(updates.Available);
            Assert.HasCount(1, _requests);

            _clock.Now += TimeSpan.FromDays(1);
            await updates.CheckAsync();
            Assert.HasCount(2, _requests);
        }

        [TestMethod]
        public async Task WithoutAConnectionTheNextCheckTriesAgain()
        {
            var updates = await OpenAsync("1.9.0");
            _answer = () => throw new HttpRequestException("offline");
            await updates.CheckAsync();
            Assert.IsNull(updates.Available);

            Answer(Release("v1.10.0"));
            await updates.CheckAsync();
            Assert.IsNotNull(updates.Available);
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
        public async Task ADamagedFileKeepsTheCheckOff()
        {
            File.WriteAllText(Path.Combine(_root, "updates.json"), """{"Enabled":fal""");
            var updates = await OpenAsync("1.9.0");
            await updates.CheckAsync();
            Assert.IsFalse(updates.Enabled);
            Assert.IsEmpty(_requests);

            updates.SetEnabled(true);
            Assert.IsTrue((await OpenAsync("1.9.0")).Enabled);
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
        }

        private static string Release(string tag) => $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,"html_url":"https://example.com/"}""";

        private void Answer(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            _answer = () => new HttpResponseMessage(status) { Content = new StringContent(body) };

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
                return Task.FromResult(test._answer());
            }
        }

        private sealed class Clock : TimeProvider
        {
            internal DateTimeOffset Now { get; set; } = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow() => Now;
        }
    }
}
