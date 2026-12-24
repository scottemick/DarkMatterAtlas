using System.Diagnostics;

namespace DarkMatterAtlas;

internal sealed class LaunchSplash : GraphicsView, IDrawable
{
    private const float Duration = 5f;
    private const float ArtWidth = 1672, ArtHeight = 941;
    private static readonly Color Ice = Color.FromArgb("#82F7FF");
    private static readonly Color Violet = Color.FromArgb("#B7A2FF");
    private float seconds;

    private LaunchSplash() => Drawable = this;

    public static Grid Wrap(View dashboard)
    {
        var lights = new LaunchSplash();
        var art = new Image { Source = "eventhorizon.png", Aspect = Aspect.AspectFit, Opacity = 0 };
        // SE 12-24-26 Use live type so the same credit sequence fits desktop and phone displays.
        var technology = Caption(App.Technology, Ice, true);
        var platforms = Caption(App.Platforms, Color.FromArgb("#E0E9FF"));
        var credit = Caption($"v{App.Release}   ·   {App.Copyright}", Color.FromArgb("#A9B8D9"));
        var spectrum = new BoxView
        {
            HeightRequest = 2, WidthRequest = 164, ScaleX = 0, HorizontalOptions = LayoutOptions.Center,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                GradientStops =
                {
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Ice, 0.33f),
                    new GradientStop(Violet, 0.67f), new GradientStop(Colors.Transparent, 1)
                }
            }
        };
        var credits = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center, Padding = new Thickness(8, 0),
            Children = { technology, platforms, spectrum, credit }
        };
        var scene = new Grid { Children = { art, lights } };
        var splash = new Grid
        {
            BackgroundColor = Color.FromArgb("#01030C"),
            Children = { scene, credits }
        };
        splash.SizeChanged += (_, _) => Arrange();
        credits.SizeChanged += (_, _) => Arrange();

        void Arrange()
        {
            if (splash.Width <= 0 || splash.Height <= 0) return;
            double unit = Math.Clamp(Math.Min(splash.Width / 780, splash.Height / 520), 0.72, 1.18);
            technology.FontSize = 17 * unit;
            platforms.FontSize = 15 * unit;
            credit.FontSize = 12 * unit;
            credits.Spacing = 7 * unit;
            double height = Math.Min(splash.Height, splash.Width * ArtHeight / ArtWidth);
            double top = height * 0.245 + 15 * unit;
            double lift = Math.Max(0, top + credits.Height + 12 - splash.Height / 2);
            scene.TranslationY = -lift;
            credits.TranslationY = top - lift + credits.Height / 2;
        }
        var root = new Grid { Children = { dashboard, splash } };
        dashboard.IsEnabled = false;
        splash.Loaded += Start;

        void Start(object? sender, EventArgs args)
        {
            splash.Loaded -= Start;
            var clock = Stopwatch.StartNew();
            var timer = splash.Dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Tick += Advance;
            splash.Unloaded += Finish;
            timer.Start();

            // SE 12-21-26 Use elapsed time so dropped frames never extend the introduction.
            void Advance(object? sender, EventArgs args)
            {
                lights.seconds = (float)clock.Elapsed.TotalSeconds;
                if (lights.seconds >= Duration)
                {
                    Finish(sender, args);
                    return;
                }

                art.Opacity = Smooth(lights.seconds / 0.65f);
                technology.Opacity = Smooth((lights.seconds - 0.40f) / 0.55f);
                platforms.Opacity = Smooth((lights.seconds - 0.65f) / 0.55f);
                spectrum.ScaleX = Smooth((lights.seconds - 0.8f) / 0.7f);
                credit.Opacity = Smooth((lights.seconds - 1.0f) / 0.5f);
                splash.Opacity = Smooth((Duration - lights.seconds) / 0.5f);
                lights.Invalidate();
            }

            void Finish(object? sender, EventArgs args)
            {
                timer.Stop();
                timer.Tick -= Advance;
                splash.Unloaded -= Finish;
                dashboard.IsEnabled = true;
                root.Children.Remove(splash);
            }
        }

        return root;
    }

    private static Label Caption(string value, Color color, bool emphasis = false) => new()
    {
        Text = value, TextColor = color, HorizontalTextAlignment = TextAlignment.Center,
        FontFamily = emphasis ? "OpenSansSemibold" : "OpenSansRegular",
        CharacterSpacing = emphasis ? 1.0 : 0.35, Opacity = 0
    };

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        // SE 12-21-26 Match the image's aspect fit so the orbit stays on the rim as the window resizes.
        float scale = Math.Min((float)Width / ArtWidth, (float)Height / ArtHeight);
        if (scale <= 0) return;
        canvas.SaveState();
        canvas.Translate(((float)Width - ArtWidth * scale) / 2, ((float)Height - ArtHeight * scale) / 2);
        canvas.Scale(scale, scale);
        float fade = Smooth(seconds / 0.65f);

        for (int i = 0; i < 96; i++)
        {
            float x = (i * 137 + seconds * (10 + i % 17)) % ArtWidth;
            if (x is > 590 and < 1120) continue;
            float offset = x < 590 ? (590 - x) / 590 : (x - 1120) / 552;
            float y = x < 590 ? 365 + 420 * offset * offset : 312 - 260 * offset * offset;
            y += 45 * MathF.Sin(i * 73);
            float pulse = 0.5f + 0.5f * MathF.Sin(i * 23 + seconds * 3);
            Glow(canvas, x, y, 1 + 2 * pulse, pulse * fade, i % 2 == 0 ? Ice : Violet);
        }

        // SE 12-21-26 Trace the lit front arc. The glint disappears behind the dark core.
        for (int i = 0; i < 32; i++)
        {
            float t = (seconds / 2.25f + 0.12f) % 1 - i * 0.006f;
            if (t is < 0 or > 0.8f) continue;
            t /= 0.8f;
            float x = 626 + 424 * t;
            float y = 480 - 24 * t - 80 * t * t - 69 * MathF.Pow(t, 7);
            float intensity = Smooth(t * 8) * Smooth((1 - t) * 8) * fade;
            Glow(canvas, x, y, i == 0 ? 7 : 3, intensity * (1 - i / 32f), Ice);
        }
        canvas.RestoreState();
    }

    private static void Glow(ICanvas canvas, float x, float y, float radius, float intensity, Color tint)
    {
        canvas.FillColor = tint;
        canvas.Alpha = intensity * 0.12f;
        canvas.FillCircle(x, y, radius * 4);
        canvas.Alpha = intensity * 0.32f;
        canvas.FillCircle(x, y, radius * 2);
        canvas.FillColor = Colors.White;
        canvas.Alpha = intensity;
        canvas.FillCircle(x, y, radius);
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
