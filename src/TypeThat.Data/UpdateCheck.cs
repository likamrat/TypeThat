// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TypeThat.Data;

/// <summary>
/// Asks GitHub about once a day whether there's a newer stable version. Use it from one thread.
/// </summary>
/// <remarks>
/// Its state has a file of its own because version 1.0.0 doesn't start if settings.json has a value it doesn't know.
/// </remarks>
public sealed partial class UpdateCheck
{
    public const string ReleasesPage = "https://github.com/likamrat/TypeThat/releases";
    private const string LatestRelease = "https://api.github.com/repos/likamrat/TypeThat/releases/latest";
    private const int LongestAnswer = 1024 * 1024;
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
    };

    private readonly AppData _data;
    private readonly string _path;
    private readonly Func<HttpMessageHandler> _createHandler;
    private readonly TimeProvider _time;
    private State _state;
    private CancellationTokenSource? _request;

    public UpdateCheck(AppData data, Version current, Func<HttpMessageHandler>? createHandler = null, TimeProvider? time = null)
    {
        _data = data;
        _path = Path.Combine(Path.GetDirectoryName(data.DataDirectory)!, "updates.json");
        Current = new Version(current.Major, current.Minor, Math.Max(current.Build, 0));
        _createHandler = createHandler ?? (() => new HttpClientHandler { UseCookies = false });
        _time = time ?? TimeProvider.System;
        _state = Load(_path);
    }

    /// <summary>Raised after the switch changes or GitHub answers.</summary>
    public event EventHandler? Changed;

    public Version Current { get; }

    public bool Enabled => _state.Enabled;

    /// <summary>Gets the newer version to tell the user about, if there is one.</summary>
    public Version? Available => Enabled && _state.Latest > Current ? _state.Latest : null;

    public void SetEnabled(bool enabled)
    {
        var desired = _state with { Enabled = enabled };
        AppData.WriteJson(_path, desired, Options);
        _state = desired;
        if (!enabled)
        {
            _request?.Cancel();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Asks GitHub, unless the check is off or GitHub answered in the last day.</summary>
    public async Task CheckAsync()
    {
        // A clock that was wrong by more than a day must not stop later checks.
        if (!Enabled || _request is not null ||
            (_state.LastCheck is { } last && (_time.GetUtcNow() - last).Duration() < Interval))
        {
            return;
        }

        using var request = new CancellationTokenSource(LongestWait);
        _request = request;
        try
        {
            _data.Log("update.check");

            // Finding the proxy can block, so keep the whole request off the caller's thread.
            var (answered, latest) = await Task.Run(() => AskAsync(request.Token));
            if (latest is null)
            {
                _data.Log("update.failed");
            }

            if (answered && Enabled)
            {
                TrySave(_state with { LastCheck = _time.GetUtcNow(), Latest = latest ?? _state.Latest });
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _request = null;
        }
    }

    /// <summary>Calls <paramref name="show"/> once for each newer version, but not while the user is choosing or typing a text.</summary>
    public void Announce(bool busy, Func<Version, bool> show)
    {
        if (busy || Available is not { } version || version <= _state.Notified)
        {
            return;
        }

        // Save first. Otherwise a version could be announced again each time TypeThat starts.
        var before = _state;
        if (TrySave(before with { Notified = version }) && !show(version))
        {
            TrySave(before);
        }
    }

    // Any answer counts, even a refusal, so that GitHub isn't asked again for a day.
    private async Task<(bool Answered, Version? Latest)> AskAsync(CancellationToken token)
    {
        var answered = false;
        try
        {
            using var client = new HttpClient(_createHandler()) { Timeout = Timeout.InfiniteTimeSpan };

            // GitHub refuses requests without a name.
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("TypeThat", null));
            using var response = await client.GetAsync(LatestRelease, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            answered = true;
            if (!response.IsSuccessStatusCode)
            {
                return (answered, null);
            }

            await response.Content.LoadIntoBufferAsync(LongestAnswer, token).ConfigureAwait(false);
            using var release = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            return (answered, StableVersion(release.RootElement));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            return (answered, null);
        }
    }

    private static Version? StableVersion(JsonElement release) =>
        release.ValueKind == JsonValueKind.Object &&
        release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.False &&
        release.TryGetProperty("prerelease", out var prerelease) && prerelease.ValueKind == JsonValueKind.False &&
        release.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String &&
        StableTag().Match(tag.GetString()!) is { Success: true } match
            ? Version.Parse(match.Groups[1].ValueSpan)
            : null;

    [GeneratedRegex(@"\Av([0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9})\z")]
    private static partial Regex StableTag();

    private static State Load(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<State>(file, Options) ?? new State(Enabled: false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new State(Enabled: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // The user might have turned the check off, so don't turn it back on.
            return new State(Enabled: false);
        }
    }

    // If the file can't be written, the state still applies until TypeThat exits.
    private bool TrySave(State desired)
    {
        _state = desired;
        try
        {
            AppData.WriteJson(_path, desired, Options);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _data.Log("operation.failed");
            return false;
        }
    }

    private sealed record State(bool Enabled, DateTimeOffset? LastCheck = null, Version? Latest = null, Version? Notified = null);
}
