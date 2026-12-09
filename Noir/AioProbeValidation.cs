#if NOIR_VALIDATE
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Noir;

public partial class MainWindow
{
    // --aio-probe: times one real AIOStreams search and TorBox lookups for a show and records the
    // response *shape* (field names, counts, which fields are present) — never URLs, keys or links.
    async Task ProbeAio()
    {
        var report = new Dictionary<string, object?>();
        try
        {
            using var dl = new PcDownloads(store, start: false);
            var c = dl.Config;
            report["service"] = c.Service;
            report["manifestSet"] = c.Manifest.Length > 0;
            // NOIR_PROBE_STREAMS=tt1234567:1:1,tt1234567:2:1 — why an episode has no stream here: what each
            // link answers for it and what Noir keeps of that. Counts, kinds and release names only.
            if (Environment.GetEnvironmentVariable("NOIR_PROBE_STREAMS") is { Length: > 0 } wanted)
            {
                if (Environment.GetEnvironmentVariable("NOIR_PROBE_STREMIO") == "1")
                    report["stremioAddons"] = await ProbeStremioAddons(c);
                report["streams"] = await ProbeStreams(c, wanted);
                // NOIR_PROBE_FOLLOW=1 — the search Noir really runs: follow the Stremio account's stream addons
                // (saved in this data folder only), then ask every source at once.
                if (Environment.GetEnvironmentVariable("NOIR_PROBE_FOLLOW") == "1")
                    report["search"] = await ProbeSearch(dl, wanted);
                File.WriteAllText(
                    Path.Combine(store.DataDirectory, "aio-probe.json"),
                    Regex.Replace(
                        JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }),
                        @"https?://[^\s""\\]+",
                        "[link]"
                    )
                );
                return;
            }
            var title =Environment.GetEnvironmentVariable("NOIR_PROBE_TITLE") is { Length: > 0 } t ? t : "Bureau";
            var group = store
                .Archive.First(i => !i.IsMovie && i.Title.Contains(title, StringComparison.OrdinalIgnoreCase))
                .GroupKey;
            var eps = store
                .EpisodesFor(group)
                .Where(i => i.Season > 0)
                .OrderBy(i => i.Season)
                .ThenBy(i => i.Episode)
                .ToList();
            report["episodes"] = eps.Count;
            report["imdb"] = eps[0].ImdbId.Length > 0;
            if (Environment.GetCommandLineArgs().Contains("--plan-only"))
            {
                var seasons = eps.Select(i => i.Season).Distinct().Order().ToList();
                var steps = new List<string>();
                var sw = Stopwatch.StartNew();
                var plan = await dl.PlanSeason(
                    eps[0].Id,
                    new() { Scope = "Several seasons / whole show", Seasons = seasons },
                    new Progress<DownloadSourceStatus>(p =>
                    {
                        lock (steps)
                            steps.Add($"{sw.ElapsedMilliseconds}ms {p.Source} · {p.Message}");
                    }),
                    CancellationToken.None
                );
                sw.Stop();
                report["planMs"] = sw.ElapsedMilliseconds;
                report["planEntries"] = plan.Entries.Count;
                report["planEpisodes"] = plan.Episodes.Count;
                report["planMissing"] = plan.MissingEpisodes.Count;
                report["planMessage"] = plan.Message;
                report["planReasons"] = plan
                    .Episodes.GroupBy(e => e.Reason)
                    .Select(g => $"{g.Count()} × {g.Key}")
                    .ToList();
                report["planSources"] = plan
                    .Sources.Select(x => $"{x.Source} · {x.State} · {x.Message}")
                    .Distinct()
                    .ToList();
                report["sample"] = plan
                    .Episodes.Take(3)
                    .Select(e => new
                    {
                        e.Season,
                        e.Episode,
                        release = e.Chosen?.Release,
                        res = e.Chosen?.Resolution,
                        cache = e.Chosen?.CacheState,
                        alts = e.Alternatives.Count,
                    })
                    .ToList();
                report["progressFirstLast"] = steps.Take(3).Concat(steps.TakeLast(3)).ToList();
                // Read-only: would the download worker find each chosen file inside its torrent?
                var provider0 = new TorboxProvider(() => dl.Config);
                var checks = new List<string>();
                foreach (var e in plan.Episodes.Where(e => e.Chosen != null).Take(4))
                {
                    var hash = dl.ReleaseHash(e.Chosen!.ReleaseId);
                    if (hash.Length == 0)
                    {
                        checks.Add("no hash");
                        continue;
                    }
                    var list = await provider0.Files(hash, CancellationToken.None);
                    string Base(string n) => n.Replace('\\', '/').Split('/').Last();
                    var exact = list.Count(f =>
                        Base(f.Name) == Base(e.Chosen.File.Name) && f.Size == e.Chosen.File.Size
                    );
                    var byName = list.Count(f =>
                        Base(f.Name).Equals(Base(e.Chosen.File.Name), StringComparison.OrdinalIgnoreCase)
                    );
                    checks.Add($"S{e.Season:00}E{e.Episode:00}: name+size {exact}, name {byName}, files {list.Count}");
                }
                report["fileMatch"] = checks;
                File.WriteAllText(
                    Path.Combine(store.DataDirectory, "aio-probe.json"),
                    Regex.Replace(
                        JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }),
                        @"https?://[^\s""]+",
                        "[link]"
                    )
                );
                return;
            }
            using var http = DownloadSecurity.Client(TimeSpan.FromSeconds(60));
            var samples = new List<object>();
            foreach (var ep in new[] { eps[0], eps[Math.Min(4, eps.Count - 1)] })
            {
                var sw = Stopwatch.StartNew();
                using var request = new HttpRequestMessage(HttpMethod.Get, TorboxProvider.StreamUri(c.Manifest, ep));
                request.Headers.UserAgent.ParseAdd("AIO-Noir/0.11.0");
                using var response = await http.SendAsync(request);
                var text = await response.Content.ReadAsStringAsync();
                sw.Stop();
                using var doc = JsonDocument.Parse(text);
                var streams = doc.RootElement.TryGetProperty("streams", out var s) ? s.EnumerateArray().ToList() : [];
                static List<string> Keys(JsonElement e) =>
                    e.ValueKind == JsonValueKind.Object
                        ? e.EnumerateObject()
                            .Select(p =>
                                p.Name
                                + (
                                    p.Value.ValueKind == JsonValueKind.Object
                                        ? "{" + string.Join(",", p.Value.EnumerateObject().Select(q => q.Name)) + "}"
                                        : ""
                                )
                            )
                            .ToList()
                        : [];
                var hashes = streams
                    .Select(x => x.TryGetProperty("infoHash", out var h) ? h.GetString() : null)
                    .Where(h => h != null)
                    .ToList();
                samples.Add(
                    new
                    {
                        episode = $"S{ep.Season:00}E{ep.Episode:00}",
                        ms = sw.ElapsedMilliseconds,
                        status = (int)response.StatusCode,
                        streams = streams.Count,
                        withHash = hashes.Count,
                        distinctHashes = hashes.Distinct().Count(),
                        withFileIdx = streams.Count(x => x.TryGetProperty("fileIdx", out _)),
                        withFilename = streams.Count(x =>
                            x.TryGetProperty("behaviorHints", out var b) && b.TryGetProperty("filename", out _)
                        ),
                        withStreamData = streams.Count(x => x.TryGetProperty("streamData", out _)),
                        withUrl = streams.Count(x => x.TryGetProperty("url", out _)),
                        topKeys = streams.Take(3).Select(Keys).ToList(),
                        streamDataKeys = streams
                            .Where(x => x.TryGetProperty("streamData", out _))
                            .Take(2)
                            .Select(x => Keys(x.GetProperty("streamData")))
                            .ToList(),
                        // Release/file names only (no links): to see whether pack folders and episode files are named.
                        names = streams
                            .Take(6)
                            .Select(x => new
                            {
                                file = x.TryGetProperty("behaviorHints", out var b)
                                && b.TryGetProperty("filename", out var f)
                                    ? f.GetString()
                                    : "",
                                folder = x.TryGetProperty("streamData", out var d)
                                && d.TryGetProperty("folderName", out var fo)
                                    ? fo.GetString()
                                    : "",
                                size = x.TryGetProperty("behaviorHints", out var b2)
                                && b2.TryGetProperty("videoSize", out var v)
                                    ? v.ToString()
                                    : "",
                            })
                            .ToList(),
                    }
                );
            }
            report["aiostreams"] = samples;
            var provider = new TorboxProvider(() => dl.Config);
            var sw2 = Stopwatch.StartNew();
            try
            {
                await provider.IndexSearch(eps[0], CancellationToken.None);
            }
            catch (Exception e)
            {
                report["indexSearchError"] = e.GetType().Name;
            }
            report["indexSearchWithCacheCheckMs"] = sw2.ElapsedMilliseconds;
            var sw3 = Stopwatch.StartNew();
            try
            {
                var d = await ((IDownloadProvider)provider).Discover(
                    eps[0],
                    false,
                    [eps[0]],
                    null,
                    CancellationToken.None
                );
                report["discoverReleases"] = d.Releases.Count;
            }
            catch (Exception e)
            {
                report["discoverError"] = e.GetType().Name;
            }
            report["discoverMs"] = sw3.ElapsedMilliseconds;
            var sw4 = Stopwatch.StartNew();
            try
            {
                var d = await ((IDownloadProvider)provider).Discover(
                    eps[0],
                    true,
                    eps.Where(i => i.Season == 1).ToList(),
                    null,
                    CancellationToken.None
                );
                report["seasonReleases"] = d.Releases.Count;
                report["seasonPacks"] = d.Releases.Count(r => r.Direct == null);
                var first = d.Releases.FirstOrDefault(r => r.Direct == null);
                if (first != null)
                {
                    var sw5 = Stopwatch.StartNew();
                    try
                    {
                        var files = await provider.Files(first.Hash, CancellationToken.None);
                        report["oneFileListCount"] = files.Count;
                    }
                    catch (Exception e)
                    {
                        report["fileListError"] = e.GetType().Name;
                    }
                    report["oneFileListMs"] = sw5.ElapsedMilliseconds;
                }
            }
            catch (Exception e)
            {
                report["seasonError"] = e.GetType().Name;
            }
            report["seasonDiscoverMs"] = sw4.ElapsedMilliseconds;
        }
        catch (Exception e)
        {
            report["error"] = e.GetType().Name + ": " + e.Message;
        }
        var output = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        output = Regex.Replace(output, @"https?://[^\s""]+", "[link]");
        File.WriteAllText(Path.Combine(store.DataDirectory, "aio-probe.json"), output);
    }

    // The addons installed in the connected Stremio account: names and hosts, and whether Noir's links are among them.
    async Task<object> ProbeStremioAddons(DownloadCredentials c)
    {
        var key = StremioLibraryWriter.StoredKey(store.DataDirectory);
        if (key == null)
            return "Stremio is not connected";
        static string Same(string a, string b) =>
            a.Length > 0 && a.Trim().TrimEnd('/').Equals(b.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                ? "yes"
                : "no";
        using var http = DownloadSecurity.Client(TimeSpan.FromSeconds(30));
        using var content = new StringContent(
            JsonSerializer.Serialize(
                new
                {
                    type = "AddonCollectionGet",
                    authKey = key,
                    update = true,
                }
            ),
            System.Text.Encoding.UTF8,
            "application/json"
        );
        using var response = await http.PostAsync(StremioLibraryWriter.Api + "addonCollectionGet", content);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (
            !doc.RootElement.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Object
            || !result.TryGetProperty("addons", out var addons)
            || addons.ValueKind != JsonValueKind.Array
        )
            return "no addon list (status " + (int)response.StatusCode + ")";
        var list = new List<object>();
        foreach (var a in addons.EnumerateArray())
        {
            var url =
                a.TryGetProperty("transportUrl", out var u) && u.ValueKind == JsonValueKind.String
                    ? u.GetString() ?? ""
                    : "";
            var manifest = a.TryGetProperty("manifest", out var m) && m.ValueKind == JsonValueKind.Object ? m : default;
            var streams =
                manifest.ValueKind == JsonValueKind.Object
                && manifest.TryGetProperty("resources", out var r)
                && r.ValueKind == JsonValueKind.Array
                && r.EnumerateArray()
                    .Any(x =>
                        x.ValueKind == JsonValueKind.String && x.GetString() == "stream"
                        || x.ValueKind == JsonValueKind.Object
                            && x.TryGetProperty("name", out var n)
                            && n.ValueKind == JsonValueKind.String
                            && n.GetString() == "stream"
                    );
            list.Add(
                new
                {
                    name = manifest.ValueKind == JsonValueKind.Object && manifest.TryGetProperty("name", out var nm)
                        ? nm.ToString()
                        : "",
                    host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "",
                    streams,
                    isNoirStreamLink = Same(StreamSources.Manifest(c), url),
                    isNoirDownloadLink = Same(c.Manifest, url),
                }
            );
        }
        return list;
    }

    async Task<object> ProbeSearch(PcDownloads dl, string wanted)
    {
        string followed;
        try
        {
            var key = StremioKeyForSources(store.DataDirectory);
            if (key == null)
                followed = "Stremio isn't connected";
            else
            {
                using var api = DownloadSecurity.Client(TimeSpan.FromSeconds(30));
                var installed = await StreamSources.FromStremio(key, api, CancellationToken.None);
                dl.ChangeStreamAddons(x => StreamSources.Follow(x, installed));
                followed = installed.Count + " stream addons in Stremio";
            }
        }
        catch (IOException e)
        {
            followed = "failed: " + e.Message;
        }
        var c = dl.Config;
        var runs = new List<object>();
        using var http = DownloadSecurity.Client(TimeSpan.FromSeconds(60));
        foreach (var id in wanted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = id.Split(':');
            var item = new VideoItem
            {
                ImdbId = parts[0],
                IsMovie = parts.Length < 3,
                Season = parts.Length < 3 ? 0 : int.Parse(parts[1]),
                Episode = parts.Length < 3 ? 0 : int.Parse(parts[2]),
            };
            // Each source on its own: which of them answer, and with what.
            var each = new List<object>();
            foreach (var addon in c.StreamAddons.Where(x => !x.Off))
            {
                var one = Stopwatch.StartNew();
                try
                {
                    var alone = await StreamSources.Find(
                        new() { OriginalManifest = addon.Url },
                        item,
                        http,
                        CancellationToken.None
                    );
                    each.Add(
                        new
                        {
                            addon.Name,
                            addon.From,
                            ms = one.ElapsedMilliseconds,
                            found = alone.Count,
                            ready = alone.Count(o => o.Cached),
                            sample = alone.Take(2).Select(o => DownloadSecurity.SafeText(o.Name, c)).ToList(),
                        }
                    );
                }
                catch (IOException e)
                {
                    each.Add(new { addon.Name, addon.From, ms = one.ElapsedMilliseconds, error = DownloadSecurity.SafeText(e.Message, c) });
                }
            }
            runs.Add(new { id, each });
            var sw = Stopwatch.StartNew();
            try
            {
                var found = StreamSources.Rank(
                    await StreamSources.Find(c, item, http, CancellationToken.None),
                    c.PreferredResolution,
                    item.IsMovie
                );
                runs.Add(
                    new
                    {
                        id,
                        ms = sw.ElapsedMilliseconds,
                        found = found.Count,
                        ready = found.Count(o => o.Cached),
                        wouldPlay = found.Count > 0 && found[0].Cached ? found[0].Name : "(asks the user to choose)",
                        top = found
                            .Take(5)
                            .Select(o => new
                            {
                                o.Name,
                                o.Resolution,
                                gb = Math.Round(o.Size / 1073741824d, 2),
                                ready = o.Cached,
                            })
                            .ToList(),
                    }
                );
            }
            catch (IOException e)
            {
                runs.Add(new { id, ms = sw.ElapsedMilliseconds, error = DownloadSecurity.SafeText(e.Message, c) });
            }
        }
        return new
        {
            followed,
            sourcesAsked = StreamSources.Links(c).Count,
            sources = c.StreamAddons.Select(a => new { a.Name, a.From, off = a.Off }).ToList(),
            sentToPhone = StreamSources.LinksForPhone(c).Count,
            runs,
        };
    }

    static async Task<List<object>> ProbeStreams(DownloadCredentials c, string wanted)
    {
        static string Str(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() ?? ""
                : "";
        string Short(string s)
        {
            var t = DownloadSecurity.SafeText(
                Regex.Replace(Regex.Replace(s, @"https?://\S+", "[link]"), @"\s+", " ").Trim(),
                c
            );
            return t.Length > 170 ? t[..170] : t;
        }
        var links = new List<(string Name, string Manifest)> { ("the link Stream uses", StreamSources.Manifest(c)) };
        if (c.Manifest.Length > 0 && c.Manifest != StreamSources.Manifest(c))
            links.Add(("the download link", c.Manifest));
        var results = new List<object>();
        using var http = DownloadSecurity.Client(TimeSpan.FromSeconds(60));
        foreach (var id in wanted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = id.Split(':');
            var item = new VideoItem
            {
                ImdbId = parts[0],
                IsMovie = parts.Length < 3,
                Season = parts.Length < 3 ? 0 : int.Parse(parts[1]),
                Episode = parts.Length < 3 ? 0 : int.Parse(parts[2]),
            };
            foreach (var (name, manifest) in links)
            {
                if (manifest.Length == 0)
                {
                    results.Add(new { id, link = name, error = "no link set" });
                    continue;
                }
                try
                {
                    var sw = Stopwatch.StartNew();
                    using var request = new HttpRequestMessage(HttpMethod.Get, TorboxProvider.StreamUri(manifest, item));
                    request.Headers.UserAgent.ParseAdd("AIO-Noir/0.15.1");
                    using var response = await http.SendAsync(request);
                    var text = await response.Content.ReadAsStringAsync();
                    sw.Stop();
                    using var doc = JsonDocument.Parse(text);
                    var streams =
                        doc.RootElement.TryGetProperty("streams", out var s) && s.ValueKind == JsonValueKind.Array
                            ? s.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToList()
                            : [];
                    static JsonElement Data(JsonElement x) =>
                        x.TryGetProperty("streamData", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;
                    var kept = StreamSources.Parse(doc.RootElement, c);
                    results.Add(
                        new
                        {
                            id,
                            link = name,
                            status = (int)response.StatusCode,
                            ms = sw.ElapsedMilliseconds,
                            answered = streams.Count,
                            kinds = streams
                                .GroupBy(x => Str(Data(x), "type") is { Length: > 0 } t ? t : "(no kind)")
                                .ToDictionary(g => g.Key, g => g.Count()),
                            withPlayableLink = streams.Count(x => Str(x, "url").StartsWith("http")),
                            torrentOnly = streams.Count(x => Str(x, "url").Length == 0 && Str(x, "infoHash").Length > 0),
                            opensElsewhere = streams.Count(x =>
                                Str(x, "url").Length == 0 && Str(x, "externalUrl").Length > 0
                            ),
                            noirKeeps = kept.Count,
                            noirKeepsReady = kept.Count(o => o.Cached),
                            keptServices = kept.GroupBy(o => o.Service.Length > 0 ? o.Service : "(none)")
                                .ToDictionary(g => g.Key, g => g.Count()),
                            keptSample = kept.Take(4)
                                .Select(o => new
                                {
                                    o.Name,
                                    o.Resolution,
                                    o.Size,
                                    o.Cached,
                                    o.Service,
                                })
                                .ToList(),
                            // Which addons answered, by the label AIOStreams gives each result.
                            sources = streams
                                .GroupBy(x => Short(Str(x, "name")))
                                .ToDictionary(g => g.Key, g => g.Count()),
                            // How each answer is labelled (the addon and service it came through), as Stremio shows it.
                            labels = streams
                                .Take(8)
                                .Select(x => new
                                {
                                    name = Short(Str(x, "name")),
                                    text = Short(Str(x, "description") is { Length: > 0 } d ? d : Str(x, "title")),
                                    fields = string.Join(",", x.EnumerateObject().Select(p => p.Name)),
                                })
                                .ToList(),
                            droppedSample = streams
                                .Where(x =>
                                    !Str(x, "url").StartsWith("http") || Str(Data(x), "type") is "error" or "p2p" or "live"
                                )
                                .Take(8)
                                .Select(x => new
                                {
                                    kind = Str(Data(x), "type"),
                                    name = Short(Str(x, "name")),
                                    text = Short(Str(x, "description") is { Length: > 0 } d ? d : Str(x, "title")),
                                })
                                .ToList(),
                        }
                    );
                }
                catch (Exception e)
                {
                    results.Add(new { id, link = name, error = e.GetType().Name });
                }
            }
        }
        return results;
    }
}
#endif
