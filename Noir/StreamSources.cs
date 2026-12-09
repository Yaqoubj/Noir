using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Noir;

// Streaming through AIOStreams: the same stream list Stremio shows. Each entry's link already goes
// through the user's debrid or usenet service, so Noir hands the best ready one straight to VLC and
// keeps its own resume, history, intro skip and Up next.
public sealed record StreamOption(
    string Url,
    string Name,
    string Detail,
    string Resolution,
    long Size,
    bool Cached,
    string Service,
    string UserAgent,
    string Referrer
);

public static class StreamSources
{
    // The user's own Stremio profile streams best; a Noir download profile (if any) is the fallback.
    public static string Manifest(DownloadCredentials c) =>
        c.OriginalManifest.Length > 0 ? c.OriginalManifest : c.Manifest;

    public static bool SameLink(string a, string b) =>
        a.Trim().TrimEnd('/').Equals(b.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    // Every link a stream search asks, in order: the saved AIOStreams link, then each source that is on.
    // The saved link is skipped only when the same link is in the list and switched off there.
    public static List<string> Links(DownloadCredentials c)
    {
        var links = new List<string>();
        void Add(string link)
        {
            link = link.Trim();
            if (link.Length > 0 && !links.Any(l => SameLink(l, link)))
                links.Add(link);
        }
        if (!c.StreamAddons.Any(a => a.Off && SameLink(a.Url, Manifest(c))))
            Add(Manifest(c));
        foreach (var addon in c.StreamAddons.Where(a => !a.Off))
            Add(addon.Url);
        return links;
    }

    // What a phone or TV gets when the PC shares its settings. The phone already receives the AIOStreams link it
    // searches and downloads with (c.Manifest), so the same setup's stream link is not sent a second time.
    public static List<string> LinksForPhone(DownloadCredentials c) =>
        Links(c).Where(link => c.Manifest.Length == 0 || !SameLink(link, Manifest(c)) && !SameLink(link, c.Manifest)).ToList();

    // One slow or broken source must not hold the others back.
    static readonly TimeSpan PerSource = TimeSpan.FromSeconds(30);

    // Asks every source at once, as Stremio does, and joins what they answer. A source that fails is left out;
    // the search fails only when none of them answered.
    public static async Task<List<StreamOption>> Find(
        DownloadCredentials c,
        VideoItem item,
        HttpClient http,
        CancellationToken ct
    )
    {
        var links = Links(c);
        if (links.Count == 0)
            throw new IOException("Add your AIOStreams link in Settings → Downloads to stream.");
        if (!Regex.IsMatch(item.ImdbId, @"^tt\d+$"))
            throw new IOException("This title needs a verified match before it can stream.");
        var answers = await Task.WhenAll(links.Select(link => Ask(link, c, item, http, ct)));
        ct.ThrowIfCancellationRequested();
        if (answers.All(a => a.Failure != null))
            throw links.Count == 1
                ? answers[0].Failure!
                : new IOException("None of your stream sources answered. Try again shortly.");
        return Join(answers.Where(a => a.Found != null).Select(a => a.Found!));
    }

    static async Task<(List<StreamOption>? Found, IOException? Failure)> Ask(
        string link,
        DownloadCredentials c,
        VideoItem item,
        HttpClient http,
        CancellationToken ct
    )
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(PerSource);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, TorboxProvider.StreamUri(link, item));
            request.Headers.UserAgent.ParseAdd("AIO-Noir/0.15.1");
            using var response = await http.SendAsync(request, limit.Token);
            if (!response.IsSuccessStatusCode)
                return (null, new IOException($"AIOStreams couldn't find streams ({(int)response.StatusCode})."));
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
            // Some addons answer a bad key with an error object in place of a stream list.
            if (
                doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("streams", out var list)
                || list.ValueKind != JsonValueKind.Array
            )
                return (null, new IOException("AIOStreams couldn't find streams (unreadable answer)."));
            return (Parse(doc.RootElement, c), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, new IOException("AIOStreams took too long. Try again shortly."));
        }
        catch (HttpRequestException)
        {
            return (null, new IOException("Couldn't connect to AIOStreams."));
        }
        catch (JsonException)
        {
            return (null, new IOException("AIOStreams couldn't find streams (unreadable answer)."));
        }
        catch (IOException e)
        {
            return (null, e);
        }
    }

    // Two sources often offer the same release: it is listed once, and a ready copy wins over one that isn't.
    public static List<StreamOption> Join(IEnumerable<List<StreamOption>> answers)
    {
        var joined = new List<StreamOption>();
        foreach (var option in answers.SelectMany(a => a))
        {
            var same = joined.FindIndex(o =>
                o.Url == option.Url || o.Size > 0 && o.Size == option.Size && o.Name.Length > 0 && o.Name == option.Name
            );
            if (same < 0)
                joined.Add(option);
            else if (option.Cached && !joined[same].Cached)
                joined[same] = option;
        }
        return joined;
    }

    public static List<StreamOption> Parse(JsonElement root, DownloadCredentials c)
    {
        var found = new List<StreamOption>();
        if (!root.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
            return found;
        foreach (var s in streams.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object)
                continue;
            var url = Text(s, "url");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
                continue;
            var data = s.TryGetProperty("streamData", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;
            var type = Text(data, "type");
            if (type is "error" or "p2p" or "live")
                continue;
            // Addons without AIOStreams' labels report a refused key as a stream of their own ("Torrentio\nTB error",
            // "[❌] torbox") whose link plays a notice video.
            if (Regex.IsMatch(Text(s, "name"), @"\[❌\]|(?i)\berror\s*$"))
                continue;
            var hints =
                s.TryGetProperty("behaviorHints", out var h) && h.ValueKind == JsonValueKind.Object ? h : default;
            // VLC can send a user agent and referrer, nothing else; streams needing other headers are skipped.
            string agent = "",
                referrer = "";
            var unsupported = false;
            if (
                hints.ValueKind == JsonValueKind.Object
                && hints.TryGetProperty("proxyHeaders", out var proxy)
                && proxy.ValueKind == JsonValueKind.Object
                && proxy.TryGetProperty("request", out var headers)
                && headers.ValueKind == JsonValueKind.Object
            )
                foreach (var header in headers.EnumerateObject())
                {
                    if (header.Value.ValueKind != JsonValueKind.String)
                    {
                        unsupported = true;
                        continue;
                    }
                    var value = header.Value.GetString() ?? "";
                    if (value.Contains('\r') || value.Contains('\n'))
                    {
                        unsupported = true;
                        continue;
                    }
                    if (header.Name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase))
                        agent = value;
                    else if (header.Name.Equals("Referer", StringComparison.OrdinalIgnoreCase))
                        referrer = value;
                    else
                        unsupported = true;
                }
            if (unsupported)
                continue;
            var detail = Regex
                .Replace(
                    Text(s, "description") is { Length: > 0 } desc ? desc : Text(s, "title"),
                    @"\[NOIR_[A-Z]+:[^\]\r\n]*\]",
                    ""
                )
                .Trim();
            // AIOStreams names the file; other addons put the release name on the first line of their text.
            var name = Text(hints, "filename");
            if (name.Length == 0)
                name = detail.Split('\n')[0].Trim();
            if (name.Length == 0)
                name = Text(s, "name");
            long size =
                hints.ValueKind == JsonValueKind.Object
                && hints.TryGetProperty("videoSize", out var bytes)
                && bytes.ValueKind == JsonValueKind.Number
                && bytes.TryGetInt64(out var n)
                    ? n
                    : 0;
            if (
                size == 0
                && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("size", out var ds)
                && ds.ValueKind == JsonValueKind.Number
                && ds.TryGetInt64(out var dn)
            )
                size = dn;
            // Addons that don't give the size as a number write it in their text ("💾 2.19 GB").
            if (
                size == 0
                && Regex.Match(detail, @"(?i)(\d+(?:\.\d+)?)\s*(GiB|GB|MiB|MB)\b") is { Success: true } written
                && double.TryParse(
                    written.Groups[1].Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount
                )
            )
                size = (long)(amount * (written.Groups[2].Value.StartsWith("G", StringComparison.OrdinalIgnoreCase) ? 1L << 30 : 1L << 20));
            var service =
                data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("service", out var sv)
                && sv.ValueKind == JsonValueKind.Object
                    ? sv
                    : default;
            var label = Text(s, "name") + " " + detail;
            var cached =
                service.ValueKind == JsonValueKind.Object && service.TryGetProperty("cached", out var ca)
                    ? ca.ValueKind == JsonValueKind.True
                    : label.Contains('⚡')
                        || Regex.IsMatch(label, @"(?i)\[(?:TB|RD|AD|PM|DL|ED|OC|PKP|TRB)\+\]|\bcached\b")
                        || type is "http" or "usenet" && !label.Contains('⏳');
            var resolution = TorboxProvider.Resolution(name + " " + label);
            found.Add(
                new(
                    url,
                    DownloadSecurity.SafeText(Clean(name), c),
                    DownloadSecurity.SafeText(Clean(detail), c),
                    resolution,
                    size,
                    cached,
                    Text(service, "id"),
                    agent,
                    referrer
                )
            );
        }
        return found;
    }

    // Ready first, then a size that streams comfortably (remuxes need 30+ Mbps), then the preferred
    // quality; ties keep AIOStreams' own order, which reflects the user's sorting rules.
    public static List<StreamOption> Rank(IEnumerable<StreamOption> options, string preferred, bool movie = false)
    {
        int Quality(StreamOption o) =>
            o.Resolution == preferred ? 0
            : preferred == "Any" ? 0
            : o.Resolution.Length == 0 ? 3
            : Math.Abs(Order(o.Resolution) - Order(preferred));
        static int Order(string r) =>
            r switch
            {
                "2160p" => 4,
                "1080p" => 3,
                "720p" => 2,
                "480p" => 1,
                _ => 3,
            };
        var comfortable = (movie ? 25L : 6L) * 1024 * 1024 * 1024;
        bool Heavy(StreamOption o) => o.Size > comfortable || Regex.IsMatch(o.Name, @"(?i)\bremux\b");
        return options.OrderByDescending(o => o.Cached).ThenBy(Heavy).ThenBy(Quality).ToList();
    }

    // ---- The addons installed in the user's Stremio account ----

    public sealed record InstalledAddon(string Url, string Name);

    // The stream addons of a Stremio addon collection that Noir can ask: an HTTPS link, movies or shows, IMDb ids.
    public static List<InstalledAddon> Installed(JsonElement collection)
    {
        var found = new List<InstalledAddon>();
        if (
            collection.ValueKind != JsonValueKind.Object
            || !collection.TryGetProperty("addons", out var addons)
            || addons.ValueKind != JsonValueKind.Array
        )
            return found;
        static bool Has(JsonElement list, Func<string, bool> match) =>
            list.ValueKind == JsonValueKind.Array
            && list.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && match(x.GetString() ?? ""));
        static JsonElement Field(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;
        // A list that is absent sets no limit; one that is present must include what Noir asks for.
        static bool Fits(JsonElement types, JsonElement prefixes) =>
            (types.ValueKind != JsonValueKind.Array || Has(types, t => t is "movie" or "series"))
            && (prefixes.ValueKind != JsonValueKind.Array || Has(prefixes, p => p.StartsWith("tt")));
        foreach (var addon in addons.EnumerateArray())
        {
            var url = Text(addon, "transportUrl");
            if (
                !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || uri.Scheme != "https"
                || uri.UserInfo.Length > 0
                || uri.IsLoopback
                || !uri.AbsolutePath.EndsWith("/manifest.json")
            )
                continue;
            var manifest = Field(addon, "manifest");
            var resources = Field(manifest, "resources");
            if (resources.ValueKind != JsonValueKind.Array)
                continue;
            var streams = resources
                .EnumerateArray()
                .Any(r =>
                    r.ValueKind == JsonValueKind.String
                        ? r.GetString() == "stream" && Fits(Field(manifest, "types"), Field(manifest, "idPrefixes"))
                        : Text(r, "name") == "stream"
                            && Fits(
                                Field(r, "types").ValueKind == JsonValueKind.Array
                                    ? Field(r, "types")
                                    : Field(manifest, "types"),
                                Field(r, "idPrefixes").ValueKind == JsonValueKind.Array
                                    ? Field(r, "idPrefixes")
                                    : Field(manifest, "idPrefixes")
                            )
                );
            if (streams && !found.Any(f => SameLink(f.Url, url)))
                found.Add(new(url, Text(manifest, "name") is { Length: > 0 } name ? name : uri.Host));
        }
        return found;
    }

    // Brings the list in line with Stremio: new addons join it, ones removed from Stremio leave it. What the user
    // switched off stays off, and links added by hand or from a suggestion are never touched. True when it changed.
    public static bool Follow(DownloadCredentials c, IReadOnlyList<InstalledAddon> installed)
    {
        var changed = c.StreamAddons.RemoveAll(a => a.From == "stremio" && !installed.Any(i => SameLink(i.Url, a.Url))) > 0;
        foreach (var addon in installed)
        {
            var known = c.StreamAddons.FirstOrDefault(a => SameLink(a.Url, addon.Url));
            if (known == null)
            {
                c.StreamAddons.Add(
                    new()
                    {
                        Url = addon.Url,
                        Name = addon.Name,
                        From = "stremio",
                    }
                );
                changed = true;
            }
            else if (known.From == "stremio" && known.Name != addon.Name)
            {
                known.Name = addon.Name;
                changed = true;
            }
        }
        return changed;
    }

    // Reads the addon collection of the Stremio account Noir is connected to (the key from the history import).
    public static async Task<List<InstalledAddon>> FromStremio(string authKey, HttpClient http, CancellationToken ct)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(
                new
                {
                    type = "AddonCollectionGet",
                    authKey,
                    update = true,
                }
            ),
            System.Text.Encoding.UTF8,
            "application/json"
        );
        try
        {
            using var response = await http.PostAsync(StremioApi + "addonCollectionGet", content, ct);
            if (!response.IsSuccessStatusCode)
                throw new IOException("Stremio didn't answer. Try again shortly.");
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (
                !doc.RootElement.TryGetProperty("result", out var result)
                || result.ValueKind != JsonValueKind.Object
                || !result.TryGetProperty("addons", out _)
            )
                throw new IOException("Stremio needs to be connected again.");
            return Installed(result);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new IOException("Couldn't reach Stremio. Try again shortly.");
        }
    }

    const string StremioApi = "https://api.strem.io/api/";

    static string Clean(string s) => Regex.Replace(Regex.Replace(s, @"https?://\S+", "[link]"), @"\s+", " ").Trim();

    static string Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? ""
            : "";
}

// Sources Noir can set up for the user: ticking one builds the addon's link from the user's own service key.
// The group is the addons that are maintained, give ready links for TorBox and Real-Debrid, and whose operator is
// known. Each one is sent the key, the same as installing it in Stremio, so none is on until the user ticks it.
public sealed record SuggestedSource(string Name, string Host, string Why, string WhyArabic, bool AsksServer = false);

public static class StreamSuggestions
{
    public static readonly IReadOnlyList<SuggestedSource> All =
    [
        new(
            "Torrentio",
            "torrentio.strem.fun",
            "The largest index for movies and shows.",
            "أكبر فهرس للأفلام والمسلسلات."
        ),
        new(
            "Comet",
            "comet.feels.legal",
            "Fast, and clear about what is ready to play.",
            "سريع، ويوضّح ما هو جاهز للتشغيل."
        ),
        new(
            "MediaFusion",
            "mediafusion.elfhosted.com",
            "The widest mix, with Asian, Indian and European titles.",
            "أوسع تنوع، ويشمل الأعمال الآسيوية والهندية والأوروبية.",
            AsksServer: true
        ),
        new(
            "StremThru Torz",
            "stremthru.13377001.xyz",
            "Finds what others already have ready; good for anime.",
            "يجد ما هو جاهز لدى الآخرين؛ جيد للأنمي."
        ),
    ];

    // The service a suggestion is built for: the chosen download service when it has a key, else whichever key exists.
    public static (string Service, string Key) Account(DownloadCredentials c)
    {
        var torbox =
            c.TorBoxKey.Length > 0 ? c.TorBoxKey
            : c.Service == "TorBox" ? c.Key
            : "";
        var realDebrid =
            c.RealDebridKey.Length > 0 ? c.RealDebridKey
            : c.Service == "Real-Debrid" ? c.Key
            : "";
        if (c.Service == "Real-Debrid" && realDebrid.Length > 0)
            return ("Real-Debrid", realDebrid);
        return torbox.Length > 0 ? ("TorBox", torbox)
            : realDebrid.Length > 0 ? ("Real-Debrid", realDebrid)
            : ("", "");
    }

    // These addons read their settings as standard base64 in the link's path, so a '+' or '/' would break it. In
    // plain text only '>', '?', '~' and DEL can produce one, so a key is written with those as JSON escapes.
    static string Quoted(string key) =>
        Regex.Replace(JsonSerializer.Serialize(key), "[>?~\u007F]", m => $"\\u{(int)m.Value[0]:X4}");

    static string Packed(string json)
    {
        var packed = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        if (packed.Contains('+') || packed.Contains('/'))
            throw new IOException("This key can't be used with this source.");
        return packed;
    }

    // The link of a suggestion that can be built without asking anyone; null for one that needs its server.
    public static string? Offline(string name, string service, string key)
    {
        var torbox = service == "TorBox";
        var quoted = Quoted(key);
        return name switch
        {
            "Torrentio" =>
                $"https://torrentio.strem.fun/{(torbox ? "torbox" : "realdebrid")}={Uri.EscapeDataString(key)}/manifest.json",
            "Comet" => "https://comet.feels.legal/"
                + Packed(
                    $$"""{"debridServices":[{"service":"{{(torbox ? "torbox" : "realdebrid")}}","apiKey":{{quoted}}}]}"""
                )
                + "/manifest.json",
            "StremThru Torz" => "https://stremthru.13377001.xyz/stremio/torz/"
                + Packed($$"""{"stores":[{"c":"{{(torbox ? "tb" : "rd")}}","t":{{quoted}}}]}""")
                + "/manifest.json",
            _ => null,
        };
    }

    // Builds a suggestion's link. MediaFusion seals the settings on its own server, which checks the key first.
    public static async Task<string> Build(
        string name,
        string service,
        string key,
        HttpClient http,
        CancellationToken ct
    )
    {
        if (key.Length == 0 || service is not ("TorBox" or "Real-Debrid"))
            throw new IOException("Add your TorBox or Real-Debrid key first.");
        if (Offline(name, service, key) is { } link)
            return link;
        if (name != "MediaFusion")
            throw new IOException("Noir doesn't know this source.");
        var body =
            $$"""{"streaming_providers":[{"service":"{{(service == "TorBox" ? "torbox" : "realdebrid")}}","token":{{JsonSerializer.Serialize(
                key
            )}}}]}""";
        try
        {
            using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
            using var response = await http.PostAsync("https://mediafusion.elfhosted.com/encrypt-user-data", content, ct);
            if ((int)response.StatusCode == 400)
                throw new IOException($"MediaFusion didn't accept your {service} key.");
            if (!response.IsSuccessStatusCode)
                throw new IOException("MediaFusion didn't answer. Try again shortly.");
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var secret =
                doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("encrypted_str", out var sealedText)
                && sealedText.ValueKind == JsonValueKind.String
                    ? sealedText.GetString() ?? ""
                    : "";
            if (!Regex.IsMatch(secret, @"^[A-Za-z0-9_\-\.]{8,4000}$"))
                throw new IOException("MediaFusion didn't answer. Try again shortly.");
            return $"https://mediafusion.elfhosted.com/{secret}/manifest.json";
        }
        catch (Exception e)
            when (e is HttpRequestException or JsonException
                || e is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw new IOException("Couldn't reach MediaFusion. Try again shortly.");
        }
    }

    // After the key changed: links Noir can build are rebuilt for the new key; one sealed by its server for the old
    // key is dropped, to be ticked again.
    public static void Rekey(DownloadCredentials c)
    {
        var (service, key) = Account(c);
        foreach (var addon in c.StreamAddons.Where(a => a.From == "suggested").ToList())
            if (key.Length > 0 && Offline(addon.Name, service, key) is { } link)
                addon.Url = link;
            else
                c.StreamAddons.Remove(addon);
    }
}
