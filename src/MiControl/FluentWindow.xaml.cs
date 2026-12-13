using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Win32;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI;
using WinRT.Interop;
using C = Microsoft.UI.Xaml.Controls;
using D = System.Drawing;
using M = Microsoft.UI.Xaml.Media;
using S = Microsoft.UI.Xaml.Shapes;
using X = Microsoft.UI.Xaml;

namespace SukaControl;

public sealed partial class FluentWindow : Window
{
    readonly Firmware firmware = new();
    readonly Lighting lighting = new();
    readonly Telemetry telemetry = new();
    readonly DisplayControl displayControl = new();
    readonly Preferences preferences = Preferences.Load();
    readonly LightingSession lightingSession;
    readonly SoftwareLighting softwareLighting;
    readonly SemaphoreSlim lightingUiGate = new(1);
    SoftwareLightingPreset? activeSoftwareLighting;
    bool keyboardPreviewChanged;
    Func<SoftwareLightingPreset?>? readSoftwareLighting;
    readonly List<C.Button> lightApplyButtons = new();
    readonly List<Func<Task>> lightApplyActions = new();
    readonly List<C.ComboBox> lightEffectChoices = new();
    readonly List<Action<LightingReadback>> lightingBindings = new();
    readonly List<Action> clearLightingDrafts = new();
    readonly List<Func<Dictionary<string, bool>>> lightingControlStates = new();
    C.Button? saveLightingButton;
    Func<Task>? saveLightingAction;
    bool closingPreview;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer keyTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly DispatcherTimer warmthTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    readonly DispatcherTimer displayTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    bool refreshingDisplays;
    readonly List<C.Control> displayControls = new();
    readonly List<UIElement> displayContainers = new();
    readonly TaskCompletionSource hardwareReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task HardwareReady => hardwareReady.Task;
    readonly TrayIcon tray;
    readonly Dictionary<string, C.TextBlock> readings = new();
    readonly Dictionary<string, Trend> trends = new();
    readonly Dictionary<string, C.StackPanel> pages = new();
    readonly List<C.ToggleSwitch> lightSwitches = new();
    readonly C.TextBlock firmwareText = new(), lightingText = new(), profileText = new(), modeText = new(), graphicsText = new();
    readonly C.ComboBox displays = new(), profileChoice = new(), modeChoice = new(), gfxChoice = new();
    C.ToggleSwitch? eyeSwitch, overdriveSwitch, fnSwitch, winSwitch;
    C.ToggleSwitch? restorePerformanceSwitch, acFullSpeedSwitch;
    bool policySaving;
    C.Slider? keyboardBrightness;
    C.ComboBox? keyboardAudioSource;
    Action<D.Color>? setKeyboardColor;
    bool keyPolling;
    bool polling, exiting, updating;
    bool performanceSelectionDirty, graphicsSelectionDirty;
    bool displaysInitialized;
    bool initialized;
    int ticks;
    readonly IntPtr hwnd;
    readonly List<Func<Task>> onLoadedCallbacks = new();
    bool rootLoaded;
    LiquidGlassPalette palette = LiquidGlassPalette.ForSystem(true);
    LiquidGlassBrush? sidebarGlass, headerGlass;
    readonly List<NavItemHandle> navItems = new();
    readonly List<C.Button> primaryButtons = new();
    readonly List<C.Button> secondaryButtons = new();
    string activePageId = "monitor";

    sealed record NavItemHandle(string Id, C.Border Pill, C.Border Indicator, C.FontIcon Icon, C.TextBlock Label);

    bool IsNativeStyle => string.Equals(preferences.ThemeStyle, "native", StringComparison.OrdinalIgnoreCase);

    LiquidGlassPalette ResolvePalette(bool dark) => preferences.ThemeStyle switch
    {
        "purple" or "blue" or "pink" or "red" or "orange" or "yellow" or "green" or "graphite" => LiquidGlassPalette.Create(preferences.ThemeStyle, dark),
        _ => LiquidGlassPalette.ForSystem(dark)
    };

    DisplayTarget Display => displays.SelectedItem as DisplayTarget ?? throw new IOException("No display available.");

    public FluentWindow()
    {
        InitializeComponent();

        hwnd = WindowNative.GetWindowHandle(this);
        ConfigureWindow();

        sidebarGlass = new LiquidGlassBrush { TintColor = palette.SidebarFill, BlurAmount = 36f, Saturation = 1.85f, RefractionAmount = 0f };
        SidebarHost.Background = sidebarGlass;
        headerGlass = new LiquidGlassBrush { TintColor = palette.Fill, BlurAmount = 28f, Saturation = 1.90f, RefractionAmount = 22f };
        FloatingHeader.Background = headerGlass;
        AuroraCanvas.SizeChanged += (_, _) => LiquidGlassVisuals.RenderAurora(AuroraCanvas, palette);

        softwareLighting = new(lighting);
        lightingSession = new(lighting, () => softwareLighting.HardwareBaseline);
        softwareLighting.Failed += ex => DispatcherQueue.TryEnqueue(async () =>
        {
            try { await RevertLighting(); } catch (Exception cleanup) { Store.Log(cleanup.ToString()); }
            Status(L.Error(ex), true);
        });

        string[] ids = ["monitor", "lighting", "display", "shortcuts", "settings"];
        string[] icons = ["\uE9D9", "\uE781", "\uE7F4", "\uE765", "\uE713"];
        for (int i = 0; i < ids.Length; i++)
        {
            string pageId = ids[i];
            var indicator = new C.Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-8, 0, 0, 0), Visibility = Visibility.Collapsed };
            var icon = new C.FontIcon { Glyph = icons[i], FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
            var label = new C.TextBlock { Text = L.T(pageId), FontSize = 13.5, LineHeight = 16, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
            var row = new C.StackPanel { Orientation = C.Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(icon);
            row.Children.Add(label);

            var contentGrid = new C.Grid { VerticalAlignment = VerticalAlignment.Center };
            contentGrid.Children.Add(indicator);
            contentGrid.Children.Add(row);

            var pill = new C.Border
            {
                CornerRadius = new CornerRadius(10),
                Height = 36,
                Padding = new Thickness(12, 0, 12, 0),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderBrush = new SolidColorBrush(Colors.Transparent),
                Child = contentGrid
            };
            var handle = new NavItemHandle(pageId, pill, indicator, icon, label);
            navItems.Add(handle);
            LiquidGlassVisuals.AttachElasticHover(pill, 1.02f, 0.98f);
            pill.PointerEntered += (_, _) =>
            {
                if (activePageId != pageId)
                    pill.Background = IsNativeStyle ? ThemeBrush("SubtleFillColorSecondaryBrush") : new SolidColorBrush(palette.FillHover);
            };
            pill.PointerExited += (_, _) => { if (activePageId != pageId) pill.Background = new SolidColorBrush(Colors.Transparent); };
            pill.PointerPressed += (_, _) => SelectPage(pageId);
            Navigation.Children.Add(pill);
        }

        BuildMonitor();
        BuildLighting();
        BuildDisplay();
        BuildShortcuts();
        BuildSettings();

        SelectPage("monitor");
        ApplyThemeToDynamicElements();

        tray = new TrayIcon("SukaControl", L.T("showApp"), L.T("exit"));
        tray.OpenRequested += () => DispatcherQueue.TryEnqueue(Restore);
        tray.ExitRequested += () => DispatcherQueue.TryEnqueue(async () => await Exit());

        SystemEvents.UserPreferenceChanged += ThemeChanged;
        SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        displayTimer.Tick += async (_, _) => await RefreshDisplaysAsync();
        timer.Tick += async (_, _) => await Poll();
        keyTimer.Tick += async (_, _) => await PollKeys();
        warmthTimer.Tick += async (_, _) =>
        {
            warmthTimer.Stop();
            preferences.Save();
            if (eyeSwitch?.IsOn == true)
                await Execute(() => { displayControl.Eye(Display, true, preferences.Warmth); return Task.CompletedTask; });
        };

        RootGrid.ActualThemeChanged += (_, _) => ApplyThemeToDynamicElements();
        RootGrid.Loaded += async (_, _) =>
        {
            rootLoaded = true;
            ApplyThemeToDynamicElements();
            await InitializeOnce();
            var pending = onLoadedCallbacks.ToArray();
            onLoadedCallbacks.Clear();
            foreach (var callback in pending) _ = callback();
        };

        AppWindow.Closing += (sender, args) =>
        {
            if (!exiting)
            {
                args.Cancel = true;
                _ = CloseToTray();
            }
        };

        Closed += (_, _) =>
        {
            timer.Stop();
            keyTimer.Stop();
            warmthTimer.Stop();
            displayTimer.Stop();
            tray.Dispose();
            displayControl.Dispose();
            firmware.Dispose();
            SystemEvents.UserPreferenceChanged -= ThemeChanged;
            SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
        };

        Activated += async (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated && hardwareReady.Task.IsCompleted)
                await UpdateModes();
        };
    }

    void ConfigureWindow()
    {
        Title = "SukaControl";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "MiControl.ico");
        if (File.Exists(iconPath)) AppWindow.SetIcon(iconPath);

        double scale = GetDpiForWindow(hwnd) / 96.0;
        if (scale <= 0) scale = 1.0;

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)Math.Round(1000 * scale);
            presenter.PreferredMinimumHeight = (int)Math.Round(740 * scale);
        }

        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        int width = (int)Math.Round(1180 * scale), height = (int)Math.Round(850 * scale);
        if (displayArea != null)
        {
            var work = displayArea.WorkArea;
            width = Math.Min(width, work.Width);
            height = Math.Min(height, work.Height);
            int x = work.X + (work.Width - width) / 2;
            int y = work.Y + (work.Height - height) / 2;
            AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        }
        else
        {
            AppWindow.Resize(new SizeInt32(width, height));
        }
    }

    internal void WhenLoaded(Func<Task> callback)
    {
        if (rootLoaded) _ = callback();
        else onLoadedCallbacks.Add(callback);
    }

    async Task InitializeOnce()
    {
        if (initialized) return;
        initialized = true;
        await InitializeHardware();
        if (AppWindow.IsVisible) StartForegroundTimers();
    }

    void StartForegroundTimers()
    {
        if (!displayTimer.IsEnabled) displayTimer.Start();
        if (!timer.IsEnabled) timer.Start();
        if (!keyTimer.IsEnabled) keyTimer.Start();
    }

    void StopForegroundTimers()
    {
        displayTimer.Stop();
        timer.Stop();
        keyTimer.Stop();
    }

    internal void StartInTray()
    {
        AppWindow.Hide();
        DispatcherQueue.TryEnqueue(async () => await InitializeOnce());
    }

    void ThemeChanged(object sender, UserPreferenceChangedEventArgs e) =>
        DispatcherQueue.TryEnqueue(() => { tray.RefreshIcon(); ApplyThemeToDynamicElements(); });

    void DisplaysChanged(object? sender, EventArgs e) =>
        DispatcherQueue.TryEnqueue(async () => { if (!exiting) await RefreshDisplaysAsync(); });

    async Task RefreshDisplaysAsync()
    {
        if (exiting || refreshingDisplays || displays.IsDropDownOpen) return;
        refreshingDisplays = true;
        try
        {
            var connected = await Task.Run(DisplayControl.Displays);
            if (exiting || displays.IsDropDownOpen) return;
            if (displaysInitialized && displays.ItemsSource is IEnumerable<DisplayTarget> current && current.SequenceEqual(connected)) return;
            var previous = displays.SelectedItem as DisplayTarget;
            var selected = connected.FirstOrDefault(d => previous != null && d.DeviceId.Equals(previous.DeviceId, StringComparison.OrdinalIgnoreCase)) ?? connected.FirstOrDefault();
            displayControl.ReconcileDisplays(connected);
            warmthTimer.Stop();
            displays.ItemsSource = connected;
            displays.SelectedItem = selected;
            displaysInitialized = true;
            displays.IsEnabled = connected.Count > 0;
            foreach (var control in displayControls) control.IsEnabled = selected != null;
            foreach (var container in displayContainers) SetChildrenEnabled(container, selected != null);
            if (eyeSwitch != null && (selected == null || selected.DeviceId != previous?.DeviceId))
            {
                bool wasUpdating = updating; updating = true;
                eyeSwitch.IsOn = false;
                updating = wasUpdating;
            }
            UpdateProfile();
        }
        catch (Exception ex) { Store.Log("Display refresh: " + ex.Message); }
        finally { refreshingDisplays = false; }
    }

    static void SetChildrenEnabled(UIElement root, bool enabled)
    {
        if (root is C.Control control) control.IsEnabled = enabled;
        else if (root is C.Panel panel)
            foreach (var child in panel.Children) SetChildrenEnabled(child, enabled);
        else if (root is C.Border border && border.Child != null) SetChildrenEnabled(border.Child, enabled);
    }

    readonly List<(C.Border Card, bool IsSwatch)> themedBorders = new();
    readonly List<(C.TextBlock Text, bool Muted)> themedTexts = new();
    readonly List<LiquidGlassCardHandle> glassCards = new();

    bool IsDarkTheme => RootGrid.ActualTheme != ElementTheme.Light;

    void ApplyThemeToDynamicElements()
    {
        bool native = IsNativeStyle;
        palette = ResolvePalette(IsDarkTheme);
        var p = palette;

        if (native && SystemBackdrop is not MicaBackdrop) SystemBackdrop = new MicaBackdrop();
        else if (!native && SystemBackdrop is not DesktopAcrylicBackdrop) SystemBackdrop = new DesktopAcrylicBackdrop();

        WallBase.Visibility = native ? Visibility.Collapsed : Visibility.Visible;
        AuroraCanvas.Visibility = native ? Visibility.Collapsed : Visibility.Visible;
        if (!native)
        {
            WallBase.Background = LiquidGlassVisuals.CreateWallBase(p);
            LiquidGlassVisuals.RenderAurora(AuroraCanvas, p);
        }

        if (native)
        {
            SidebarHost.Background = new SolidColorBrush(Colors.Transparent);
            SidebarHost.BorderBrush = new SolidColorBrush(Colors.Transparent);
            SidebarSheen.Visibility = Visibility.Collapsed;
            LogoDivider.BorderBrush = new SolidColorBrush(Colors.Transparent);
            BrandTitle.Foreground = ThemeBrush("TextFillColorPrimaryBrush");
            BrandSubtitle.Foreground = ThemeBrush("TextFillColorSecondaryBrush");

            FloatingHeader.Background = new SolidColorBrush(Colors.Transparent);
            FloatingHeader.BorderBrush = new SolidColorBrush(Colors.Transparent);
            FloatingHeader.CornerRadius = new CornerRadius(0);
            HeaderReflection.Visibility = Visibility.Collapsed;
            HeaderGlintTop.Visibility = Visibility.Collapsed;
            HeaderRim.Visibility = Visibility.Collapsed;
            PageTitle.FontSize = 26;
            PageTitle.Foreground = ThemeBrush("TextFillColorPrimaryBrush");
            PageSubtitle.Foreground = ThemeBrush("TextFillColorSecondaryBrush");
            StatusText.Foreground = ThemeBrush("TextFillColorSecondaryBrush");
        }
        else
        {
            if (sidebarGlass != null) { sidebarGlass.TintColor = p.SidebarFill; SidebarHost.Background = sidebarGlass; }
            SidebarHost.BorderBrush = new SolidColorBrush(p.EdgeSoft);
            SidebarSheen.Background = LiquidGlassVisuals.CreateReflection(p.IsDark);
            SidebarSheen.Visibility = Visibility.Visible;
            LogoDivider.BorderBrush = new SolidColorBrush(p.Divider);
            BrandTitle.Foreground = new SolidColorBrush(p.Ink);
            BrandSubtitle.Foreground = new SolidColorBrush(p.Muted);

            if (headerGlass != null) { headerGlass.TintColor = p.Fill; FloatingHeader.Background = headerGlass; }
            FloatingHeader.BorderBrush = LiquidGlassVisuals.CreateChromaticEdge(p.IsDark);
            FloatingHeader.CornerRadius = new CornerRadius(26);
            HeaderReflection.Background = LiquidGlassVisuals.CreateReflection(p.IsDark);
            HeaderReflection.Visibility = Visibility.Visible;
            HeaderGlintTop.Background = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = new Windows.Foundation.Point(180, 0),
                GradientOrigin = new Windows.Foundation.Point(180, 0),
                RadiusX = 145,
                RadiusY = 54,
                GradientStops =
                {
                    new GradientStop { Offset = 0.0, Color = p.Glint },
                    new GradientStop { Offset = 1.0, Color = Color.FromArgb(0, 255, 255, 255) }
                }
            };
            HeaderGlintTop.Visibility = Visibility.Visible;
            HeaderRim.BorderBrush = new SolidColorBrush(p.Rim);
            HeaderRim.Visibility = Visibility.Visible;
            PageTitle.FontSize = 18;
            PageTitle.Foreground = new SolidColorBrush(p.Ink);
            PageSubtitle.Foreground = new SolidColorBrush(p.Muted);
            StatusText.Foreground = new SolidColorBrush(p.Muted);
        }

        UpdateNavVisuals();

        var controlStroke = native ? ThemeBrush("ControlStrokeColorDefaultBrush") : new SolidColorBrush(p.EdgeSoft);
        var primaryText = native ? ThemeBrush("TextFillColorPrimaryBrush") : new SolidColorBrush(p.Ink);
        var secondaryText = native ? ThemeBrush("TextFillColorSecondaryBrush") : new SolidColorBrush(p.Muted);
        foreach (var (border, isSwatch) in themedBorders)
        {
            if (isSwatch) border.BorderBrush = controlStroke;
        }
        foreach (var handle in glassCards) handle.ApplyAppearance(native, p);
        foreach (var btn in primaryButtons) ApplyPrimaryButtonStyle(btn, p, native);
        foreach (var btn in secondaryButtons) ApplySecondaryButtonStyle(btn, p, native);
        foreach (var (text, muted) in themedTexts) text.Foreground = muted ? secondaryText : primaryText;

        var nativeAccent = ThemeBrush("AccentFillColorDefaultBrush") is SolidColorBrush scb ? scb.Color : p.PillTop;
        foreach (var trend in trends.Values) { trend.AccentColor = native ? nativeAccent : p.PillTop; trend.Redraw(); }
    }

    void UpdateNavVisuals()
    {
        bool native = IsNativeStyle;
        var p = palette;
        foreach (var item in navItems)
        {
            bool selected = item.Id == activePageId;
            if (native)
            {
                item.Pill.CornerRadius = new CornerRadius(6);
                item.Pill.Background = selected ? ThemeBrush("SubtleFillColorSecondaryBrush") : new SolidColorBrush(Colors.Transparent);
                item.Pill.BorderBrush = new SolidColorBrush(Colors.Transparent);
                item.Indicator.Background = ThemeBrush("AccentFillColorDefaultBrush");
                item.Indicator.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
                var fg = ThemeBrush("TextFillColorPrimaryBrush");
                item.Icon.Foreground = fg;
                item.Label.Foreground = fg;
                item.Label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                item.Icon.Opacity = selected ? 1.0 : 0.86;
            }
            else if (selected)
            {
                item.Pill.CornerRadius = new CornerRadius(10);
                item.Pill.Background = LiquidGlassVisuals.CreateSelectionPill(p);
                item.Pill.BorderBrush = new SolidColorBrush(p.Edge);
                item.Indicator.Visibility = Visibility.Collapsed;
                var fg = new SolidColorBrush(p.PillInk);
                item.Icon.Foreground = fg;
                item.Label.Foreground = fg;
                item.Label.FontWeight = FontWeights.SemiBold;
                item.Icon.Opacity = 1.0;
            }
            else
            {
                item.Pill.CornerRadius = new CornerRadius(10);
                item.Pill.Background = new SolidColorBrush(Colors.Transparent);
                item.Pill.BorderBrush = new SolidColorBrush(Colors.Transparent);
                item.Indicator.Visibility = Visibility.Collapsed;
                var fg = new SolidColorBrush(p.Ink);
                item.Icon.Foreground = fg;
                item.Label.Foreground = fg;
                item.Label.FontWeight = FontWeights.Medium;
                item.Icon.Opacity = 0.86;
            }
        }
    }

    static void ApplyPrimaryButtonStyle(C.Button button, LiquidGlassPalette p, bool native)
    {
        if (native)
        {
            button.Background = ThemeBrush("AccentFillColorDefaultBrush");
            button.Foreground = ThemeBrush("TextOnAccentFillColorPrimaryBrush");
            button.BorderBrush = ThemeBrush("ControlStrokeColorOnAccentDefaultBrush");
            button.BorderThickness = new Thickness(1);
            button.CornerRadius = new CornerRadius(4);
        }
        else
        {
            button.Background = LiquidGlassVisuals.CreateSelectionPill(p);
            button.Foreground = new SolidColorBrush(p.PillInk);
            button.BorderBrush = new SolidColorBrush(p.Edge);
            button.BorderThickness = new Thickness(1);
            button.CornerRadius = new CornerRadius(10);
        }
    }

    static void ApplySecondaryButtonStyle(C.Button button, LiquidGlassPalette p, bool native)
    {
        if (native)
        {
            button.Background = ThemeBrush("ControlFillColorDefaultBrush");
            button.Foreground = ThemeBrush("TextFillColorPrimaryBrush");
            button.BorderBrush = ThemeBrush("ControlStrokeColorDefaultBrush");
            button.BorderThickness = new Thickness(1);
            button.CornerRadius = new CornerRadius(4);
        }
        else
        {
            button.Background = new SolidColorBrush(p.FillSubtle);
            button.Foreground = new SolidColorBrush(p.Ink);
            button.BorderBrush = new SolidColorBrush(p.EdgeSoft);
            button.BorderThickness = new Thickness(1);
            button.CornerRadius = new CornerRadius(10);
        }
    }

    static M.Brush ThemeBrush(string key) => (M.Brush)X.Application.Current.Resources[key];

    C.TextBlock Text(string value, double size = 14, bool muted = false)
    {
        var text = new C.TextBlock
        {
            Text = value,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(muted ? palette.Muted : palette.Ink)
        };
        themedTexts.Add((text, muted));
        return text;
    }

    static C.Primitives.Popup? FindPopup(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is C.Primitives.Popup popup) return popup;
            var nested = FindPopup(child);
            if (nested != null) return nested;
        }
        return null;
    }

    static void ConfigureComboBox(C.ComboBox box)
    {
        void PinPopup()
        {
            if (FindPopup(box) is { } popup)
                popup.ShouldConstrainToRootBounds = true;
        }
        box.Loaded += (_, _) => PinPopup();
        box.DropDownOpened += (_, _) =>
        {
            PinPopup();
            SetCursor(LoadCursorW(IntPtr.Zero, new IntPtr(32512)));
        };
    }

    C.StackPanel Page(string id) { var panel = new C.StackPanel { Spacing = 0 }; pages[id] = panel; return panel; }

    static C.StackPanel Horizontal(params UIElement[] children)
    {
        var row = new C.StackPanel { Orientation = C.Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    static C.TextBlock CenteredButtonText(string text) => new()
    {
        Text = text,
        FontSize = 13.5,
        LineHeight = 16,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    C.Button Button(string key, Func<Task> action, bool primary = false)
    {
        var button = new C.Button
        {
            Content = CenteredButtonText(L.T(key)),
            Height = 34,
            Padding = new Thickness(16, 0, 16, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (primary) { ApplyPrimaryButtonStyle(button, palette, IsNativeStyle); primaryButtons.Add(button); }
        else { ApplySecondaryButtonStyle(button, palette, IsNativeStyle); secondaryButtons.Add(button); }
        LiquidGlassVisuals.AttachElasticHover(button, 1.03f, 0.97f);
        button.Click += async (_, _) => await Execute(action);
        return button;
    }

    C.Button Button(string key, Action action, bool primary = false) => Button(key, () => { action(); return Task.CompletedTask; }, primary);

    static C.ComboBox Choice(IEnumerable<object> values, double width = 190)
    {
        var box = new C.ComboBox { Width = width, MinHeight = 34, VerticalAlignment = VerticalAlignment.Center };
        ConfigureComboBox(box);
        foreach (var value in values) box.Items.Add(value);
        if (box.Items.Count > 0) box.SelectedIndex = 0;
        return box;
    }

    C.ToggleSwitch Switch(string name, bool value, Func<bool, Task> action, string? successMessage = null)
    {
        var toggle = new C.ToggleSwitch
        {
            IsOn = value,
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        C.ToolTipService.SetToolTip(toggle, L.T(name));
        AutomationProperties.SetName(toggle, L.T(name));
        toggle.Toggled += async (_, _) =>
        {
            if (updating) return;
            bool requested = toggle.IsOn;
            bool ok = await Execute(() => action(requested), successMessage);
            if (!ok)
            {
                bool wasUpdating = updating; updating = true;
                toggle.IsOn = !requested;
                updating = wasUpdating;
            }
        };
        return toggle;
    }

    C.Border Card(UIElement content, double padding = 16) => LiquidGlassVisuals.CreateCard(content, padding, palette, glassCards);

    C.Border Setting(string title, string? description, FrameworkElement control)
    {
        var grid = new C.Grid();
        grid.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new C.ColumnDefinition { Width = GridLength.Auto });
        var labels = new C.StackPanel { Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(Text(L.T(title)));
        if (description is "restartNeeded" or "performanceShortcut")
        {
            var desc = Text(L.T(description), 12, true);
            desc.Margin = new Thickness(0, 4, 0, 0);
            labels.Children.Add(desc);
        }
        grid.Children.Add(labels);
        C.Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return Card(grid);
    }

    void Section(C.StackPanel page, string key)
    {
        var title = Text(L.T(key), 14);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(2, 20, 0, 10);
        page.Children.Add(title);
    }

    void ShowPage(string id)
    {
        PageTitle.Text = L.T(id);
        PageSubtitle.Text = id == "monitor" ? L.T("live") : id == "lighting" ? "" : id == "display" ? L.T("profileNote") : id == "shortcuts" ? L.T("trayNote") : L.T("independent");
        PageContent.Content = pages[id];
    }

    void BuildMonitor()
    {
        var page = Page("monitor");
        var grid = new C.Grid { Margin = new Thickness(0, 0, 0, 10), ColumnSpacing = 12 };
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        string[] keys = ["CPU", "GPU", "memory"];
        for (int i = 0; i < keys.Length; i++)
        {
            var panel = new C.StackPanel();
            panel.Children.Add(Text(L.T(keys[i]), 14, true));
            var value = Text("—", 32);
            value.FontWeight = FontWeights.SemiBold;
            value.Margin = new Thickness(0, 8, 0, 4);
            readings[keys[i]] = value;
            panel.Children.Add(value);
            var trend = new Trend { Height = 50, Margin = new Thickness(0, 6, 0, 0) };
            trends[keys[i]] = trend;
            panel.Children.Add(trend);
            var card = Card(panel, 18);
            card.Margin = new Thickness(0);
            C.Grid.SetColumn(card, i);
            grid.Children.Add(card);
        }
        page.Children.Add(grid);

        var sensors = new C.Grid { RowSpacing = 12, ColumnSpacing = 12 };
        for (int c = 0; c < 3; c++) sensors.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 2; r++) sensors.RowDefinitions.Add(new C.RowDefinition { Height = GridLength.Auto });
        string[] sensorIds = ["cpuTemp", "gpuTemp", "gpuPower", "cpuFan", "gpuFan", "gpuClock"];
        for (int i = 0; i < sensorIds.Length; i++)
        {
            string id = sensorIds[i];
            var panel = new C.StackPanel { Margin = new Thickness(4, 4, 10, 4) };
            panel.Children.Add(Text(L.T(id), 12, true));
            var value = Text("—", 20);
            value.Margin = new Thickness(0, 5, 0, 0);
            readings[id] = value;
            panel.Children.Add(value);
            C.Grid.SetRow(panel, i / 3);
            C.Grid.SetColumn(panel, i % 3);
            sensors.Children.Add(panel);
        }
        page.Children.Add(Card(sensors));

        Section(page, "performance");
        ConfigureComboBox(modeChoice);
        foreach (var (id, code) in new[] { ("quiet", 2), ("balanced", 1), ("turbo", 3), ("full", 4) }) modeChoice.Items.Add(new Option(id, code));
        modeChoice.Width = 150;
        modeChoice.MinHeight = 34;
        modeChoice.SelectedIndex = -1;
        modeChoice.SelectionChanged += (_, _) => { if (!updating) performanceSelectionDirty = true; };
        page.Children.Add(Setting("performance", "performanceShortcut", Horizontal(modeChoice, Button("apply", ApplyPerformance, primary: true))));
        modeText.Margin = new Thickness(4, 2, 0, 10);
        modeText.FontSize = 12;
        modeText.Foreground = ThemeBrush("TextFillColorSecondaryBrush");
        themedTexts.Add((modeText, true));
        page.Children.Add(modeText);

        restorePerformanceSwitch = Switch("restorePerformance", true, enabled => SavePerformancePolicy(1, enabled));
        acFullSpeedSwitch = Switch("acFullSpeed", false, enabled => SavePerformancePolicy(2, enabled));
        C.ToolTipService.SetToolTip(acFullSpeedSwitch, L.T("acFullSpeedHint"));
        restorePerformanceSwitch.IsEnabled = acFullSpeedSwitch.IsEnabled = false;
        page.Children.Add(Setting("restorePerformance", null, restorePerformanceSwitch));
        page.Children.Add(Setting("acFullSpeed", null, acFullSpeedSwitch));

        ConfigureComboBox(gfxChoice);
        foreach (var (id, code) in new[] { ("hybrid", 0), ("direct", 1) }) gfxChoice.Items.Add(new Option(id, code));
        gfxChoice.Width = 150;
        gfxChoice.MinHeight = 34;
        gfxChoice.SelectedIndex = -1;
        gfxChoice.SelectionChanged += (_, _) => { if (!updating) graphicsSelectionDirty = true; };
        page.Children.Add(Setting("graphics", "restartNeeded", Horizontal(gfxChoice, Button("apply", async () =>
        {
            if (gfxChoice.SelectedItem is not Option selected) return;
            int mode = selected.Code;
            await Task.Run(() => firmware.SetGraphicsMode(mode));
            graphicsSelectionDirty = false;
            graphicsText.Text = L.F("pendingGraphics", L.T(mode == 1 ? "direct" : "hybrid"));
            await RestartAsync();
        }, primary: true))));
        graphicsText.Margin = new Thickness(4, 2, 0, 10);
        graphicsText.FontSize = 12;
        graphicsText.Foreground = ThemeBrush("TextFillColorSecondaryBrush");
        themedTexts.Add((graphicsText, true));
        page.Children.Add(graphicsText);
    }

    void BuildLighting()
    {
        var page = Page("lighting");
        saveLightingButton = new C.Button
        {
            Content = CenteredButtonText(L.T("saveLighting")),
            IsEnabled = false,
            Height = 34,
            Padding = new Thickness(16, 0, 16, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        ApplyPrimaryButtonStyle(saveLightingButton, palette, IsNativeStyle);
        primaryButtons.Add(saveLightingButton);
        LiquidGlassVisuals.AttachElasticHover(saveLightingButton, 1.03f, 0.97f);
        saveLightingAction = async () => await Execute(() => LightingOperation(SaveLighting), activeSoftwareLighting != null ? "softwareLightingSaved" : "lightingSaved");
        saveLightingButton.Click += async (_, _) => await saveLightingAction();
        var saveRow = new C.Grid { Margin = new Thickness(0, 0, 0, 12) };
        saveRow.Children.Add(saveLightingButton);
        page.Children.Add(saveRow);

        for (int area = 0; area < 3; area++)
        {
            int index = area;
            string id = new[] { "keyboard", "logo", "bar" }[area];
            var apply = new C.Button
            {
                Content = CenteredButtonText(L.T("apply")),
                Height = 34,
                Padding = new Thickness(16, 0, 16, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            ApplyPrimaryButtonStyle(apply, palette, IsNativeStyle);
            primaryButtons.Add(apply);
            LiquidGlassVisuals.AttachElasticHover(apply, 1.03f, 0.97f);
            lightApplyButtons.Add(apply);
            var dirty = new HashSet<string>();
            bool built = false, refreshingControls = false;
            bool draggingBright = false, draggingSpeed = false;
            Action? refreshControls = null;
            clearLightingDrafts.Add(dirty.Clear);
            void Changed(string field)
            {
                refreshControls?.Invoke();
                if (built && !updating)
                {
                    dirty.Add(field);
                    apply.IsEnabled = lightSwitches[index].IsOn;
                    Status(L.T("lightingParametersChanged"));
                }
            }

            var panel = new C.StackPanel();
            var titleRow = new C.Grid();
            titleRow.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new C.ColumnDefinition { Width = GridLength.Auto });
            var enable = Switch(id, true, on => LightingOperation(async () =>
            {
                if (index == 0) { await softwareLighting.Stop(); activeSoftwareLighting = null; keyboardPreviewChanged = true; }
                await lightingSession.Apply(() => lighting.Enable(index, on));
                saveLightingButton.IsEnabled = lightingSession.Pending;
                apply.IsEnabled = on;
            }), "lightingPreviewApplied");
            lightSwitches.Add(enable);
            var title = Text(L.T(id), 16);
            title.FontWeight = FontWeights.SemiBold;
            titleRow.Children.Add(title);
            C.Grid.SetColumn(enable, 1);
            titleRow.Children.Add(enable);
            panel.Children.Add(titleRow);

            var choices = area == 0
                ? new[] { new LightEffect("screenSync", -1), new LightEffect("audioSync", -2), new LightEffect("soft", -3), new LightEffect("rainbow", 7), new LightEffect("trigger", 5), new LightEffect("wavelet", 3), new LightEffect("colorwave", 6), new LightEffect("firefly", 10), new LightEffect("snake", 8), new LightEffect("wave", 1), new LightEffect("breath", 2), new LightEffect("keep", 9) }
                : area == 1
                    ? new[] { new LightEffect("keep", 9), new LightEffect("breath", 2), new LightEffect("gradient", 3), new LightEffect("linked", 4), new LightEffect("linkedBar", 5) }
                    : new[] { new LightEffect("keep", 9), new LightEffect("breath", 2), new LightEffect("gradient", 3), new LightEffect("linked", 4) };
            var effect = Choice(choices, 210);
            effect.SelectedIndex = area == 0 ? choices.Length - 1 : 0;
            lightEffectChoices.Add(effect);

            var bright = new C.Slider { Minimum = 0, Maximum = 3, Value = 2, StepFrequency = 1, SnapsTo = C.Primitives.SliderSnapsTo.StepValues, Width = 160, VerticalAlignment = VerticalAlignment.Center };
            var speed = new C.Slider { Minimum = 1, Maximum = 4, Value = 2, StepFrequency = 1, SnapsTo = C.Primitives.SliderSnapsTo.StepValues, Width = 160, VerticalAlignment = VerticalAlignment.Center };
            bright.PointerPressed += (_, _) => draggingBright = true;
            bright.PointerCaptureLost += (_, _) => draggingBright = false;
            bright.PointerReleased += (_, _) => draggingBright = false;
            speed.PointerPressed += (_, _) => draggingSpeed = true;
            speed.PointerCaptureLost += (_, _) => draggingSpeed = false;
            speed.PointerReleased += (_, _) => draggingSpeed = false;

            var direction = Choice(new[] { new Option("right", 1), new Option("left", 0) }, 160);
            var audio = Choice(new[] { L.T("speaker"), L.T("microphone") }, 160);
            C.StackPanel? audioRow = null;

            effect.SelectionChanged += (_, _) => Changed("effect");
            direction.SelectionChanged += (_, _) => Changed("direction");
            bright.ValueChanged += (_, _) => Changed("brightness");
            speed.ValueChanged += (_, _) => Changed("speed");

            D.Color color = D.Color.FromArgb(0, 120, 212);
            if (area == 0 && preferences.SoftwareLighting is { } saved && choices.Any(choice => choice.Id == saved.Effect))
            {
                effect.SelectedItem = choices.Single(choice => choice.Id == saved.Effect);
                bright.Value = Math.Clamp(saved.Brightness, 0, 3);
                speed.Value = Math.Clamp(saved.Speed, 1, 4);
                audio.SelectedIndex = saved.Microphone ? 1 : 0;
                color = D.Color.FromArgb(saved.Argb);
            }

            var swatch = new C.Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), BorderBrush = ThemeBrush("ControlStrokeColorDefaultBrush"), VerticalAlignment = VerticalAlignment.Center };
            themedBorders.Add((swatch, true));
            var colorLabelText = new C.TextBlock { FontSize = 13.5, LineHeight = 16, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, VerticalAlignment = VerticalAlignment.Center };
            var colorButton = new C.Button
            {
                Height = 34,
                Padding = new Thickness(12, 0, 14, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Content = Horizontal(swatch, colorLabelText)
            };
            ApplySecondaryButtonStyle(colorButton, palette, IsNativeStyle);
            secondaryButtons.Add(colorButton);
            void ColorLabel()
            {
                swatch.Background = new SolidColorBrush(Color.FromArgb(255, color.R, color.G, color.B));
                colorLabelText.Text = $"{L.T("colorPicker")} · #{color.R:X2}{color.G:X2}{color.B:X2}";
            }
            effect.SelectionChanged += (_, _) =>
            {
                if (built && !updating && (effect.SelectedItem as LightEffect)?.Code < 0)
                {
                    color = D.Color.FromArgb(preferences.SoftwareLighting?.Argb ?? D.Color.White.ToArgb());
                    ColorLabel();
                    Changed("color");
                }
            };
            colorButton.Click += async (_, _) =>
            {
                var picked = await PickColorAsync(color);
                if (picked is { } chosen) { color = chosen; ColorLabel(); Changed("color"); }
            };
            ColorLabel();

            var effectRow = new C.StackPanel { Orientation = C.Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
            var effectLabel = Text(L.T("effect")); effectLabel.Width = 100;
            effectRow.Children.Add(effectLabel);
            effectRow.Children.Add(effect);
            panel.Children.Add(effectRow);

            var colorRow = new C.StackPanel { Orientation = C.Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
            var colorLabel = Text(L.T("color")); colorLabel.Width = 100;
            colorRow.Children.Add(colorLabel);
            colorRow.Children.Add(colorButton);
            panel.Children.Add(colorRow);

            if (area == 0)
            {
                keyboardBrightness = bright;
                keyboardAudioSource = audio;
                setKeyboardColor = value => { color = value; ColorLabel(); Changed("color"); };
                foreach (var (label, control) in new (string, UIElement)[] { ("brightness", bright), ("speed", speed), ("direction", direction) })
                {
                    var row = new C.StackPanel { Orientation = C.Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
                    var lbl = Text(L.T(label)); lbl.Width = 100;
                    row.Children.Add(lbl);
                    row.Children.Add(control);
                    panel.Children.Add(row);
                }
                audioRow = new C.StackPanel
                {
                    Orientation = C.Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 10, 0, 0),
                    Visibility = ((LightEffect)effect.SelectedItem).Id == "audioSync" ? Visibility.Visible : Visibility.Collapsed
                };
                var audioLabel = Text(L.T("audioSource")); audioLabel.Width = 100;
                audioRow.Children.Add(audioLabel);
                audioRow.Children.Add(audio);
                panel.Children.Add(audioRow);
                effect.SelectionChanged += (_, _) => { audioRow.Visibility = (effect.SelectedItem as LightEffect)?.Id == "audioSync" ? Visibility.Visible : Visibility.Collapsed; };
                audio.SelectionChanged += (_, _) => Changed("audio");
                readSoftwareLighting = () => ((LightEffect)effect.SelectedItem).Code < 0
                    ? new(((LightEffect)effect.SelectedItem).Id, color.ToArgb(), (int)bright.Value, (int)speed.Value, audio.SelectedIndex == 1, (displays.SelectedItem as DisplayTarget)?.DeviceId)
                    : null;
            }

            async Task RunApply()
            {
                if (!enable.IsOn) return;
                apply.IsEnabled = false;
                bool ok = await Execute(() => LightingOperation(async () =>
                {
                    var selected = effect.SelectedItem as LightEffect ?? throw new InvalidOperationException(L.T("selectLightingEffect"));
                    if (index == 0)
                    {
                        await softwareLighting.Stop();
                        activeSoftwareLighting = readSoftwareLighting?.Invoke();
                        keyboardPreviewChanged = true;
                        await lightingSession.Apply(() => activeSoftwareLighting is { } preset
                            ? StartSoftwareLighting(preset)
                            : lighting.Keyboard((byte)selected.Code, (int)bright.Value, (int)speed.Value, color, ((Option)direction.SelectedItem).Code));
                    }
                    else await lightingSession.Apply(() => lighting.Accent(index == 1, (byte)selected.Code, color));
                    saveLightingButton.IsEnabled = lightingSession.Pending;
                    dirty.Clear();
                }), "lightingPreviewApplied");
                if (!ok) apply.IsEnabled = enable.IsOn;
            }
            lightApplyActions.Add(RunApply);
            apply.Click += async (_, _) => await RunApply();

            var actions = Horizontal(apply);
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            actions.Margin = new Thickness(0, 16, 0, 0);
            panel.Children.Add(actions);
            page.Children.Add(Card(panel, 20));

            lightingBindings.Add(state =>
            {
                if (effect.IsDropDownOpen || direction.IsDropDownOpen || audio.IsDropDownOpen) return;
                var config = state.Config;
                var preset = index == 0 && config[5] == 0 && softwareLighting.Running ? activeSoftwareLighting : null;
                int code; D.Color actualColor;
                bool changed = false;
                if (index == 0)
                {
                    code = preset?.Effect switch { "screenSync" => -1, "audioSync" => -2, "soft" => -3, _ => config[5] == 11 ? 9 : config[5] };
                    int Channel(byte value) => value == 127 ? 255 : Math.Min(255, value * 2);
                    actualColor = preset != null ? D.Color.FromArgb(preset.Argb) : D.Color.FromArgb(Channel(config[18]), Channel(config[19]), Channel(config[20]));
                    double targetBright = preset != null ? Math.Round(preset.Brightness * config[8] / 3.0) : config[8];
                    if (!dirty.Contains("brightness") && !draggingBright && Math.Abs(bright.Value - targetBright) > 0.01) { bright.Value = targetBright; changed = true; }
                    double targetSpeed = Math.Clamp(preset?.Speed ?? config[9], 1, 4);
                    if (!dirty.Contains("speed") && !draggingSpeed && Math.Abs(speed.Value - targetSpeed) > 0.01) { speed.Value = targetSpeed; changed = true; }
                    var targetDir = direction.Items.Cast<Option>().FirstOrDefault(option => option.Code == config[7]);
                    if (!dirty.Contains("direction") && !Equals(direction.SelectedItem, targetDir)) { direction.SelectedItem = targetDir; changed = true; }
                    int targetAudio = preset?.Microphone == true ? 1 : 0;
                    if (!dirty.Contains("audio") && preset != null && audio.SelectedIndex != targetAudio) { audio.SelectedIndex = targetAudio; changed = true; }
                }
                else
                {
                    var mode = index == 1 ? state.Logo : state.Bar;
                    var rgb = index == 1 ? state.LogoColor : state.BarColor;
                    int linked = index == 1 ? (config[12] >> 6) & 3 : (config[12] & 4) == 0 ? 0 : 1;
                    code = linked == 0 ? 4 : index == 1 && linked == 2 ? 5 : mode[5] == 1 ? 9 : mode[5];
                    actualColor = D.Color.FromArgb(rgb[6], rgb[7], rgb[8]);
                }
                var targetEffect = choices.FirstOrDefault(choice => choice.Code == code);
                if (!dirty.Contains("effect") && !Equals(effect.SelectedItem, targetEffect)) { effect.SelectedItem = targetEffect; changed = true; }
                if (!dirty.Contains("color") && (color.R != actualColor.R || color.G != actualColor.G || color.B != actualColor.B)) { color = actualColor; ColorLabel(); changed = true; }
                bool previouslyEnabled = enable.IsOn;
                bool targetEnabled = Lighting.AreaEnabled(config[12], index);
                if (previouslyEnabled != targetEnabled) { enable.IsOn = targetEnabled; changed = true; }
                if (!targetEnabled && apply.IsEnabled) apply.IsEnabled = false;
                else if (targetEnabled && !previouslyEnabled && !apply.IsEnabled) apply.IsEnabled = true;
                if (changed) refreshControls?.Invoke();
            });

            refreshControls = () =>
            {
                if (refreshingControls) return;
                refreshingControls = true;
                try
                {
                    int code = (effect.SelectedItem as LightEffect)?.Code ?? 0;
                    bool on = enable.IsOn;
                    string directionLabel = code == 7 ? "clockwise" : "right";
                    if (direction.Items[0] is Option first && first.Id != directionLabel)
                    {
                        int selectedDirection = (direction.SelectedItem as Option)?.Code ?? 1;
                        bool wasUpdating = updating; updating = true;
                        try
                        {
                            direction.Items.Clear();
                            direction.Items.Add(new Option(directionLabel, 1));
                            direction.Items.Add(new Option(code == 7 ? "counterclockwise" : "left", 0));
                            direction.SelectedItem = direction.Items.Cast<Option>().First(option => option.Code == selectedDirection);
                        }
                        finally { updating = wasUpdating; }
                    }
                    effect.IsEnabled = on;
                    bright.IsEnabled = on;
                    colorButton.IsEnabled = on && (index == 0 ? code is 2 or 9 or -2 or -3 : code is 9 or 2);
                    speed.IsEnabled = on && index == 0 && code is 1 or 2 or 3 or 6 or 7 or 8 or -3;
                    direction.IsEnabled = on && index == 0 && code is 1 or 6 or 7;
                    audio.IsEnabled = on && index == 0 && code == -2;
                    if (!on) apply.IsEnabled = false;
                }
                finally { refreshingControls = false; }
            };

            lightingControlStates.Add(() => new()
            {
                ["effect"] = effect.IsEnabled,
                ["brightness"] = bright.IsEnabled,
                ["color"] = colorButton.IsEnabled,
                ["speed"] = speed.IsEnabled,
                ["direction"] = direction.IsEnabled,
                ["audio"] = audio.IsEnabled
            });
            enable.Toggled += (_, _) => refreshControls();
            built = true;
            refreshControls();
        }
    }

    async Task<D.Color?> PickColorAsync(D.Color initial)
    {
        var picker = new C.ColorPicker
        {
            Color = Color.FromArgb(255, initial.R, initial.G, initial.B),
            IsAlphaEnabled = false,
            IsColorSliderVisible = true,
            IsColorChannelTextInputVisible = true,
            IsHexInputVisible = true
        };
        var dialog = new C.ContentDialog
        {
            Title = L.T("colorPicker"),
            Content = picker,
            PrimaryButtonText = L.T("apply"),
            CloseButtonText = "✕",
            DefaultButton = C.ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dialog.ShowAsync() == C.ContentDialogResult.Primary)
        {
            var c = picker.Color;
            return D.Color.FromArgb(255, c.R, c.G, c.B);
        }
        return null;
    }

    async Task LightingOperation(Func<Task> action)
    {
        await lightingUiGate.WaitAsync();
        SetChildrenEnabled(pages["lighting"], false);
        try { await action(); }
        finally { SetChildrenEnabled(pages["lighting"], true); lightingUiGate.Release(); }
    }

    Task StartSoftwareLighting(SoftwareLightingPreset preset)
    {
        string? screen = DisplayControl.Displays().FirstOrDefault(display => display.DeviceId == preset.DisplayId)?.GdiName;
        return softwareLighting.Start(preset.Effect, D.Color.FromArgb(preset.Argb), Math.Clamp(preset.Brightness, 0, 3) / 3.0, Math.Clamp(preset.Speed, 1, 4), preset.Microphone, screen);
    }

    async Task SaveLighting()
    {
        var preset = activeSoftwareLighting;
        try
        {
            await softwareLighting.Stop();
            await lightingSession.Save();
            if (keyboardPreviewChanged || preset != null) preferences.SoftwareLighting = preset;
            preferences.Save();
            keyboardPreviewChanged = false;
            saveLightingButton!.IsEnabled = false;
            foreach (var clear in clearLightingDrafts) clear();
            ResetLightApplyButtons();
        }
        finally
        {
            if (preset != null)
                try { await StartSoftwareLighting(preset); activeSoftwareLighting = preset; }
                catch { activeSoftwareLighting = null; throw; }
        }
    }

    void ResetLightApplyButtons() { for (int i = 0; i < lightApplyButtons.Count; i++) lightApplyButtons[i].IsEnabled = lightSwitches[i].IsOn; }

    async Task ResumeSavedSoftwareLighting()
    {
        if (preferences.SoftwareLighting is not { Effect: "screenSync" or "audioSync" or "soft" } preset) return;
        try
        {
            await LightingOperation(async () =>
            {
                if (softwareLighting.Running || lightingSession.Pending || !Lighting.AreaEnabled((await lighting.ReadConfig())[12], 0)) return;
                if (keyboardBrightness != null) { updating = true; keyboardBrightness.Value = Math.Clamp(preset.Brightness, 0, 3); updating = false; }
                await StartSoftwareLighting(preset);
                activeSoftwareLighting = preset;
            });
        }
        catch (Exception ex) { Store.Log("Saved software lighting: " + ex); Status(L.Error(ex), true); }
    }

    void BuildDisplay()
    {
        var page = Page("display");
        ConfigureComboBox(displays);
        displays.Width = 350;
        displays.MinHeight = 34;
        displays.SelectionChanged += (_, _) => UpdateProfile();
        page.Children.Add(Setting("displayTarget", null, displays));

        eyeSwitch = Switch("eye", false, on => { displayControl.Eye(Display, on, preferences.Warmth); return Task.CompletedTask; });
        page.Children.Add(Setting("eye", "eyeDescription", eyeSwitch));

        var warmth = new C.Slider { Minimum = 0, Maximum = 100, Value = preferences.Warmth, Width = 300, TickFrequency = 10, VerticalAlignment = VerticalAlignment.Center };
        warmth.ValueChanged += (_, _) => { preferences.Warmth = (int)warmth.Value; warmthTimer.Stop(); warmthTimer.Start(); };
        page.Children.Add(Setting("warmth", null, warmth));

        overdriveSwitch = Switch("overdrive", false, on => Task.Run(() => firmware.SetOverdrive(on)));
        page.Children.Add(Setting("overdrive", "overdriveDescription", overdriveSwitch));

        Section(page, "profiles");
        var panel = new C.StackPanel();
        ConfigureComboBox(profileChoice);
        profileChoice.Width = 420;
        profileChoice.MinHeight = 34;
        profileChoice.HorizontalAlignment = HorizontalAlignment.Left;
        foreach (var path in DisplayControl.Profiles()) profileChoice.Items.Add(new Profile(path));
        if (profileChoice.Items.Count > 0) profileChoice.SelectedIndex = 0;
        panel.Children.Add(profileChoice);

        profileText.Margin = new Thickness(0, 12, 0, 16);
        profileText.TextWrapping = TextWrapping.Wrap;
        profileText.Foreground = ThemeBrush("TextFillColorSecondaryBrush");
        themedTexts.Add((profileText, true));
        panel.Children.Add(profileText);

        panel.Children.Add(Horizontal(
            Button("apply", () =>
            {
                var display = Display;
                RememberProfile(display);
                displayControl.Dispose();
                bool wasUpdating = updating; updating = true;
                eyeSwitch.IsOn = false;
                updating = wasUpdating;
                DisplayControl.ApplyProfile(display, ((Profile)profileChoice.SelectedItem).Path);
                UpdateProfile();
            }, primary: true),
            Button("restore", () =>
            {
                if (preferences.ColorBackups.TryGetValue(Display.DeviceId, out var snapshot)) snapshot.Restore();
                else if (preferences.OriginalProfiles.TryGetValue(Display.DeviceId, out var profile) && !string.IsNullOrEmpty(profile)) DisplayControl.ApplyProfile(Display, ProfilePath(profile));
                else throw new InvalidOperationException(L.T("noOriginalProfile"));
                UpdateProfile();
            }),
            Button("systemColor", () => Process.Start(new ProcessStartInfo("colorcpl.exe") { UseShellExecute = true }))
        ));
        page.Children.Add(Card(panel, 20));
        displayControls.AddRange([eyeSwitch, warmth]);
        displayContainers.Add(panel);
        _ = RefreshDisplaysAsync();
    }

    void BuildShortcuts()
    {
        var page = Page("shortcuts");
        fnSwitch = Switch("fnLock", false, locked => Task.Run(() => firmware.SetFnLocked(locked)));
        winSwitch = Switch("winLock", false, locked => Task.Run(() => firmware.SetWinLocked(locked)));
        page.Children.Add(Setting("fnLock", "fnLockNote", fnSwitch));
        page.Children.Add(Setting("winLock", "winLockNote", winSwitch));

        Section(page, "captureF7");
        page.Children.Add(Setting("captureF7", null, Switch("captureF7", preferences.CaptureF7, on => { preferences.CaptureF7 = on; preferences.Save(); return Task.CompletedTask; })));

        string[] ids = ["copilot", "toggleEye", "launchProgram", "nothing"];
        var action = Choice(ids.Select((id, i) => new Option(id, i)), 270);
        int selected = Array.IndexOf(ids, preferences.F7Action);
        action.SelectedIndex = selected >= 0 ? selected : 0;
        preferences.F7Action = ids[action.SelectedIndex];
        action.SelectionChanged += (_, _) => { preferences.F7Action = ((Option)action.SelectedItem).Id; preferences.Save(); };
        page.Children.Add(Setting("action", null, action));

        var path = new C.TextBox { Text = preferences.Program, Width = 330, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center };
        path.TextChanged += (_, _) => { preferences.Program = path.Text; preferences.Save(); };
        page.Children.Add(Setting("program", null, Horizontal(path, Button("browse", async () =>
        {
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, hwnd);
            picker.FileTypeFilter.Add(".exe");
            picker.FileTypeFilter.Add(".lnk");
            var file = await picker.PickSingleFileAsync();
            if (file != null) path.Text = file.Path;
        }))));

        Section(page, "background");
        page.Children.Add(Setting("startup", null, Switch("startup", StartupTask.Enabled, enabled => { StartupTask.Set(enabled); return Task.CompletedTask; })));
    }

    void BuildSettings()
    {
        var page = Page("settings");
        (string Key, string Value)[] themeOptions =
        [
            ("themeAuto", "auto"),
            ("themeNative", "native"),
            ("themePurple", "purple"),
            ("themeBlue", "blue"),
            ("themePink", "pink"),
            ("themeRed", "red"),
            ("themeOrange", "orange"),
            ("themeYellow", "yellow"),
            ("themeGreen", "green"),
            ("themeGraphite", "graphite")
        ];
        var themeChoice = Choice(themeOptions.Select((item, i) => new Option(item.Key, i)), 240);
        int selectedTheme = Array.FindIndex(themeOptions, item => item.Value.Equals(preferences.ThemeStyle, StringComparison.OrdinalIgnoreCase));
        themeChoice.SelectedIndex = selectedTheme >= 0 ? selectedTheme : 0;
        themeChoice.SelectionChanged += (_, _) =>
        {
            if (themeChoice.SelectedItem is not Option opt) return;
            preferences.ThemeStyle = themeOptions[opt.Code].Value;
            preferences.Save();
            ApplyThemeToDynamicElements();
        };
        page.Children.Add(Setting("themeStyle", null, themeChoice));
        page.Children.Add(Setting("language", "automaticLanguage", Text(L.Language == "zh-CN" ? "简体中文" : L.Language == "zh-TW" ? "繁體中文" : L.Language == "ja" ? "日本語" : "English")));

        Section(page, "connections");
        firmwareText.Foreground = ThemeBrush("TextFillColorPrimaryBrush");
        lightingText.Foreground = ThemeBrush("TextFillColorPrimaryBrush");
        themedTexts.Add((firmwareText, false));
        themedTexts.Add((lightingText, false));
        page.Children.Add(Setting("firmware", null, firmwareText));
        page.Children.Add(Setting("lighting", null, lightingText));

        var actions = Horizontal(
            Button("refresh", InitializeHardware),
            Button("diagnostics", async () => { string path = await Diagnostics.Write(); Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }),
            Button("logs", () => Process.Start(new ProcessStartInfo(Store.Root) { UseShellExecute = true }))
        );
        actions.Margin = new Thickness(0, 12, 0, 12);
        page.Children.Add(actions);

        if (!HardwareClient.Installed)
        {
            page.Children.Add(Setting("installService", "serviceNote", Button("installService", async () =>
            {
                var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--install-service --owner-sid " + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value) { UseShellExecute = true, Verb = "runas" });
                if (process != null) await process.WaitForExitAsync();
                if (!HardwareClient.Installed) throw new IOException("Service install failed.");
                await InitializeHardware();
            })));
        }

        Section(page, "about");
        var about = new C.StackPanel();
        about.Children.Add(Text($"SukaControl {Store.Version}"));
        var author = new C.HyperlinkButton
        {
            Content = "SuzukiNatsume",
            NavigateUri = new Uri("https://github.com/SuzukiNatsume"),
            Padding = new Thickness(0),
            Margin = new Thickness(0, 6, 0, 0)
        };
        about.Children.Add(author);
        page.Children.Add(Card(about));
    }

    async Task InitializeHardware()
    {
        try { await Task.Run(firmware.Connect); firmwareText.Text = L.T("connected"); } catch (Exception ex) { firmwareText.Text = L.Error(ex); }
        try
        {
            await Task.Run(lighting.Detect);
            var config = await lighting.ReadConfig();
            bool wasUpdating = updating; updating = true;
            try { for (int i = 0; i < 3; i++) lightSwitches[i].IsOn = Lighting.AreaEnabled(config[12], i); }
            finally { updating = wasUpdating; }
            lightingText.Text = L.T("connected");
        }
        catch (Exception ex) { lightingText.Text = L.Error(ex); }

        await UpdateModes();
        await PollKeys();
        await Poll();
        Status(L.T("ready"));
        await ResumeSavedSoftwareLighting();
        hardwareReady.TrySetResult();
    }

    async Task UpdateModes()
    {
        try
        {
            var values = await Task.Run(() => (mode: firmware.Performance(), od: firmware.Overdrive(), graphics: firmware.GraphicsMode()));
            updating = true;
            UpdatePerformanceReadback(values.mode);
            int targetGfx = values.graphics is 0 or 1 ? values.graphics : -1;
            if (!graphicsSelectionDirty && !gfxChoice.IsDropDownOpen && gfxChoice.SelectedIndex != targetGfx) gfxChoice.SelectedIndex = targetGfx;
            if (overdriveSwitch != null && overdriveSwitch.IsOn != values.od) overdriveSwitch.IsOn = values.od;
        }
        catch (Exception ex) { modeText.Text = L.Error(ex); }
        finally { updating = false; }
    }

    async Task PollKeys()
    {
        if (keyPolling || exiting || !HardwareClient.Installed) return;
        keyPolling = true;
        try
        {
            var reply = await Task.Run(() => HardwareClient.Send(new(0x40)));
            if (!reply.Ok || reply.Keys == null) return;
            var state = reply.Keys;
            updating = true;
            if (lightingUiGate.CurrentCount != 0 && reply.Lights is { } lights)
                foreach (var bind in lightingBindings) bind(lights);
            if (!policySaving && reply.Policy is { } policy && restorePerformanceSwitch != null && acFullSpeedSwitch != null)
            {
                if (restorePerformanceSwitch.IsOn != policy.RestoreOnStartup) restorePerformanceSwitch.IsOn = policy.RestoreOnStartup;
                if (acFullSpeedSwitch.IsOn != policy.FullSpeedOnAC) acFullSpeedSwitch.IsOn = policy.FullSpeedOnAC;
                if (!restorePerformanceSwitch.IsEnabled) restorePerformanceSwitch.IsEnabled = true;
                if (!acFullSpeedSwitch.IsEnabled) acFullSpeedSwitch.IsEnabled = true;
            }
            if (state.PerformanceMode > 0) UpdatePerformanceReadback(state.PerformanceMode);
            if (fnSwitch != null && fnSwitch.IsOn != state.FnLocked) fnSwitch.IsOn = state.FnLocked;
            if (winSwitch != null && winSwitch.IsOn != state.WinLocked) winSwitch.IsOn = state.WinLocked;
        }
        catch (Exception ex) { Store.Log("Key state: " + ex.Message); }
        finally { updating = false; keyPolling = false; }
    }

    public Task RunF7() => F7();

    async Task SavePerformancePolicy(byte option, bool enabled)
    {
        policySaving = true;
        restorePerformanceSwitch!.IsEnabled = acFullSpeedSwitch!.IsEnabled = false;
        try
        {
            var reply = await Task.Run(() => HardwareClient.Send(new(0x43, true, option, enabled ? (byte)1 : (byte)0)));
            if (!reply.Ok) throw new IOException(reply.Error);
        }
        finally { policySaving = false; restorePerformanceSwitch.IsEnabled = acFullSpeedSwitch.IsEnabled = true; }
        await UpdateModes();
    }

    void UpdatePerformanceReadback(int mode)
    {
        int targetIndex = mode switch { 2 => 0, 1 => 1, 3 => 2, 4 => 3, _ => -1 };
        if (!performanceSelectionDirty && !modeChoice.IsDropDownOpen && modeChoice.SelectedIndex != targetIndex)
            modeChoice.SelectedIndex = targetIndex;
        string label = L.T(mode switch { 2 => "quiet", 1 => "balanced", 3 => "turbo", 4 => "full", _ => "unavailable" });
        if (modeText.Text != label) modeText.Text = label;
    }

    async Task Poll()
    {
        if (polling || exiting) return;
        polling = true;
        try
        {
            var s = await Task.Run(() => telemetry.Read(firmware));
            string Value(double? value, string unit) => value is null ? "—" : $"{value:0.#} {unit}";
            foreach (var (key, value) in new (string, double?)[] { ("CPU", s.Cpu), ("GPU", s.GpuUsage), ("memory", s.Memory) })
            {
                readings[key].Text = Value(value, "%");
                trends[key].Add(value);
            }
            readings["cpuTemp"].Text = Value(s.CpuTemp, "°C");
            readings["gpuTemp"].Text = Value(s.GpuTemp, "°C");
            readings["gpuPower"].Text = Value(s.GpuPower, "W");
            readings["gpuClock"].Text = Value(s.GpuClock, "MHz");
            readings["cpuFan"].Text = Value(s.CpuFan, "RPM");
            readings["gpuFan"].Text = Value(s.GpuFan, "RPM");
            if (++ticks % 5 == 0) await UpdateModes();
        }
        catch (Exception ex) { Status(L.Error(ex), true); }
        finally { polling = false; }
    }

    async Task F7() => await Execute(async () =>
    {
        switch (preferences.F7Action)
        {
            case "copilot":
                using (var protocol = Registry.ClassesRoot.OpenSubKey("ms-copilot"))
                    Process.Start(new ProcessStartInfo(protocol != null ? "ms-copilot:" : "https://copilot.microsoft.com/") { UseShellExecute = true });
                break;
            case "toggleEye": ToggleEye(); break;
            case "launchProgram":
                if (!File.Exists(preferences.Program)) { Status(L.T("chooseProgram"), true); return; }
                Process.Start(new ProcessStartInfo(preferences.Program) { UseShellExecute = true });
                break;
        }
    });

    async Task ApplyPerformance()
    {
        if (modeChoice.SelectedItem is not Option selected) return;
        int mode = selected.Code;
        await Task.Run(() => firmware.SetPerformance(mode));
        performanceSelectionDirty = false;
        await UpdateModes();
    }

    internal async Task<Dictionary<string, object?>> TestPerformanceUI()
    {
        var result = new Dictionary<string, object?>();
        int before = await Task.Run(firmware.Performance);
        try
        {
            int target = before == 2 ? 1 : 2;
            modeChoice.SelectedItem = modeChoice.Items.Cast<Option>().Single(option => option.Code == target);
            await ApplyPerformance();
            int actual = await Task.Run(firmware.Performance);
            result["before"] = before; result["requested"] = target; result["actual"] = actual;
            result["passed"] = actual == target;
        }
        catch (Exception ex) { result["passed"] = false; result["error"] = ex.ToString(); }
        finally
        {
            await Task.Run(() => firmware.SetPerformance(before));
            performanceSelectionDirty = false;
            await UpdateModes();
            result["restored"] = await Task.Run(firmware.Performance) == before;
        }
        return result;
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadCursorW(IntPtr instance, IntPtr cursorName);
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr cursor);

    void ToggleEye()
    {
        displayControl.Eye(Display, !displayControl.EyeEnabled, preferences.Warmth);
        if (eyeSwitch != null) { bool wasUpdating = updating; updating = true; eyeSwitch.IsOn = displayControl.EyeEnabled; updating = wasUpdating; }
    }

    void RememberProfile(DisplayTarget display)
    {
        if (!preferences.ColorBackups.ContainsKey(display.DeviceId)) preferences.ColorBackups[display.DeviceId] = ColorSnapshot.Capture(display);
        if (!preferences.OriginalProfiles.ContainsKey(display.DeviceId)) preferences.OriginalProfiles[display.DeviceId] = DisplayControl.CurrentProfile(display);
        preferences.Save();
    }

    static string ProfilePath(string profile) => Path.IsPathRooted(profile) ? profile : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers", "color", profile);

    async void UpdateProfile()
    {
        if (displays.SelectedItem is not DisplayTarget display) { profileText.Text = L.T("unavailable"); return; }
        try
        {
            string current = await Task.Run(() => DisplayControl.CurrentProfile(display));
            if (displays.SelectedItem is DisplayTarget latest && latest.DeviceId == display.DeviceId)
                profileText.Text = L.F("currentProfile", current.Length > 0 ? current : L.T("systemDefault"));
        }
        catch (Exception ex) { Store.Log("Profile read: " + ex.Message); }
    }

    async Task RestartAsync()
    {
        var dialog = new C.ContentDialog
        {
            Title = L.T("restart"),
            Content = L.T("restartConfirm"),
            PrimaryButtonText = L.T("restart"),
            CloseButtonText = "✕",
            DefaultButton = C.ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dialog.ShowAsync() == C.ContentDialogResult.Primary)
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
    }

    public void Restore()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter presenter && presenter.State == OverlappedPresenterState.Minimized)
            presenter.Restore();
        Activate();
        SetForegroundWindow(hwnd);
        if (initialized)
        {
            StartForegroundTimers();
            _ = Poll();
            _ = PollKeys();
        }
    }

    internal void SelectPage(string id)
    {
        if (!pages.ContainsKey(id)) return;
        activePageId = id;
        UpdateNavVisuals();
        ShowPage(id);
    }

    async Task CloseToTray()
    {
        if (closingPreview) return;
        closingPreview = true;
        ShellGrid.IsHitTestVisible = false;
        try
        {
            if (!await Execute(CancelTemporaryLighting, "lightingPreviewEnded")) return;
            StopForegroundTimers();
            AppWindow.Hide();
        }
        finally { closingPreview = false; ShellGrid.IsHitTestVisible = true; }
    }

    Task RevertLighting() => LightingOperation(async () =>
    {
        await softwareLighting.Stop(); activeSoftwareLighting = null; keyboardPreviewChanged = false;
        await lightingSession.Revert();
        foreach (var clear in clearLightingDrafts) clear();
        if (saveLightingButton != null) saveLightingButton.IsEnabled = false;
        ResetLightApplyButtons();
    });

    Task CancelTemporaryLighting() => LightingOperation(async () =>
    {
        if (lightingSession.Pending)
        {
            await softwareLighting.Stop(); activeSoftwareLighting = null; keyboardPreviewChanged = false;
            await lightingSession.Revert();
            if (preferences.SoftwareLighting is { Effect: "screenSync" or "audioSync" or "soft" } saved && Lighting.AreaEnabled((await lighting.ReadConfig())[12], 0))
            {
                try { await StartSoftwareLighting(saved); activeSoftwareLighting = saved; }
                catch (Exception ex) { Store.Log("Resume saved lighting after preview: " + ex); }
            }
        }
        foreach (var clear in clearLightingDrafts) clear();
        if (saveLightingButton != null) saveLightingButton.IsEnabled = false;
        ResetLightApplyButtons();
    });

    internal async Task<Dictionary<string, object?>> TestLightingUI()
    {
        var result = new Dictionary<string, object?>();
        await LightingOperation(async () => { await softwareLighting.Stop(); activeSoftwareLighting = null; });
        var before = await lighting.ReadConfig();
        try
        {
            SelectPage("lighting");
            lightEffectChoices[0].SelectedItem = lightEffectChoices[0].Items.Cast<LightEffect>().Single(effect => effect.Code == 2);
            await lightApplyActions[0]();
            for (int i = 0; i < 100 && saveLightingButton?.IsEnabled != true; i++) await Task.Delay(50);
            result["applyDisabled"] = !lightApplyButtons[0].IsEnabled;
            result["saveEnabled"] = saveLightingButton?.IsEnabled == true;
            result["savePrompt"] = StatusText.Text == L.T("lightingPreviewApplied");
            if (result["applyDisabled"] is not true || result["saveEnabled"] is not true || result["savePrompt"] is not true) throw new IOException("Apply/Save UI state failed.");
            if ((await lighting.ReadConfig())[5] != 2) throw new IOException("Preview effect was not applied.");
            lightEffectChoices[0].SelectedIndex = 0;
            result["parameterChangeReenablesApply"] = lightApplyButtons[0].IsEnabled;
            await CloseToTray();
            await LightingOperation(async () => { await softwareLighting.Stop(); activeSoftwareLighting = null; });
            var after = await lighting.ReadConfig();
            result["closeHidesWindow"] = !AppWindow.IsVisible;
            result["closeRestoresSettings"] = after.AsSpan(5, 59).SequenceEqual(before.AsSpan(5, 59));
            result["passed"] = lightApplyButtons[0].IsEnabled && !AppWindow.IsVisible && result["closeRestoresSettings"] is true;
        }
        catch (Exception ex) { result["passed"] = false; result["error"] = ex.ToString(); }
        finally { await RevertLighting(); }
        return result;
    }

    internal async Task<Dictionary<string, object?>> TestLightingOffUI()
    {
        var result = new Dictionary<string, object?>();
        await RevertLighting();
        var original = Lighting.HardwareFallback(await lighting.ReadConfig());
        var savedPreference = preferences.SoftwareLighting;
        try
        {
            preferences.SoftwareLighting = null;
            var setup = (byte[])original.Clone(); setup[5] = 11; setup[6] = 0; setup[7] = setup[9] = 0; setup[12] = (byte)((setup[12] & 8) | 0xb3);
            await Lighting.RestoreCommon(lighting, setup); await PollKeys(); SelectPage("lighting");
            async Task ToggleKeyboardOff()
            {
                lightSwitches[0].IsOn = false;
                for (int i = 0; i < 100 && (saveLightingButton?.IsEnabled != true || Lighting.AreaEnabled((await lighting.ReadConfig())[12], 0)); i++) await Task.Delay(30);
                if (!lightingSession.Pending || saveLightingButton?.IsEnabled != true || Lighting.AreaEnabled((await lighting.ReadConfig())[12], 0)) throw new IOException("Off preview was not available for saving.");
            }
            await ToggleKeyboardOff();
            await CloseToTray();
            result["unsavedOffReverts"] = (await lighting.ReadConfig())[12] == setup[12];
            Restore(); await PollKeys(); await ToggleKeyboardOff();
            await saveLightingAction!();
            for (int i = 0; i < 100 && lightingSession.Pending; i++) await Task.Delay(30);
            var saved = await lighting.ReadConfig();
            result["savedOffAndFollowChain"] = !lightingSession.Pending && (saved[12] & 0x33) == 0 && (saved[12] & 0xc4) == 0x80;
            preferences.SoftwareLighting = new("soft", D.Color.White.ToArgb(), 2, 2, false, null);
            await InitializeHardware();
            result["staleSoftwarePresetDoesNotReenable"] = !softwareLighting.Running && ((await lighting.ReadConfig())[12] & 0x33) == 0 && !lightingSession.Pending;
            await CloseToTray(); Restore(); await InitializeHardware();
            result["reopenStaysOff"] = ((await lighting.ReadConfig())[12] & 0x33) == 0 && lightSwitches.All(control => !control.IsOn) && !softwareLighting.Running;
            result["passed"] = result.Values.All(value => value is true);
        }
        catch (Exception ex) { result["passed"] = false; result["error"] = ex.ToString(); }
        finally
        {
            await RevertLighting(); await Lighting.RestoreCommon(lighting, original); await lighting.Save();
            preferences.SoftwareLighting = savedPreference; preferences.Save();
            result["originalAreaFlagsRestored"] = (await lighting.ReadConfig())[12] == original[12];
        }
        return result;
    }

    internal async Task<Dictionary<string, object?>> TestSoftwareLightingUI()
    {
        var result = new Dictionary<string, object?>();
        await LightingOperation(async () => { await softwareLighting.Stop(); activeSoftwareLighting = null; });
        var before = await lighting.ReadConfig(); var oldPreference = preferences.SoftwareLighting;
        try
        {
            SelectPage("lighting");
            lightEffectChoices[0].SelectedItem = lightEffectChoices[0].Items.Cast<LightEffect>().Single(effect => effect.Id == "soft");
            if (keyboardBrightness != null) keyboardBrightness.Value = 3;
            await lightApplyActions[0]();
            for (int i = 0; i < 100 && (softwareLighting.FramesWritten == 0 || !softwareLighting.Running || saveLightingButton?.IsEnabled != true); i++) await Task.Delay(50);
            if (!softwareLighting.Running || softwareLighting.FramesWritten == 0) throw new IOException("Soft glow preview did not start.");
            result["softwarePreviewStarted"] = true;
            result["framesWritten"] = softwareLighting.FramesWritten;
            await saveLightingAction!();
            for (int i = 0; i < 100 && (StatusText.Text != L.T("softwareLightingSaved") || !softwareLighting.Running); i++) await Task.Delay(50);
            if (preferences.SoftwareLighting?.Effect != "soft" || StatusText.Text != L.T("softwareLightingSaved")) throw new IOException("Software effect settings were not saved.");
            result["softwareParametersSaved"] = true;
            for (int i = 0; i < 20; i++) { await PollKeys(); await Task.Delay(60); }
            result["effectSelectionSurvivesReadback"] = (lightEffectChoices[0].SelectedItem as LightEffect)?.Id == "soft";
            if (result["effectSelectionSurvivesReadback"] is not true) throw new IOException("Readback replaced the active software effect.");
            result["applyReenabledAfterSave"] = lightApplyButtons[0].IsEnabled;
            if (!lightApplyButtons[0].IsEnabled) throw new IOException("Save did not reenable Apply.");
            await CloseToTray();
            var fallback = await lighting.ReadConfig();
            result["savedSoftwareContinuesInTray"] = softwareLighting.Running;
            result["activeControllerMode"] = fallback[5];
            result["passed"] = softwareLighting.Running && fallback[5] == 0 && !AppWindow.IsVisible;
        }
        catch (Exception ex) { result["passed"] = false; result["error"] = ex.ToString(); }
        finally
        {
            await RevertLighting(); await lighting.Exchange(2, Lighting.SettingsPayload(before, true)); await lighting.Save();
            preferences.SoftwareLighting = oldPreference; preferences.Save();
            var after = await lighting.ReadConfig(); result["originalHardwareRestored"] = after.AsSpan(5, 59).SequenceEqual(before.AsSpan(5, 59));
            if (result["originalHardwareRestored"] is not true) result["passed"] = false;
        }
        return result;
    }

    internal async Task<Dictionary<string, object?>> TestLightingReadbackUI()
    {
        var result = new Dictionary<string, object?>();
        await RevertLighting(); var before = await lighting.ReadConfig();
        try
        {
            await lighting.Keyboard(2, 1, 3, D.Color.Coral, 0);
            for (int i = 0; i < 60; i++)
            {
                await PollKeys();
                if ((lightEffectChoices[0].SelectedItem as LightEffect)?.Code == 2 && keyboardBrightness?.Value == 1) break;
                await Task.Delay(50);
            }
            result["externalEffectReflected"] = (lightEffectChoices[0].SelectedItem as LightEffect)?.Code == 2;
            result["externalBrightnessReflected"] = keyboardBrightness?.Value == 1;
            result["passed"] = result["externalEffectReflected"] is true && result["externalBrightnessReflected"] is true;
        }
        finally { await lighting.Exchange(2, Lighting.SettingsPayload(before, false)); }
        return result;
    }

    internal async Task<Dictionary<string, object?>> TestAudioLightingUI()
    {
        var result = new Dictionary<string, object?>();
        await RevertLighting(); var before = await lighting.ReadConfig(); var oldPreference = preferences.SoftwareLighting; preferences.SoftwareLighting = null;
        try
        {
            SelectPage("lighting");
            lightEffectChoices[0].SelectedItem = lightEffectChoices[0].Items.Cast<LightEffect>().Single(effect => effect.Id == "audioSync");
            if (keyboardBrightness != null) keyboardBrightness.Value = 2;
            if (keyboardAudioSource != null) keyboardAudioSource.SelectedIndex = 0;
            setKeyboardColor?.Invoke(D.Color.White);
            await lightApplyActions[0]();
            for (int i = 0; i < 100 && (!softwareLighting.Running || saveLightingButton?.IsEnabled != true); i++) await Task.Delay(50);
            using var device = NAudio.Wave.WasapiLoopbackCapture.GetDefaultLoopbackCaptureDevice();
            result["outputMuted"] = device.AudioEndpointVolume.Mute;
            using var output = new NAudio.Wave.WasapiOut(device, NAudio.CoreAudioApi.AudioClientShareMode.Shared, false, 100);
            var format = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
            var buffer = new NAudio.Wave.BufferedWaveProvider(format);
            var tone = new byte[48000 * 2 * 4 * 4];
            for (int i = 0; i < 48000 * 4; i++) for (int channel = 0; channel < 2; channel++) BitConverter.GetBytes((float)(.04 * Math.Sin(2 * Math.PI * 440 * i / 48000))).CopyTo(tone, (i * 2 + channel) * 4);
            buffer.AddSamples(tone, 0, tone.Length); output.Init(buffer); output.Play();
            for (int i = 0; i < 60 && (softwareLighting.AudioFramesReceived == 0 || softwareLighting.AudioPeak < .0001 || softwareLighting.LitKeys == 0); i++) await Task.Delay(50);
            result["audioFramesReceived"] = softwareLighting.AudioFramesReceived; result["audioPeak"] = softwareLighting.AudioPeak; result["litKeys"] = softwareLighting.LitKeys;
            result["controllerMode"] = (await lighting.ReadConfig())[5];
            result["controllerBrightness"] = (await lighting.ReadConfig())[8];
            var observedModes = new List<byte>();
            for (int i = 0; i < 20; i++) { await PollKeys(); observedModes.Add((await lighting.ReadConfig())[5]); await Task.Delay(60); }
            result["realTimeModeStayedActive"] = observedModes.All(mode => mode == 0);
            result["framesWritten"] = softwareLighting.FramesWritten; result["changedFrames"] = softwareLighting.ChangedFrames;
            result["visualizerSelectionSurvivesReadback"] = (lightEffectChoices[0].SelectedItem as LightEffect)?.Id == "audioSync";
            result["passed"] = result["realTimeModeStayedActive"] is true && softwareLighting.FramesWritten > 10 && softwareLighting.ChangedFrames > 1 && result["controllerMode"] is byte mode && mode == 0 && softwareLighting.AudioFramesReceived > 0 && softwareLighting.AudioPeak >= .0001 && softwareLighting.LitKeys > 0 && result["visualizerSelectionSurvivesReadback"] is true;
            output.Stop(); await CloseToTray(); result["closeStopsAudio"] = !softwareLighting.Running;
        }
        catch (Exception ex) { result["passed"] = false; result["error"] = ex.ToString(); }
        finally { await RevertLighting(); await lighting.Exchange(2, Lighting.SettingsPayload(before, false)); preferences.SoftwareLighting = oldPreference; }
        return result;
    }

    internal Dictionary<string, object?> TestDisabledLightingUI()
    {
        bool previousUpdating = updating; bool passed = true; var results = new List<bool>(); var modes = new List<object>();
        try
        {
            updating = true;
            for (int i = 0; i < lightSwitches.Count; i++)
            {
                updating = true; bool enabled = lightSwitches[i].IsOn; object? selected = lightEffectChoices[i].SelectedItem;
                lightSwitches[i].IsOn = false; ResetLightApplyButtons();
                lightEffectChoices[i].SelectedIndex = (lightEffectChoices[i].SelectedIndex + 1) % lightEffectChoices[i].Items.Count;
                bool disabled = !lightApplyButtons[i].IsEnabled && lightingControlStates[i]().Values.All(value => !value); results.Add(disabled); passed &= disabled;
                lightSwitches[i].IsOn = true;
                foreach (LightEffect choice in lightEffectChoices[i].Items)
                {
                    lightEffectChoices[i].SelectedItem = choice; var controls = lightingControlStates[i]();
                    modes.Add(new { area = i, effect = choice.Id, controls });
                    if (i == 0 && choice.Id == "screenSync") passed &= !controls["color"] && !controls["speed"] && !controls["direction"] && !controls["audio"];
                    if (i == 0 && choice.Id == "audioSync") passed &= controls["audio"] && !controls["speed"] && !controls["direction"];
                    if (i > 0 && choice.Id is "linked" or "linkedBar" or "gradient") passed &= !controls["color"] && !controls["speed"] && !controls["direction"] && !controls["audio"];
                }
                updating = true; lightSwitches[i].IsOn = enabled; lightEffectChoices[i].SelectedItem = selected; updating = previousUpdating;
            }
        }
        finally { updating = previousUpdating; foreach (var clear in clearLightingDrafts) clear(); ResetLightApplyButtons(); }
        return new() { ["passed"] = passed, ["disabledApplyForAllThreeAreas"] = results, ["modeControls"] = modes };
    }

    public async Task Exit(bool restoreColor = false)
    {
        exiting = true;
        ShellGrid.IsHitTestVisible = false;
        timer.Stop();
        keyTimer.Stop();
        warmthTimer.Stop();
        try { await RevertLighting(); } catch (Exception ex) { Store.Log(ex.ToString()); }
        if (restoreColor) foreach (var snapshot in preferences.ColorBackups.Values) snapshot.Restore();
        Close();
    }

    async Task<bool> Execute(Func<Task> action, string? successMessage = null)
    {
        Status(L.T("working"));
        try { await action(); Status(L.T(successMessage ?? "done")); return true; }
        catch (Exception ex) { Status(ex is InvalidOperationException ? ex.Message : L.Error(ex), true); return false; }
    }

    void Status(string text, bool error = false) { StatusText.Text = error ? L.T("error") + " · " + text : text; Store.Log(text); }

    internal async Task SavePreview(string path)
    {
        var rtb = new RenderTargetBitmap();
        await rtb.RenderAsync(RootGrid);
        var pixels = (await rtb.GetPixelsAsync()).ToArray();
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
        stream.Seek(0);
        using var file = File.Create(path);
        await stream.AsStreamForRead().CopyToAsync(file);
    }

    sealed record Option(string Id, int Code) { public override string ToString() => L.T(Id); }
    sealed record LightEffect(string Id, int Code) { public override string ToString() => L.T(Id); }
    sealed record Profile(string Path) { public override string ToString() => System.IO.Path.GetFileName(Path); }

    sealed class Trend : C.Canvas
    {
        readonly Queue<double?> values = new();
        public Color AccentColor { get; set; } = Color.FromArgb(255, 179, 89, 212);
        public Trend() { SizeChanged += (_, _) => Redraw(); }
        public void Add(double? value)
        {
            values.Enqueue(value);
            while (values.Count > 45) values.Dequeue();
            Redraw();
        }
        public void Redraw()
        {
            Children.Clear();
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            var items = values.ToArray();
            if (items.Length < 2) return;
            var accentColor = AccentColor;
            var stroke = new SolidColorBrush(accentColor);
            var areaFill = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0.5, 0),
                EndPoint = new Windows.Foundation.Point(0.5, 1),
                GradientStops =
                {
                    new GradientStop { Offset = 0.0, Color = Color.FromArgb(80, accentColor.R, accentColor.G, accentColor.B) },
                    new GradientStop { Offset = 1.0, Color = Color.FromArgb(0, accentColor.R, accentColor.G, accentColor.B) }
                }
            };
            S.Polyline? current = null;
            S.Polygon? currentArea = null;
            double segmentStartX = 0;
            double lastX = 0;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] is not double v)
                {
                    if (currentArea != null)
                    {
                        currentArea.Points.Add(new Windows.Foundation.Point(lastX, h));
                        currentArea.Points.Add(new Windows.Foundation.Point(segmentStartX, h));
                    }
                    current = null;
                    currentArea = null;
                    continue;
                }
                double x = i * w / 44.0;
                double y = h - Math.Clamp(v, 0, 100) * h / 100.0;
                if (current == null)
                {
                    segmentStartX = x;
                    currentArea = new S.Polygon { Fill = areaFill };
                    current = new S.Polyline { Stroke = stroke, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round };
                    Children.Add(currentArea);
                    Children.Add(current);
                }
                var pt = new Windows.Foundation.Point(x, y);
                current.Points.Add(pt);
                currentArea!.Points.Add(pt);
                lastX = x;
            }
            if (currentArea != null)
            {
                currentArea.Points.Add(new Windows.Foundation.Point(lastX, h));
                currentArea.Points.Add(new Windows.Foundation.Point(segmentStartX, h));
            }
        }
    }
}
