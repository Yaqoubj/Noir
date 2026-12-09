using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Noir;

public static class SubtitleAddon
{
    public const string Default = "https://opensubtitles-v3.strem.io";

    public static string Normalize(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return "";
        if (text.StartsWith("stremio://", StringComparison.OrdinalIgnoreCase))
            text = "https://" + text[10..];
        if (
            !SubtitleTransport.ValidUrl(text)
            || !Uri.TryCreate(text, UriKind.Absolute, out var u)
            || u.Query.Length > 0
        )
            throw new IOException("Paste an HTTPS Stremio subtitle addon link without credentials or a custom port.");
        var path = u.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase))
            path = path[..^14];
        return u.GetLeftPart(UriPartial.Authority) + path;
    }

    public static List<string> Sources(string link, bool only)
    {
        var baseUrl = Normalize(link);
        if (baseUrl.Length == 0)
            return [Default];
        return only || baseUrl == Default ? [baseUrl] : [baseUrl, Default];
    }

    public static string ManifestName(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        if (
            root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("resources", out var resources)
            || resources.ValueKind != JsonValueKind.Array
            || !resources
                .EnumerateArray()
                .Any(r =>
                    r.ValueKind == JsonValueKind.String
                        ? r.GetString() == "subtitles"
                        : r.ValueKind == JsonValueKind.Object
                            && r.TryGetProperty("name", out var n)
                            && n.ValueKind == JsonValueKind.String
                            && n.GetString() == "subtitles"
                )
        )
            throw new IOException("This addon does not provide subtitles.");
        var name =
            root.TryGetProperty("name", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        return name.Length == 0
            ? "Subtitle addon"
            : name[..Math.Min(120, name.Length)].Replace('\r', ' ').Replace('\n', ' ');
    }

    public static async Task<string> Check(string link, CancellationToken ct, HttpClient? client = null)
    {
        var baseUrl = Normalize(link);
        if (baseUrl.Length == 0)
            throw new IOException("Paste a subtitle addon link first.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var owned = client == null ? SubtitleTransport.Client() : null;
        var http = client ?? owned!;
        try
        {
            using var response = await http.GetAsync(
                baseUrl + "/manifest.json",
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token
            );
            response.EnsureSuccessStatusCode();
            const int max = 256 * 1024;
            if (response.Content.Headers.ContentLength > max)
                throw new IOException("Subtitle addon manifest is too large.");
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int n;
            while ((n = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (output.Length + n > max)
                    throw new IOException("Subtitle addon manifest is too large.");
                output.Write(buffer, 0, n);
            }
            return ManifestName(output.ToArray());
        }
        catch (HttpRequestException)
        {
            throw new IOException("Couldn't check the subtitle addon. Check the link and connection.");
        }
        catch (JsonException)
        {
            throw new IOException("The subtitle addon returned an invalid manifest.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("Subtitle addon check timed out. Try again.");
        }
    }
}

// The older OpenSubtitles.org search. It needs no key and lists files the Stremio addon leaves out (Arabic for many
// films), so both are asked. One language per request; its files are often not UTF-8, which Decode handles.
public static class OpenSubtitlesOrg
{
    public static string Url(string imdb, bool movie, int season, int episode, string language) =>
        "https://rest.opensubtitles.org/search/"
        + (movie ? "" : "episode-" + episode + "/")
        + "imdbid-"
        + imdb[2..]
        + (movie ? "" : "/season-" + season)
        + "/sublanguageid-"
        + (language == "ar" ? "ara" : "eng");

    public static List<SubtitleCandidate> Parse(byte[] bytes, VideoItem item, string release)
    {
        using var doc = JsonDocument.Parse(bytes);
        var found = new List<(int Downloads, SubtitleCandidate Candidate)>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException();
        foreach (var row in doc.RootElement.EnumerateArray().Take(500))
        {
            if (row.ValueKind != JsonValueKind.Object)
                continue;
            string Text(string k) =>
                row.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var language = SubtitleDownloads.Language(Text("SubLanguageID"));
            var name = Text("SubFileName");
            var link = Text("SubDownloadLink");
            if (
                language.Length == 0
                || Text("SubFormat").ToLowerInvariant() is not ("srt" or "ass" or "ssa" or "vtt")
                || Text("SubBad") == "1"
                || !Uri.TryCreate(link, UriKind.Absolute, out var u)
                || u.Scheme != "https"
                || u.Host != "dl.opensubtitles.org"
                || u.UserInfo.Length > 0
            )
                continue;
            if (
                !item.IsMovie
                && (
                    int.TryParse(Text("SeriesSeason"), out var season) && season != item.Season
                    || int.TryParse(Text("SeriesEpisode"), out var episode) && episode != item.Episode
                )
            )
                continue;
            var rel = Text("MovieReleaseName");
            _ = int.TryParse(Text("SubDownloadsCnt"), out var downloads);
            found.Add(
                (
                    downloads,
                    new(
                        Text("IDSubtitleFile"),
                        language,
                        SubtitleDownloads.TextSubtitle(name) ? name : "subtitle." + Text("SubFormat").ToLowerInvariant(),
                        rel,
                        link,
                        false,
                        SubtitleDownloads.ReleaseScore(rel + " " + name, release)
                    )
                )
            );
        }
        // The most used first: the caller's sort by score keeps this order among equals.
        return found.OrderByDescending(f => f.Downloads).Select(f => f.Candidate).ToList();
    }
}
