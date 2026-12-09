using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Noir;

// Settings → Downloads → "Where streams come from": the sources a stream search asks (StreamSources.Links).
public partial class MainWindow
{
    static string? StremioKeyForSources(string dataDirectory) =>
        StremioLibraryWriter.StoredKey(dataDirectory)
        ?? StremioLibraryWriter.StoredKey(SharedKeys.Root(dataDirectory));

    // Follows the connected Stremio account: the stream addons installed there are the ones Noir asks.
    // Returns what to tell the user; throws IOException with a message when Stremio can't be read.
    async Task<string> FollowStremioSources()
    {
        if (downloads == null)
            return T("Downloads are starting. Try again shortly.");
        var key = StremioKeyForSources(store.DataDirectory);
        if (key == null)
            return T(
                "Stremio isn't connected in Noir, so its addons can't be read. You can still add a source link here.",
                "Stremio غير متصل في Noir، فلا يمكن قراءة إضافاته. يمكنك إضافة رابط مصدر هنا."
            );
        using var http = DownloadSecurity.Client(TimeSpan.FromSeconds(30));
        var installed = await StreamSources.FromStremio(key, http, CancellationToken.None);
        downloads.ChangeStreamAddons(c => StreamSources.Follow(c, installed));
        return installed.Count == 0
            ? T("Your Stremio account has no stream addons.", "لا توجد إضافات بث في حسابك على Stremio.")
            : T(
                "Stremio has {0} stream addons; Noir asks the ones that are on.",
                "في Stremio {0} إضافات بث؛ يسأل Noir المفعّل منها.",
                installed.Count
            );
    }

    // Once after start, without a word: a source added or removed in Stremio shows up here by itself.
    async void FollowStremioSourcesQuietly()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            if (!closing && StremioKeyForSources(store.DataDirectory) != null)
                await FollowStremioSources();
        }
        catch (IOException) { }
    }

    // A source's label: its name and host on one line (Latin, so it keeps its own order in Arabic), what it is below.
    static StackPanel SourceLabel(string name, string host, string note)
    {
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(Bidi(Text(name.Length == 0 || name == host ? host : name + " · " + host, Density.Body)));
        var below = Body(note, 12);
        below.Margin = new(0, 1, 0, 0);
        label.Children.Add(below);
        return label;
    }

    StackPanel StreamSourcesPanel()
    {
        var panel = new StackPanel { Margin = new(0, 8, 0, 12), Tag = "StreamSources" };
        FillStreamSources(panel, "");
        return panel;
    }

    void FillStreamSources(StackPanel panel, string message)
    {
        panel.Children.Clear();
        if (downloads == null)
            return;
        var manager = downloads;
        var c = manager.Config;
        panel.Children.Add(Body(T("Where streams come from", "من أين يأتي البث"), 13));
        panel.Children.Add(
            Body(
                T(
                    "A stream search asks every source that is on, the way Stremio does, and plays the best ready result. Stream addons installed in your Stremio account are added here by themselves.",
                    "يسأل البحث عن البث كل مصدر مفعّل، كما يفعل Stremio، ويشغّل أفضل نتيجة جاهزة. إضافات البث المثبتة في حسابك على Stremio تُضاف هنا تلقائيًا."
                ),
                12
            )
        );
        var status = Body(message, 12);
        void Refill(string text) => FillStreamSources(panel, text);
        // The saved AIOStreams link is always a source; it gets a row of its own unless Stremio already lists it.
        var saved = StreamSources.Manifest(c);
        // Suggestions have their own list below: ticked there means in use.
        var rows = c.StreamAddons.Where(a => a.From != "suggested").ToList();
        if (saved.Length > 0 && !rows.Any(a => StreamSources.SameLink(a.Url, saved)))
            rows.Insert(
                0,
                new()
                {
                    Url = saved,
                    Name = "AIOStreams",
                    From = "saved",
                }
            );
        foreach (var addon in rows)
        {
            var link = addon.Url;
            var name = addon.Name;
            var host = Uri.TryCreate(link, UriKind.Absolute, out var uri) ? uri.Host : "";
            var yours = T("your AIOStreams link", "رابط AIOStreams الخاص بك");
            var from = addon.From switch
            {
                "saved" => yours,
                "stremio" => T("from Stremio", "من Stremio")
                    + (StreamSources.SameLink(link, saved) ? " · " + yours : ""),
                _ => T("added by you", "أضفته أنت"),
            };
            var row = new DockPanel { Margin = new(0, 2, 0, 2), LastChildFill = true };
            if (addon.From == "own")
            {
                var remove = ActionButton(T("Remove", "إزالة"), () =>
                {
                    manager.ChangeStreamAddons(x => x.StreamAddons.RemoveAll(a => StreamSources.SameLink(a.Url, link)) > 0);
                    Refill(T("Source removed.", "أُزيل المصدر."));
                });
                remove.Margin = new(10, 0, 0, 0);
                System.Windows.Automation.AutomationProperties.SetName(remove, "Remove source " + addon.Name);
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
            }
            var use = new CheckBox
            {
                Content = SourceLabel(addon.Name, host, from),
                IsChecked = !addon.Off,
                VerticalAlignment = VerticalAlignment.Center,
                Tag = "StreamSource",
            };
            System.Windows.Automation.AutomationProperties.SetName(use, "Use source " + addon.Name);
            use.Click += (_, _) =>
            {
                var on = use.IsChecked == true;
                manager.ChangeStreamAddons(x =>
                {
                    var known = x.StreamAddons.FirstOrDefault(a => StreamSources.SameLink(a.Url, link));
                    // The saved link is in the list only while it is switched off.
                    if (known == null && on)
                        return false;
                    if (known == null)
                        x.StreamAddons.Add(
                            new()
                            {
                                Url = link,
                                Name = name,
                                From = "saved",
                                Off = true,
                            }
                        );
                    else if (known.From == "saved" && on)
                        x.StreamAddons.Remove(known);
                    else if (known.Off == !on)
                        return false;
                    else
                        known.Off = !on;
                    return true;
                });
            };
            row.Children.Add(use);
            panel.Children.Add(row);
        }
        if (rows.Count == 0)
            panel.Children.Add(
                Body(
                    T(
                        "No sources yet. Add one below, or connect Stremio.",
                        "لا مصادر بعد. أضف مصدرًا أدناه أو اتصل بـ Stremio."
                    ),
                    12
                )
            );
        var own = Secret("");
        System.Windows.Automation.AutomationProperties.SetName(own, "New source link");
        var add = ActionButton(T("Add source", "إضافة مصدر"), () =>
        {
            var link = own.Password.Trim();
            try
            {
                var checkedLink = TorboxProvider.Manifest(link).AbsoluteUri;
                var added = manager.ChangeStreamAddons(x =>
                {
                    if (x.StreamAddons.Any(a => StreamSources.SameLink(a.Url, checkedLink)))
                        return false;
                    x.StreamAddons.Add(
                        new()
                        {
                            Url = checkedLink,
                            Name = new Uri(checkedLink).Host,
                            From = "own",
                        }
                    );
                    return true;
                });
                Refill(added ? T("Source added.", "أُضيف المصدر.") : T("That source is already in the list.", "هذا المصدر موجود في القائمة."));
            }
            catch (IOException)
            {
                status.Text = T(
                    "Paste the addon's full HTTPS installation link ending in /manifest.json.",
                    "الصق رابط تثبيت الإضافة الكامل (HTTPS) المنتهي بـ ‎/manifest.json."
                );
            }
        });
        panel.Children.Add(Body(T("Add a stream addon by its installation link (manifest.json)", "أضف إضافة بث برابط تثبيتها (manifest.json)"), 12));
        panel.Children.Add(FieldRow(own, add).Row);
        Button? stremio = null;
        stremio = ActionButton(T("Update from Stremio", "تحديث من Stremio"), async () =>
        {
            stremio!.IsEnabled = false;
            status.Text = T("Reading your Stremio addons…", "جارٍ قراءة إضافات Stremio…");
            string result;
            try
            {
                result = await FollowStremioSources();
            }
            catch (IOException e)
            {
                result = T(e.Message);
            }
            if (!closing)
                Refill(result);
        });
        panel.Children.Add(stremio);
        panel.Children.Add(status);
        AddSuggestedSources(panel, manager, c);
    }

    // The sources Noir can set up by itself from the user's key. None is on until ticked.
    void AddSuggestedSources(StackPanel panel, PcDownloads manager, DownloadCredentials c)
    {
        var (service, key) = StreamSuggestions.Account(c);
        panel.Children.Add(Body(T("Suggested sources", "مصادر مقترحة"), 13));
        panel.Children.Add(
            Body(
                key.Length == 0
                    ? T(
                        "Add your TorBox or Real-Debrid key above, and Noir can set these up for you.",
                        "أضف مفتاح TorBox أو Real-Debrid أعلاه ليتمكن Noir من إعداد هذه المصادر لك."
                    )
                    : T(
                        "Tick one and Noir sets it up with your {0} key. The key is sent to that source, the same as installing it in Stremio.",
                        "اختر مصدرًا وسيُعدّه Noir بمفتاح {0}. يُرسل المفتاح إلى ذلك المصدر، كما عند تثبيته في Stremio.",
                        service
                    ),
                12
            )
        );
        var note = Body("", 12);
        foreach (var suggestion in StreamSuggestions.All)
        {
            var use = new CheckBox
            {
                Content = SourceLabel(suggestion.Name, suggestion.Host, T(suggestion.Why, suggestion.WhyArabic)),
                IsChecked = c.StreamAddons.Any(a => a.From == "suggested" && a.Name == suggestion.Name),
                IsEnabled = key.Length > 0,
                Margin = new(0, 2, 0, 2),
                Tag = "SuggestedSource",
            };
            System.Windows.Automation.AutomationProperties.SetName(use, "Suggested source " + suggestion.Name);
            use.Click += async (_, _) =>
            {
                if (use.IsChecked != true)
                {
                    manager.ChangeStreamAddons(x =>
                        x.StreamAddons.RemoveAll(a => a.From == "suggested" && a.Name == suggestion.Name) > 0
                    );
                    note.Text = "";
                    return;
                }
                // The key as it is now: it may have been typed or changed since this list was drawn.
                var (nowService, nowKey) = StreamSuggestions.Account(manager.Config);
                use.IsEnabled = false;
                note.Text = suggestion.AsksServer
                    ? T("Setting up {0}…", "جارٍ إعداد {0}…", suggestion.Name)
                    : "";
                try
                {
                    using var http = DownloadSecurity.Client(TimeSpan.FromSeconds(30));
                    var link = await StreamSuggestions.Build(suggestion.Name, nowService, nowKey, http, CancellationToken.None);
                    manager.ChangeStreamAddons(x =>
                    {
                        x.StreamAddons.RemoveAll(a => a.From == "suggested" && a.Name == suggestion.Name);
                        x.StreamAddons.Add(
                            new()
                            {
                                Url = link,
                                Name = suggestion.Name,
                                From = "suggested",
                            }
                        );
                        return true;
                    });
                    note.Text = T("{0} is on.", "تم تفعيل {0}.", suggestion.Name);
                }
                catch (IOException e)
                {
                    use.IsChecked = false;
                    note.Text = T(DownloadSecurity.SafeText(e.Message, c, [nowKey]));
                }
                use.IsEnabled = nowKey.Length > 0;
            };
            panel.Children.Add(use);
        }
        panel.Children.Add(note);
    }
}
