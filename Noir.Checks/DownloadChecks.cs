using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Noir;

static class DownloadChecks
{
    public static async Task Run(string parent, Action<bool, string> check)
    {
        var dir = Path.Combine(parent, "download-tests");
        var media = Path.Combine(dir, "shows");
        Directory.CreateDirectory(media);
        var store = new LibraryStore(Path.Combine(dir, "profile"));
        store.State.Roots = [new() { Path = media, Movies = false }];
        store.State.Catalog.Clear();
        var item = new VideoItem
        {
            Id = "download-target",
            CollectionKey = "show:test",
            Title = "Test",
            Year = 2026,
            Season = 2,
            Episode = 1,
            ImdbId = "tt123",
            Available = false,
        };
        store.State.Catalog[item.Id] = new() { Item = item };
        store.Save();
        check(
            DownloadNaming
                .Destination(media, item, "../../unsafe.mkv")
                .EndsWith(Path.Combine("Test (2026)", "Season 02", "Test (2026) S02E01.mkv")),
            "Downloads ignore remote paths and use organized episode filenames"
        );
        check(
            DownloadNaming.Episode("Test.S02E03.1080p.mkv", 1) == (2, 3)
                && DownloadNaming.Episode("Test.2x04.mkv", 1) == (2, 4),
            "Download selection recognizes season/episode numbers"
        );
        check(
            DownloadNaming.Episode("Test.1080p.mkv", 2).Episode == 0,
            "Ambiguous pack filenames are not guessed as episode numbers"
        );
        var unsafePath = Path.Combine(media, "..", "outside.mkv");
        bool refused = false;
        try
        {
            DownloadNaming.Validate(media, unsafePath);
        }
        catch (IOException)
        {
            refused = true;
        }
        check(refused, "Downloads reject destinations outside library roots");
        using (var json = JsonDocument.Parse("{\"infoHash\":\"" + new string('a', 40) + "\"}"))
            check(
                TorboxProvider.Hash(json.RootElement) == new string('a', 40),
                "AIOStreams raw torrent hashes can be resolved exclusively through TorBox"
            );
        using (
            var json = JsonDocument.Parse("{\"behaviorHints\":{\"bingeGroup\":\"torbox|" + new string('b', 40) + "\"}}")
        )
            check(
                TorboxProvider.Hash(json.RootElement) == new string('b', 40),
                "TorBox addon hash hints work without exposing download URLs"
            );
        using (
            var json = JsonDocument.Parse(
                JsonSerializer.Serialize(new { streamData = new { torrent = new { infoHash = new string('c', 40) } } })
            )
        )
            check(
                TorboxProvider.Hash(json.RootElement) == new string('c', 40),
                "AIOStreams parsed metadata provides hashes for debrid results"
            );
        using (
            var json = JsonDocument.Parse(
                JsonSerializer.Serialize(
                    new { url = "https://provider.invalid/play/config/" + new string('d', 40) + "/3/Test.mkv" }
                )
            )
        )
            check(
                TorboxProvider.Hash(json.RootElement) == new string('d', 40),
                "Wrapped Comet and StremThru file links resolve torrent identities"
            );
        using (
            var json = JsonDocument.Parse(
                JsonSerializer.Serialize(
                    new { url = "https://provider.invalid/config/" + new string('e', 40) + "/watch" }
                )
            )
        )
            check(
                TorboxProvider.Hash(json.RootElement) == "",
                "Unrelated credential-like URL segments are not mistaken for torrent hashes"
            );
        var apiConfig = new DownloadCredentials
        {
            Manifest = "https://index.fixture.invalid/stremio/private/manifest.json",
            Key = "private-fixture-key",
        };
        var accountHandler = new ProviderHandler();
        var accountProvider = new TorboxProvider(() => apiConfig, new HttpClient(accountHandler));
        var accountPacks = await accountProvider.SearchSeason(item, CancellationToken.None);
        check(
            accountPacks.Count == 1 && accountPacks[0].Choice.Cached && accountHandler.IndexRequests == 1,
            "Season search always checks AIOStreams even when the TorBox account contains a pack"
        );
        var detailed = await accountProvider.Discover(item, true, [item], null, CancellationToken.None);
        check(
            detailed.Sources.Any(s => s.Source == "AIOStreams" && s.State == "Failed") && detailed.Releases.Count == 1,
            "TorBox results cannot hide a failed AIOStreams source"
        );
        var selectedUri = TorboxProvider.StreamUri(
            "https://index.fixture.invalid/stremio/private/manifest.json?variant=movies",
            item
        );
        check(
            selectedUri.Query == "?variant=movies" && selectedUri.AbsolutePath.Contains("stream/series/"),
            "AIO request construction preserves configuration selectors"
        );
        var accountFiles = await accountProvider.Files(accountPacks[0].Hash, CancellationToken.None);
        var accountTorrent = await accountProvider.Prepare(accountPacks[0].Hash, -1, CancellationToken.None);
        check(
            accountFiles.Count == 2 && accountTorrent.Id == 77 && accountHandler.Creates == 0,
            "Existing TorBox torrents reuse their account file list and torrent ID without creating another download"
        );
        var accountEpisodes = await accountProvider.Search(item, CancellationToken.None);
        check(
            accountEpisodes.Count == 1 && accountHandler.MetadataRequested,
            "An unavailable AIO index still permits an existing TorBox episode and requests documented parsed metadata"
        );
        var timeoutProvider = new TorboxProvider(
            () => apiConfig,
            new HttpClient(new ProviderHandler { IndexTimeout = true })
        );
        var timed = await timeoutProvider.Discover(item, true, [item], null, CancellationToken.None);
        check(
            timed.Releases.Count == 1
                && timed.Sources.Single(s => s.Source == "AIOStreams").State == "Failed"
                && timed.Sources.Single(s => s.Source == "AIOStreams").Message.Contains("timed out"),
            "A timed-out AIO source stays visible without discarding working TorBox account choices"
        );
        var metadataHandler = new ProviderHandler { IncludeAccount = false, IndexError = false };
        var metadataProvider = new TorboxProvider(() => apiConfig, new HttpClient(metadataHandler));
        check(
            (await metadataProvider.Search(item, CancellationToken.None)).Count == 1,
            "Debrid-only AIO results remain selectable from parsed metadata even with no direct infoHash"
        );
        var errorProvider = new TorboxProvider(
            () => apiConfig,
            new HttpClient(new ProviderHandler { IncludeAccount = false })
        );
        string actualError = "";
        try
        {
            await errorProvider.Search(item, CancellationToken.None);
        }
        catch (IOException e)
        {
            actualError = e.Message;
        }
        check(
            actualError.Contains("TorBox Search has been removed")
                && !actualError.Contains("No torrent hashes")
                && !actualError.Contains(apiConfig.Key)
                && !actualError.Contains("https://"),
            "Noir reports the actual AIO error while redacting links and credentials"
        );
        using (var account = JsonDocument.Parse(ProviderHandler.Torrent("Contest", 2026)))
            check(
                !TorboxProvider.AccountMatch(item, account.RootElement, true),
                "TorBox account matching respects title word boundaries"
            );
        using (var account = JsonDocument.Parse(ProviderHandler.Torrent("Test", 2025)))
            check(
                !TorboxProvider.AccountMatch(item, account.RootElement, true),
                "TorBox account matching distinguishes dated remakes"
            );
        using (var account = JsonDocument.Parse(ProviderHandler.Torrent("Test", 2026)))
            check(
                !TorboxProvider.AccountMatch(
                    new VideoItem
                    {
                        Title = "Test",
                        Season = 3,
                        Episode = 1,
                    },
                    account.RootElement,
                    true
                ),
                "Season choices never offer another season's episode files"
            );
        using (var torboxOnly = new PcDownloads(store, accountProvider, start: false))
        {
            torboxOnly.Configure("", apiConfig.Key, media, "");
            check(
                torboxOnly.Configured && (await torboxOnly.Search(item.Id, true)).Count == 1,
                "The PC season command works with TorBox alone and dispatches the season provider"
            );
        }
        using var manager = new PcDownloads(store, new FakeProvider(), start: false);
        manager.Configure(
            "https://example.invalid/private/manifest.json",
            "fixture-not-real",
            media,
            "",
            subtitleLanguages: []
        );
        var encrypted = File.ReadAllBytes(Path.Combine(store.DataDirectory, "downloads-settings.dpapi"));
        check(
            !System.Text.Encoding.UTF8.GetString(encrypted).Contains("fixture-not-real"),
            "TorBox credentials are encrypted separately from library state"
        );
        store.State.EpisodeSchedules[item.GroupKey] =
        [
            new()
            {
                Season = 2,
                Episode = 2,
                Title = "Missing episode",
            },
        ];
        store.Save();
        var virtualEpisode = store.EpisodesFor(item.GroupKey).Single(i => i.Episode == 2);
        var virtualReleases = await manager.Search(virtualEpisode.Id, false);
        var virtualFiles = await manager.Files(virtualReleases[0].Id);
        check(
            virtualFiles.Count(f => f.Selectable) == 1 && virtualFiles.Single(f => f.Selectable).Episode == 2,
            "Known episodes that were never on disk can find a release from their season page"
        );
        var choices = await manager.Search(item.Id, true);
        var files = await manager.Files(choices[0].Id);
        check(
            files.Count(f => f.Selectable) == 2 && files.Any(f => f.Season == 3 && !f.Selectable),
            "Season downloads offer only verified episodes from the chosen season and exclude samples"
        );
        var planned = await manager.Plan(item.Id, choices.Select(c => c.Id).ToList());
        check(
            planned.Entries.Count == 2 && planned.SelectedBytes == 16384 && planned.MissingEpisodes.Count == 0,
            "Season plans verify episode coverage and selected bytes before acquisition"
        );
        var request = new DownloadRequest
        {
            RequestId = Guid.NewGuid().ToString(),
            ReleaseId = choices[0].Id,
            FileIds = files.Where(f => f.Selectable).Select(f => f.Id).ToList(),
        };
        var first = manager.Enqueue(request);
        check(
            manager.Enqueue(request).SequenceEqual(first) && manager.Jobs().Count == 2,
            "Retried phone commands cannot duplicate a season download"
        );
        manager.Control(first[0], "pause");
        check(manager.Jobs()[0].Status == "Paused", "PC download pauses persist");
        using (var reloaded = new PcDownloads(store, new FakeProvider(), start: false))
            check(
                reloaded.Jobs().Count == 2 && reloaded.Config.Key == "fixture-not-real",
                "PC queue and encrypted setup survive restart"
            );
        var visible = JsonSerializer.Serialize(manager.PublicJobs());
        check(
            !visible.Contains(media, StringComparison.OrdinalIgnoreCase)
                && !visible.Contains("fixture-not-real")
                && !visible.Contains("example.invalid"),
            "Phone queue contains no Windows paths, manifest URLs or TorBox credentials"
        );
        var bytes = Enumerable.Range(0, 8192).Select(n => (byte)(n % 251)).ToArray();
        var handler = new TransferHandler(bytes);
        using var http = new HttpClient(handler);
        using var downloader = new PcDownloads(store, new FakeProvider(), http, start: false);
        var job = manager.Jobs()[0];
        var part = Path.Combine(store.DataDirectory, "download-parts", job.Id + ".part");
        File.WriteAllBytes(part, bytes[..777]);
        job.Size = bytes.Length;
        job.ETag = "\"fixture\"";
        await downloader.Transfer(job, "https://cdn.example.invalid/file", CancellationToken.None);
        check(
            handler.Start == 777 && File.ReadAllBytes(job.Destination).SequenceEqual(bytes),
            "PC downloads resume an exact partial file using ETag and validated ranges"
        );
        check(
            !File.Exists(part) && store.Archive.Any(i => i.Id == item.Id && i.Available && i.Path == job.Destination),
            "Completed downloads atomically enter the local catalog without losing viewing identity"
        );
        refused = false;
        try
        {
            await downloader.Transfer(job, "https://cdn.example.invalid/file", CancellationToken.None);
        }
        catch (IOException)
        {
            refused = true;
        }
        check(
            refused && File.ReadAllBytes(job.Destination).SequenceEqual(bytes),
            "Existing completed episode files are never overwritten"
        );
        File.WriteAllText(
            Path.ChangeExtension(job.Destination, ".en.srt"),
            "1\n00:00:01,000 --> 00:00:03,000\nHello\n"
        );
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(job.Destination)!, "Unrelated.srt"), "other");
        var subtitles = MobileSubtitles.Find(store.Archive.First(i => i.Id == item.Id));
        check(
            subtitles.Count == 1
                && subtitles[0].Info.Name == "en"
                && !JsonSerializer
                    .Serialize(subtitles.Select(s => s.Info))
                    .Contains(media, StringComparison.OrdinalIgnoreCase),
            "Phone subtitle projection contains matching sidecars and opaque IDs without private paths"
        );
        var badJob = manager.Jobs()[1];
        badJob.Size = 8192;
        var badPart = Path.Combine(store.DataDirectory, "download-parts", badJob.Id + ".part");
        File.WriteAllBytes(badPart, bytes[..100]);
        badJob.ETag = "\"fixture\"";
        using var bad = new PcDownloads(
            store,
            new FakeProvider(),
            new HttpClient(new TransferHandler(bytes) { WrongRange = true }),
            start: false
        );
        refused = false;
        try
        {
            await bad.Transfer(badJob, "https://cdn.example.invalid/file", CancellationToken.None);
        }
        catch (IOException)
        {
            refused = true;
        }
        check(
            refused && !File.Exists(badJob.Destination) && new FileInfo(badPart).Length == 100,
            "Mismatched CDN ranges cannot corrupt or publish a partial episode"
        );
        var workerMedia = Path.Combine(dir, "worker-media");
        Directory.CreateDirectory(workerMedia);
        var workerStore = new LibraryStore(Path.Combine(dir, "worker-profile"));
        workerStore.State.Roots = [new() { Path = workerMedia }];
        workerStore.State.Catalog.Clear();
        workerStore.State.Catalog[item.Id] = new()
        {
            Item = new()
            {
                Id = item.Id,
                Title = "Worker",
                Season = 2,
                Episode = 1,
                CollectionKey = "worker",
                ImdbId = "tt123",
                Available = false,
            },
        };
        workerStore.Save();
        var workerProvider = new ReadyProvider();
        using var worker = new PcDownloads(workerStore, workerProvider, new HttpClient(new TransferHandler(bytes)));
        worker.Configure(
            "https://example.invalid/private/manifest.json",
            "fixture-not-real",
            workerMedia,
            "",
            subtitleLanguages: []
        );
        var release = await worker.Search(item.Id, true);
        var workerFiles = await worker.Files(release[0].Id);
        worker.Enqueue(
            new()
            {
                RequestId = Guid.NewGuid().ToString(),
                ReleaseId = release[0].Id,
                FileIds = workerFiles.Where(f => f.Selectable).Select(f => f.Id).ToList(),
            }
        );
        for (int n = 0; n < 200 && worker.Jobs().Any(j => j.Status != "Completed" && j.Status != "Failed"); n++)
            await Task.Delay(50);
        check(
            worker.Jobs().All(j => j.Status == "Completed")
                && workerProvider.LinkedIds.SequenceEqual(new long[] { 101, 102 })
                && workerStore.Archive.Count(i => i.Available) == 2,
            "Queue worker rematches owned TorBox file IDs and completes a season into the library"
        );
        // Keys and connections are for the PC, not for one profile; preferences stay per profile.
        {
            var sharedRoot = Path.Combine(dir, "shared-keys-root");
            var secondFolder = Path.Combine(sharedRoot, "profiles", "abc123");
            Directory.CreateDirectory(secondFolder);
            var firstStore = new LibraryStore(sharedRoot);
            var secondStore = new LibraryStore(secondFolder);
            firstStore.State.Roots = [new() { Path = media, Movies = false }];
            secondStore.State.Roots = [new() { Path = media, Movies = false }];
            using (var pcFirst = new PcDownloads(firstStore, new FakeProvider(), start: false))
                pcFirst.Configure(
                    "https://example.invalid/shared/manifest.json",
                    "shared-key-not-real",
                    media,
                    "",
                    resolution: "720p",
                    subtitleLanguages: []
                );
            using (var pcSecond = new PcDownloads(secondStore, new FakeProvider(), start: false))
            {
                var sharedConfig = pcSecond.Config;
                check(
                    sharedConfig.Key == "shared-key-not-real"
                        && sharedConfig.Manifest.Contains("/shared/")
                        && sharedConfig.PreferredResolution == "1080p"
                        && sharedConfig.ShowsRoot.Length == 0,
                    "A second profile uses the PC's keys without entering them and keeps its own preferences"
                );
                pcSecond.Configure(sharedConfig.Manifest, "changed-in-second", media, "", subtitleLanguages: []);
            }
            using (var pcAgain = new PcDownloads(firstStore, new FakeProvider(), start: false))
                check(
                    pcAgain.Config.Key == "changed-in-second" && pcAgain.Config.PreferredResolution == "720p",
                    "A key changed in one profile is the key in every profile"
                );
            check(
                !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(SharedKeys.PathIn(secondFolder))).Contains("changed-in-second"),
                "The shared keys file is encrypted"
            );
            // Upgrade: before keys were shared they may have been entered only inside another profile.
            File.Delete(SharedKeys.PathIn(sharedRoot));
            File.Delete(Path.Combine(sharedRoot, "downloads-settings.dpapi"));
            using (var pcUpgraded = new PcDownloads(firstStore, new FakeProvider(), start: false))
                check(
                    pcUpgraded.Config.Key == "changed-in-second",
                    "Keys entered in another profile before the change are picked up by the others"
                );
            // A settings file from an older version has only some of the fields.
            var oldRoot = Path.Combine(dir, "shared-keys-old");
            Directory.CreateDirectory(oldRoot);
            File.WriteAllBytes(
                Path.Combine(oldRoot, "downloads-settings.dpapi"),
                System.Security.Cryptography.ProtectedData.Protect(
                    System.Text.Encoding.UTF8.GetBytes(
                        "{\"Manifest\":\"https://example.invalid/old/manifest.json\",\"Key\":\"old-key\"}"
                    ),
                    null,
                    System.Security.Cryptography.DataProtectionScope.CurrentUser
                )
            );
            using (var pcOld = new PcDownloads(new LibraryStore(oldRoot), new FakeProvider(), start: false))
            {
                var old = pcOld.Config;
                check(
                    old.Key == "old-key" && old.SubtitleSource.Length == 0 && old.SubtitleSiteKeys.Count == 0 && old.Servers.Count == 0,
                    "A settings file from an older version loads with its keys and no missing values"
                );
            }
            using (var pcOldAgain = new PcDownloads(new LibraryStore(oldRoot), new FakeProvider(), start: false))
                check(pcOldAgain.Config.Key == "old-key", "…and loads the same the second time, from the shared file");
        }
        await SmartDownloadChecks.Run(dir, check);
        await SourceDownloadChecks.Run(dir, check);
        var savedJobs = worker.Jobs();
        var interrupted = savedJobs[0];
        interrupted.Status = "Paused";
        interrupted.SubtitleLanguages = [];
        var recoveryDir = Path.Combine(dir, "subtitle-stage-recovery");
        Directory.CreateDirectory(recoveryDir);
        File.Copy(
            Path.Combine(workerStore.DataDirectory, "downloads-settings.dpapi"),
            Path.Combine(recoveryDir, "downloads-settings.dpapi"),
            true
        );
        File.WriteAllText(Path.Combine(recoveryDir, "pc-downloads.json"), JsonSerializer.Serialize(savedJobs));
        File.Copy(
            Path.Combine(workerStore.DataDirectory, "library.json"),
            Path.Combine(recoveryDir, "library.json"),
            true
        );
        var recoveryStore = new LibraryStore(recoveryDir);
        using var recovery = new PcDownloads(recoveryStore, new FakeProvider());
        recovery.Control(interrupted.Id, "resume");
        for (int n = 0; n < 100 && recovery.Jobs().First().Status != "Completed"; n++)
            await Task.Delay(50);
        check(
            recovery.Jobs().First().Status == "Completed" && File.Exists(interrupted.Destination),
            "Resuming after video delivery finishes the subtitle stage without downloading or overwriting the saved video"
        );
        using var workerReload = new PcDownloads(workerStore, workerProvider, start: false);
        check(workerReload.Jobs().All(j => j.Status == "Completed"), "Completed queue receipts survive restart");
        await Resilience(dir, check);
    }

    // F3 (interrupted jobs continue, user pauses stay) and F4 (network drop, Last-Modified validator).
    static async Task Resilience(string dir, Action<bool, string> check)
    {
        var root = Path.Combine(dir, "resilience");
        var media = Path.Combine(root, "shows");
        Directory.CreateDirectory(media);
        var store = new LibraryStore(Path.Combine(root, "profile"));
        store.State.Roots = [new() { Path = media }];
        store.State.Catalog.Clear();
        store.State.Language = "en";
        VideoItem Episode(int n) =>
            new()
            {
                Id = "resilience-" + n,
                CollectionKey = "show:resilience",
                Title = "Resilient",
                Year = 2026,
                Season = 1,
                Episode = n,
                ImdbId = "tt456",
                Available = false,
            };
        PcDownloadJob Job(int n, string status, bool interrupted = false)
        {
            var item = Episode(n);
            store.State.Catalog[item.Id] = new() { Item = item };
            return new()
            {
                Name = item.Label,
                Target = item,
                Root = media,
                Destination = DownloadNaming.Destination(media, item, "Resilient.S01E0" + n + ".mkv"),
                Status = status,
                Interrupted = interrupted,
                Message = interrupted ? "Interrupted · resume to continue" : "",
                Size = 8192,
            };
        }
        var crashed = Job(1, "Downloading");
        var closed = Job(2, "Paused", true);
        var paused = Job(3, "Paused");
        store.Save();
        File.WriteAllText(
            Path.Combine(store.DataDirectory, "pc-downloads.json"),
            JsonSerializer.Serialize(new[] { crashed, closed, paused })
        );
        using (var reopened = new PcDownloads(store, new FakeProvider(), start: false))
        {
            var jobs = reopened.Jobs();
            check(
                jobs.Single(j => j.Id == crashed.Id).Status == "Queued"
                    && jobs.Single(j => j.Id == closed.Id).Status == "Queued"
                    && jobs.Single(j => j.Id == closed.Id).Message == "",
                "Downloads cut off by closing Noir come back Queued and continue by themselves"
            );
            check(
                jobs.Single(j => j.Id == paused.Id).Status == "Paused"
                    && !jobs.Single(j => j.Id == paused.Id).Interrupted,
                "A download the user paused stays paused after a restart"
            );
            var old = JsonSerializer.Deserialize<PcDownloadJob>("{\"Status\":\"Queued\",\"Hash\":\"abc\"}")!;
            check(
                !old.Interrupted && old.Trackers.Count == 0 && old.LastModified.Length == 0,
                "Old job files without trackers, validator or interrupted marker still load"
            );
        }

        var bytes = Enumerable.Range(0, 8192).Select(n => (byte)(n % 251)).ToArray();
        var drop = Job(4, "Downloading");
        var handler = new DropHandler(bytes) { Failures = 4 };
        using var http = new HttpClient(handler);
        using var downloader = new PcDownloads(store, new FakeProvider(), http, start: false);
        var waits = new List<TimeSpan>();
        downloader.Pause = (t, _) =>
        {
            waits.Add(t);
            return Task.CompletedTask;
        };
        var part = Path.Combine(store.DataDirectory, "download-parts", drop.Id + ".part");
        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        File.WriteAllBytes(part, bytes[..1000]);
        drop.LastModified = DropHandler.Stamp;
        await downloader.Transfer(drop, "https://cdn.example.invalid/file", CancellationToken.None);
        check(
            File.ReadAllBytes(drop.Destination).SequenceEqual(bytes)
                && waits.Select(w => (int)w.TotalSeconds).SequenceEqual(new[] { 5, 15, 30, 60 }),
            "A network drop is retried with growing waits (5, 15, 30, 60 s) and the download completes"
        );
        check(
            handler.IfRange == DropHandler.Stamp && handler.Start == 1000,
            "A server without ETag resumes the partial file using Last-Modified as the If-Range validator"
        );

        var dead = Job(5, "Downloading");
        var deadHandler = new DropHandler(bytes) { Failures = 100 };
        using var deadHttp = new HttpClient(deadHandler);
        using var deadDownloads = new PcDownloads(store, new FakeProvider(), deadHttp, start: false);
        var deadWaits = new List<TimeSpan>();
        deadDownloads.Pause = (t, _) =>
        {
            deadWaits.Add(t);
            return Task.CompletedTask;
        };
        var gaveUp = false;
        try
        {
            await deadDownloads.Transfer(dead, "https://cdn.example.invalid/file", CancellationToken.None);
        }
        catch (HttpRequestException)
        {
            gaveUp = true;
        }
        check(
            gaveUp && deadWaits.Count == 6 && deadWaits.Max() == TimeSpan.FromSeconds(120),
            "A download that never reconnects gives up after six waits, none longer than 120 s"
        );

        var bare = Job(6, "Downloading");
        var barePart = Path.Combine(store.DataDirectory, "download-parts", bare.Id + ".part");
        File.WriteAllBytes(barePart, bytes[..500]);
        var bareHandler = new DropHandler(bytes) { Validators = false };
        using var bareHttp = new HttpClient(bareHandler);
        using var bareDownloads = new PcDownloads(store, new FakeProvider(), bareHttp, start: false);
        await bareDownloads.Transfer(bare, "https://cdn.example.invalid/file", CancellationToken.None);
        check(
            bareHandler.Start == 0 && File.ReadAllBytes(bare.Destination).SequenceEqual(bytes),
            "With no ETag and no Last-Modified a resume still restarts from zero"
        );
    }

    sealed class DropHandler(byte[] bytes) : HttpMessageHandler
    {
        public const string Stamp = "Wed, 21 Oct 2026 07:28:00 GMT";
        public int Failures;
        public bool Validators = true;
        public long Start;
        public string IfRange = "";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Failures-- > 0)
                throw new HttpRequestException("network down");
            Start = request.Headers.Range?.Ranges.First().From ?? 0;
            IfRange = request.Headers.TryGetValues("If-Range", out var v) ? v.First() : "";
            var response = new HttpResponseMessage(Start > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes[(int)Start..]),
            };
            if (Validators)
                response.Content.Headers.LastModified = DateTimeOffset.Parse(Stamp);
            if (Start > 0)
                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(
                    Start,
                    bytes.Length - 1,
                    bytes.Length
                );
            return Task.FromResult(response);
        }
    }

    sealed class FakeProvider : IDownloadProvider
    {
        public Task<List<IndexedRelease>> Search(VideoItem i, CancellationToken ct) =>
            Task.FromResult(
                new List<IndexedRelease>
                {
                    new(new() { Id = Guid.NewGuid().ToString("N"), Name = "Season pack 1080p" }, new string('a', 40)),
                }
            );

        public Task<List<TorboxFile>> Files(string hash, CancellationToken ct) =>
            Task.FromResult(
                new List<TorboxFile>
                {
                    new(1, "Test.S02E01.mkv", 8192),
                    new(2, "Test.S02E02.mkv", 8192),
                    new(3, "Test.S03E01.mkv", 8192),
                    new(4, "sample.mkv", 400),
                }
            );

        public Task<TorboxTorrent> Prepare(string h, long id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<string> Link(long id, long file, CancellationToken ct) => throw new NotSupportedException();
    }

    sealed class ProviderHandler : HttpMessageHandler
    {
        public bool IncludeAccount = true,
            IndexError = true,
            IndexTimeout = false,
            MetadataRequested = false;
        public int IndexRequests,
            Creates;

        public static string Torrent(string title, int year) =>
            JsonSerializer.Serialize(
                new
                {
                    id = 77,
                    hash = new string('a', 40),
                    name = $"{title}.{year}.S02.1080p",
                    download_present = true,
                    files = new[]
                    {
                        new
                        {
                            id = 101,
                            name = "Test.S02E01.mkv",
                            size = 8192,
                        },
                        new
                        {
                            id = 102,
                            name = "Test.S02E02.mkv",
                            size = 8192,
                        },
                    },
                }
            );

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string body;
            if (request.RequestUri!.Host == "index.fixture.invalid")
            {
                if (IndexTimeout)
                    throw new TaskCanceledException("Fixture timeout");
                IndexRequests++;
                MetadataRequested = request.Headers.UserAgent.ToString().StartsWith("AIO");
                body = IndexError
                    ? JsonSerializer.Serialize(
                        new
                        {
                            streams = new[]
                            {
                                new
                                {
                                    name = "Error",
                                    description = "TorBox Search has been removed private-fixture-key https://index.fixture.invalid/private",
                                    streamData = new
                                    {
                                        type = "error",
                                        error = new
                                        {
                                            description = "TorBox Search has been removed private-fixture-key https://index.fixture.invalid/private",
                                        },
                                    },
                                },
                            },
                        }
                    )
                    : JsonSerializer.Serialize(
                        new
                        {
                            streams = new[]
                            {
                                new
                                {
                                    name = "1080p",
                                    description = "Episode release",
                                    url = "https://provider.invalid/wrapped",
                                    streamData = new { torrent = new { infoHash = new string('b', 40) } },
                                },
                            },
                        }
                    );
            }
            else
            {
                if (request.RequestUri.AbsolutePath.EndsWith("createtorrent"))
                    Creates++;
                body =
                    "{\"success\":true,\"data\":"
                    + (
                        request.RequestUri.AbsolutePath.EndsWith("mylist")
                            ? (IncludeAccount ? "[" + Torrent("Test", 2026) + "]" : "[]")
                            : "[]"
                    )
                    + "}";
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    sealed class TransferHandler(byte[] bytes) : HttpMessageHandler
    {
        public long Start;
        public bool WrongRange;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Start = request.Headers.Range?.Ranges.First().From ?? 0;
            var response = new HttpResponseMessage(Start > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes[(int)Start..]),
            };
            response.Headers.ETag = new EntityTagHeaderValue("\"fixture\"");
            if (Start > 0)
                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(
                    WrongRange ? Start + 1 : Start,
                    bytes.Length - 1,
                    bytes.Length
                );
            return Task.FromResult(response);
        }
    }

    sealed class ReadyProvider : IDownloadProvider
    {
        readonly FakeProvider index = new();
        public List<long> LinkedIds = [];

        public Task<List<IndexedRelease>> Search(VideoItem i, CancellationToken ct) => index.Search(i, ct);

        public Task<List<TorboxFile>> Files(string hash, CancellationToken ct) => index.Files(hash, ct);

        public Task<TorboxTorrent> Prepare(string h, long id, CancellationToken ct) =>
            Task.FromResult(
                new TorboxTorrent(
                    55,
                    h,
                    true,
                    [new(101, "pack/Test.S02E01.mkv", 8192), new(102, "pack/Test.S02E02.mkv", 8192)]
                )
            );

        public Task<string> Link(long id, long file, CancellationToken ct)
        {
            LinkedIds.Add(file);
            return Task.FromResult("https://cdn.example.invalid/file");
        }
    }
}
