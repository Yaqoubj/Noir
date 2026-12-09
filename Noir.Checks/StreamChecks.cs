using System.Text.Json;
using Noir;

static class StreamChecks
{
    public static void Run(Action<bool, string> check)
    {
        var c = new DownloadCredentials();
        using var doc = JsonDocument.Parse(
            """
            {"streams":[
             {"name":"[TB+] 1080p","url":"https://aio.example/play/1","behaviorHints":{"filename":"Show.S01E01.1080p.WEB.mkv","videoSize":2000000000},"streamData":{"type":"debrid","service":{"id":"torbox","cached":true}}},
             {"name":"[TB] 2160p","url":"https://aio.example/play/2","behaviorHints":{"filename":"Show.S01E01.2160p.mkv","videoSize":9000000000},"streamData":{"type":"debrid","service":{"id":"torbox","cached":false}}},
             {"name":"⚡ 1080p Remux","url":"https://aio.example/play/3","behaviorHints":{"filename":"Show.S01E01.1080p.BluRay.REMUX.mkv","videoSize":14000000000}},
             {"name":"P2P","url":"https://aio.example/p2p","streamData":{"type":"p2p"}},
             {"name":"Error","streamData":{"type":"error","error":{"description":"no results"}}},
             {"name":"Proxy","url":"https://proxy.example/x","behaviorHints":{"proxyHeaders":{"request":{"Authorization":"Bearer x"}}}},
             {"name":"UA","url":"https://proxy.example/ua","behaviorHints":{"filename":"Show.S01E01.720p.mkv","proxyHeaders":{"request":{"User-Agent":"Kodi"}}}},
             {"name":"magnet only","infoHash":"0123456789abcdef0123456789abcdef01234567"}
            ]}
            """
        );
        var parsed = StreamSources.Parse(doc.RootElement, c);
        using var badHeaders = JsonDocument.Parse(
            """{"streams":[{"url":"https://a/x","behaviorHints":{"proxyHeaders":{"request":{"User-Agent":42}}}},{"url":"https://a/y","behaviorHints":{"proxyHeaders":{"request":{"Referer":"value\r\ninjected"}}}}]}"""
        );
        check(
            StreamSources.Parse(badHeaders.RootElement, c).Count == 0,
            "Malformed stream headers are skipped instead of crashing playback discovery"
        );
        check(
            parsed.Count == 4,
            "Streams keep playable HTTP links and drop p2p, errors, magnets and unsupported headers"
        );
        check(parsed.Single(o => o.Url.EndsWith("/ua")).UserAgent == "Kodi", "A required user agent is passed to VLC");
        check(
            parsed.Single(o => o.Url.EndsWith("/1")).Cached
                && !parsed.Single(o => o.Url.EndsWith("/2")).Cached
                && parsed.Single(o => o.Url.EndsWith("/3")).Cached,
            "Ready flags come from AIOStreams' service data or its ⚡ marker"
        );
        var ranked = StreamSources.Rank(parsed, "1080p");
        check(ranked[0].Url.EndsWith("/1"), "A ready, comfortably sized stream in the preferred quality plays first");
        check(
            ranked.FindIndex(o => o.Url.EndsWith("/3")) < ranked.FindIndex(o => o.Url.EndsWith("/2")),
            "A ready remux still beats a stream that isn't ready"
        );
        check(
            ranked.FindIndex(o => o.Url.EndsWith("/1")) < ranked.FindIndex(o => o.Url.EndsWith("/3")),
            "Episode remuxes rank below lighter ready releases"
        );
        check(
            StreamSources
                .Rank(
                    [
                        new("https://a/1", "Movie.1080p.REMUX.mkv", "", "1080p", 20L << 30, true, "", "", " "),
                        new("https://a/2", "Movie.720p.mkv", "", "720p", 3L << 30, true, "", "", ""),
                    ],
                    "1080p",
                    movie: true
                )[0]
                .Url == "https://a/2",
            "Movies treat remuxes as heavy too"
        );
        check(
            StreamSources.Manifest(
                new() { Manifest = "https://a/noir/manifest.json", OriginalManifest = "https://a/mine/manifest.json" }
            ) == "https://a/mine/manifest.json",
            "Streaming uses the user's own AIOStreams profile, not the Noir download profile"
        );
        Sources(check);
    }

    sealed class Canned(Func<Uri, (int Status, string Body)> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var (status, body) = reply(request.RequestUri!);
            return Task.FromResult(
                new HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new StringContent(body) }
            );
        }
    }

    // Streams come from every source that is on: the saved link, the addons of the Stremio account, links added by hand.
    static void Sources(Action<bool, string> check)
    {
        var c = new DownloadCredentials
        {
            Manifest = "https://aio.example/noir/manifest.json",
            OriginalManifest = "https://aio.example/mine/manifest.json",
            StreamAddons =
            [
                new() { Url = "https://two.example/b/manifest.json", Name = "Second", From = "stremio" },
                new() { Url = "https://AIO.example/mine/manifest.json/", Name = "Same as saved", From = "stremio" },
                new() { Url = "https://off.example/manifest.json", Name = "Off", From = "own", Off = true },
            ],
        };
        var links = StreamSources.Links(c);
        check(
            links.Count == 2 && links[0] == "https://aio.example/mine/manifest.json" && links[1].Contains("two.example"),
            "A stream search asks the saved link first, then each source that is on, each link once"
        );
        c.StreamAddons[1].Off = true;
        check(
            StreamSources.Links(c).Single().Contains("two.example"),
            "Switching off the source that is the saved link stops Noir asking the saved link"
        );
        c.StreamAddons[1].Off = false;
        check(
            StreamSources.LinksForPhone(c).Single().Contains("two.example"),
            "A phone gets the other sources; its own AIOStreams link already covers the saved one"
        );
        check(
            StreamSources.LinksForPhone(new() { OriginalManifest = "https://aio.example/mine/manifest.json" }).Count == 1,
            "With no download link to send, the phone gets the stream link among its sources"
        );

        using var collection = JsonDocument.Parse(
            """
            {"addons":[
             {"transportUrl":"https://meta.example/manifest.json","manifest":{"name":"Catalog","resources":["catalog","meta"],"types":["movie","series"]}},
             {"transportUrl":"https://two.example/b/manifest.json","manifest":{"name":"Second renamed","resources":["stream"],"types":["movie","series"],"idPrefixes":["tt"]}},
             {"transportUrl":"https://three.example/c/manifest.json","manifest":{"name":"Third","resources":[{"name":"stream","types":["series"],"idPrefixes":["tt","kitsu"]}],"types":["other"]}},
             {"transportUrl":"https://anime.example/manifest.json","manifest":{"name":"Anime only","resources":["stream"],"types":["anime"],"idPrefixes":["kitsu"]}},
             {"transportUrl":"http://plain.example/manifest.json","manifest":{"name":"Not HTTPS","resources":["stream"],"types":["movie"]}},
             {"transportUrl":"https://127.0.0.1:11470/local-addon/manifest.json","manifest":{"name":"Local Files","resources":["stream"],"types":["movie"]}},
             {"transportUrl":"https://open.example/manifest.json","manifest":{"name":"No limits","resources":["stream"]}},
             {"transportUrl":"https://two.example/b/manifest.json/","manifest":{"name":"Second again","resources":["stream"],"types":["movie"]}},
             {"transportUrl":"https://subs.example/manifest.json","manifest":{"name":"Subtitles","resources":["subtitles"],"types":["movie","series"]}},
             "junk"
            ]}
            """
        );
        var installed = StreamSources.Installed(collection.RootElement);
        check(
            string.Join("|", installed.Select(i => i.Name)) == "Second renamed|Third|No limits",
            "From a Stremio account Noir takes the HTTPS stream addons for movies and shows with IMDb ids, each once"
        );
        using var nothing = JsonDocument.Parse("""{"addons":"none"}""");
        check(StreamSources.Installed(nothing.RootElement).Count == 0, "A malformed Stremio addon list gives no sources");

        c.StreamAddons.Add(new() { Url = "https://gone.example/manifest.json", Name = "Removed in Stremio", From = "stremio" });
        c.StreamAddons[0].Off = true;
        var changed = StreamSources.Follow(c, installed);
        check(
            changed
                && !c.StreamAddons.Any(a => a.Name is "Removed in Stremio" or "Same as saved")
                && c.StreamAddons.Single(a => a.Url.Contains("two.example")) is { Off: true, Name: "Second renamed" }
                && c.StreamAddons.Any(a => a.Name == "Third" && a.From == "stremio" && !a.Off)
                && c.StreamAddons.Any(a => a.Name == "Off" && a.From == "own" && a.Off),
            "Following Stremio adds new addons and drops removed ones; what was switched off stays off and own links stay"
        );
        check(!StreamSources.Follow(c, installed), "Following Stremio again with nothing new changes nothing");

        var joined = StreamSources.Join(
            [
                [
                    new("https://a/1", "Show.S01E01.1080p.mkv", "", "1080p", 2000, false, "", "", ""),
                    new("https://a/2", "Other.mkv", "", "", 0, true, "", "", ""),
                ],
                [
                    new("https://b/1", "Show.S01E01.1080p.mkv", "", "1080p", 2000, true, "", "", ""),
                    new("https://a/2", "Other.mkv", "", "", 0, true, "", "", ""),
                    new("https://b/3", "Other.mkv", "", "", 0, true, "", "", ""),
                ],
            ]
        );
        check(
            joined.Count == 3 && joined[0].Url == "https://b/1" && joined[0].Cached,
            "The same release from two sources is listed once, and the ready copy wins"
        );

        const string ready =
            """{"streams":[{"name":"[TB⚡] MediaFusion 1080p","description":"Show.S02E01.1080p.WEB-DL.mkv\n💾 2.19 GB","url":"https://mf.example/play/1"}]}""";
        var asked = new System.Collections.Concurrent.ConcurrentBag<string>();
        var find = new DownloadCredentials
        {
            OriginalManifest = "https://aio.example/mine/manifest.json",
            StreamAddons =
            [
                new() { Url = "https://mf.example/cfg/manifest.json?x=1", From = "stremio" },
                new() { Url = "https://down.example/manifest.json", From = "own" },
                new() { Url = "https://broken.example/manifest.json", From = "own" },
            ],
        };
        using var http = new HttpClient(
            new Canned(uri =>
            {
                asked.Add(uri.ToString());
                return uri.Host switch
                {
                    "aio.example" => (200, """{"streams":[{"name":"[❌] torbox-search","description":"removed","streamData":{"type":"error"}}]}"""),
                    "mf.example" => (200, ready),
                    "broken.example" => (200, "<html>not json</html>"),
                    _ => (503, ""),
                };
            })
        );
        var episode = new VideoItem { ImdbId = "tt31867638", Season = 2, Episode = 1 };
        var found = StreamSources.Find(find, episode, http, CancellationToken.None).GetAwaiter().GetResult();
        check(
            asked.Count == 4
                && asked.All(a => a.Contains("/stream/series/tt31867638%3A2%3A1.json"))
                && asked.Any(a => a.StartsWith("https://mf.example/cfg/stream/") && a.EndsWith("?x=1")),
            "Every source is asked for the same episode, the way Stremio asks its addons"
        );
        check(
            found.Count == 1
                && found[0].Cached
                && found[0].Name == "Show.S02E01.1080p.WEB-DL.mkv"
                && found[0].Size == (long)(2.19 * (1L << 30))
                && found[0].Resolution == "1080p",
            "A ready stream from one source plays even when the saved link has none and other sources fail"
        );
        find.StreamAddons.RemoveAt(0);
        check(
            StreamSources.Find(find, episode, http, CancellationToken.None).GetAwaiter().GetResult().Count == 0,
            "Sources that answer with nothing give an empty result, not an error"
        );
        find.OriginalManifest = "";
        var failed = "";
        try
        {
            StreamSources.Find(find, episode, http, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (IOException e)
        {
            failed = e.Message;
        }
        check(
            failed == "None of your stream sources answered. Try again shortly.",
            "The search fails only when no source answered at all"
        );
        Suggested(check);
    }

    sealed class Sealer(List<string> bodies) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadAsStringAsync(ct);
            bodies.Add(request.Method + " " + request.RequestUri + " " + body);
            return body.Contains("bad-key")
                ? new(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("""{"status":"error"}""") }
                : new(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"status":"success","encrypted_str":"D-abc_DEF-123.x"}"""),
                };
        }
    }

    // Suggested sources are built from the user's own key, in each addon's own link format.
    static void Suggested(Action<bool, string> check)
    {
        static string Unpack(string link, string prefix) =>
            System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(link[prefix.Length..^"/manifest.json".Length])).Trim();
        const string key = "0a1b2c3d-1111-2222-3333-444455556666";
        check(
            StreamSuggestions.Offline("Torrentio", "TorBox", key) == $"https://torrentio.strem.fun/torbox={key}/manifest.json"
                && StreamSuggestions.Offline("Torrentio", "Real-Debrid", "AB CD")
                    == "https://torrentio.strem.fun/realdebrid=AB%20CD/manifest.json",
            "Torrentio's link carries the key as a plain path setting"
        );
        var comet = StreamSuggestions.Offline("Comet", "TorBox", key)!;
        var torz = StreamSuggestions.Offline("StremThru Torz", "Real-Debrid", key)!;
        check(
            Unpack(comet, "https://comet.feels.legal/") == $$"""{"debridServices":[{"service":"torbox","apiKey":"{{key}}"}]}"""
                && Unpack(torz, "https://stremthru.13377001.xyz/stremio/torz/") == $$"""{"stores":[{"c":"rd","t":"{{key}}"}]}""",
            "Comet and StremThru Torz get their settings as base64 JSON, for TorBox or Real-Debrid"
        );
        // '?' and '~' are the plain characters that can encode to '/' or '+'.
        var awkward = StreamSuggestions.Offline("Comet", "TorBox", "a?~b??~~c?~?")!;
        var packed = awkward["https://comet.feels.legal/".Length..^"/manifest.json".Length];
        check(
            !packed.Contains('/')
                && !packed.Contains('+')
                && JsonDocument
                    .Parse(Unpack(awkward, "https://comet.feels.legal/"))
                    .RootElement.GetProperty("debridServices")[0]
                    .GetProperty("apiKey")
                    .GetString() == "a?~b??~~c?~?",
            "A key is never packed into a link with a '/' or '+' that would break the path"
        );
        check(
            new[] { comet, torz, StreamSuggestions.Offline("Torrentio", "TorBox", key)! }.All(l =>
                TorboxProvider.Manifest(l).AbsoluteUri.EndsWith("/manifest.json")
            ) && StreamSuggestions.Offline("MediaFusion", "TorBox", key) == null,
            "Built links are valid addon links; MediaFusion's can't be built without its server"
        );

        var sent = new List<string>();
        using var http = new HttpClient(new Sealer(sent));
        var fusion = StreamSuggestions.Build("MediaFusion", "TorBox", key, http, CancellationToken.None).GetAwaiter().GetResult();
        check(
            fusion == "https://mediafusion.elfhosted.com/D-abc_DEF-123.x/manifest.json"
                && sent.Single()
                    == "POST https://mediafusion.elfhosted.com/encrypt-user-data "
                        + $$"""{"streaming_providers":[{"service":"torbox","token":"{{key}}"}]}""",
            "MediaFusion seals the key on its server and Noir keeps the sealed link"
        );
        string Refused(string name, string service, string k)
        {
            try
            {
                StreamSuggestions.Build(name, service, k, http, CancellationToken.None).GetAwaiter().GetResult();
                return "";
            }
            catch (IOException e)
            {
                return e.Message;
            }
        }
        check(
            Refused("MediaFusion", "Real-Debrid", "bad-key") == "MediaFusion didn't accept your Real-Debrid key."
                && Refused("Comet", "", "") == "Add your TorBox or Real-Debrid key first."
                && !Refused("MediaFusion", "Real-Debrid", "bad-key").Contains("bad-key"),
            "A refused key or a missing key is said plainly, without the key"
        );

        var c = new DownloadCredentials
        {
            Service = "TorBox",
            Key = key,
            RealDebridKey = "RDKEY",
            StreamAddons =
            [
                new() { Url = comet, Name = "Comet", From = "suggested" },
                new() { Url = fusion, Name = "MediaFusion", From = "suggested" },
                new() { Url = "https://mine.example/manifest.json", Name = "Mine", From = "own" },
            ],
        };
        check(StreamSuggestions.Account(c) == ("TorBox", key), "Suggestions use the chosen download service's key");
        c.Service = "Real-Debrid";
        c.Key = "RDKEY";
        check(StreamSuggestions.Account(c) == ("Real-Debrid", "RDKEY"), "Choosing Real-Debrid makes suggestions use that key");
        StreamSuggestions.Rekey(c);
        check(
            c.StreamAddons.Count == 2
                && Unpack(c.StreamAddons[0].Url, "https://comet.feels.legal/").Contains("\"realdebrid\",\"apiKey\":\"RDKEY\"")
                && c.StreamAddons[1].Name == "Mine",
            "After a key change built links follow the new key, a server-sealed one is dropped, own links stay"
        );
        check(
            StreamSuggestions.All.Select(s => s.Name).SequenceEqual(["Torrentio", "Comet", "MediaFusion", "StremThru Torz"])
                && StreamSuggestions.All.All(s =>
                    s.AsksServer == (StreamSuggestions.Offline(s.Name, "TorBox", key) == null)
                    && (s.AsksServer || new Uri(StreamSuggestions.Offline(s.Name, "TorBox", key)!).Host == s.Host)
                ),
            "Each suggestion names the host its link really goes to"
        );

        using var refused = JsonDocument.Parse(
            """
            {"streams":[
             {"name":"Torrentio\nTB error","title":"Invalid TorBox ApiKey/Token!","url":"https://t.example/videos/failed_access_v3.mp4"},
             {"name":"[❌] torbox","description":"torbox: Invalid API key.","url":"https://c.example/placeholder"},
             {"name":"[TB+] Torrentio\n1080p","title":"Show.S01E01.1080p.WEB.mkv\n👤 12 💾 1.5 GB","url":"https://t.example/resolve/1"},
             {"name":"[TB download] Torrentio\n720p","title":"Show.S01E01.720p.WEB.mkv\n👤 3 💾 700 MB","url":"https://t.example/resolve/2"},
             {"name":"⚡️ [TB] Torz 1080p","description":"Show.S01E01.1080p.BluRay.mkv","url":"https://s.example/strem/3","behaviorHints":{"filename":"Show.S01E01.1080p.BluRay.mkv","videoSize":3000000000}}
            ]}
            """
        );
        var kept = StreamSources.Parse(refused.RootElement, new());
        check(
            kept.Count == 3
                && kept[0] is { Cached: true, Name: "Show.S01E01.1080p.WEB.mkv", Resolution: "1080p" }
                && kept[0].Size == (long)(1.5 * (1L << 30))
                && kept[1] is { Cached: false, Resolution: "720p" }
                && kept[1].Size == 700L << 20
                && kept[2].Cached,
            "Addons without AIOStreams' labels: a refused-key notice is not a stream, and ready, name and size are read from their text"
        );
        using var http2 = new HttpClient(new Canned(_ => (200, """{"error":{"code":"INTERNAL_SERVER_ERROR","message":"BAD_TOKEN"}}""")));
        var only = "";
        try
        {
            StreamSources
                .Find(new() { OriginalManifest = "https://s.example/x/manifest.json" }, new VideoItem { ImdbId = "tt1", IsMovie = true }, http2, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
        }
        catch (IOException e)
        {
            only = e.Message;
        }
        check(only.Contains("unreadable"), "An answer without a stream list counts as a failed source, not as no results");
    }
}
