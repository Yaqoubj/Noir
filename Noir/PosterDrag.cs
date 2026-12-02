using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Noir;

// Drag a poster onto the side rail: My List adds the title, Downloads opens the same download sheet the poster's
// Download action opens. This is function, so it works with the "Interactive effects" setting off; only the
// fade of the drop outlines is an effect. The press-and-move rules keep click-to-open, hover actions, the right-click
// menu and row scrolling exactly as they were: a drag starts only after the pointer moves the system's drag distance
// with the left button down.

/// <summary>What a dragged poster can do when it lands on the rail.</summary>
sealed class PosterDragData
{
    public string Title { get; init; } = "";

    /// <summary>The poster file, for the little copy that follows the pointer.</summary>
    public string Poster { get; init; } = "";

    public required Func<bool> InList { get; init; }

    public required Action AddToList { get; init; }

    /// <summary>Opens the title's download sheet; null when the poster has no Download action (then Downloads is not a target).</summary>
    public Action? Download { get; init; }
}

/// <summary>The gold outline a rail item wears while a poster is being dragged; brighter when the poster is over it.</summary>
sealed class DropOutline : Adorner
{
    bool hot;

    public DropOutline(UIElement target)
        : base(target)
    {
        IsHitTestVisible = false;
    }

    public bool Hot
    {
        get => hot;
        set
        {
            if (hot == value)
                return;
            hot = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var gold = Color.FromRgb(0xE4, 0xC0, 0x84);
        var fill = new SolidColorBrush(Color.FromArgb(hot ? (byte)0x48 : (byte)0x14, gold.R, gold.G, gold.B));
        var pen = new Pen(new SolidColorBrush(hot ? Color.FromRgb(0xF4, 0xD8, 0xA8) : gold), hot ? 2.4 : 1.4);
        var box = new Rect(1, 1, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2));
        dc.DrawRoundedRectangle(fill, pen, box, 10, 10);
    }
}

public partial class MainWindow
{
    PosterDragData? draggingPoster;
    bool posterDropsAttached;
    readonly Dictionary<Button, DropOutline> dropOutlines = new();

    /// <summary>The rail items a poster can land on, with what each does (My List always; Downloads only for a title with a Download action).</summary>
    internal bool PosterDropAllowed(Button target, PosterDragData? data) =>
        data != null && (target == WatchlistNav || target == DownloadsNav && data.Download != null);

    /// <summary>What happens when a poster is dropped on a rail item. Dropping on a title already in My List changes nothing.</summary>
    internal void DropPoster(Button target, PosterDragData data)
    {
        if (!PosterDropAllowed(target, data))
            return;
        if (target == WatchlistNav)
        {
            if (!data.InList())
                data.AddToList();
        }
        else
            data.Download?.Invoke();
    }

    /// <summary>Starts a drag from <paramref name="source"/> once the pointer has moved the system's drag distance with the left button down.</summary>
    void MakePosterDraggable(FrameworkElement source, Func<PosterDragData?> data)
    {
        var pressed = false;
        var start = default(Point);
        source.PreviewMouseLeftButtonDown += (_, e) =>
        {
            pressed = true;
            start = e.GetPosition(source);
        };
        source.PreviewMouseLeftButtonUp += (_, _) => pressed = false;
        source.MouseLeave += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed)
                pressed = false;
        };
        source.PreviewMouseMove += (_, e) =>
        {
            if (!pressed)
                return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                pressed = false;
                return;
            }
            var moved = e.GetPosition(source) - start;
            // The system distance is about 4 px, which an ordinary click can cover; 12 px keeps a slightly moving click a click.
            if (
                Math.Abs(moved.X) < Math.Max(12, SystemParameters.MinimumHorizontalDragDistance)
                && Math.Abs(moved.Y) < Math.Max(12, SystemParameters.MinimumVerticalDragDistance)
            )
                return;
            pressed = false;
            if (data() is { } payload)
                RunPosterDrag(source, payload);
        };
    }

    void RunPosterDrag(FrameworkElement source, PosterDragData data)
    {
        draggingPoster = data;
        ShowDropTargets(true);
        var ghost = BuildGhost(data);
        void Follow(object? sender, QueryContinueDragEventArgs e) => MoveGhost(ghost);
        source.QueryContinueDrag += Follow;
        MoveGhost(ghost);
        ghost.IsOpen = true;
        try
        {
            DragDrop.DoDragDrop(source, new DataObject("NoirPoster", data.Title), DragDropEffects.Copy);
        }
        finally
        {
            source.QueryContinueDrag -= Follow;
            ghost.IsOpen = false;
            draggingPoster = null;
            ShowDropTargets(false);
            // The press that started the drag never sees its release; let go of the button it was on.
            Mouse.Capture(null);
        }
    }

    // A small see-through copy of the poster, kept a little below and beside the pointer so it never sits under it.
    Popup BuildGhost(PosterDragData data)
    {
        FrameworkElement picture;
        var image = data.Poster.Length > 0 ? CachedImage(data.Poster, 384) : null;
        if (image != null)
            picture = new Image { Source = image, Stretch = Stretch.UniformToFill };
        else
        {
            var name = Text(data.Title, 11, "#E9E4DC");
            name.TextWrapping = TextWrapping.Wrap;
            name.Margin = new(6);
            name.VerticalAlignment = VerticalAlignment.Center;
            picture = new Grid { Background = Brush("#2A2724"), Children = { name } };
        }
        var frame = new Border
        {
            Width = 64,
            Height = 96,
            CornerRadius = new(6),
            ClipToBounds = true,
            BorderThickness = new(1.2),
            BorderBrush = Brush("#E4C084"),
            Opacity = .72,
            IsHitTestVisible = false,
            Child = picture,
            Tag = "PosterGhost",
        };
        if (Interactive.Enabled)
            Motion.Opacity(frame, .72, 140, 0, 0);
        return new Popup
        {
            FlowDirection = FlowDirection,
            Child = frame,
            AllowsTransparency = true,
            Placement = PlacementMode.Absolute,
            StaysOpen = true,
            IsHitTestVisible = false,
        };
    }

    void MoveGhost(Popup ghost)
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        var dpi = VisualTreeHelper.GetDpi(this);
        ghost.HorizontalOffset = cursor.X / dpi.DpiScaleX + 14;
        ghost.VerticalOffset = cursor.Y / dpi.DpiScaleY + 14;
    }

    /// <summary>Outlines the rail items that can take the poster being dragged, and removes the outlines when the drag ends.</summary>
    internal void ShowDropTargets(bool on)
    {
        foreach (var (_, outline) in dropOutlines)
            if (AdornerLayer.GetAdornerLayer(outline.AdornedElement) is { } old)
                old.Remove(outline);
        dropOutlines.Clear();
        if (!on)
            return;
        foreach (var target in new[] { WatchlistNav, DownloadsNav })
        {
            if (!PosterDropAllowed(target, draggingPoster) || AdornerLayer.GetAdornerLayer(target) is not { } layer)
                continue;
            var outline = new DropOutline(target);
            dropOutlines[target] = outline;
            layer.Add(outline);
            if (Interactive.Enabled)
                Motion.Opacity(outline, 1, 160, 0, 0);
        }
    }

    // Hooked once: the two rail items take drops of posters.
    void AttachPosterDrops()
    {
        if (posterDropsAttached)
            return;
        posterDropsAttached = true;
        foreach (var target in new[] { WatchlistNav, DownloadsNav })
        {
            var button = target;
            button.AllowDrop = true;
            void Over(object? sender, DragEventArgs e)
            {
                var ok = e.Data.GetDataPresent("NoirPoster") && PosterDropAllowed(button, draggingPoster);
                e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
                if (dropOutlines.TryGetValue(button, out var outline))
                    outline.Hot = ok;
                e.Handled = true;
            }
            button.DragEnter += Over;
            button.DragOver += Over;
            button.DragLeave += (_, _) =>
            {
                if (dropOutlines.TryGetValue(button, out var outline))
                    outline.Hot = false;
            };
            button.Drop += (_, e) =>
            {
                e.Handled = true;
                var data = draggingPoster;
                if (data == null || !e.Data.GetDataPresent("NoirPoster"))
                    return;
                // Let the drag finish before the page redraws or a sheet opens.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => DropPoster(button, data)));
            };
        }
    }

    /// <summary>What dragging this library title does: My List adds it, Downloads opens the same sheet its Download action opens.</summary>
    PosterDragData DragDataFor(List<VideoItem> group)
    {
        var item = group[0];
        var next = store.ContinueFor(group) ?? store.UpNextFor(group)?.Item ?? item;
        // The same conditions as the poster's own Download button (PosterQuickActions): not on this PC, a real title id, nothing running for it.
        var download =
            downloads != null && !CanPlay(next) && Regex.IsMatch(next.ImdbId, @"^tt\d+$") && ActiveDownload(next) == null;
        return new PosterDragData
        {
            Title = item.Title,
            Poster = item.Poster,
            InList = () => store.State.Watchlist.Contains(item.GroupKey),
            AddToList = () =>
            {
                if (!store.State.Watchlist.Contains(item.GroupKey))
                    ToggleWatchlist(item);
            },
            Download = download ? () => FindDownloads(next) : null,
        };
    }

    /// <summary>The same for a Discover title (which may not be in the library yet).</summary>
    PosterDragData DragDataFor(DiscoverTitle title)
    {
        var existing = store.Archive.Where(i => i.ImdbId == title.Id && i.IsMovie == title.IsMovie).ToList();
        // The same conditions as the Discover poster's Download button (DiscoverQuickActions).
        var download = downloads != null && !TrackerOnly && !existing.Any(CanPlay);
        bool Listed() => TrackedGroup(title) is { Count: > 0 } group && store.State.Watchlist.Contains(group[0].GroupKey);
        return new PosterDragData
        {
            Title = title.Name,
            Poster = title.Poster,
            InList = Listed,
            AddToList = () =>
            {
                if (!Listed())
                    ToggleDiscoveredWatchlist(title);
            },
            Download = download ? () => DiscoverQuick(title, true) : null,
        };
    }
}
