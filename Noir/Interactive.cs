using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Noir;

// Pointer-reactive effects, kept subtle: poster tilt with glare, a gold spotlight under the pointer on tiles, and a
// selection that slides between tabs. All of them are render-only (transforms, opacity, brush centres), do work only while
// the pointer is over the element, and are off when the "Interactive effects" setting or Windows animations are off.
// Positions are read in the element's own coordinates, which are mirrored with it in right-to-left, so a brush centre
// or a lean follows the pointer in Arabic without any special case.
static class Interactive
{
    // Read through the open library, so a profile switch follows. Tests replace it.
    public static Func<bool> Setting { get; set; } = () => true;

    public static bool Enabled => Setting() && Motion.Enabled;

    static readonly ConditionalWeakTable<FrameworkElement, object> attached = new();

    public static bool IsAttached(FrameworkElement element) => attached.TryGetValue(element, out _);

    static bool Claim(FrameworkElement element)
    {
        if (!Enabled || IsAttached(element))
            return false;
        attached.Add(element, new object());
        return true;
    }

    static RadialGradientBrush Light(Color color, byte alpha)
    {
        var edge = Color.FromArgb(0, color.R, color.G, color.B);
        return new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            GradientStops =
            [
                new GradientStop(Color.FromArgb(alpha, color.R, color.G, color.B), 0),
                new GradientStop(edge, 1),
            ],
        };
    }

    static void Aim(RadialGradientBrush brush, Point at, double radius)
    {
        brush.Center = at;
        brush.GradientOrigin = at;
        brush.RadiusX = radius;
        brush.RadiusY = radius;
    }

    static void Rest(DependencyObject owner, Animatable target, params DependencyProperty[] properties)
    {
        foreach (var property in properties)
            target.BeginAnimation(property, null);
    }

    /// <summary>The glow layer a tile template carries: add it after the template's chrome, inside a Grid.</summary>
    public static FrameworkElementFactory GlowRoot(FrameworkElementFactory chrome, double radius)
    {
        var root = new FrameworkElementFactory(typeof(Grid));
        root.AppendChild(chrome);
        var glow = new FrameworkElementFactory(typeof(Border), "Glow");
        glow.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        glow.SetValue(UIElement.IsHitTestVisibleProperty, false);
        glow.SetValue(UIElement.OpacityProperty, 0.0);
        root.AppendChild(glow);
        return root;
    }

    /// <summary>
    /// A poster leans a few degrees toward the pointer and a soft light follows it across the artwork. The lean is
    /// applied to <paramref name="art"/> (the bordered picture) and measured from <paramref name="card"/>, which does
    /// not tilt, so the pointer position does not feed back into itself.
    /// </summary>
    public static void Tilt(FrameworkElement card, Border art)
    {
        if (!Claim(card) || art.Child is not Panel layers)
            return;
        var skew = new SkewTransform();
        var shift = new TranslateTransform();
        var group = new TransformGroup();
        if (art.RenderTransform is { } existing && existing != Transform.Identity)
            group.Children.Add(existing);
        group.Children.Add(skew);
        group.Children.Add(shift);
        art.RenderTransform = group;
        art.RenderTransformOrigin = new(.5, .5);

        var light = Light(Colors.White, 0x24);
        var glare = new Border
        {
            IsHitTestVisible = false,
            Opacity = 0,
            CornerRadius = new(8),
            Background = light,
            Tag = "PosterGlare",
        };
        layers.Children.Insert(Math.Min(1, layers.Children.Count), glare);

        void Move(object? sender, MouseEventArgs e)
        {
            if (!Enabled || art.ActualWidth <= 0 || art.ActualHeight <= 0)
                return;
            var at = e.GetPosition(card);
            var offset = VisualTreeHelper.GetOffset(art);
            var x = Math.Clamp(at.X - offset.X, 0, art.ActualWidth);
            var y = Math.Clamp(at.Y - offset.Y, 0, art.ActualHeight);
            var nx = x / art.ActualWidth * 2 - 1;
            var ny = y / art.ActualHeight * 2 - 1;
            skew.AngleY = nx * 3;
            skew.AngleX = -ny * 3;
            shift.X = nx * 2;
            shift.Y = ny * 2;
            Aim(light, new Point(x, y), art.ActualWidth * .8);
        }
        void Enter(object? sender, MouseEventArgs e)
        {
            if (!Enabled)
                return;
            Rest(card, skew, SkewTransform.AngleXProperty, SkewTransform.AngleYProperty);
            Rest(card, shift, TranslateTransform.XProperty, TranslateTransform.YProperty);
            card.MouseMove -= Move;
            card.MouseMove += Move;
            Motion.Opacity(glare, 1, 150);
            Move(sender, e);
        }
        void Settle()
        {
            card.MouseMove -= Move;
            Motion.To(card, skew, SkewTransform.AngleXProperty, 0, 220);
            Motion.To(card, skew, SkewTransform.AngleYProperty, 0, 220);
            Motion.To(card, shift, TranslateTransform.XProperty, 0, 220);
            Motion.To(card, shift, TranslateTransform.YProperty, 0, 220);
            Motion.Opacity(glare, 0, 160);
        }
        card.MouseEnter += Enter;
        card.MouseLeave += (_, _) => Settle();
        card.Unloaded += (_, _) =>
        {
            card.MouseMove -= Move;
            Rest(card, skew, SkewTransform.AngleXProperty, SkewTransform.AngleYProperty);
            Rest(card, shift, TranslateTransform.XProperty, TranslateTransform.YProperty);
            skew.AngleX = skew.AngleY = shift.X = shift.Y = 0;
            glare.BeginAnimation(UIElement.OpacityProperty, null);
            glare.Opacity = 0;
        };
    }

    /// <summary>A soft gold glow follows the pointer inside a button whose template has a "Glow" layer.</summary>
    public static void Spotlight(Button tile)
    {
        if (!Claim(tile))
            return;
        tile.ApplyTemplate();
        if (tile.Template?.FindName("Glow", tile) is not Border glow)
            return;
        var light = Light(Color.FromRgb(0xE4, 0xC0, 0x84), 0x30);
        glow.Background = light;

        void Move(object? sender, MouseEventArgs e)
        {
            if (!Enabled)
                return;
            Aim(light, e.GetPosition(glow), Math.Max(70, glow.ActualWidth * .45));
        }
        tile.MouseEnter += (_, e) =>
        {
            if (!Enabled)
                return;
            tile.MouseMove -= Move;
            tile.MouseMove += Move;
            Move(null, e);
            Motion.Opacity(glow, 1, 150);
        };
        tile.MouseLeave += (_, _) =>
        {
            tile.MouseMove -= Move;
            Motion.Opacity(glow, 0, 220);
        };
        tile.Unloaded += (_, _) =>
        {
            tile.MouseMove -= Move;
            glow.BeginAnimation(UIElement.OpacityProperty, null);
            glow.Opacity = 0;
        };
    }

    /// <summary>
    /// A gold outline that slides from the old tab to the new one. It sits over the tabs in <paramref name="host"/>
    /// and is measured from the tab itself, so it lands on the right tab in either reading direction.
    /// </summary>
    public sealed class Sliding
    {
        readonly Grid host;
        readonly TranslateTransform shift = new();
        readonly ScaleTransform grow = new();
        FrameworkElement? target;
        double baseWidth;

        public Border Indicator { get; }

        /// <summary>Where the indicator is heading, in the host's coordinates (settled once its slide ends).</summary>
        public double TargetX { get; private set; }

        public double TargetWidth { get; private set; }

        public double X => shift.X;

        public double Width => baseWidth * grow.ScaleX;

        internal Sliding(Grid host)
        {
            this.host = host;
            var group = new TransformGroup();
            group.Children.Add(grow);
            group.Children.Add(shift);
            Indicator = new Border
            {
                Tag = "TabIndicator",
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Stretch,
                CornerRadius = new(12),
                BorderThickness = new(1.4),
                BorderBrush = Frozen(Color.FromRgb(0xE4, 0xC0, 0x84)),
                Background = Frozen(Color.FromArgb(0x26, 0xE4, 0xC0, 0x84)),
                RenderTransform = group,
                RenderTransformOrigin = new(0, .5),
                Opacity = 0,
            };
            host.Children.Add(Indicator);
            host.Loaded += (_, _) => Place(false);
            host.SizeChanged += (_, _) => Place(false);
        }

        static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public void MoveTo(FrameworkElement tab, bool animate)
        {
            target = tab;
            Place(animate);
        }

        void Place(bool animate)
        {
            if (target == null || !host.IsLoaded || target.ActualWidth <= 0 || !target.IsDescendantOf(host))
                return;
            var x = target.TranslatePoint(new Point(0, 0), host).X;
            var width = target.ActualWidth;
            if (baseWidth <= 0)
            {
                baseWidth = width;
                Indicator.Width = width;
                animate = false;
            }
            var scale = width / baseWidth;
            TargetX = x;
            TargetWidth = width;
            animate &= Enabled && Indicator.Opacity > 0;
            Set(grow, ScaleTransform.ScaleXProperty, scale, animate);
            Set(shift, TranslateTransform.XProperty, x, animate);
            Indicator.Opacity = 1;
        }

        void Set(Animatable transform, DependencyProperty property, double value, bool animate)
        {
            if (animate)
                Motion.To(host, transform, property, value, 220);
            else
            {
                transform.BeginAnimation(property, null);
                transform.SetValue(property, value);
            }
        }
    }

    public static Sliding? Slide(Grid host) => Enabled ? new Sliding(host) : null;
}
