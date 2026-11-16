#if NOIR_VALIDATE
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Noir;

public partial class MainWindow
{
    sealed class HomeCatalogFixtureHandler(Dictionary<string, byte[]> art) : HttpMessageHandler
    {
        public int Calls;
        public string Last = "";
        public static readonly string[] Names =
        [
            "Blue Horizon",
            "After the Rain",
            "Northern Lights",
            "The Last Signal",
            "Beyond the Pines",
            "Midnight Crossing",
            "A Quiet Place to Begin",
            "Golden Hour",
            "The Long Way Home",
            "Paper Moons",
            "Winter Sun",
            "The Other Shore",
            "A World Apart",
            "Echoes of Tomorrow",
            "Under the Stars",
            "The Hidden Garden",
            "Still Water",
            "Parallel Lives",
            "The First Light",
            "Distant Voices",
            "The Glass City",
            "A Different Season",
            "Wild Roads",
            "The Night Train",
        ];

        public static object Meta(int i, string type) =>
            new
            {
                id = "tt" + (810000 + i),
                name = Names[i],
                releaseInfo = (2025 - i % 12).ToString(),
                description = "A new perspective, an unexpected journey, and a story that stays with you.",
                genres = new[] { "Thriller", "Drama" },
                imdbRating = (9.5 - i * .06).ToString("0.0", CultureInfo.InvariantCulture),
                poster = "https://home-fixture.noir/art/" + i + ".png",
                background = "https://home-fixture.noir/art/wide-" + i + ".png",
            };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            var path = request.RequestUri!.AbsolutePath;
            Last = request.RequestUri.ToString();
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            if (path.StartsWith("/art/") || request.RequestUri.Host == "images.metahub.space")
            {
                response.Content = new ByteArrayContent(art.GetValueOrDefault(path) ?? art.Values.First());
                response.Content.Headers.ContentType = new("image/png");
            }
            else
            {
                var type = path.Contains("/series/") ? "series" : "movie";
                response.Content = new StringContent(
                    path.Contains("/meta/")
                        ? JsonSerializer.Serialize(new { meta = Meta(0, type) })
                        : JsonSerializer.Serialize(
                            new { metas = Enumerable.Range(0, Names.Length).Select(i => Meta(i, type)) }
                        )
                );
            }
            return Task.FromResult(response);
        }
    }

    byte[] HomeFixtureArt(string title, int index, bool wide)
    {
        var width = wide ? 960 : 400;
        var height = wide ? 540 : 600;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var colors = new[] { "#314F69", "#635045", "#335955", "#504465", "#574F32", "#3E5060" };
            dc.DrawRectangle(
                new LinearGradientBrush(Brush(colors[index % colors.Length]).Color, Brush("#101319").Color, 70),
                null,
                new Rect(0, 0, width, height)
            );
            dc.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(45, 228, 192, 132)),
                null,
                new Point(width * .74, height * .28),
                width * .46,
                width * .46
            );
            dc.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(35, 244, 241, 235)),
                null,
                new Point(width * .22, height * .62),
                width * .40,
                width * .40
            );
            dc.DrawRectangle(Brush("#151B24"), null, new Rect(0, height * .75, width, height * .25));
            var text = new FormattedText(
                title,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),
                wide ? 48 : 34,
                Brush("#F4F1EB"),
                1
            )
            {
                MaxTextWidth = width - 64,
                MaxTextHeight = height * .35,
            };
            dc.DrawText(text, new Point(32, height * .65));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var bytes = new MemoryStream();
        encoder.Save(bytes);
        return bytes.ToArray();
    }

    async Task ValidateHomeLayout()
    {
        var results = new List<string>();
        void Check(bool condition, string label)
        {
            if (!condition)
                throw new Exception(label);
            results.Add("PASS: " + label);
        }
        async Task Settle(int ms = 600)
        {
            UpdateLayout();
            await Task.Delay(ms);
            UpdateLayout();
        }
        void Capture(FrameworkElement element, string name)
        {
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap(
                Math.Max(1, (int)element.ActualWidth),
                Math.Max(1, (int)element.ActualHeight),
                96,
                96,
                PixelFormats.Pbgra32
            );
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(store.DataDirectory, "browsing-" + name + ".png"));
            encoder.Save(file);
        }
        try
        {
            WindowState = WindowState.Normal;
            Width = 1320;
            Height = 900;
            SetLanguage("en");
            store.State.OnlineMetadata = false;
            store.State.AppMode = "Library";
            var defaults = new HomeLayout().Resolve([]).Select(r => r.Id).ToList();
            Check(
                defaults
                    .Take(6)
                    .SequenceEqual(new[] { "continue", "queue", "list", "ready", "recently-added", "upcoming" })
                    && defaults
                        .Skip(6)
                        .Take(7)
                        .SequenceEqual(new[] { "top10", "because" }.Concat(HomeLayout.DiscoveryRows)),
                "Home default order starts with your own rows (queue, My List, Keep ready, Recently added, Coming up), then Top 10 and discovery"
            );
            File.WriteAllText(
                Path.Combine(store.DataDirectory, "home-layout.json"),
                "{\"Rows\":[{\"Id\":\"ready\",\"Visible\":false},{\"Id\":\"services\"},{\"Id\":\"because\",\"Visible\":false},{\"Id\":\"list\"},{\"Id\":\"continue\",\"Visible\":false}]}"
            );
            var migrated = HomeLayout.Load(store.DataDirectory);
            var old = migrated.Resolve([]);
            var oldIds = old.Select(r => r.Id).ToList();
            Check(
                migrated.Version == HomeLayout.CurrentVersion
                    && oldIds.IndexOf("ready") == oldIds.IndexOf("list") + 1
                    && oldIds.Skip(oldIds.IndexOf("because") + 1).Take(5).SequenceEqual(HomeLayout.DiscoveryRows)
                    && !old.Single(r => r.Id == "because").Visible
                    && !old.Single(r => r.Id == "ready").Visible
                    && old[0].Id == "continue"
                    && old[0].Visible,
                "Old Home layout migrates once, keeps hidden rows and locks Continue first"
            );
            new HomeLayout().Save(store.DataDirectory);
            var artwork = new Dictionary<string, byte[]>();
            for (int i = 0; i < HomeCatalogFixtureHandler.Names.Length; i++)
            {
                artwork["/art/" + i + ".png"] = HomeFixtureArt(HomeCatalogFixtureHandler.Names[i], i, false);
                artwork["/art/wide-" + i + ".png"] = HomeFixtureArt(HomeCatalogFixtureHandler.Names[i], i, true);
            }
            var handler = new HomeCatalogFixtureHandler(artwork);
            discoveryFactory = () => new DiscoveryClient(store.DataDirectory, handler);
            var localPoster = Path.Combine(store.DataDirectory, "home-fixture-poster.png");
            var localBackdrop = Path.Combine(store.DataDirectory, "home-fixture-backdrop.png");
            File.WriteAllBytes(localPoster, HomeFixtureArt("The Night Archive", 1, false));
            File.WriteAllBytes(localBackdrop, HomeFixtureArt("The Night Archive", 1, true));
            var previous = store.AddDiscovered(
                new()
                {
                    Id = "tt820002",
                    Name = "Quiet Orbit",
                    Type = "movie",
                    Genres = ["Thriller", "Drama"],
                    Poster = localPoster,
                    Background = localBackdrop,
                    Summary = "A quiet journey to the edge of the known world.",
                },
                true
            )[0];
            store.Record(previous, 5400, 5400, true);
            var show = store.AddDiscovered(
                new()
                {
                    Id = "tt820001",
                    Name = "The Night Archive",
                    Type = "series",
                    Genres = ["Thriller", "Drama"],
                    Poster = localPoster,
                    Background = localBackdrop,
                    Summary = "A hidden archive brings two strangers together in a city full of untold stories.",
                    Episodes =
                    [
                        new()
                        {
                            Season = 2,
                            Episode = 3,
                            Title = "The letter",
                            AirsAt = DateTimeOffset.UtcNow.AddDays(-10),
                        },
                        new()
                        {
                            Season = 2,
                            Episode = 4,
                            Title = "The crossing",
                            AirsAt = DateTimeOffset.UtcNow.AddDays(-3),
                        },
                    ],
                },
                true
            );
            store.Record(show[0], 2700, 2700, true);
            store.Record(show[1], 840, 2700);
            store.State.LibraryAdds.Add(show[0].GroupKey);
            var unwatched = store.AddDiscovered(
                new()
                {
                    Id = "tt820003",
                    Name = "The Open Road",
                    Type = "movie",
                    Genres = ["Thriller"],
                    Poster = localPoster,
                    Background = localBackdrop,
                },
                true
            )[0];
            store.State.LibraryAdds.Add(unwatched.GroupKey);
            store.State.Favorites = [show[0].GroupKey];
            store.State.Likes.Add(show[0].GroupKey);
            store.State.ShowRatings[show[0].GroupKey] = 5;
            titleExtras = new()
            {
                ["tt820001"] = new()
                {
                    CheckedAt = DateTimeOffset.UtcNow,
                    Rating = "8.6",
                    Runtime = "45 min",
                },
                ["tt820002"] = new()
                {
                    CheckedAt = DateTimeOffset.UtcNow,
                    Rating = "8.2",
                    Runtime = "90 min",
                },
                ["tt820003"] = new()
                {
                    CheckedAt = DateTimeOffset.UtcNow,
                    Rating = "8.1",
                    Runtime = "95 min",
                },
            };
            // Use DiscoveryClient's real hashed catalog cache, including the rating endpoint, with no external network.
            using (var client = DiscoverClient())
                foreach (var type in new[] { "movie", "series" })
                foreach (var genre in new[] { "Thriller", "Drama" })
                {
                    await client.Genre(type, genre, default);
                    var path = HomeDiscovery.CachePath(
                        store.DataDirectory,
                        HomeDiscovery.CatalogPath(type, genre, true)
                    );
                    File.WriteAllText(
                        path,
                        JsonSerializer.Serialize(
                            new { metas = Enumerable.Range(0, 24).Select(i => HomeCatalogFixtureHandler.Meta(i, type)) }
                        )
                    );
                }
            store.State.OnlineMetadata = true;
            homeCatalogs.Clear();
            homeCatalogPending.Clear();
            topTen = Enumerable
                .Range(0, 10)
                .Select(i => new DiscoverTitle
                {
                    Id = "tt" + (810000 + i),
                    Name = HomeCatalogFixtureHandler.Names[i],
                    Type = i % 2 == 0 ? "movie" : "series",
                    Poster = localPoster,
                    Background = localBackdrop,
                    Rating = "8.6",
                })
                .ToList();
            topTenAt = DateTimeOffset.UtcNow;
            Navigate("Home");
            await Settle(1800);
            Render();
            await Settle(1000);
            var library = store.LibraryGroups().Select(store.EpisodesFor).ToList();
            var because = HomeBecauseCards(store.EpisodesFor(show[0].GroupKey), library, new());
            Check(
                because.Count >= 12 && because.Count <= 20,
                "Because you watched fills to 12–20 cards from the Cinemeta fixture cache"
            );
            Check(
                homeRowNames["because"] != homeRowNames["because-2"]
                    && HomeBecauseCards(store.EpisodesFor(previous.GroupKey), library, new()).Count >= 12,
                "The second Because row uses a different recently watched title and fills from the catalog"
            );
            Check(
                !Descendants(Rail("Empty fixture", "", [], () => { })).OfType<TextBlock>().Any(),
                "Empty rails render no heading or See all tile"
            );
            Check(
                Descendants(ContentPanel).OfType<FrameworkElement>().Any(e => Equals(e.Tag, "HomeWideContinue")),
                "Wide Continue watching card renders by default"
            );
            Check(
                Descendants(Art("", "No Art Title", 100, false, false)).OfType<TextBlock>().Count() == 0
                    && Descendants(Art("", "No Art Title", 100)).OfType<TextBlock>().Count() == 1
                    && !Descendants(ContentPanel)
                        .OfType<FrameworkElement>()
                        .Where(e => Equals(e.Tag, "HomeWideContinue"))
                        .SelectMany(e => Descendants(e).OfType<TextBlock>())
                        .Any(t => t.FontSize == 21 && t.FontWeight == FontWeights.SemiBold),
                "U99 a Continue watching tile without artwork shows its name once (the placeholder text is left out)"
            );
            Check(
                !Descendants(ContentPanel).OfType<Button>().Any(b => Equals(b.Tag, "HomeSeeAllTile")),
                "Home rails offer See all once, as the header link (U31)"
            );
            foreach (var id in new[] { "picked", "fav-like", "genre-popular", "genre-top" })
                Check(
                    Descendants(ContentPanel).OfType<TextBlock>().Any(t => t.Text == homeRowNames[id]),
                    "Discovery row renders: " + id
                );
            // Premium round, Home (U119–U126).
            var strip = Descendants(ContentPanel).OfType<DockPanel>().FirstOrDefault(d => Equals(d.Tag, "HomeStatusStrip"));
            var editButtons = Descendants(ContentPanel)
                .OfType<Button>()
                .Where(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Edit Home")
                .ToList();
            // A library with videos on this PC always has the storage tile, so the strip must be there.
            var expectStrip = downloads != null && store.Archive.Any(i => i.Available) && store.State.Roots.Count > 0;
            Check(
                !expectStrip
                    || strip != null
                        && ContentPanel.Children.IndexOf(strip) == ContentPanel.Children.IndexOf(homeHero) + 1
                        && Descendants(strip)
                            .OfType<Button>()
                            .Any(b => (b.Tag as string)?.StartsWith("HomeStatus:") == true),
                "U119 the status strip sits directly under the Home hero with at least one tile"
            );
            Check(
                editButtons.Count == 1 && (strip == null || Descendants(strip).Contains(editButtons[0])),
                "U120 Edit Home is offered once: at the end of the status strip, or at the page's end when there is no strip"
            );
            Check(
                IconSet.Draw("chevron-left") is System.Windows.Shapes.Path left
                    && IconSet.Draw("more") is System.Windows.Shapes.Path dots
                    && !ReferenceEquals(left.Data, dots.Data),
                "U126 the row's Previous arrow is a chevron, not the three-dots fallback"
            );
            var quick = Descendants(PosterQuickActions(store.EpisodesFor(unwatched.GroupKey)))
                .OfType<Button>()
                .Select(b => System.Windows.Automation.AutomationProperties.GetName(b))
                .ToList();
            Check(
                downloads == null
                    || quick.Any(n => n.StartsWith("Stream now")) && quick.Any(n => n.StartsWith("Download")),
                "U125 a title that is not on this PC offers Stream now and Download on hover (" + string.Join(", ", quick) + ")"
            );
            // Pointer effects (Interactive.cs): attached when on, absent when the setting is off.
            {
                Motion.Override = true;
                var effectsOn = Motion.Enabled && store.State.InteractiveEffects;
                var motionGroup = store.EpisodesFor(unwatched.GroupKey);
                var poster = PosterCard(motionGroup);
                var tile = NewStatusTile("drive", "motion-check", () => { }).Root;
                Check(
                    Interactive.Enabled == effectsOn,
                    "Interactive effects follow the setting and Windows animations (" + effectsOn + ")"
                );
                Check(
                    Interactive.IsAttached(poster) == effectsOn
                        && (Descendants(poster).OfType<Border>().Any(b => Equals(b.Tag, "PosterGlare") && !b.IsHitTestVisible)
                            == effectsOn),
                    "A poster card gets the tilt and a glare layer that cannot take clicks, when effects are on"
                );
                tile.ApplyTemplate();
                Check(
                    Interactive.IsAttached(tile) == effectsOn
                        && (tile.Template.FindName("Glow", tile) is Border) == true,
                    "A status tile gets the spotlight and its template carries the glow layer"
                );
                var saved = Interactive.Setting;
                Interactive.Setting = () => false;
                var offPoster = PosterCard(motionGroup);
                var offTile = NewStatusTile("drive", "motion-check", () => { }).Root;
                var offGold = HeroGold("x", () => { });
                var offBeats = (Interactive.Pops, Interactive.Pulses);
                Interactive.Pop(offGold);
                PulseNav(WatchlistNav);
                var offInert = offBeats == (Interactive.Pops, Interactive.Pulses);
                Interactive.Setting = saved;
                Motion.Override = null;
                Check(
                    !Interactive.IsAttached(offPoster)
                        && !Interactive.IsAttached(offTile)
                        && !Descendants(offPoster).OfType<Border>().Any(b => Equals(b.Tag, "PosterGlare")),
                    "With Interactive effects off neither poster nor tile gets a handler or a glare layer"
                );
                Check(
                    !Interactive.IsAttached(offGold)
                        && !(offGold.RenderTransform is TransformGroup offGroup
                            && offGroup.Children.OfType<TranslateTransform>().Any())
                        && !(offGold.RenderTransform is TranslateTransform)
                        && offInert,
                    "With effects off the gold button has no magnet and pops and pulses do nothing"
                );
                // Second batch: magnetic gold buttons, rail magnification, feedback pops and pulses.
                Motion.Override = true;
                var gold = HeroGold("x", () => { });
                var detailGold = DetailTile("[[play]]", "Play", () => { }, null, true);
                var plainTile = DetailTile("[[play]]", "Trailer", () => { });
                Check(
                    Interactive.IsAttached(gold) == effectsOn
                        && Interactive.IsAttached(detailGold) == effectsOn
                        && !Interactive.IsAttached(plainTile)
                        && (gold.RenderTransform is TransformGroup gg && gg.Children.OfType<TranslateTransform>().Any())
                            == effectsOn,
                    "Gold hero and title-page buttons are magnetic when effects are on; other buttons are not"
                );
                var clicked = 0;
                var magnetic = HeroGold("x", () => clicked++);
                magnetic.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(clicked == 1, "A magnetic gold button still takes its click");
                UpdateNavSelection();
                UpdateLayout();
                Check(
                    Interactive.IsAttached(NavLinks) == effectsOn && (railMagnifier != null) == effectsOn,
                    "The rail magnifier is attached exactly when effects are on"
                );
                if (railMagnifier != null)
                {
                    var icons = navItems.Values.Select(i => i.Icon).ToList();
                    double Centre(FrameworkElement e) =>
                        e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), NavLinks).Y;
                    var middle = icons[3];
                    railMagnifier.Follow(Centre(middle));
                    await Task.Delay(220);
                    double Grown(FrameworkElement e) =>
                        e.RenderTransform is TransformGroup g && g.Children.OfType<ScaleTransform>().FirstOrDefault() is { } s
                            ? s.ScaleX
                            : e.RenderTransform is ScaleTransform one ? one.ScaleX : 1;
                    Check(
                        Math.Abs(Grown(middle) - 1.18) < .02
                            && Math.Abs(Grown(icons[2]) - 1.08) < .03
                            && Math.Abs(Grown(icons[4]) - 1.08) < .03
                            && Math.Abs(Grown(icons[0]) - 1) < .01
                            && Math.Abs(Grown(icons[7]) - 1) < .01,
                        "The rail icon under the pointer grows to 1.18, its neighbours to 1.08, the rest stay 1"
                            + $" ({Grown(icons[2]):0.00}/{Grown(middle):0.00}/{Grown(icons[4]):0.00})"
                    );
                    railMagnifier.Release();
                    await Task.Delay(220);
                    Check(icons.All(i => Math.Abs(Grown(i) - 1) < .01), "The rail icons return to size when the pointer leaves");
                }
                var beats = (Interactive.Pops, Interactive.Pulses);
                Interactive.Pop(gold);
                PulseNav(WatchlistNav);
                PulseNav(DownloadsNav);
                Check(
                    effectsOn == (Interactive.Pops == beats.Pops + 1 && Interactive.Pulses == beats.Pulses + 2),
                    "A pop and the rail pulses run exactly when effects are on"
                );
                Check(
                    navItems[WatchlistNav].Icon.Background == null || effectsOn,
                    "The rail icon holder has no leftover background when effects are off"
                );
                await Task.Delay(800);
                Check(
                    navItems.Values.All(i => i.Icon.Background == null),
                    "The rail pulse leaves no background behind once it ends"
                );
                Motion.Override = null;
            }
            // Every smart row that made it onto Home has at least SmartRowMin cards.
            var smartNames = SmartLists.Ids.Select(SmartName).ToHashSet();
            var thin = ContentPanel
                .Children.OfType<StackPanel>()
                .Where(rail =>
                    Descendants(rail).OfType<TextBlock>().FirstOrDefault() is { } heading
                    && smartNames.Contains(heading.Text)
                    && rail.Children.OfType<ScrollViewer>().FirstOrDefault()?.Content is Panel cards
                    && cards.Children.Count < HomeLayout.SmartRowMin
                )
                .Select(rail => Descendants(rail).OfType<TextBlock>().First().Text)
                .ToList();
            Check(
                thin.Count == 0,
                "U121 a smart row with fewer than three titles is not drawn on Home (" + string.Join(", ", thin) + ")"
            );
            var savedLikes = store.State.Likes;
            var savedFavorites = store.State.Favorites;
            store.State.Likes = [];
            store.State.Favorites = [];
            Render();
            await Settle(250);
            Check(
                !Descendants(ContentPanel).OfType<TextBlock>().Any(t => t.Text == homeRowNames["fav-like"]),
                "More like your favourites hides when no liked titles or top four exist"
            );
            store.State.Likes = savedLikes;
            store.State.Favorites = savedFavorites;
            Render();
            await Settle(400);
            var homeHeight = ContentPanel.ActualHeight;
            var focusCard = Descendants(ContentPanel)
                .OfType<Button>()
                .First(b => System.Windows.Automation.AutomationProperties.GetName(b) == unwatched.Title + " details");
            var owner = (FrameworkElement)((FrameworkElement)focusCard.Parent).Parent;
            while (owner is not StackPanel && owner.Parent is FrameworkElement parent)
                owner = parent;
            owner.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
            await Settle(850);
            Check(homeHeroTitle == unwatched.Title, "Hovering a Home card changes the hero after its dwell");
            Check(
                Math.Abs(homeHeight - ContentPanel.ActualHeight) < 1,
                "Hero focus crossfade keeps Home's height fixed"
            );
            CloseHoverCard();
            ContentScroll.ScrollToTop();
            await Settle(200);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-focus-en.png"));
            owner.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
            await Settle(3300);
            Check(homeHeroTitle != unwatched.Title, "Leaving the Home cards restores the carousel after a few seconds");
            var discoverCard = HomeDiscoverCard(topTen[2]);
            ContentPanel.Children.Add(discoverCard);
            discoverCard.RaiseEvent(
                new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, discoverCard)
                {
                    RoutedEvent = Keyboard.GotKeyboardFocusEvent,
                }
            );
            await Settle(700);
            Check(
                homeHeroTitle == topTen[2].Name,
                "Keyboard focus on a Cinemeta card changes the hero using its existing artwork"
            );
            ContentPanel.Children.Remove(discoverCard);
            homeHeroCard = null;
            homeHeroFocus?.Invoke(null);
            CloseHoverCard();
            var cached = HomeBecauseCards(store.EpisodesFor(show[0].GroupKey), library, new());
            await Settle(200);
            Render();
            await Settle(200);
            var calls = handler.Calls;
            Render();
            await Settle(200);
            Check(
                homeCatalogPending.Count == 0 && handler.Calls == calls,
                $"Cached Home catalogs do not reload or trigger a render loop (pending {homeCatalogPending.Count}: {string.Join(", ", homeCatalogPending)}; calls {calls}->{handler.Calls}, last {handler.Last})"
            );
            ContentScroll.ScrollToTop();
            await Settle(500);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-en.png"));
            ContentScroll.ScrollToVerticalOffset(540);
            await Settle(350);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-rows-en.png"));
            ContentScroll.ScrollToVerticalOffset(1200);
            await Settle(350);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-discovery-en.png"));
            ContentScroll.ScrollToVerticalOffset(2050);
            await Settle(350);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-picked-en.png"));
            var layout = HomeLayout.Load(store.DataDirectory);
            layout.ContinueStyle = "Poster";
            layout.ShowPosterTitles = false;
            layout.Save(store.DataDirectory);
            Render();
            await Settle(400);
            Check(
                Descendants(ContentPanel).OfType<FrameworkElement>().Any(e => Equals(e.Tag, "HomePosterContinue")),
                "Poster Continue card style persists and renders"
            );
            Check(
                HomeLayout.Load(store.DataDirectory).ShowPosterTitles == false
                    && Descendants(ContentPanel)
                        .OfType<TextBlock>()
                        .Any(t => t.Text == unwatched.Title && t.Visibility == Visibility.Collapsed),
                "Show titles under posters setting persists and hides Home poster captions"
            );
            // Tile size (Edit Home): Small draws Home's cards smaller, and only Home's.
            new HomeLayout().Save(store.DataDirectory);
            Render();
            await Settle(300);
            double WideWidth() =>
                Descendants(ContentPanel)
                    .OfType<FrameworkElement>()
                    .First(e => Equals(e.Tag, "HomeWideContinue"))
                    .Width;
            var medium = WideWidth();
            new HomeLayout { CardSize = "S" }.Save(store.DataDirectory);
            Render();
            await Settle(300);
            var small = WideWidth();
            new HomeLayout { CardSize = "L" }.Save(store.DataDirectory);
            Render();
            await Settle(300);
            var large = WideWidth();
            Navigate("Shows");
            await Settle(300);
            var elsewhere = Density.CardScale;
            Navigate("Home");
            Check(
                small < medium && medium < large && elsewhere == 1,
                $"Edit Home's tile size draws Home's cards smaller or larger ({small} < {medium} < {large}) and leaves other pages at their own size"
            );
            new HomeLayout().Save(store.DataDirectory);
            Render();
            await Settle(400);
            var editor = CreateHomeLayoutEditor(HomeLayout.Defaults.Concat(["genre:Drama", "collection:Weekend"]));
            await Settle();
            Check(
                HomeLayout.DiscoveryRows.All(id =>
                    Descendants(editor.Body)
                        .OfType<CheckBox>()
                        .Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == HomeRowName(id))
                ),
                "All new discovery rows appear in Edit Home"
            );
            Capture(editor.Panel, "home-editor");
            editor.Close(false);
            Navigate("Shows");
            SaveLibraryView("Poster", "M");
            Render();
            await Settle();
            var group = store.LibraryGroups().Select(store.EpisodesFor).First(g => !g[0].IsMovie);
            var card = Descendants(ContentPanel)
                .OfType<Button>()
                .First(b => System.Windows.Automation.AutomationProperties.GetName(b) == group[0].Title + " details");
            card.BringIntoView();
            await Settle(200);
            var anchor = (FrameworkElement)card.Parent;
            ShowHoverCard(anchor, anchor, group);
            await Settle();
            Check(hoverCard?.IsOpen == true, "Hover preview expands without reflowing the library");
            Capture((FrameworkElement)hoverCard!.Child, "hover-expanded");
            CloseHoverCard();
            SaveLibraryView("List", "M");
            Render();
            await Settle();
            Check(Descendants(ContentPanel).OfType<DockPanel>().Any(), "Library list view renders compact title rows");
            CaptureLibrary(Path.Combine(store.DataDirectory, "browsing-list-view.png"));
            SaveLibraryView("Landscape", "S");
            Render();
            await Settle();
            CaptureLibrary(Path.Combine(store.DataDirectory, "browsing-landscape-view.png"));
            SaveLibraryView("Poster", "M");
            Navigate("Home");
            await OpenDiscover(topTen[0]);
            await Settle();
            Check(
                discoverPanel != null
                    && Descendants(discoverPanel)
                        .OfType<Button>()
                        .Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Full page"),
                "Discover preview exposes a full-page link"
            );
            Capture((FrameworkElement)LibraryRoot.Parent, "discover-panel");
            CloseDiscoverPanel();
            Check(discoverPanel == null, "Discover preview closes without replacing the current page");
            SetLanguage("ar");
            Navigate("Home");
            await Settle(700);
            Check(
                Loc.Arabic && Descendants(ContentPanel).OfType<TextBlock>().Any(t => t.Text == homeRowNames["picked"]),
                "Arabic Home renders discovery rows without exceptions"
            );
            ContentScroll.ScrollToTop();
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-ar.png"));
            ContentScroll.ScrollToVerticalOffset(540);
            await Settle(350);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-rows-ar.png"));
            ContentScroll.ScrollToVerticalOffset(1200);
            await Settle(350);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-discovery-ar.png"));
            ContentScroll.ScrollToVerticalOffset(2050);
            await Settle(350);
            CaptureLibrary(Path.Combine(store.DataDirectory, "home-picked-ar.png"));
            var arabic = CreateHomeLayoutEditor(HomeLayout.Defaults);
            await Settle();
            Capture(arabic.Panel, "home-editor-ar");
            arabic.Close(false);
            SetLanguage("en");
            store.State.OnlineMetadata = false;
            Navigate("Home");
            await Settle(350);
            Check(
                !Descendants(ContentPanel).OfType<TextBlock>().Any(t => t.Text == homeRowNames["picked"]),
                "Online discovery rows hide when online metadata is disabled"
            );
        }
        catch (Exception error)
        {
            results.Add("FAIL: " + error);
        }
        finally
        {
            CloseHoverCard();
            CloseDiscoverPanel();
            File.WriteAllText(
                Path.Combine(store.DataDirectory, "home-layout-checks.json"),
                JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true })
            );
        }
    }
}
#endif
