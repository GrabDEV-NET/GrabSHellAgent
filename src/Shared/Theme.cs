using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GrabSHell.Core;
using Microsoft.Win32;

namespace GrabSHell.App;

/// <summary>The design of all windows and (through <see cref="Changed"/>) of the terminal: plain like Windows, or with own colours.</summary>
internal static class Theme
{
    private static readonly HashSet<string> Keys = [];
    private static ThemeChoice _choice;

    public static bool IsDark { get; private set; }
    /// <summary>Null for the plain designs.</summary>
    public static ThemeColors? Colors { get; private set; }
    public static event Action? Changed;

    /// <param name="choice">A fixed design instead of the one in the settings.</param>
    public static void Initialize(ThemeChoice? choice = null)
    {
        // Every window is measured before it becomes visible, also those without a style of their own.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((sender, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, sender) && e.PreviousSize == default) Paint((Window)sender);
        }));
        var settings = AppSettings.Load();
        Apply(choice ?? settings.Theme, settings.CustomTheme);
        SystemEvents.UserPreferenceChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_choice == ThemeChoice.System && WindowsIsDark() != IsDark) Apply(_choice);
        });
    }

    public static void Apply(ThemeChoice choice, ThemeColors? custom = null)
    {
        _choice = choice;
        Colors = SystemParameters.HighContrast ? null : choice == ThemeChoice.Custom ? custom ?? new() : ThemeColors.Presets.GetValueOrDefault(choice);
        IsDark = Colors?.IsDark ?? (choice is not (ThemeChoice.Light or ThemeChoice.System) || (choice == ThemeChoice.System && WindowsIsDark()));
        var app = Application.Current;
        var mode = choice == ThemeChoice.System ? ThemeMode.System : IsDark ? ThemeMode.Dark : ThemeMode.Light;
        if (app.ThemeMode != mode) app.ThemeMode = mode; // loads all styles again
        foreach (var key in Keys) app.Resources.Remove(key);
        Keys.Clear();

        void SetBrush(Brush brush, params string[] keys)
        {
            brush.Freeze();
            foreach (var key in keys)
            {
                app.Resources[key] = brush;
                Keys.Add(key);
            }
        }
        void Set(Color color, params string[] keys) => SetBrush(new SolidColorBrush(color), keys);

        // The blue of the logo instead of the Windows accent colour, dark enough for white text.
        var button = Colors?.ButtonColor ?? new Rgb(0x0B, 0x6F, 0xD6);
        var onButton = button.TextOn;
        Set(button.ToColor(), "AccentFillColorDefaultBrush", "AccentButtonBackground",
            "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundStrokeChecked", "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedStroke");
        Set(button.Mix(Rgb.White, 0.1).ToColor(), "AccentFillColorSecondaryBrush", "AccentButtonBackgroundPointerOver",
            "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPointerOver",
            "RadioButtonCheckOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedStrokePointerOver");
        Set(button.Mix(Rgb.Black, 0.14).ToColor(), "AccentFillColorTertiaryBrush", "AccentButtonBackgroundPressed",
            "CheckBoxCheckBackgroundFillCheckedPressed", "CheckBoxCheckBackgroundStrokeCheckedPressed",
            "RadioButtonCheckOuterEllipseCheckedFillPressed", "RadioButtonCheckOuterEllipseCheckedStrokePressed");
        Set(onButton.ToColor(), "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed", "CheckBoxCheckGlyphForegroundChecked",
            "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed", "RadioButtonCheckGlyphFill");

        string[] focus = ["BrandBrush", "TextControlElevationBorderFocusedBrush", "TextControlBorderBrushFocused", "ComboBoxItemPillFillBrush", "ListViewItemPillFillBrush"];
        if (Colors is null)
        {
            Set(button.ToColor(), focus);
            Set(Color.FromArgb(IsDark ? (byte)0x40 : (byte)0x24, 0x12, 0x9C, 0xFF), "BrandSoftBrush");
            Set(IsDark ? Color.FromRgb(0x5C, 0xBB, 0xFF) : Color.FromRgb(0x0B, 0x5F, 0xB8), "BrandTextBrush");
            Set(System.Windows.Media.Colors.Transparent, "EdgeBrush");
        }
        else
        {
            Rgb accent = Colors.AccentColor, back = Colors.BackgroundColor, contrast = back.TextOn;
            var panel = back.Mix(contrast, 0.04);
            Set(accent.ToColor(), [.. focus, "BrandTextBrush", "TabViewSelectedItemBorderBrush"]);
            Set(accent.ToColor(0x2C), "BrandSoftBrush");
            Set(accent.ToColor(0x80), "EdgeBrush");
            Set(accent.ToColor(0x48), "CardStrokeColorDefaultBrush", "TabViewBorderBrush", "SurfaceStrokeColorFlyoutBrush", "ComboBoxDropDownBorderBrush", "ContextMenuBorderBrush",
                "FlyoutBorderBrush", "ToolTipBorderBrush");
            Set(back.ToColor(), "WindowBackground", "ApplicationBackgroundBrush", "SolidBackgroundFillColorBaseBrush");
            Set(back.Mix(accent, 0.16).ToColor(), "TabViewItemHeaderBackgroundSelected");
            Set(panel.ToColor(), "ComboBoxDropDownBackground", "ContextMenuBackground", "FlyoutBackground", "ToolTipBackground", "ToolTipBackgroundBrush");
            Set(contrast.ToColor(0x0A), "CardBackgroundFillColorDefaultBrush");
            Set(button.ToColor(), "TextControlSelectionHighlightColor");
            // Both ends stay close to the chosen colour, so that texts remain readable everywhere.
            SetBrush(Colors.Glow
                ? new LinearGradientBrush([new(back.Mix(accent, 0.07).ToColor(), 0), new(back.ToColor(), 0.45), new(back.Mix(Rgb.Black, IsDark ? 0.35 : 0.04).ToColor(), 1)], new Point(0.9, 0), new Point(0.1, 1))
                : new SolidColorBrush(back.ToColor()), "AppBackgroundBrush");
        }
        // The main buttons ("New connection"): from the button colour towards the accent, with a soft glow of the same colours.
        var heroEnd = button.Mix(Colors?.AccentColor ?? new Rgb(0x12, 0xB5, 0xE5), 0.55);
        SetBrush(new LinearGradientBrush(button.ToColor(), heroEnd.ToColor(), new Point(0, 0), new Point(1, 1)), "HeroBrush");
        SetBrush(new LinearGradientBrush(button.Mix(Rgb.White, 0.12).ToColor(), heroEnd.Mix(Rgb.White, 0.12).ToColor(), new Point(0, 0), new Point(1, 1)), "HeroHoverBrush");
        SetBrush(new LinearGradientBrush(button.Mix(Rgb.Black, 0.12).ToColor(), heroEnd.Mix(Rgb.Black, 0.12).ToColor(), new Point(0, 0), new Point(1, 1)), "HeroPressedBrush");
        // Calm variant for the "New connection" buttons: tinted glass with a gradient edge, filled a little more on hover.
        byte soft = IsDark ? (byte)0x2E : (byte)0x1C;
        SetBrush(new LinearGradientBrush(button.ToColor(soft), heroEnd.ToColor((byte)(soft / 2)), new Point(0, 0), new Point(1, 1)), "HeroSoftBrush");
        SetBrush(new LinearGradientBrush(button.ToColor((byte)(soft * 1.8)), heroEnd.ToColor(soft), new Point(0, 0), new Point(1, 1)), "HeroSoftHoverBrush");
        SetBrush(new LinearGradientBrush(button.ToColor(0x90), heroEnd.ToColor(0x60), new Point(0, 0), new Point(1, 1)), "HeroEdgeBrush");
        app.Resources["HeroGlowColor"] = button.Mix(heroEnd, 0.5).ToColor();
        Keys.Add("HeroGlowColor");
        foreach (Window window in app.Windows) Paint(window);
        Changed?.Invoke();
    }

    /// <summary>Background and, with Windows 11, the title bar.</summary>
    private static void Paint(Window window)
    {
        if (Colors is null) window.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
        else window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "AppBackgroundBrush");
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        const int border = 34, caption = 35, text = 36;
        void Set(int attribute, Rgb? color)
        {
            int value = color is { } c ? c.R | c.G << 8 | c.B << 16 : -1; // -1: the default of Windows
            _ = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int)); // older versions do not know it
        }
        Set(caption, Colors?.BackgroundColor);
        Set(text, Colors?.BackgroundColor.TextOn);
        Set(border, Colors is { Glow: true } ? Colors.AccentColor : null);
    }

    public static Color ToColor(this Rgb c, byte alpha = 255) => Color.FromArgb(alpha, c.R, c.G, c.B);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}
