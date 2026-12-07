using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Noir;

// The window frame around every page: floating top bar, page margins, entrance motion and the
// status notice that appears briefly at the bottom.
public partial class MainWindow
{
    double sidePad = Density.PageSide(1320);
    bool cinematic;

    // Pages with a hero start under the top bar; the others leave room for it and show a title.
    void ApplyPageLayout()
    {
        LibraryHeader.Visibility = cinematic ? Visibility.Collapsed : Visibility.Visible;
        LibraryHeader.Margin = new Thickness(sidePad, TopBar.Height + Density.Pick(22, 30), sidePad, 10);
        ContentPanel.Margin = new Thickness(sidePad, cinematic ? 0 : 6, sidePad, Density.Pick(48, 64));
        if (!cinematic)
            PageAmbient.Background = null;
        UpdateTopBar();
        UpdateIncognitoChip();
    }

    // Lets an element span the full window width from inside the padded content column.
    FrameworkElement Bleed(FrameworkElement element, double bottom = 0)
    {
        element.Margin = new Thickness(-sidePad, 0, -sidePad, bottom);
        return element;
    }

    void Content_ScrollChanged(object sender, ScrollChangedEventArgs e) => UpdateTopBar();

    void UpdateTopBar()
    {
        if (TopBarFill == null)
            return;
        var fill = cinematic
            ? Math.Clamp(ContentScroll.VerticalOffset / 220, 0, 1)
            : Math.Clamp(ContentScroll.VerticalOffset / 40, 0, 1);
        TopBarFill.Opacity = fill;
    }

    void Logo_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => Navigate("Home");

    void PageEntrance()
    {
        Motion.RiseIn(ContentPanel);
    }

    double indicatorY = double.NaN;

    void SlideNavIndicator()
    {
        var selected = NavLinks.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == "Selected");
        if (selected == null || !selected.IsVisible || selected.ActualHeight == 0)
        {
            NavIndicator.Opacity = 0;
            return;
        }
        var y = selected.TransformToAncestor(NavSurface).Transform(new Point(0, (selected.ActualHeight - 24) / 2)).Y;
        if (Math.Abs(y - indicatorY) < .5)
            return;
        var first = double.IsNaN(indicatorY);
        indicatorY = y;
        NavIndicator.Opacity = 1;
        Motion.To(
            NavIndicator,
            (TranslateTransform)NavIndicator.RenderTransform,
            TranslateTransform.YProperty,
            y,
            first ? 0 : 180
        );
    }

    DispatcherTimer? toastTimer;
    bool warningToast,
        toastCloseAdded;

    void WatchStatusText() =>
        DependencyPropertyDescriptor
            .FromProperty(TextBlock.TextProperty, typeof(TextBlock))
            .AddValueChanged(Status, (_, _) => ShowToast());

    // A small X so a warning can be dismissed; the pill is otherwise click-through.
    void AddToastClose()
    {
        if (toastCloseAdded)
            return;
        toastCloseAdded = true;
        var close = new Button
        {
            Content = Icon("M5,5 L19,19 M19,5 L5,19", 11, "#C7C2BC"),
            Width = 22,
            Height = 22,
            Padding = new(0),
            Margin = new(12, 0, -6, 0),
            Background = Brush("Transparent"),
            BorderThickness = new(0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = T("Dismiss"),
        };
        System.Windows.Automation.AutomationProperties.SetName(close, T("Dismiss"));
        close.Click += (_, _) =>
        {
            Status.Text = "";
        };
        close.Visibility = Visibility.Collapsed;
        close.Name = "ToastClose";
        StatusToast.Child = null;
        var host = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        host.Children.Add(close);
        host.Children.Add(Status);
        StatusToast.Child = host;
    }

    // Every Status.Text update appears as a short notice that hides itself after 4 seconds and never takes clicks.
    // Scan warnings (warningToast) stay until dismissed with their X.
    void ShowToast()
    {
        AddToastClose();
        var sticky = warningToast;
        warningToast = false;
        var close = (UIElement)((DockPanel)StatusToast.Child).Children[0];
        if (string.IsNullOrWhiteSpace(Status.Text))
        {
            toastTimer?.Stop();
            StatusToast.IsHitTestVisible = false;
            Motion.Opacity(StatusToast, 0, 200);
            return;
        }
        // Same chrome as the sheets: elevated surface, 1 px edge, 14 px radius.
        StatusToast.CornerRadius = new(14);
        StatusToast.Padding = new(16, 9, 16, 9);
        StatusToast.Background = Brush("#F7141416");
        StatusToast.BorderBrush = Brush("#2EFFFFFF");
        close.Visibility = sticky ? Visibility.Visible : Visibility.Collapsed;
        StatusToast.IsHitTestVisible = sticky;
        Motion.Opacity(StatusToast, 1, 180);
        Motion.Pop(StatusToast);
        toastTimer ??= new DispatcherTimer();
        toastTimer.Stop();
        toastTimer.Tick -= HideToast;
        if (sticky)
            return;
        toastTimer.Interval = TimeSpan.FromSeconds(4);
        toastTimer.Tick += HideToast;
        toastTimer.Start();
    }

    void HideToast(object? sender, EventArgs e)
    {
        toastTimer?.Stop();
        StatusToast.IsHitTestVisible = false;
        Motion.Opacity(StatusToast, 0, 400);
    }

    static new FrameworkElement Icon(string geometry, double size = 20, string color = "#E9E4DC") =>
        new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geometry),
            Stroke = Brush(color),
            StrokeThickness = 1.7,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
        };

    const string DownloadGlyph = "M12,1 L12,16 M6,10 L12,16 L18,10 M2,17 L2,23 L22,23 L22,17",
        ScanGlyph = "M3,8 A10,10 0 0 1 20,4 M20,1 L20,7 L14,7 M21,16 A10,10 0 0 1 4,20 M4,23 L4,17 L10,17",
        SettingsGlyph = "M1,5 L23,5 M1,12 L23,12 M1,19 L23,19 M7,2 L7,8 M17,9 L17,15 M10,16 L10,22";

    FrameworkElement DownloadIcon(int active)
    {
        var grid = new Grid { Width = 26, Height = 26 };
        grid.Children.Add(Icon(DownloadGlyph, 19));
        if (active > 0)
            grid.Children.Add(
                new Border
                {
                    Background = Brush("#E4C084"),
                    CornerRadius = new(8),
                    MinWidth = 16,
                    Height = 16,
                    Padding = new(4, 0, 4, 0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new(0, -4, -6, 0),
                    Child = new TextBlock
                    {
                        Text = active.ToString(),
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brush("#16120C"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                }
            );
        return grid;
    }
}
