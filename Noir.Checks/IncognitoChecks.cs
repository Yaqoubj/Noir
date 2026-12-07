using Noir;

// Incognito: while it is on the player's records are refused (no place, no viewing, no watched mark, nothing queued
// for a history service), what the user does on purpose still works, and the switch belongs to the PC, not a profile.
static class IncognitoChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var home = Path.Combine(root, "incognito-" + Guid.NewGuid().ToString("N"));
        var s = new LibraryStore(home);
        s.State.Roots = [];
        VideoItem Movie(string id) =>
            new()
            {
                Id = id,
                CollectionKey = "movie:" + id,
                Title = id,
                IsMovie = true,
                Duration = 100,
            };
        check(!s.Incognito, "Incognito is off until it is turned on");
        var before = Movie("before");
        s.BeginViewing(before, false);
        s.Record(before, 40, 100);
        var completions = 0;
        s.WatchCompleted += () => completions++;

        s.SetIncognito(true);
        var secret = Movie("secret");
        s.BeginViewing(secret, false);
        check(!s.Record(secret, 30, 100), "Incognito: the player's place is refused");
        check(!s.Record(secret, 100, 100, true), "Incognito: finishing a title is refused too");
        check(
            s.GetProgress(secret) == null && !s.EverWatched(secret) && s.ViewingHistory(secret).Count == 0,
            "Incognito: nothing is kept for a title watched while it is on"
        );
        check(
            s.Archive.All(i => i.Id != "secret") && !s.State.Catalog.ContainsKey("secret"),
            "Incognito: a title only watched while it is on never enters the library"
        );
        check(completions == 0 && s.State.WatchSync.Count == 0, "Incognito: nothing is queued for history services");
        check(!s.Record(before, 80, 100), "Incognito: a title started earlier stops being updated");
        check(s.GetProgress(before) is { Position: 40, Completed: false }, "Incognito: the earlier place is left as it was");
        check(
            s.MobileSnapshot().Items.All(i => i.Id != "secret"),
            "Incognito: nothing about the title reaches a paired phone or TV"
        );

        var chosen = Movie("chosen");
        s.Mark(chosen, true);
        check(
            s.EverWatched(chosen) && completions == 1,
            "Incognito: marking a title watched yourself still works"
        );

        // The switch is one file beside the profile list: every profile of this PC reads the same one.
        var other = Path.Combine(home, "profiles", Guid.NewGuid().ToString("N"));
        check(new LibraryStore(other).Incognito, "Incognito covers every profile on this PC");
        check(new LibraryStore(home).Incognito, "Incognito stays on after a restart");

        s.SetIncognito(false);
        check(!new LibraryStore(other).Incognito && !IncognitoMode.Load(home), "Turning Incognito off turns it off everywhere");
        check(s.Record(secret, 30, 100) && s.GetProgress(secret)?.Position == 30, "After Incognito, watching is saved again");
    }
}
