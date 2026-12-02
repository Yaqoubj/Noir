using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Noir;

// Pointer-reactive effects, strong enough to see at a glance: poster tilt with glare, a gold spotlight under the pointer on tiles, and a
// selection that slides between tabs. All of them are render-only (transforms, opacity, brush centres), do work only while
// the pointer is over the element, and are off when the "Interactive effects" setting or Windows animations are off.
// Positions are read in the element's own coordinates, which are mirrored with it in right-to-left, so a brush centre
// or a lean follows the pointer in Arabic without any special case.
static class Interactive
{
    // Read through the open library, so a profile switch follows. Tests replace it.
    public static Func<bool> Setting { get; set; } = () => true;

    public static bool Enabled => Setting() && Motion.Enabled;

    static readonly ConditionalWeakTable<FrameworkElement, HashSet<string>> attached = new();

    /// <summary>
    /// Whether an effect of this kind is attached. The original effects (tilt, spotlight, magnet, magnify) use the
    /// default kind; the newer ones ("ripple", "shine", "parallax") are separate so one element can carry several.
    /// </summary>
    public static bool IsAttached(FrameworkElement element, string kind = "") =>
        attached.TryGetValue(element, out var kinds) && kinds.Contains(kind);

    static bool Claim(FrameworkElement element, string kind = "")
    {
        if (!Enabled || IsAttached(element, kind))
            return false;
        attached.GetOrCreateValue(element).Add(kind);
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
        var ripple = new FrameworkElementFactory(typeof(Border), "Ripple");
        ripple.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        ripple.SetValue(UIElement.IsHitTestVisibleProperty, false);
        ripple.SetValue(UIElement.OpacityProperty, 0.0);
        root.AppendChild(ripple);
        return root;
    }

    /// <summary>
    /// A poster leans (up to 8 degrees) toward the pointer and a soft light follows it across the artwork. The lean is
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

        var light = Light(Colors.White, 0x58);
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
            skew.AngleY = nx * 8;
            skew.AngleX = -ny * 8;
            shift.X = nx * 5;
            shift.Y = ny * 5;
            Aim(light, new Point(x, y), art.ActualWidth * .95);
        }
        void Enter(object? sender, MouseEventArgs e)
        {
            if (!Enabled)
                return;
            Rest(card, skew, SkewTransform.AngleXProperty, SkewTransform.AngleYProperty);
            Rest(card, shift, TranslateTransform.XProperty, TranslateTransform.YProperty);
            card.MouseMove -= Move;
            card.MouseMove += Move;
            Motion.Opacity(glare, 1, 120);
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
        var light = Light(Color.FromRgb(0xE4, 0xC0, 0x84), 0x78);
        glow.Background = light;

        void Move(object? sender, MouseEventArgs e)
        {
            if (!Enabled)
                return;
            Aim(light, e.GetPosition(glow), Math.Max(110, glow.ActualWidth * .7));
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

    // ---- Second batch: magnetic gold buttons, rail magnification, counting numbers, feedback pops and pulses ----

    /// <summary>How many pops and pulses have started, for the validation suites.</summary>
    internal static int Pops { get; private set; }

    internal static int Pulses { get; private set; }

    /// <summary>The element's own transform of this type, added to its RenderTransform without losing what was there.</summary>
    static T Own<T>(FrameworkElement element)
        where T : Transform, new()
    {
        if (element.RenderTransform is T { IsFrozen: false } found)
            return found;
        var group = element.RenderTransform as TransformGroup;
        if (group == null || group.IsFrozen)
        {
            group = new TransformGroup();
            if (element.RenderTransform is { } existing && existing != Transform.Identity)
                group.Children.Add(existing.CloneCurrentValue());
            element.RenderTransform = group;
        }
        var mine = group.Children.OfType<T>().FirstOrDefault();
        if (mine != null)
            return mine;
        mine = new T();
        group.Children.Add(mine);
        return mine;
    }

    /// <summary>How far, in pixels outside a gold button, the pointer already pulls it.</summary>
    internal const double MagnetReach = 40;

    /// <summary>The most a gold button is pulled toward the pointer, in pixels.</summary>
    internal const double MagnetPull = 10;

    /// <summary>The pull on a button of this size for a pointer at <paramref name="at"/> in its own coordinates; null when the pointer is farther than 40 px away.</summary>
    internal static (double X, double Y)? MagnetPullAt(Point at, double width, double height)
    {
        if (width <= 0 || height <= 0 || at.X < -MagnetReach || at.Y < -MagnetReach || at.X > width + MagnetReach || at.Y > height + MagnetReach)
            return null;
        var nx = Math.Clamp((at.X - width / 2) / (width / 2 + MagnetReach), -1, 1);
        var ny = Math.Clamp((at.Y - height / 2) / (height / 2 + MagnetReach), -1, 1);
        return (nx * MagnetPull, ny * MagnetPull);
    }

    /// <summary>
    /// The primary gold button is pulled up to 10 px toward the pointer once the pointer is within 40 px of it (or over
    /// it), and springs back when the pointer goes away. The shift is applied to the render only, so the click lands
    /// where the button is drawn and layout is untouched. The pointer is followed on the window while the button is loaded.
    /// </summary>
    public static void Magnet(Button button)
    {
        if (!Claim(button))
            return;
        var shift = Own<TranslateTransform>(button);
        Window? window = null;
        var pulled = false;

        void Pull((double X, double Y) by)
        {
            pulled = true;
            Motion.To(button, shift, TranslateTransform.XProperty, by.X, 90);
            Motion.To(button, shift, TranslateTransform.YProperty, by.Y, 90);
        }
        void Release()
        {
            if (!pulled)
                return;
            pulled = false;
            Motion.To(button, shift, TranslateTransform.XProperty, 0, 260);
            Motion.To(button, shift, TranslateTransform.YProperty, 0, 260);
        }
        void Move(object? sender, MouseEventArgs e)
        {
            if (!Enabled || !button.IsVisible || button.ActualWidth <= 0 || button.ActualHeight <= 0)
            {
                Release();
                return;
            }
            // Measured in the button's own (mirrored in Arabic) coordinates, so the pull points at the pointer either way.
            if (MagnetPullAt(e.GetPosition(button), button.ActualWidth, button.ActualHeight) is { } by)
                Pull(by);
            else
                Release();
        }
        void Gone(object? sender, MouseEventArgs e) => Release();
        void Hook()
        {
            Unhook();
            window = Window.GetWindow(button);
            if (window == null)
                return;
            window.PreviewMouseMove += Move;
            window.MouseLeave += Gone;
        }
        void Unhook()
        {
            if (window == null)
                return;
            window.PreviewMouseMove -= Move;
            window.MouseLeave -= Gone;
            window = null;
        }
        button.Loaded += (_, _) => Hook();
        button.Unloaded += (_, _) =>
        {
            Unhook();
            pulled = false;
            Rest(button, shift, TranslateTransform.XProperty, TranslateTransform.YProperty);
            shift.X = shift.Y = 0;
        };
        if (button.IsLoaded)
            Hook();
    }

    /// <summary>
    /// The side rail's icons grow toward the pointer: about 1.30 under it, 1.12 for the neighbours, 1 beyond. Only the
    /// icon's own render transform changes, never the button's layout.
    /// </summary>
    public sealed class Magnifier
    {
        readonly Panel rail;
        readonly Func<IEnumerable<FrameworkElement>> icons;

        internal Magnifier(Panel rail, Func<IEnumerable<FrameworkElement>> icons)
        {
            this.rail = rail;
            this.icons = icons;
            rail.MouseMove += (_, e) =>
            {
                if (Enabled)
                    Follow(e.GetPosition(rail).Y);
            };
            rail.MouseLeave += (_, _) => Release();
            rail.Unloaded += (_, _) => Release(false);
        }

        /// <summary>The scale of an icon whose centre is <paramref name="pitches"/> item heights from the pointer.</summary>
        public static double ScaleAt(double pitches) =>
            pitches <= 1 ? 1.30 - .18 * pitches
            : pitches < 2 ? 1.12 - .12 * (pitches - 1)
            : 1;

        /// <summary>Applies the magnification for a pointer at <paramref name="y"/> in the rail's coordinates.</summary>
        public void Follow(double y)
        {
            var shown = icons().Where(i => i.IsVisible && i.ActualHeight > 0 && i.IsDescendantOf(rail)).ToList();
            if (shown.Count == 0)
                return;
            var centres = shown.Select(i => i.TranslatePoint(new Point(i.ActualWidth / 2, i.ActualHeight / 2), rail).Y).ToList();
            var pitch = centres.Count > 1 ? Math.Max(20, centres.Zip(centres.Skip(1), (a, b) => Math.Abs(b - a)).Min()) : 40;
            for (var n = 0; n < shown.Count; n++)
                Set(shown[n], ScaleAt(Math.Abs(centres[n] - y) / pitch), true);
        }

        public void Release(bool animate = true)
        {
            foreach (var icon in icons())
                if (icon.RenderTransform is TransformGroup or ScaleTransform)
                    Set(icon, 1, animate);
        }

        static void Set(FrameworkElement icon, double value, bool animate)
        {
            icon.RenderTransformOrigin = new(.5, .5);
            var scale = Own<ScaleTransform>(icon);
            if (animate)
            {
                Motion.To(icon, scale, ScaleTransform.ScaleXProperty, value, 90);
                Motion.To(icon, scale, ScaleTransform.ScaleYProperty, value, 90);
            }
            else
            {
                Rest(icon, scale, ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty);
                scale.ScaleX = scale.ScaleY = value;
            }
        }
    }

    /// <summary>Attaches the rail magnification once; null when effects are off or it is already attached.</summary>
    public static Magnifier? Magnify(Panel rail, Func<IEnumerable<FrameworkElement>> icons) =>
        Claim(rail) ? new Magnifier(rail, icons) : null;

    static System.Windows.Shapes.Path? FirstIcon(DependencyObject root)
    {
        for (var n = 0; n < VisualTreeHelper.GetChildrenCount(root); n++)
        {
            var child = VisualTreeHelper.GetChild(root, n);
            if (child is System.Windows.Shapes.Path path)
                return path;
            if (FirstIcon(child) is { } deeper)
                return deeper;
        }
        return null;
    }

    static DoubleAnimationUsingKeyFrames Beat(double peak, int ms)
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        animation.KeyFrames.Add(
            new EasingDoubleKeyFrame(
                peak,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms / 2.0)),
                new CubicEase { EasingMode = EasingMode.EaseOut }
            )
        );
        animation.KeyFrames.Add(
            new EasingDoubleKeyFrame(
                1,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                new CubicEase { EasingMode = EasingMode.EaseIn }
            )
        );
        return animation;
    }

    /// <summary>A quick pop of the icon inside <paramref name="owner"/> (1, 1.45, 1 in about 260 ms), once its visuals exist.</summary>
    public static void Pop(FrameworkElement owner)
    {
        if (!Enabled)
            return;
        Pops++;
        void Run()
        {
            if (!Enabled)
                return;
            var target = (FrameworkElement?)FirstIcon(owner) ?? owner;
            target.RenderTransformOrigin = new(.5, .5);
            var scale = Own<ScaleTransform>(target);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Beat(1.45, 260));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Beat(1.45, 260));
        }
        if (owner.IsLoaded)
            Run();
        else
        {
            RoutedEventHandler? once = null;
            once = (_, _) =>
            {
                owner.Loaded -= once;
                Run();
            };
            owner.Loaded += once;
        }
    }

    static string? markedKey;
    static long markedAt;

    /// <summary>An action just changed what <paramref name="key"/> shows; the page is about to be drawn again.</summary>
    public static void Mark(string key)
    {
        markedKey = key;
        markedAt = Environment.TickCount64;
    }

    /// <summary>Pops <paramref name="element"/> if its title was marked a moment ago (the redrawn button that shows the result).</summary>
    public static void PopIfMarked(FrameworkElement element, string key)
    {
        if (markedKey == key && Environment.TickCount64 - markedAt < 2000)
            Pop(element);
    }

    /// <summary>One soft gold pulse behind an icon holder (the rail's icon).</summary>
    public static void Pulse(Border host) => PulseBehind(() => host.Background, brush => host.Background = brush);

    /// <summary>The same pulse behind a button (the top bar's downloads icon).</summary>
    public static void Pulse(Button host) => PulseBehind(() => host.Background, brush => host.Background = brush);

    static void PulseBehind(Func<Brush?> get, Action<Brush?> set)
    {
        if (!Enabled)
            return;
        var light = Light(Color.FromRgb(0xF0, 0xC8, 0x70), 0xE0);
        light.Center = new Point(.5, .5);
        light.GradientOrigin = new Point(.5, .5);
        light.MappingMode = BrushMappingMode.RelativeToBoundingBox;
        light.RadiusX = light.RadiusY = .85;
        light.Opacity = 0;
        var before = get();
        set(light);
        var glow = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        glow.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
        glow.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
        glow.Completed += (_, _) =>
        {
            if (ReferenceEquals(get(), light))
                set(before);
        };
        light.BeginAnimation(Brush.OpacityProperty, glow);
        Pulses++;
    }

    // ---- Third batch: gold button shine, click ripple, hero parallax ----

    /// <summary>How many shines and ripples have run, for the validation suites.</summary>
    internal static int Shines { get; private set; }

    internal static int Ripples { get; private set; }

    /// <summary>The effect layer a button template carries ("Shine", "Ripple"): a border in the button's own shape that cannot take clicks.</summary>
    static Border? Layer(Button button, string name)
    {
        if (button.Template == null)
            return null;
        if (button.Template.FindName(name, button) == null)
            button.ApplyTemplate();
        return button.Template.FindName(name, button) as Border;
    }

    /// <summary>
    /// A soft light band sweeps once across a gold button when the pointer enters it (about 600 ms). The band is a
    /// brush on a layer in the button's own rounded shape, so it is clipped to that shape and moves in the button's
    /// own (mirrored in Arabic) coordinates.
    /// </summary>
    public static void Shine(Button button)
    {
        if (!Claim(button, "shine"))
            return;
        button.MouseEnter += (_, _) => Sweep(button);
        button.Unloaded += (_, _) => Sweeping.Remove(button);
    }

    static void Sweep(Button button)
    {
        if (!Enabled || Sweeping.Contains(button) || Layer(button, "Shine") is not { } layer)
            return;
        Shines++;
        var move = new TranslateTransform(-1, 0);
        var band = new LinearGradientBrush
        {
            StartPoint = new(0, 0),
            EndPoint = new(1, .35),
            RelativeTransform = move,
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0, 255, 255, 255), .30),
                new GradientStop(Color.FromArgb(0x90, 255, 252, 240), .50),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), .70),
            ],
        };
        layer.Background = band;
        layer.Opacity = 1;
        var sweep = new DoubleAnimation(-1, 1, TimeSpan.FromMilliseconds(600))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        };
        sweep.Completed += (_, _) =>
        {
            if (ReferenceEquals(layer.Background, band))
            {
                layer.Opacity = 0;
                layer.Background = null;
            }
            Sweeping.Remove(button);
        };
        Sweeping.Add(button);
        move.BeginAnimation(TranslateTransform.XProperty, sweep);
    }

    static readonly HashSet<Button> Sweeping = [];

    /// <summary>
    /// A soft circle grows from the click point and fades (about 400 ms), clipped to the button's shape. It listens to
    /// the preview of the press without handling it, so the click is neither swallowed nor delayed.
    /// </summary>
    public static void Ripple(Button button)
    {
        if (!Claim(button, "ripple"))
            return;
        button.PreviewMouseLeftButtonDown += (_, e) => Splash(button, e);
    }

    static void Splash(Button button, MouseButtonEventArgs e)
    {
        if (!Enabled || Layer(button, "Ripple") is not { } layer || layer.ActualWidth <= 0)
            return;
        Ripples++;
        // The click point in the layer's own coordinates (mirrored with the button in Arabic).
        var at = e.GetPosition(layer);
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0x70, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(0x38, 255, 255, 255), .55),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 1),
            ],
        };
        Aim(brush, at, 6);
        layer.Background = brush;
        var reach = Math.Max(layer.ActualWidth, layer.ActualHeight) * 1.15;
        var grow = new DoubleAnimation(6, reach, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        brush.BeginAnimation(RadialGradientBrush.RadiusXProperty, grow);
        brush.BeginAnimation(RadialGradientBrush.RadiusYProperty, grow);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(420))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        fade.Completed += (_, _) =>
        {
            if (ReferenceEquals(layer.Background, brush))
                layer.Background = null;
        };
        layer.Opacity = 0;
        layer.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>The most a hero backdrop shifts against the pointer, in pixels.</summary>
    internal const double ParallaxShift = 14;

    /// <summary>
    /// Prepares a hero's backdrop layer (a Grid that holds the picture, inside a clipping viewport): it is drawn a little
    /// larger so that a shift of up to 14 px never shows an edge. Returns false, doing nothing, when effects are off.
    /// </summary>
    public static bool ParallaxLayer(Grid layer)
    {
        if (!Enabled)
            return false;
        layer.Tag = "HeroParallax";
        layer.RenderTransformOrigin = new(.5, .5);
        var grow = Own<ScaleTransform>(layer);
        Own<TranslateTransform>(layer);
        void Fit()
        {
            var side = Math.Min(layer.ActualWidth, layer.ActualHeight);
            var scale = side > 0 ? Math.Max(1.04, 1 + 2 * ParallaxShift / side + .004) : 1.04;
            grow.ScaleX = grow.ScaleY = scale;
        }
        layer.SizeChanged += (_, _) => Fit();
        Fit();
        return true;
    }

    /// <summary>The backdrop shift for a pointer at <paramref name="at"/> over a hero of this size, in the hero's own coordinates: against the pointer, at most 14 px.</summary>
    internal static (double X, double Y) ParallaxOffset(Point at, double width, double height) =>
        (
            -Math.Clamp(at.X / width * 2 - 1, -1, 1) * ParallaxShift,
            -Math.Clamp(at.Y / height * 2 - 1, -1, 1) * ParallaxShift
        );

    /// <summary>
    /// While the pointer is over <paramref name="hero"/> its backdrop layer (found by <paramref name="find"/>, because
    /// Discover paints it again when the artwork arrives) shifts up to 14 px against the pointer and eases back on leave.
    /// The pointer is measured in the hero's own coordinates, so it works the same right-to-left.
    /// </summary>
    public static void Parallax(FrameworkElement hero, Func<FrameworkElement?> find)
    {
        if (!Claim(hero, "parallax"))
            return;
        FrameworkElement? held = null;
        FrameworkElement? Current() => held is { IsLoaded: true } ? held : held = find();
        void Move(object? sender, MouseEventArgs e)
        {
            if (!Enabled || hero.ActualWidth <= 0 || hero.ActualHeight <= 0 || Current() is not { } layer)
                return;
            var by = ParallaxOffset(e.GetPosition(hero), hero.ActualWidth, hero.ActualHeight);
            var shift = Own<TranslateTransform>(layer);
            Motion.To(hero, shift, TranslateTransform.XProperty, by.X, 140);
            Motion.To(hero, shift, TranslateTransform.YProperty, by.Y, 140);
        }
        void Settle()
        {
            hero.MouseMove -= Move;
            if (Current() is not { } layer)
                return;
            var shift = Own<TranslateTransform>(layer);
            Motion.To(hero, shift, TranslateTransform.XProperty, 0, 450);
            Motion.To(hero, shift, TranslateTransform.YProperty, 0, 450);
        }
        hero.MouseEnter += (_, e) =>
        {
            if (!Enabled)
                return;
            held = null;
            hero.MouseMove -= Move;
            hero.MouseMove += Move;
            Move(null, e);
        };
        hero.MouseLeave += (_, _) => Settle();
        hero.Unloaded += (_, _) =>
        {
            hero.MouseMove -= Move;
            if (Current() is { } layer)
            {
                var shift = Own<TranslateTransform>(layer);
                Rest(layer, shift, TranslateTransform.XProperty, TranslateTransform.YProperty);
                shift.X = shift.Y = 0;
            }
        };
    }

    // ---- Counting numbers ----

    static readonly System.Text.RegularExpressions.Regex NumberToken = new(
        @"[0-9\u0660-\u0669]+(?:[.,\u066B\u066C][0-9\u0660-\u0669]+)*"
    );

    const double CountMs = 900;

    static readonly Dictionary<string, (string Text, long At)> counted = [];

    /// <summary>Forgets what was shown before, so the next showing counts up again (validation).</summary>
    internal static void ForgetCounts() => counted.Clear();

    static string Scaled(string token, double progress)
    {
        var arabic = token.Any(c => c is >= '\u0660' and <= '\u0669');
        var latin = new string(token.Select(c => c is >= '\u0660' and <= '\u0669' ? (char)('0' + (c - '\u0660')) : c).ToArray());
        var seps = latin.Where(c => c is '.' or ',' or '\u066B' or '\u066C').ToList();
        var decimals = 0;
        char? point = null,
            group = null;
        var digits = new string(latin.Where(char.IsDigit).ToArray());
        if (seps.Count > 0)
        {
            var tail = latin.Length - latin.LastIndexOfAny(['.', ',', '\u066B', '\u066C']) - 1;
            if (tail != 3)
            {
                decimals = tail;
                point = seps[^1];
                if (seps.Count > 1)
                    group = seps[0];
            }
            else
                group = seps[0];
        }
        var value = decimal.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) / (decimal)Math.Pow(10, decimals);
        var now = Math.Round(value * (decimal)progress, decimals, MidpointRounding.ToEven);
        var whole = decimal.Floor(now);
        var text = ((long)whole).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (group is { } g)
            for (var at = text.Length - 3; at > 0; at -= 3)
                text = text.Insert(at, g.ToString());
        if (decimals > 0)
            text += point + ((long)((now - whole) * (decimal)Math.Pow(10, decimals))).ToString("D" + decimals);
        return arabic ? new string(text.Select(c => char.IsDigit(c) ? (char)('\u0660' + (c - '0')) : c).ToArray()) : text;
    }

    internal static string CountFrame(string final, double progress) =>
        NumberToken.Replace(final, m => Scaled(m.Value, progress));

    /// <summary>
    /// The digits in <paramref name="block"/> (already holding its final text) count up from 0 in about 900 ms (ease-out), then the
    /// final text is set exactly as it was. Nothing happens when the same text was shown before under this key, or when it
    /// was drawn again within three seconds of the last count.
    /// </summary>
    public static void CountDigits(TextBlock block, string key)
    {
        var final = block.Text;
        if (!Enabled)
            return;
        var now = Environment.TickCount64;
        var seen = counted.TryGetValue(key, out var last);
        counted[key] = (final, seen && last.Text == final ? last.At : now);
        if (seen && (last.Text == final || now - last.At < 3000))
            return;
        if (!NumberToken.Matches(final).Any(m => m.Value.Any(c => c is not ('0' or '\u0660'))))
            return;
        block.Text = CountFrame(final, 0);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        void Finish()
        {
            timer.Stop();
            block.Unloaded -= Gone;
            block.Text = final;
        }
        void Gone(object? sender, RoutedEventArgs e) => Finish();
        timer.Tick += (_, _) =>
        {
            var t = Math.Min(1, watch.Elapsed.TotalMilliseconds / CountMs);
            if (t >= 1)
            {
                Finish();
                return;
            }
            block.Text = CountFrame(final, 1 - Math.Pow(1 - t, 3));
        };
        block.Unloaded += Gone;
        timer.Start();
    }
}
