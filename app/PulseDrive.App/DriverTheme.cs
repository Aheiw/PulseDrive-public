using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PulseDrive.App
{
    internal static class DriverTheme
    {
        private sealed class Palette
        {
            internal bool IsAula;
            internal Brush Window;
            internal Brush Surface;
            internal Brush OpaqueSurface;
            internal Brush ModalSurface;
            internal Brush OverlaySurface;
            internal Brush Fill;
            internal Brush Fill6;
            internal Brush Line;
            internal Brush StrongLine;
            internal Brush InputBorder;
            internal Brush Text;
            internal Brush Headline;
            internal Brush Secondary60;
            internal Brush Hint40;
            internal Brush Secondary;
            internal Brush Muted;
            internal Brush Accent;
            internal Brush PrimaryButtonSurface;
            internal Brush AccentSoft;
            internal Brush HoverText;
            internal Brush OnAccent;
            internal Brush SelectedMuted;
            internal Brush SelectedAction;
            internal Brush ButtonHoverPrimary;
            internal Brush ButtonPressedPrimary;
            internal Brush ButtonDisabledText;
            internal Brush FocusBorder;
            internal Brush Warning;
            internal Brush Danger;
            internal Brush Success;
        }

        private static readonly Palette ApplicationPalette = new Palette
        {
            Window = ThemeBrush("#EDEEF3"),
            Surface = ThemeBrush("#CCFFFFFF"),
            OpaqueSurface = ThemeBrush("#FFFFFFFF"),
            ModalSurface = ThemeBrush("#FFFFFFFF"),
            OverlaySurface = ThemeBrush("#80C7C7C7"),
            Fill = ThemeBrush("#0A000000"),
            Fill6 = ThemeBrush("#0F000000"),
            Line = ThemeBrush("#14000000"),
            StrongLine = ThemeBrush("#29000000"),
            InputBorder = ThemeBrush("#33000000"),
            Text = ThemeBrush("#D9000000"),
            Headline = ThemeBrush("#FF000000"),
            Secondary60 = ThemeBrush("#99000000"),
            Hint40 = ThemeBrush("#66000000"),
            Secondary = ThemeBrush("#A6000000"),
            Muted = ThemeBrush("#4D000000"),
            Accent = ThemeBrush("#FF000000"),
            PrimaryButtonSurface = ThemeBrush("#FF262626"),
            AccentSoft = ThemeBrush("#14000000"),
            HoverText = ThemeBrush("#8C000000"),
            OnAccent = ThemeBrush("#FFFFFFFF"),
            SelectedMuted = ThemeBrush("#99FFFFFF"),
            SelectedAction = ThemeBrush("#42FFFFFF"),
            ButtonHoverPrimary = ThemeBrush("#99000000"),
            ButtonPressedPrimary = ThemeBrush("#D9000000"),
            ButtonDisabledText = ThemeBrush("#4D000000"),
            FocusBorder = ThemeBrush("#80000000"),
            Warning = ThemeBrush("#FFA95B20"),
            Danger = ThemeBrush("#FFF53F3F"),
            Success = ThemeBrush("#FF297A50")
        };
        private static readonly object PaletteResourceKey = new object();
        private static readonly List<WeakReference> AppearanceScopes = new List<WeakReference>();
        private static string _appearanceMode = "light";
        private static bool _isDarkAppearance;
        private static string _lightBaseColor;
        private static string _darkBaseColor;
        private static bool _systemThemeListenerInstalled;
        private static bool _isRefreshingAppearanceStyles;

        [DataContract]
        private sealed class AppearancePreferences
        {
            [DataMember(Name = "mode")]
            internal string Mode;
            [DataMember(Name = "lightBaseColor", EmitDefaultValue = false)]
            internal string LightBaseColor;
            [DataMember(Name = "darkBaseColor", EmitDefaultValue = false)]
            internal string DarkBaseColor;
        }
        private static readonly ImageBrush AulaButtonNormal =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.button_nr.png");
        private static readonly ImageBrush AulaCheckNormal =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.check_nr.png");
        private static readonly ImageBrush AulaCheckDown =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.check_dn.png");
        private static readonly ImageBrush AulaRadioNormal =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.radio_nr.png");
        private static readonly ImageBrush AulaRadioDown =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.radio_dn.png");
        private static readonly ImageBrush AulaSwitchNormal =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.sw_nr.png");
        private static readonly ImageBrush AulaSwitchDown =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.sw_dn.png");
        private static readonly ImageBrush AulaComboNormal =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.combo_nr.png");
        private static readonly ImageBrush AulaComboCompact =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.combo2_nr.png");
        private static readonly ImageBrush AulaComboNarrow =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.combo3_nr.png");
        private static readonly ImageBrush AulaSliderThumb =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.slider.png");
        private static readonly ImageBrush AulaSliderTrack =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.bar_nr.png");
        private static readonly ImageBrush AulaSliderTrackActive =
            BitmapBrush("PulseDrive.App.Assets.OfficialAula.bar_ov.png");
        private static readonly DependencyProperty AulaScopeProperty = DependencyProperty.RegisterAttached(
            "AulaScope", typeof(bool), typeof(DriverTheme),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, OnAulaScopeChanged));
        private static readonly DependencyProperty AulaComboSkinProperty = DependencyProperty.RegisterAttached(
            "AulaComboSkin", typeof(int), typeof(DriverTheme), new PropertyMetadata(0));
        [ThreadStatic]
        private static Palette _buildingPalette;

        internal static Brush Window { get { return CurrentPalette.Window; } }
        internal static Brush Surface { get { return CurrentPalette.Surface; } }
        internal static Brush OpaqueSurface { get { return CurrentPalette.OpaqueSurface; } }
        internal static Brush ModalSurface { get { return CurrentPalette.ModalSurface; } }
        internal static Brush OverlaySurface { get { return CurrentPalette.OverlaySurface; } }
        internal static Brush Fill { get { return CurrentPalette.Fill; } }
        internal static Brush Fill6 { get { return CurrentPalette.Fill6; } }
        internal static Brush Line { get { return CurrentPalette.Line; } }
        internal static Brush StrongLine { get { return CurrentPalette.StrongLine; } }
        internal static Brush InputBorder { get { return CurrentPalette.InputBorder; } }
        internal static Brush Text { get { return CurrentPalette.Text; } }
        internal static Brush Primary85 { get { return CurrentPalette.Text; } }
        internal static Brush Headline { get { return CurrentPalette.Headline; } }
        internal static Brush Secondary60 { get { return CurrentPalette.Secondary60; } }
        internal static Brush Hint40 { get { return CurrentPalette.Hint40; } }
        internal static Brush Secondary { get { return CurrentPalette.Secondary; } }
        internal static Brush Muted { get { return CurrentPalette.Muted; } }
        internal static Brush HoverText { get { return CurrentPalette.HoverText; } }
        internal static Brush Accent { get { return CurrentPalette.Accent; } }
        internal static Brush PrimaryButtonSurface { get { return CurrentPalette.PrimaryButtonSurface; } }
        internal static Brush AccentSoft { get { return CurrentPalette.AccentSoft; } }
        internal static Brush OnAccent { get { return CurrentPalette.OnAccent; } }
        internal static Brush SelectedMuted { get { return CurrentPalette.SelectedMuted; } }
        internal static Brush SelectedAction { get { return CurrentPalette.SelectedAction; } }
        internal static Brush ButtonHoverPrimary { get { return CurrentPalette.ButtonHoverPrimary; } }
        internal static Brush ButtonPressedPrimary { get { return CurrentPalette.ButtonPressedPrimary; } }
        internal static Brush ButtonDisabledText { get { return CurrentPalette.ButtonDisabledText; } }
        internal static Brush FocusBorder { get { return CurrentPalette.FocusBorder; } }
        internal static Brush Warning { get { return CurrentPalette.Warning; } }
        internal static Brush Danger { get { return CurrentPalette.Danger; } }
        internal static Brush Success { get { return CurrentPalette.Success; } }
        internal static string AppearanceMode { get { return _appearanceMode; } }
        internal static bool IsDarkAppearance { get { return _isDarkAppearance; } }
        internal static bool IsRefreshingAppearanceStyles { get { return _isRefreshingAppearanceStyles; } }
        internal static event Action AppearanceChanged;
        internal static readonly Brush Orange = Brush("#FF6900");
        private static readonly ConditionalWeakTable<DependencyObject, MotionState> MotionStates =
            new ConditionalWeakTable<DependencyObject, MotionState>();
        private static readonly ConditionalWeakTable<DependencyObject, FrameworkElement> MotionOwners =
            new ConditionalWeakTable<DependencyObject, FrameworkElement>();
        internal static readonly DependencyProperty ButtonBackgroundProperty = DependencyProperty.RegisterAttached(
            "ButtonBackground", typeof(Brush), typeof(DriverTheme),
            new PropertyMetadata(null, OnButtonColorChanged));
        internal static readonly DependencyProperty ButtonForegroundProperty = DependencyProperty.RegisterAttached(
            "ButtonForeground", typeof(Brush), typeof(DriverTheme),
            new PropertyMetadata(null, OnButtonColorChanged));
        internal static readonly DependencyProperty ButtonBorderBrushProperty = DependencyProperty.RegisterAttached(
            "ButtonBorderBrush", typeof(Brush), typeof(DriverTheme),
            new PropertyMetadata(null, OnButtonColorChanged));
        internal static readonly DependencyProperty IsPrimaryButtonProperty = DependencyProperty.RegisterAttached(
            "IsPrimaryButton", typeof(bool), typeof(DriverTheme), new PropertyMetadata(false));
        private static readonly DependencyProperty ChevronAngleProperty = DependencyProperty.RegisterAttached(
            "ChevronAngle", typeof(double), typeof(DriverTheme),
            new PropertyMetadata(0.0, OnChevronAngleChanged));
        private static readonly DependencyProperty CheckChromeStateProperty = DependencyProperty.RegisterAttached(
            "CheckChromeState", typeof(int), typeof(DriverTheme),
            new PropertyMetadata(0, OnCheckChromeChanged));
        private static readonly DependencyProperty CheckChromeHighlightedProperty = DependencyProperty.RegisterAttached(
            "CheckChromeHighlighted", typeof(bool), typeof(DriverTheme),
            new PropertyMetadata(false, OnCheckChromeChanged));
        private static readonly DependencyProperty CheckMarkShownProperty = DependencyProperty.RegisterAttached(
            "CheckMarkShown", typeof(bool), typeof(DriverTheme),
            new PropertyMetadata(false, OnCheckMarkShownChanged));

        private sealed class DoubleMotion
        {
            internal double Target;
            internal int Version;
        }

        private sealed class ColorMotion
        {
            internal Color Target;
            internal int Version;
        }

        private sealed class GridLengthMotion
        {
            internal GridLength Target;
            internal int Version;
        }

        private sealed class MotionState
        {
            internal readonly Dictionary<DependencyProperty, DoubleMotion> Doubles =
                new Dictionary<DependencyProperty, DoubleMotion>();
            internal readonly Dictionary<DependencyProperty, GridLengthMotion> GridLengths =
                new Dictionary<DependencyProperty, GridLengthMotion>();
            internal readonly List<DependencyObject> OwnedTargets = new List<DependencyObject>();
            internal readonly Dictionary<DependencyProperty, SolidColorBrush> ButtonBrushes =
                new Dictionary<DependencyProperty, SolidColorBrush>();
            internal readonly Dictionary<Type, Style> ThemeStyles =
                new Dictionary<Type, Style>();
            internal ColorMotion Color;
            internal bool WatchingUnload;
            internal bool WatchingAppearance;
            internal RotateTransform Chevron;
            internal double ChevronMilliseconds = 300;
            internal ScaleTransform CheckMark;
            internal TranslateTransform PageTranslation;
            internal TranslateTransform MenuTranslation;
            internal TranslateTransform EditorTranslation;
            internal ScaleTransform DialogScale;
            internal ScaleTransform SettingsScale;
            internal int DialogVersion;
            internal int DrawerVersion;
            internal SolidColorBrush CheckBackground;
            internal SolidColorBrush CheckBorder;
            internal Action RefreshSwitch;
        }

        private sealed class SettingsNavigationState
        {
            internal SolidColorBrush Background;
            internal SolidColorBrush Foreground;
            internal bool Selected;
        }

        private sealed class ComboBoxAppearanceState
        {
            internal ComboBox Control;
            internal int SelectedIndex;
            internal string Text;
        }

        private static readonly ConditionalWeakTable<Button, SettingsNavigationState>
            SettingsNavigationStates = new ConditionalWeakTable<Button, SettingsNavigationState>();

        private static Palette CurrentPalette
        {
            get { return _buildingPalette ?? ApplicationPalette; }
        }

        internal static void InitializeAppearance()
        {
            if (!_systemThemeListenerInstalled)
            {
                SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
                _systemThemeListenerInstalled = true;
                if (Application.Current != null)
                    Application.Current.Exit += delegate
                    {
                        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
                        _systemThemeListenerInstalled = false;
                    };
            }
            AppearancePreferences preferences = ReadAppearancePreferences();
            _lightBaseColor = preferences.LightBaseColor;
            _darkBaseColor = preferences.DarkBaseColor;
            SetAppearanceMode(preferences.Mode, false);
        }

        internal static void SetAppearanceMode(string mode, bool persist)
        {
            if (mode != "light" && mode != "dark" && mode != "system")
                throw new ArgumentOutOfRangeException("mode");
            bool changed = !String.Equals(_appearanceMode, mode, StringComparison.Ordinal);
            if (persist) WriteAppearancePreferences(mode, _lightBaseColor, _darkBaseColor);
            _appearanceMode = mode;
            ApplyResolvedAppearance(
                mode == "dark" || mode == "system" && ReadSystemDarkAppearance(), changed);
        }

        internal static string GetBaseColor(string mode)
        {
            if (mode == "light") return _lightBaseColor ?? "#000000";
            if (mode == "dark") return _darkBaseColor ?? "#FFFFFF";
            throw new ArgumentOutOfRangeException("mode");
        }

        internal static void SetBaseColor(string mode, string color, bool persist)
        {
            if (mode != "light" && mode != "dark") throw new ArgumentOutOfRangeException("mode");
            string normalized = NormalizeBaseColor(color);
            string light = mode == "light" ? normalized : _lightBaseColor;
            string dark = mode == "dark" ? normalized : _darkBaseColor;
            if (persist) WriteAppearancePreferences(_appearanceMode, light, dark);
            _lightBaseColor = light;
            _darkBaseColor = dark;
            ApplyResolvedAppearance(_isDarkAppearance, true);
        }

        private static string NormalizeBaseColor(string color)
        {
            if (String.IsNullOrWhiteSpace(color)) return null;
            string value = color.Trim().TrimStart('#');
            if (value.Length != 6) throw new ArgumentException("颜色需要六位十六进制值。", "color");
            foreach (char character in value)
                if (!Uri.IsHexDigit(character))
                    throw new ArgumentException("颜色需要六位十六进制值。", "color");
            return "#" + value.ToUpperInvariant();
        }

        private static AppearancePreferences ReadAppearancePreferences()
        {
            AppearancePreferences preferences = null;
            try
            {
                string path = AppearancePreferencePath();
                if (File.Exists(path))
                    using (FileStream stream = File.OpenRead(path))
                        preferences = (AppearancePreferences)new DataContractJsonSerializer(
                            typeof(AppearancePreferences)).ReadObject(stream);
            }
            catch
            {
            }
            if (preferences == null)
            {
                preferences = new AppearancePreferences { Mode = "light" };
                try
                {
                    string legacy = Path.ChangeExtension(AppearancePreferencePath(), ".txt");
                    if (File.Exists(legacy)) preferences.Mode = File.ReadAllText(legacy).Trim();
                }
                catch { }
            }
            if (preferences.Mode != "light" && preferences.Mode != "dark" && preferences.Mode != "system")
                preferences.Mode = "light";
            try { preferences.LightBaseColor = NormalizeBaseColor(preferences.LightBaseColor); }
            catch { preferences.LightBaseColor = null; }
            try { preferences.DarkBaseColor = NormalizeBaseColor(preferences.DarkBaseColor); }
            catch { preferences.DarkBaseColor = null; }
            return preferences;
        }

        private static void WriteAppearancePreferences(string mode, string light, string dark)
        {
            string path = AppearancePreferencePath();
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, "appearance-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                    new DataContractJsonSerializer(typeof(AppearancePreferences)).WriteObject(stream,
                        new AppearancePreferences { Mode = mode, LightBaseColor = light, DarkBaseColor = dark });
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static string AppearancePreferencePath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PulseDrive",
                "appearance.json");
        }

        private static bool ReadSystemDarkAppearance()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return value != null && Convert.ToInt32(value) == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_appearanceMode != "system") return;
            Application application = Application.Current;
            if (application != null && !application.Dispatcher.CheckAccess())
            {
                application.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_appearanceMode == "system") SetAppearanceMode("system", false);
                }));
                return;
            }
            SetAppearanceMode("system", false);
        }

        private static void ApplyResolvedAppearance(bool dark, bool forceRefresh)
        {
            bool changed = _isDarkAppearance != dark;
            _isDarkAppearance = dark;
            ApplyAppearancePalette(dark);
            if (!changed && !forceRefresh) return;
            bool previousRefreshingAppearanceStyles = _isRefreshingAppearanceStyles;
            _isRefreshingAppearanceStyles = true;
            try
            {
                for (int index = AppearanceScopes.Count - 1; index >= 0; index--)
                {
                    FrameworkElement scope = AppearanceScopes[index].Target as FrameworkElement;
                    if (scope == null) AppearanceScopes.RemoveAt(index);
                    else RefreshScopeAppearance(scope);
                }
                Action handler = AppearanceChanged;
                if (handler != null) handler();
            }
            finally
            {
                _isRefreshingAppearanceStyles = previousRefreshingAppearanceStyles;
            }
        }

        private static void ApplyAppearancePalette(bool dark)
        {
            Color baseColor = (Color)ColorConverter.ConvertFromString(GetBaseColor(dark ? "dark" : "light"));
            Color backgroundBaseColor = (Color)ColorConverter.ConvertFromString(dark ? "#FFFFFF" : "#000000");
            SetColor(ApplicationPalette.Window, dark ? "#FF0F0F0F" : "#FFEDEEF3");
            SetColor(ApplicationPalette.Surface, dark ? "#0AFFFFFF" : "#CCFFFFFF");
            SetColor(ApplicationPalette.OpaqueSurface, dark ? "#FF3D3D3D" : "#FFFFFFFF");
            SetColor(ApplicationPalette.ModalSurface, dark ? "#FF1F1F1F" : "#FFFFFFFF");
            SetColor(ApplicationPalette.OverlaySurface, dark ? "#66141414" : "#80C7C7C7");
            SetColor(ApplicationPalette.Fill, dark ? "#0AFFFFFF" : "#0A000000");
            SetBaseRole(ApplicationPalette.Fill6, backgroundBaseColor, .06);
            SetBaseRole(ApplicationPalette.Line, baseColor, .08);
            SetBaseRole(ApplicationPalette.StrongLine, baseColor, .16);
            SetBaseRole(ApplicationPalette.InputBorder, baseColor, .20);
            SetBaseRole(ApplicationPalette.Text, baseColor, .85);
            SetBaseRole(ApplicationPalette.Headline, baseColor, dark ? .88 : 1);
            SetBaseRole(ApplicationPalette.Secondary60, baseColor, .60);
            SetBaseRole(ApplicationPalette.Hint40, baseColor, .40);
            SetBaseRole(ApplicationPalette.Secondary, baseColor, .65);
            SetBaseRole(ApplicationPalette.Muted, baseColor, dark ? .45 : .30);
            SetBaseRole(ApplicationPalette.Accent, baseColor, 1);
            bool defaultBase = (dark && GetBaseColor("dark") == "#FFFFFF") ||
                (!dark && GetBaseColor("light") == "#000000");
            SetColor(ApplicationPalette.PrimaryButtonSurface,
                defaultBase ? (dark ? "#FFFFFFFF" : "#FF262626") :
                    ColorToHex(baseColor));
            SetColor(ApplicationPalette.AccentSoft, dark ? "#14FFFFFF" : "#14000000");
            SetBaseRole(ApplicationPalette.HoverText, baseColor, .55);
            SetColor(ApplicationPalette.OnAccent, dark ? "#FF000000" : "#FFFFFFFF");
            SetColor(ApplicationPalette.SelectedMuted, dark ? "#99000000" : "#99FFFFFF");
            SetColor(ApplicationPalette.SelectedAction, dark ? "#42000000" : "#42FFFFFF");
            SetBaseRole(ApplicationPalette.ButtonHoverPrimary, baseColor, .60);
            SetBaseRole(ApplicationPalette.ButtonPressedPrimary, baseColor, .85);
            SetBaseRole(ApplicationPalette.ButtonDisabledText, baseColor, dark ? .45 : .30);
            SetBaseRole(ApplicationPalette.FocusBorder, baseColor, .50);
            SetColor(ApplicationPalette.Warning, dark ? "#FFFFB870" : "#FFA95B20");
            SetColor(ApplicationPalette.Danger, "#FFF53F3F");
            SetColor(ApplicationPalette.Success, dark ? "#FF45C486" : "#FF297A50");
        }

        private static void SetColor(Brush brush, string color)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            if (solid == null) throw new InvalidOperationException("Theme roles must use solid brushes.");
            solid.Color = (Color)ColorConverter.ConvertFromString(color);
        }

        private static void SetBaseRole(Brush brush, Color baseColor, double alpha)
        {
            ((SolidColorBrush)brush).Color = Color.FromArgb(
                (byte)Math.Round(alpha * 255), baseColor.R, baseColor.G, baseColor.B);
        }

        private static string ColorToHex(Color color)
        {
            return String.Format(
                CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}",
                color.A, color.R, color.G, color.B);
        }

        private static Palette CreateAulaPalette()
        {
            return new Palette
            {
                IsAula = true,
                Window = AulaF87Theme.Window,
                Surface = AulaF87Theme.Surface,
                OpaqueSurface = AulaF87Theme.Surface,
                ModalSurface = AulaF87Theme.Surface,
                OverlaySurface = AulaF87Theme.Fill,
                Fill = AulaF87Theme.Fill,
                Fill6 = AulaF87Theme.Fill,
                Line = AulaF87Theme.Line,
                StrongLine = AulaF87Theme.InputBorder,
                InputBorder = AulaF87Theme.InputBorder,
                Text = AulaF87Theme.Text,
                Headline = AulaF87Theme.HoverText,
                Secondary60 = AulaF87Theme.Secondary,
                Hint40 = AulaF87Theme.Muted,
                Secondary = AulaF87Theme.Secondary,
                Muted = AulaF87Theme.Muted,
                Accent = AulaF87Theme.Accent,
                PrimaryButtonSurface = AulaF87Theme.Accent,
                AccentSoft = AulaF87Theme.AccentSoft,
                HoverText = AulaF87Theme.HoverText,
                OnAccent = AulaF87Theme.HoverText,
                SelectedMuted = AulaF87Theme.HoverText,
                SelectedAction = AulaF87Theme.HoverText,
                ButtonHoverPrimary = AulaF87Theme.Accent,
                ButtonPressedPrimary = AulaF87Theme.Accent,
                ButtonDisabledText = AulaF87Theme.Muted,
                FocusBorder = AulaF87Theme.Accent,
                Warning = AulaF87Theme.Accent,
                Danger = AulaF87Theme.Accent,
                Success = AulaF87Theme.Accent
            };
        }

        private static Palette PaletteFor(DependencyObject target)
        {
            FrameworkElement element = target as FrameworkElement;
            if (element == null) return ApplicationPalette;
            Palette palette = element.TryFindResource(PaletteResourceKey) as Palette;
            if (palette != null) return palette;
            FrameworkElement owner = element.TemplatedParent as FrameworkElement;
            return owner == null
                ? ApplicationPalette
                : owner.TryFindResource(PaletteResourceKey) as Palette ?? ApplicationPalette;
        }

        internal static bool IsAula(FrameworkElement element)
        {
            return element != null &&
                ((bool)element.GetValue(AulaScopeProperty) || PaletteFor(element).IsAula);
        }

        private static void OnAulaScopeChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            MotionState state;
            if (MotionStates.TryGetValue(target, out state) && state.RefreshSwitch != null)
                state.RefreshSwitch();
        }

        internal static void UseAulaComboSkin(ComboBox field, int variant)
        {
            if (field == null) throw new ArgumentNullException("field");
            if (variant != 0 && variant != 2 && variant != 3)
                throw new ArgumentOutOfRangeException("variant");
            field.SetValue(AulaComboSkinProperty, variant);
        }

        private sealed class GridLengthAnimationTimeline : AnimationTimeline
        {
            private readonly GridLength _from;
            private readonly GridLength _to;

            internal GridLengthAnimationTimeline(GridLength from, GridLength to)
            {
                _from = from;
                _to = to;
            }

            public override Type TargetPropertyType { get { return typeof(GridLength); } }

            public override object GetCurrentValue(
                object defaultOriginValue, object defaultDestinationValue, AnimationClock animationClock)
            {
                if (animationClock == null) throw new ArgumentNullException("animationClock");
                double progress = animationClock.CurrentProgress.GetValueOrDefault();
                double value = _from.Value + (_to.Value - _from.Value) * progress;
                return new GridLength(value, GridUnitType.Star);
            }

            protected override Freezable CreateInstanceCore()
            {
                return new GridLengthAnimationTimeline(_from, _to);
            }
        }

        internal sealed class CssBezierEase : EasingFunctionBase
        {
            private readonly double _x1, _y1, _x2, _y2;

            internal CssBezierEase(double x1, double y1, double x2, double y2)
            {
                _x1 = x1;
                _y1 = y1;
                _x2 = x2;
                _y2 = y2;
                EasingMode = EasingMode.EaseIn;
            }

            protected override double EaseInCore(double normalizedTime)
            {
                if (normalizedTime <= 0 || normalizedTime >= 1) return normalizedTime;
                double low = 0, high = 1, t = normalizedTime;
                // CSS permits Y control points outside 0..1, unlike WPF KeySpline.
                for (int i = 0; i < 24; i++)
                {
                    double x = Coordinate(t, _x1, _x2);
                    if (x < normalizedTime) low = t;
                    else high = t;
                    t = (low + high) / 2;
                }
                return Coordinate(t, _y1, _y2);
            }

            private static double Coordinate(double t, double first, double second)
            {
                double inverse = 1 - t;
                return 3 * inverse * inverse * t * first +
                    3 * inverse * t * t * second + t * t * t;
            }

            protected override Freezable CreateInstanceCore()
            {
                return new CssBezierEase(_x1, _y1, _x2, _y2);
            }
        }

        internal static void TransitionDouble(
            DependencyObject target, DependencyProperty property, double to,
            double milliseconds, bool animate, bool linear)
        {
            TransitionDoubleCore(target, property, to, milliseconds, animate,
                linear ? null : new CssBezierEase(0.25, 0.1, 0.25, 1), 0);
        }

        internal static void TransitionColor(
            SolidColorBrush target, Color to, double milliseconds, bool animate)
        {
            TransitionColorCore(target, to, milliseconds, animate,
                new CssBezierEase(0.25, 0.1, 0.25, 1));
        }

        internal static void TransitionSidebarWidth(FrameworkElement element, double to, bool animate)
        {
            if (element == null) throw new ArgumentNullException("element");
            TransitionDoubleCore(element, FrameworkElement.WidthProperty, to, 220, animate,
                new CssBezierEase(0.4, 0, 0.2, 1), 0);
        }

        internal static void TransitionDpiCard(Border card, Color border, Color fill,
            FrameworkElement actions, bool showActions)
        {
            bool animate = card.IsLoaded && card.IsVisible;
            CssBezierEase ease = new CssBezierEase(.42, 0, .58, 1);
            TransitionColorCore((SolidColorBrush)card.BorderBrush, border, 300, animate, ease);
            TransitionColorCore((SolidColorBrush)card.Background, fill, 300, animate, ease);
            TransitionDoubleCore(actions, UIElement.OpacityProperty, showActions ? 1 : 0,
                300, animate, ease, 0);
        }

        internal static void TransitionGridLength(
            ColumnDefinition target, DependencyProperty property, GridLength to,
            double milliseconds, bool animate)
        {
            if (target == null) throw new ArgumentNullException("target");
            if (property != ColumnDefinition.WidthProperty)
                throw new ArgumentException("Only ColumnDefinition.Width can be transitioned.", "property");
            if (!to.IsStar || Double.IsNaN(to.Value) || Double.IsInfinity(to.Value))
                throw new ArgumentOutOfRangeException("to", "The target width must be a finite star GridLength.");
            if (Double.IsNaN(milliseconds) || Double.IsInfinity(milliseconds) || milliseconds < 0)
                throw new ArgumentOutOfRangeException("milliseconds");

            GridLength from = (GridLength)target.GetValue(property);
            if (!from.IsStar || Double.IsNaN(from.Value) || Double.IsInfinity(from.Value) ||
                from.GridUnitType != to.GridUnitType)
                throw new ArgumentException("The current and target widths must use the same finite GridLength unit.");

            bool run = CanAnimate(target, animate, milliseconds);
            MotionState state = GetMotionState(target);
            GridLengthMotion motion;
            if (!state.GridLengths.TryGetValue(property, out motion))
            {
                motion = new GridLengthMotion();
                state.GridLengths.Add(property, motion);
            }
            else if (run && motion.Target.Equals(to) &&
                ((GridLength)target.GetAnimationBaseValue(property)).Equals(to))
            {
                return;
            }

            int version = ++motion.Version;
            target.BeginAnimation(property, null, HandoffBehavior.SnapshotAndReplace);
            target.SetCurrentValue(property, to);
            motion.Target = to;
            if (!run || from.Equals(to)) return;

            GridLengthAnimationTimeline animation = new GridLengthAnimationTimeline(from, to)
            {
                Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)),
                FillBehavior = FillBehavior.Stop
            };
            animation.Completed += delegate
            {
                if (motion.Version == version)
                    target.BeginAnimation(property, null, HandoffBehavior.SnapshotAndReplace);
            };
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        internal static void BindButtonColors(FrameworkElementFactory chrome)
        {
            if (chrome == null) throw new ArgumentNullException("chrome");
            BindTemplateProperty(chrome, ButtonBackgroundProperty, Control.BackgroundProperty);
            BindTemplateProperty(chrome, ButtonForegroundProperty, Control.ForegroundProperty);
            BindTemplateProperty(chrome, ButtonBorderBrushProperty, Control.BorderBrushProperty);
        }

        internal static void AddButtonStateTriggers(ControlTemplate template, string chromeName)
        {
            if (template == null) throw new ArgumentNullException("template");
            if (String.IsNullOrEmpty(chromeName)) throw new ArgumentException("A chrome name is required.", "chromeName");
            if (CurrentPalette.IsAula)
            {
                Trigger aulaHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                aulaHover.Setters.Add(new Setter(ButtonForegroundProperty, CurrentPalette.HoverText, chromeName));
                template.Triggers.Add(aulaHover);
                Trigger aulaPressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
                aulaPressed.Setters.Add(new Setter(ButtonForegroundProperty, Accent, chromeName));
                template.Triggers.Add(aulaPressed);
                Trigger aulaDisabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
                aulaDisabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, chromeName));
                aulaDisabled.Setters.Add(new Setter(Control.CursorProperty, Cursors.No));
                template.Triggers.Add(aulaDisabled);
                return;
            }
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(ButtonBackgroundProperty, Fill, chromeName));
            hover.Setters.Add(new Setter(ButtonForegroundProperty, CurrentPalette.HoverText, chromeName));
            template.Triggers.Add(hover);
            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(ButtonBackgroundProperty, AccentSoft, chromeName));
            pressed.Setters.Add(new Setter(ButtonForegroundProperty, CurrentPalette.HoverText, chromeName));
            template.Triggers.Add(pressed);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(ButtonBackgroundProperty, Fill, chromeName));
            disabled.Setters.Add(new Setter(ButtonForegroundProperty, Muted, chromeName));
            disabled.Setters.Add(new Setter(Control.CursorProperty, Cursors.No));
            template.Triggers.Add(disabled);

            MultiTrigger primaryHover = new MultiTrigger();
            primaryHover.Conditions.Add(new Condition
            {
                Property = IsPrimaryButtonProperty,
                Value = true
            });
            primaryHover.Conditions.Add(new Condition
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true
            });
            primaryHover.Setters.Add(new Setter(ButtonBackgroundProperty, ButtonHoverPrimary, chromeName));
            primaryHover.Setters.Add(new Setter(ButtonForegroundProperty, OnAccent, chromeName));
            template.Triggers.Add(primaryHover);

            MultiTrigger primaryPressed = new MultiTrigger();
            primaryPressed.Conditions.Add(new Condition
            {
                Property = IsPrimaryButtonProperty,
                Value = true
            });
            primaryPressed.Conditions.Add(new Condition
            {
                Property = ButtonBase.IsPressedProperty,
                Value = true
            });
            primaryPressed.Setters.Add(new Setter(ButtonBackgroundProperty, ButtonPressedPrimary, chromeName));
            primaryPressed.Setters.Add(new Setter(ButtonForegroundProperty, OnAccent, chromeName));
            template.Triggers.Add(primaryPressed);

            MultiTrigger primaryDisabled = new MultiTrigger();
            primaryDisabled.Conditions.Add(new Condition
            {
                Property = IsPrimaryButtonProperty,
                Value = true
            });
            primaryDisabled.Conditions.Add(new Condition
            {
                Property = UIElement.IsEnabledProperty,
                Value = false
            });
            primaryDisabled.Setters.Add(new Setter(ButtonBackgroundProperty, Fill, chromeName));
            primaryDisabled.Setters.Add(new Setter(ButtonForegroundProperty, ButtonDisabledText, chromeName));
            primaryDisabled.Setters.Add(new Setter(Control.CursorProperty, Cursors.No));
            template.Triggers.Add(primaryDisabled);
        }

        internal static void MarkPrimary(Button button)
        {
            if (button == null) throw new ArgumentNullException("button");
            button.SetValue(IsPrimaryButtonProperty, true);
        }

        internal static void SetDropDownExpanded(FrameworkElement arrow, bool expanded)
        {
            if (arrow == null) throw new ArgumentNullException("arrow");
            arrow.RenderTransformOrigin = new Point(.5, .5);
            GetMotionState(arrow).ChevronMilliseconds = 200;
            arrow.SetValue(ChevronAngleProperty, expanded ? 180.0 : 0.0);
        }

        internal static void SetSettingsNavigationState(Button button, bool selected)
        {
            if (button == null) throw new ArgumentNullException("button");
            Palette palette = PaletteFor(button);
            SettingsNavigationState state = SettingsNavigationStates.GetValue(button, delegate
            {
                return new SettingsNavigationState
                {
                    Background = new SolidColorBrush(Colors.Transparent),
                    Foreground = new SolidColorBrush(((SolidColorBrush)palette.Text).Color)
                };
            });
            state.Selected = selected;
            button.SetCurrentValue(Selector.IsSelectedProperty, selected);
            button.Background = state.Background;
            button.Foreground = state.Foreground;
            TransitionColor(state.Background,
                selected ? ((SolidColorBrush)palette.AccentSoft).Color : Colors.Transparent,
                180, button.IsLoaded);
            TransitionColor(state.Foreground,
                ((SolidColorBrush)(selected ? palette.Headline : palette.Text)).Color,
                180, button.IsLoaded);
            button.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
        }

        internal static void AddDropDownChevron(
            FrameworkElementFactory arrow, ControlTemplate template, string arrowName)
        {
            if (arrow == null) throw new ArgumentNullException("arrow");
            if (template == null) throw new ArgumentNullException("template");
            if (String.IsNullOrEmpty(arrowName)) throw new ArgumentException("An arrow name is required.", "arrowName");
            arrow.Name = arrowName;
            arrow.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
            Trigger open = new Trigger { Property = ComboBox.IsDropDownOpenProperty, Value = true };
            open.Setters.Add(new Setter(ChevronAngleProperty, 180.0, arrowName));
            template.Triggers.Add(open);
        }

        internal static void EnterEditor(FrameworkElement element)
        {
            if (element == null) throw new ArgumentNullException("element");
            MotionState state = GetMotionState(element);
            if (state.EditorTranslation == null)
            {
                state.EditorTranslation = new TranslateTransform();
                AppendMotionTransform(element, state.EditorTranslation);
            }
            bool animate = CanAnimate(element, true, 300);
            double width = element.ActualWidth;
            FrameworkElement parent = element.Parent as FrameworkElement;
            if (parent != null && parent.ActualWidth > 0) width = parent.ActualWidth;
            TransitionDouble(state.EditorTranslation, TranslateTransform.XProperty,
                animate ? width * 0.2 : 0, 0, false, false);
            TransitionDouble(state.EditorTranslation, TranslateTransform.XProperty, 0, 300, animate, false);
        }

        internal static void EnterMenu(FrameworkElement element)
        {
            if (element == null) throw new ArgumentNullException("element");
            MotionState state = GetMotionState(element);
            if (state.MenuTranslation == null)
            {
                state.MenuTranslation = new TranslateTransform();
                AppendMotionTransform(element, state.MenuTranslation);
            }
            bool animate = CanAnimate(element, true, 150);
            TransitionDouble(element, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
            TransitionDouble(element, UIElement.OpacityProperty, 1, 150, animate, false);
            TransitionDouble(state.MenuTranslation, TranslateTransform.YProperty,
                animate ? -4 : 0, 0, false, false);
            TransitionDouble(state.MenuTranslation, TranslateTransform.YProperty, 0, 150, animate, false);
        }

        internal static void TransitionThemeDrawer(
            FrameworkElement drawer, TranslateTransform translation, bool entering, Action completed)
        {
            if (drawer == null) throw new ArgumentNullException("drawer");
            if (translation == null) throw new ArgumentNullException("translation");
            MotionState state = GetMotionState(drawer);
            int version = ++state.DrawerVersion;
            OwnMotionTarget(drawer, translation);
            bool animate = CanAnimate(drawer, true, 240);
            double width = drawer.ActualWidth > 0 ? drawer.ActualWidth : drawer.Width;
            if (Double.IsNaN(width) || Double.IsInfinity(width)) width = 440;
            if (entering)
            {
                TransitionDouble(translation, TranslateTransform.XProperty, animate ? width : 0,
                    0, false, false);
                TransitionDouble(drawer, UIElement.OpacityProperty, animate ? 0 : 1,
                    0, false, false);
            }
            TransitionDouble(drawer, UIElement.OpacityProperty, entering ? 1 : 0,
                180, animate, false);
            TransitionDoubleCore(translation, TranslateTransform.XProperty, entering ? 0 : width,
                240, animate, new CssBezierEase(0.22, 0.61, 0.36, 1), 0, delegate
                {
                    if (state.DrawerVersion == version && completed != null) completed();
                });
        }

        internal static void EnterDialog(FrameworkElement element)
        {
            if (element == null) throw new ArgumentNullException("element");
            MotionState state = GetMotionState(element);
            state.DialogVersion++;
            ScaleTransform scale = DialogScale(element, state);
            bool animate = CanAnimate(element, true, 220);
            TransitionDouble(element, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
            TransitionDouble(element, UIElement.OpacityProperty, 1, 220, animate, false);
            TransitionDouble(scale, ScaleTransform.ScaleXProperty, animate ? 0.975 : 1, 0, false, false);
            TransitionDouble(scale, ScaleTransform.ScaleYProperty, animate ? 0.975 : 1, 0, false, false);
            TransitionDoubleCore(scale, ScaleTransform.ScaleXProperty, 1, 220, animate,
                new CssBezierEase(0.22, 1, 0.36, 1), 0);
            TransitionDoubleCore(scale, ScaleTransform.ScaleYProperty, 1, 220, animate,
                new CssBezierEase(0.22, 1, 0.36, 1), 0);
        }

        internal static void LeaveDialog(FrameworkElement element, Action completed)
        {
            if (element == null) throw new ArgumentNullException("element");
            MotionState state = GetMotionState(element);
            int version = ++state.DialogVersion;
            ScaleTransform scale = DialogScale(element, state);
            bool animate = CanAnimate(element, true, 160);
            TransitionDoubleCore(scale, ScaleTransform.ScaleXProperty, animate ? 0.985 : 1, 160, animate,
                new CssBezierEase(0.42, 0, 1, 1), 0);
            TransitionDoubleCore(scale, ScaleTransform.ScaleYProperty, animate ? 0.985 : 1, 160, animate,
                new CssBezierEase(0.42, 0, 1, 1), 0);
            TransitionDoubleCore(element, UIElement.OpacityProperty, 0, 160, animate,
                new CssBezierEase(0.25, 0.1, 0.25, 1), 0, delegate
                {
                    if (state.DialogVersion == version && completed != null) completed();
                });
        }

        internal static void ExitDialog(FrameworkElement element, Action completed)
        {
            LeaveDialog(element, completed);
        }

        private static ScaleTransform DialogScale(FrameworkElement element, MotionState state)
        {
            if (state.DialogScale == null)
            {
                state.DialogScale = new ScaleTransform();
                AppendMotionTransform(element, state.DialogScale);
            }
            state.DialogScale.CenterX = element.ActualWidth / 2;
            state.DialogScale.CenterY = element.ActualHeight / 2;
            return state.DialogScale;
        }

        private static void AppendMotionTransform(FrameworkElement element, Transform transform)
        {
            Transform current = element.RenderTransform;
            TransformGroup group = new TransformGroup();
            if (current != null) group.Children.Add(current);
            group.Children.Add(transform);
            element.RenderTransform = group;
            OwnMotionTarget(element, transform);
        }

        private static void BindTemplateProperty(
            FrameworkElementFactory element, DependencyProperty target, DependencyProperty source)
        {
            element.SetBinding(target, new Binding
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                Path = new PropertyPath(source)
            });
        }

        internal static void EnterDeviceTile(FrameworkElement tile, TranslateTransform offset, int delay)
        {
            bool animate = CanAnimate(tile, true, 200);
            TransitionDouble(tile, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
            TransitionDouble(offset, TranslateTransform.YProperty, animate ? 12 : 0, 0, false, false);
            TransitionDoubleCore(tile, UIElement.OpacityProperty, 1, 200, animate,
                new CssBezierEase(.25, .1, .25, 1), delay);
            TransitionDoubleCore(offset, TranslateTransform.YProperty, 0, 200, animate,
                new CssBezierEase(0, 0, .38, .9), delay);
        }

        internal static void TransitionDeviceLift(TranslateTransform lift, bool active, bool animate)
        {
            TransitionDoubleCore(lift, TranslateTransform.YProperty, active ? -15 : 0, 600,
                animate, new CssBezierEase(.4, 0, .2, 1), 0);
        }

        internal static void EnterPage(FrameworkElement element, bool reverse)
        {
            if (element == null) throw new ArgumentNullException("element");
            MotionState state = GetMotionState(element);
            if (state.PageTranslation == null)
            {
                state.PageTranslation = new TranslateTransform();
                AppendMotionTransform(element, state.PageTranslation);
            }
            bool animate = CanAnimate(element, true, 180);
            TransitionDouble(element, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
            TransitionDouble(element, UIElement.OpacityProperty, 1, 180, animate, false);
            TransitionDouble(state.PageTranslation, TranslateTransform.XProperty,
                animate ? (reverse ? -12 : 12) : 0, 0, false, false);
            TransitionDoubleCore(state.PageTranslation, TranslateTransform.XProperty, 0,
                180, animate, new CssBezierEase(0.22, 1, 0.36, 1), 0);
        }

        private static MotionState GetMotionState(DependencyObject target)
        {
            MotionState state = MotionStates.GetValue(target, delegate { return new MotionState(); });
            FrameworkElement element = target as FrameworkElement;
            if (element != null && !state.WatchingUnload)
            {
                state.WatchingUnload = true;
                element.Unloaded += OnMotionOwnerUnloaded;
            }
            ColumnDefinition column = target as ColumnDefinition;
            if (column != null && !state.WatchingUnload)
            {
                state.WatchingUnload = true;
                column.Unloaded += OnMotionOwnerUnloaded;
            }
            return state;
        }

        internal static bool CanAnimate(DependencyObject target, bool animate, double milliseconds)
        {
            FrameworkElement element = target as FrameworkElement;
            if (element == null) MotionOwners.TryGetValue(target, out element);
            ColumnDefinition column = target as ColumnDefinition;
            FrameworkContentElement content = target as FrameworkContentElement;
            return animate && milliseconds > 0 && SystemParameters.ClientAreaAnimation &&
                (element == null || !IsAula(element)) &&
                (content == null || !(bool)content.GetValue(AulaScopeProperty)) &&
                (element != null ? element.IsLoaded : column == null || column.IsLoaded);
        }

        private static void BeginAnimation(
            DependencyObject target, DependencyProperty property, AnimationTimeline animation)
        {
            UIElement element = target as UIElement;
            if (element != null)
            {
                element.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
                return;
            }
            IAnimatable animationTarget = target as IAnimatable;
            if (animationTarget != null)
            {
                animationTarget.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
                return;
            }
            Animatable animatable = target as Animatable;
            if (animatable == null) throw new ArgumentException("The target must support WPF animation.", "target");
            animatable.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private static object AnimationBaseValue(DependencyObject target, DependencyProperty property)
        {
            UIElement element = target as UIElement;
            return element != null
                ? element.GetAnimationBaseValue(property)
                : ((IAnimatable)target).GetAnimationBaseValue(property);
        }

        private static void TransitionDoubleCore(
            DependencyObject target, DependencyProperty property, double to,
            double milliseconds, bool animate, IEasingFunction easing, double delay, Action completed = null)
        {
            if (target == null) throw new ArgumentNullException("target");
            if (property == null) throw new ArgumentNullException("property");
            if (!(target is UIElement) && !(target is Animatable))
                throw new ArgumentException("The target must support WPF animation.", "target");
            if (property.PropertyType != typeof(double)) throw new ArgumentException("Expected a double property.", "property");
            if (Double.IsNaN(to) || Double.IsInfinity(to)) throw new ArgumentOutOfRangeException("to");
            if (Double.IsNaN(milliseconds) || Double.IsInfinity(milliseconds) || milliseconds < 0)
                throw new ArgumentOutOfRangeException("milliseconds");
            bool run = CanAnimate(target, animate, milliseconds);
            MotionState state = GetMotionState(target);
            DoubleMotion motion;
            if (!state.Doubles.TryGetValue(property, out motion))
            {
                motion = new DoubleMotion();
                state.Doubles.Add(property, motion);
            }
            else if (completed == null && run && motion.Target == to &&
                (double)AnimationBaseValue(target, property) == to)
            {
                return;
            }
            double from = (double)target.GetValue(property);
            motion.Target = to;
            int version = ++motion.Version;
            BeginAnimation(target, property, null);
            target.SetCurrentValue(property, to);
            if (!run || from == to)
            {
                if (completed != null) completed();
                return;
            }
            DoubleAnimationUsingKeyFrames animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds + delay)),
                FillBehavior = FillBehavior.Stop
            };
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0)
                animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,
                    KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            KeyTime finish = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds + delay));
            animation.KeyFrames.Add(easing == null
                ? (DoubleKeyFrame)new LinearDoubleKeyFrame(to, finish)
                : new EasingDoubleKeyFrame(to, finish, easing));
            animation.Completed += delegate
            {
                if (motion.Version == version)
                {
                    BeginAnimation(target, property, null);
                    target.SetCurrentValue(property, to);
                    if (completed != null) completed();
                }
            };
            BeginAnimation(target, property, animation);
        }

        private static void TransitionColorCore(
            SolidColorBrush target, Color to, double milliseconds, bool animate, IEasingFunction easing)
        {
            if (target == null) throw new ArgumentNullException("target");
            if (Double.IsNaN(milliseconds) || Double.IsInfinity(milliseconds) || milliseconds < 0)
                throw new ArgumentOutOfRangeException("milliseconds");
            bool run = CanAnimate(target, animate, milliseconds);
            MotionState state = GetMotionState(target);
            ColorMotion motion = state.Color;
            if (motion == null) state.Color = motion = new ColorMotion();
            else if (run && motion.Target == to &&
                (Color)target.GetAnimationBaseValue(SolidColorBrush.ColorProperty) == to) return;
            Color from = target.Color;
            motion.Target = to;
            int version = ++motion.Version;
            target.BeginAnimation(SolidColorBrush.ColorProperty, null, HandoffBehavior.SnapshotAndReplace);
            target.SetCurrentValue(SolidColorBrush.ColorProperty, to);
            if (!run || from == to) return;
            ColorAnimation animation = new ColorAnimation(from, to,
                new Duration(TimeSpan.FromMilliseconds(milliseconds)))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
            animation.Completed += delegate
            {
                if (motion.Version == version)
                {
                    target.BeginAnimation(SolidColorBrush.ColorProperty, null, HandoffBehavior.SnapshotAndReplace);
                    target.SetCurrentValue(SolidColorBrush.ColorProperty, to);
                }
            };
            target.BeginAnimation(SolidColorBrush.ColorProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }

        internal static void OwnMotionTarget(FrameworkElement owner, DependencyObject target)
        {
            MotionState state = GetMotionState(owner);
            if (!state.OwnedTargets.Contains(target)) state.OwnedTargets.Add(target);
            MotionOwners.Remove(target);
            MotionOwners.Add(target, owner);
        }

        private static void StopMotion(DependencyObject target)
        {
            MotionState state;
            if (!MotionStates.TryGetValue(target, out state)) return;
            foreach (KeyValuePair<DependencyProperty, DoubleMotion> pair in state.Doubles)
            {
                pair.Value.Version++;
                BeginAnimation(target, pair.Key, null);
                target.SetCurrentValue(pair.Key, pair.Value.Target);
            }
            foreach (KeyValuePair<DependencyProperty, GridLengthMotion> pair in state.GridLengths)
            {
                pair.Value.Version++;
                BeginAnimation(target, pair.Key, null);
                target.SetCurrentValue(pair.Key, pair.Value.Target);
            }
            SolidColorBrush brush = target as SolidColorBrush;
            if (brush != null && state.Color != null)
            {
                state.Color.Version++;
                brush.BeginAnimation(SolidColorBrush.ColorProperty, null, HandoffBehavior.SnapshotAndReplace);
                brush.SetCurrentValue(SolidColorBrush.ColorProperty, state.Color.Target);
            }
        }

        private static void OnMotionOwnerUnloaded(object sender, RoutedEventArgs e)
        {
            DependencyObject owner = (DependencyObject)sender;
            StopMotion(owner);
            MotionState state;
            if (!MotionStates.TryGetValue(owner, out state)) return;
            state.DialogVersion++;
            state.DrawerVersion++;
            foreach (DependencyObject target in state.OwnedTargets) StopMotion(target);
        }

        private static void OnButtonColorChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            Border chrome = (Border)target;
            DependencyProperty property = e.Property == ButtonBackgroundProperty
                ? Border.BackgroundProperty
                : e.Property == ButtonBorderBrushProperty
                    ? Border.BorderBrushProperty
                    : TextElement.ForegroundProperty;
            UpdateButtonColor(chrome, property, e.NewValue);
        }

        private static void UpdateButtonColor(Border chrome, DependencyProperty property, object value)
        {
            SolidColorBrush color = value as SolidColorBrush;
            MotionState state = GetMotionState(chrome);
            SolidColorBrush owned;
            if (!state.ButtonBrushes.TryGetValue(property, out owned))
            {
                SolidColorBrush current = chrome.GetValue(property) as SolidColorBrush;
                owned = new SolidColorBrush(current == null ? Colors.Transparent : current.Color);
                state.ButtonBrushes.Add(property, owned);
                OwnMotionTarget(chrome, owned);
            }
            if (color == null)
            {
                StopMotion(owned);
                chrome.SetCurrentValue(property, value);
                return;
            }
            chrome.SetCurrentValue(property, owned);
            TransitionColor(owned, color.Color, 100, chrome.IsLoaded);
        }

        private static void OnChevronAngleChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            FrameworkElement element = (FrameworkElement)target;
            MotionState state = GetMotionState(element);
            if (state.Chevron == null)
            {
                state.Chevron = new RotateTransform();
                element.RenderTransform = state.Chevron;
                OwnMotionTarget(element, state.Chevron);
            }
            TransitionDouble(state.Chevron, RotateTransform.AngleProperty,
                (double)e.NewValue, state.ChevronMilliseconds, element.IsLoaded, false);
        }

        private static void OnCheckChromeChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            RefreshCheckChrome((Border)target);
        }

        private static void RefreshCheckChrome(Border border)
        {
            Palette palette = PaletteFor(border);
            MotionState motion = GetMotionState(border);
            bool isChecked = (int)border.GetValue(CheckChromeStateProperty) != 0;
            bool highlighted = (bool)border.GetValue(CheckChromeHighlightedProperty);
            if (palette.IsAula)
            {
                border.Background = isChecked ? AulaCheckDown : AulaCheckNormal;
                border.BorderBrush = Brushes.Transparent;
                return;
            }
            if (motion.CheckBackground == null)
            {
                motion.CheckBackground = new SolidColorBrush(((SolidColorBrush)palette.Surface).Color);
                motion.CheckBorder = new SolidColorBrush(((SolidColorBrush)palette.InputBorder).Color);
                border.Background = motion.CheckBackground;
                border.BorderBrush = motion.CheckBorder;
                OwnMotionTarget(border, motion.CheckBackground);
                OwnMotionTarget(border, motion.CheckBorder);
            }
            TransitionColorCore(motion.CheckBackground,
                ((SolidColorBrush)(isChecked ? palette.Accent : palette.Surface)).Color, 250, border.IsLoaded,
                new CssBezierEase(0.71, -0.46, 0.29, 1.46));
            TransitionColorCore(motion.CheckBorder,
                ((SolidColorBrush)(isChecked || highlighted ? palette.Accent : palette.InputBorder)).Color, 250, border.IsLoaded,
                new CssBezierEase(0.71, -0.46, 0.29, 1.46));
        }

        private static void OnCheckMarkShownChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            FrameworkElement mark = (FrameworkElement)target;
            MotionState state = GetMotionState(mark);
            if (state.CheckMark == null)
            {
                state.CheckMark = new ScaleTransform(1, 0);
                mark.RenderTransform = state.CheckMark;
                OwnMotionTarget(mark, state.CheckMark);
            }
            TransitionDoubleCore(state.CheckMark, ScaleTransform.ScaleYProperty,
                (bool)e.NewValue ? 1 : 0, 150, mark.IsLoaded,
                new CssBezierEase(0.42, 0, 1, 1), 50);
        }

        internal static void Apply(Window window)
        {
            Apply(window, false);
        }

        internal static void Apply(Window window, bool aulaPalette)
        {
            if (window == null) throw new ArgumentNullException("window");
            ApplyScope(window, aulaPalette);
            window.Background = aulaPalette ? AulaF87Theme.Window : ApplicationPalette.Window;
            DriverDialog.InstallWindowChrome(window);
        }

        internal static void ApplyScope(FrameworkElement scope, bool aulaPalette)
        {
            if (scope == null) throw new ArgumentNullException("scope");
            Palette existing = scope.Resources[PaletteResourceKey] as Palette;
            if (existing != null && existing.IsAula == aulaPalette)
            {
                RefreshScopeAppearance(scope);
                return;
            }
            Palette previousPalette = _buildingPalette;
            Palette palette = aulaPalette ? CreateAulaPalette() : ApplicationPalette;
            _buildingPalette = palette;
            try
            {
                scope.Resources[PaletteResourceKey] = palette;
                scope.SetValue(AulaScopeProperty, aulaPalette);
                TextElement.SetForeground(scope, Text);
                TextElement.SetFontFamily(scope,
                    new FontFamily("OPPO Sans 4.0, HarmonyOS Sans SC, Microsoft YaHei UI, Segoe UI"));
                scope.Resources[typeof(Button)] = ButtonStyle();
                scope.Resources[typeof(TextBox)] = TextBoxStyle();
                scope.Resources[typeof(ComboBox)] = ComboBoxStyle();
                scope.Resources[typeof(ComboBoxItem)] = ComboBoxItemStyle();
                scope.Resources[typeof(TabControl)] = TabControlStyle();
                scope.Resources[typeof(TabItem)] = TabItemStyle();
                scope.Resources[typeof(ListBox)] = ListBoxStyle();
                scope.Resources[typeof(ListView)] = ListBoxStyle();
                scope.Resources[typeof(ListBoxItem)] = ListBoxItemStyle();
                scope.Resources[typeof(ListViewItem)] = ListViewItemStyle();
                scope.Resources[typeof(GridViewColumnHeader)] = GridViewColumnHeaderStyle();
                scope.Resources[typeof(CheckBox)] = CheckBoxStyle();
                scope.Resources[typeof(RadioButton)] = RadioButtonStyle();
                scope.Resources[typeof(Slider)] = SliderStyle();
                scope.Resources[typeof(ScrollBar)] = ScrollBarStyle();
                scope.Resources[typeof(TextBlock)] = TextBlockStyle();
                scope.Resources[typeof(ContextMenu)] = ContextMenuStyle();
                scope.Resources[typeof(MenuItem)] = MenuItemStyle();
                scope.Resources[typeof(Separator)] = SeparatorStyle();
                MotionState state = GetMotionState(scope);
                foreach (Type type in ThemeStyleTypes)
                    state.ThemeStyles[type] = scope.Resources[type] as Style;
                if (!state.WatchingAppearance)
                {
                    state.WatchingAppearance = true;
                    AppearanceScopes.Add(new WeakReference(scope));
                }
            }
            finally
            {
                _buildingPalette = previousPalette;
            }
        }

        internal static void RefreshScopeAppearance(FrameworkElement scope)
        {
            if (scope == null) throw new ArgumentNullException("scope");
            RefreshScopeThemeResources(scope);
            HashSet<DependencyObject> visited = new HashSet<DependencyObject>();
            Stack<DependencyObject> pending = new Stack<DependencyObject>();
            pending.Push(scope);
            while (pending.Count > 0)
            {
                DependencyObject current = pending.Pop();
                if (!visited.Add(current)) continue;
                MotionState motion;
                if (MotionStates.TryGetValue(current, out motion))
                {
                    if (motion.RefreshSwitch != null) motion.RefreshSwitch();
                    Border chrome = current as Border;
                    if (chrome != null && motion.CheckBackground != null) RefreshCheckChrome(chrome);
                    if (chrome != null && motion.ButtonBrushes.ContainsKey(Border.BackgroundProperty))
                        UpdateButtonColor(chrome, Border.BackgroundProperty,
                            chrome.GetValue(ButtonBackgroundProperty));
                    if (chrome != null && motion.ButtonBrushes.ContainsKey(TextElement.ForegroundProperty))
                        UpdateButtonColor(chrome, TextElement.ForegroundProperty,
                            chrome.GetValue(ButtonForegroundProperty));
                    if (chrome != null && motion.ButtonBrushes.ContainsKey(Border.BorderBrushProperty))
                        UpdateButtonColor(chrome, Border.BorderBrushProperty,
                            chrome.GetValue(ButtonBorderBrushProperty));
                }
                Button navigation = current as Button;
                SettingsNavigationState navigationState;
                if (navigation != null && SettingsNavigationStates.TryGetValue(navigation, out navigationState))
                    SetSettingsNavigationState(navigation, navigationState.Selected);
                if (current is Visual)
                    for (int index = 0; index < VisualTreeHelper.GetChildrenCount(current); index++)
                        pending.Push(VisualTreeHelper.GetChild(current, index));
                Popup popup = current as Popup;
                if (popup != null && popup.Child != null) pending.Push(popup.Child);
            }
        }

        private static readonly Type[] ThemeStyleTypes =
        {
            typeof(Button), typeof(TextBox), typeof(ComboBox), typeof(ComboBoxItem),
            typeof(TabControl), typeof(TabItem), typeof(ListBox), typeof(ListView),
            typeof(ListBoxItem), typeof(ListViewItem), typeof(GridViewColumnHeader),
            typeof(CheckBox), typeof(RadioButton), typeof(Slider), typeof(ScrollBar),
            typeof(TextBlock), typeof(ContextMenu), typeof(MenuItem), typeof(Separator)
        };

        private static void RefreshScopeThemeResources(FrameworkElement scope)
        {
            MotionState state = GetMotionState(scope);
            if (state.ThemeStyles.Count == 0) return;
            Palette palette = scope.Resources[PaletteResourceKey] as Palette;
            if (palette == null) return;

            Palette previousPalette = _buildingPalette;
            _buildingPalette = palette;
            bool previousRefreshingAppearanceStyles = _isRefreshingAppearanceStyles;
            _isRefreshingAppearanceStyles = true;
            try
            {
                List<ComboBoxAppearanceState> comboBoxStates = CaptureComboBoxAppearanceState(scope);
                TextElement.SetForeground(scope, palette.Text);
                Window window = scope as Window;
                if (window != null && !window.AllowsTransparency)
                    window.Background = palette.Window;
                foreach (Type type in ThemeStyleTypes)
                {
                    Style previous;
                    if (!state.ThemeStyles.TryGetValue(type, out previous) ||
                        !Object.ReferenceEquals(scope.Resources[type], previous))
                        continue;
                    Style refreshed = CreateThemeStyle(type);
                    scope.Resources[type] = refreshed;
                    state.ThemeStyles[type] = refreshed;
                }
                RestoreComboBoxAppearanceState(comboBoxStates);
            }
            finally
            {
                _isRefreshingAppearanceStyles = previousRefreshingAppearanceStyles;
                _buildingPalette = previousPalette;
            }
        }

        private static List<ComboBoxAppearanceState> CaptureComboBoxAppearanceState(
            FrameworkElement scope)
        {
            List<ComboBoxAppearanceState> states = new List<ComboBoxAppearanceState>();
            HashSet<DependencyObject> visited = new HashSet<DependencyObject>();
            Stack<DependencyObject> pending = new Stack<DependencyObject>();
            pending.Push(scope);
            while (pending.Count > 0)
            {
                DependencyObject current = pending.Pop();
                if (!visited.Add(current)) continue;
                ComboBox combo = current as ComboBox;
                if (combo != null)
                    states.Add(new ComboBoxAppearanceState
                    {
                        Control = combo,
                        SelectedIndex = combo.SelectedIndex,
                        Text = combo.Text
                    });
                if (current is Visual)
                    for (int index = 0; index < VisualTreeHelper.GetChildrenCount(current); index++)
                        pending.Push(VisualTreeHelper.GetChild(current, index));
                Popup popup = current as Popup;
                if (popup != null && popup.Child != null) pending.Push(popup.Child);
            }
            return states;
        }

        private static void RestoreComboBoxAppearanceState(
            IList<ComboBoxAppearanceState> states)
        {
            foreach (ComboBoxAppearanceState state in states)
            {
                ComboBox combo = state.Control;
                if (combo == null) continue;
                if (combo.SelectedIndex != state.SelectedIndex)
                    combo.SelectedIndex = state.SelectedIndex;
                if (combo.IsEditable && combo.Text != state.Text)
                    combo.Text = state.Text;
            }
        }

        private static Style CreateThemeStyle(Type type)
        {
            if (type == typeof(Button)) return ButtonStyle();
            if (type == typeof(TextBox)) return TextBoxStyle();
            if (type == typeof(ComboBox)) return ComboBoxStyle();
            if (type == typeof(ComboBoxItem)) return ComboBoxItemStyle();
            if (type == typeof(TabControl)) return TabControlStyle();
            if (type == typeof(TabItem)) return TabItemStyle();
            if (type == typeof(ListBox)) return ListBoxStyle();
            if (type == typeof(ListView)) return ListBoxStyle();
            if (type == typeof(ListBoxItem)) return ListBoxItemStyle();
            if (type == typeof(ListViewItem)) return ListViewItemStyle();
            if (type == typeof(GridViewColumnHeader)) return GridViewColumnHeaderStyle();
            if (type == typeof(CheckBox)) return CheckBoxStyle();
            if (type == typeof(RadioButton)) return RadioButtonStyle();
            if (type == typeof(Slider)) return SliderStyle();
            if (type == typeof(ScrollBar)) return ScrollBarStyle();
            if (type == typeof(TextBlock)) return TextBlockStyle();
            if (type == typeof(ContextMenu)) return ContextMenuStyle();
            if (type == typeof(MenuItem)) return MenuItemStyle();
            if (type == typeof(Separator)) return SeparatorStyle();
            throw new ArgumentOutOfRangeException("type");
        }

        internal static UIElement Icon(string glyph, double size)
        {
            return new TextBlock
            {
                Text = glyph ?? String.Empty,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = size,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        internal static Button IconButton(string glyph, string tooltip)
        {
            Button button = new Button
            {
                Content = Icon(glyph, 15),
                Width = 36,
                Height = 34,
                MinWidth = 36,
                MinHeight = 34,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Secondary,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = tooltip
            };
            AutomationProperties.SetName(button, tooltip);
            return button;
        }

        internal static ToggleButton BinarySwitch(bool value, string tooltip)
        {
            Palette palette = CurrentPalette;
            SolidColorBrush fill = new SolidColorBrush();
            TranslateTransform translation = new TranslateTransform();
            Border thumb = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                Background = palette.ModalSurface,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 0, 0, 0),
                RenderTransform = translation
            };
            Border track = new Border
            {
                Width = 40,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = fill,
                Child = thumb
            };
            Border aulaTrack = new Border
            {
                Name = "AulaSwitchSkin",
                Width = 44,
                Height = 17,
                Background = value ? AulaSwitchDown : AulaSwitchNormal,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid switchContent = new Grid();
            switchContent.Children.Add(track);
            switchContent.Children.Add(aulaTrack);
            ControlTemplate template = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "SwitchChrome";
            chrome.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            chrome.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            chrome.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, palette.InputBorder, "SwitchChrome"));
            template.Triggers.Add(hover);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, palette.Accent, "SwitchChrome"));
            template.Triggers.Add(focus);
            MultiTrigger aulaFocus = new MultiTrigger();
            aulaFocus.Conditions.Add(new Condition(AulaScopeProperty, true));
            aulaFocus.Conditions.Add(new Condition(UIElement.IsKeyboardFocusedProperty, true));
            aulaFocus.Setters.Add(new Setter(Border.BorderBrushProperty, AulaF87Theme.Accent, "SwitchChrome"));
            template.Triggers.Add(aulaFocus);
            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8, "SwitchChrome"));
            template.Triggers.Add(pressed);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "SwitchChrome"));
            disabled.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.Transparent, "SwitchChrome"));
            template.Triggers.Add(disabled);
            ToggleButton toggle = new ToggleButton
            {
                Content = switchContent,
                IsChecked = value,
                IsThreeState = false,
                Width = 40,
                Height = 20,
                MinHeight = 20,
                Template = template,
                ToolTip = tooltip,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                FocusVisualStyle = null
            };
            AutomationProperties.SetName(toggle, tooltip);
            OwnMotionTarget(toggle, fill);
            OwnMotionTarget(toggle, translation);
            Action refresh = delegate
            {
                bool active = toggle.IsChecked == true;
                bool aula = IsAula(toggle);
                Palette current = PaletteFor(toggle);
                aulaTrack.Visibility = aula ? Visibility.Visible : Visibility.Collapsed;
                track.Visibility = aula ? Visibility.Collapsed : Visibility.Visible;
                aulaTrack.Background = active ? AulaSwitchDown : AulaSwitchNormal;
                toggle.SetCurrentValue(FrameworkElement.WidthProperty, aula ? 44.0 : 40.0);
                toggle.SetCurrentValue(FrameworkElement.HeightProperty, aula ? 26.0 : 20.0);
                toggle.SetCurrentValue(FrameworkElement.MinHeightProperty, aula ? 26.0 : 20.0);
                TransitionColor(fill, ((SolidColorBrush)(active ? current.Accent : current.InputBorder)).Color,
                    300, toggle.IsLoaded && !aula);
                TransitionDouble(translation, TranslateTransform.XProperty, active ? 20 : 0,
                    300, toggle.IsLoaded && !aula, false);
            };
            GetMotionState(toggle).RefreshSwitch = refresh;
            toggle.Checked += delegate { refresh(); };
            toggle.Unchecked += delegate { refresh(); };
            toggle.Loaded += delegate { refresh(); };
            refresh();
            return toggle;
        }

        internal static void EnterSettingsSection(
            FrameworkElement section, IList<FrameworkElement> rows)
        {
            if (section == null) throw new ArgumentNullException("section");
            MotionState state = GetMotionState(section);
            if (state.SettingsScale == null)
            {
                state.SettingsScale = new ScaleTransform();
                section.RenderTransformOrigin = new Point(0.5, 0.5);
                AppendMotionTransform(section, state.SettingsScale);
            }
            bool animate = CanAnimate(section, true, 320);
            TransitionDouble(section, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
            TransitionDoubleCore(section, UIElement.OpacityProperty, 1, 320, animate,
                new CssBezierEase(0.22, 1, 0.36, 1), 0);
            TransitionDouble(state.SettingsScale, ScaleTransform.ScaleXProperty,
                animate ? 0.99 : 1, 0, false, false);
            TransitionDouble(state.SettingsScale, ScaleTransform.ScaleYProperty,
                animate ? 0.99 : 1, 0, false, false);
            TransitionDoubleCore(state.SettingsScale, ScaleTransform.ScaleXProperty, 1, 320, animate,
                new CssBezierEase(0.22, 1, 0.36, 1), 0);
            TransitionDoubleCore(state.SettingsScale, ScaleTransform.ScaleYProperty, 1, 320, animate,
                new CssBezierEase(0.22, 1, 0.36, 1), 0);
            if (rows == null) return;
            for (int index = 0; index < rows.Count; index++)
            {
                FrameworkElement row = rows[index];
                double delay = index == 0 ? 50 : Math.Min(290, 90 + (index - 1) * 25);
                TransitionDouble(row, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
                TransitionDoubleCore(row, UIElement.OpacityProperty, 1, 280, animate,
                    new CssBezierEase(0.25, 0.1, 0.25, 1), delay);
            }
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }

        private static Brush ThemeBrush(string value)
        {
            SolidColorBrush brush = (SolidColorBrush)Brush(value);
            // A live expression prevents Style.Seal from freezing shared theme colors.
            BindingOperations.SetBinding(brush, System.Windows.Media.Brush.OpacityProperty,
                new Binding { Source = 1.0, Mode = BindingMode.OneWay });
            return brush;
        }

        private static ImageBrush BitmapBrush(string resourceName)
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return new ImageBrush();
                    BitmapImage image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                    ImageBrush brush = new ImageBrush(image) { Stretch = Stretch.Fill };
                    brush.Freeze();
                    return brush;
                }
            }
            catch
            {
                return new ImageBrush();
            }
        }

        private static ImageBrush BitmapSlice(ImageBrush source, Int32Rect rectangle)
        {
            BitmapSource bitmap = source.ImageSource as BitmapSource;
            if (bitmap == null) return new ImageBrush();
            CroppedBitmap cropped = new CroppedBitmap(bitmap, rectangle);
            cropped.Freeze();
            ImageBrush brush = new ImageBrush(cropped) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        private static Style ButtonStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty,
                aulaPalette ? AulaButtonNormal : AccentSoft));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(aulaPalette ? 1 : 0)));
            style.Setters.Add(new Setter(Control.PaddingProperty,
                aulaPalette ? new Thickness(10, 3, 10, 3) : new Thickness(12, 7, 12, 7)));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, aulaPalette ? 26.0 : 32.0));
            style.Setters.Add(new Setter(Control.FontSizeProperty, aulaPalette ? 12.0 : 14.0));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(Control.CursorProperty, System.Windows.Input.Cursors.Hand));
            if (!aulaPalette)
            {
                Style focusVisual = new Style(typeof(Control));
                ControlTemplate focusTemplate = new ControlTemplate(typeof(Control));
                FrameworkElementFactory outline = new FrameworkElementFactory(typeof(Border));
                outline.SetValue(Border.BorderBrushProperty, FocusBorder);
                outline.SetValue(Border.BorderThicknessProperty, new Thickness(2));
                outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
                outline.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
                focusTemplate.VisualTree = outline;
                focusVisual.Setters.Add(new Setter(Control.TemplateProperty, focusTemplate));
                style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, focusVisual));
            }

            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Chrome";
            BindButtonColors(border);
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 6));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            border.AppendChild(presenter);
            template.VisualTree = border;

            AddButtonStateTriggers(template, "Chrome");
            if (aulaPalette)
            {
                Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
                focus.Setters.Add(new Setter(ButtonBorderBrushProperty, Accent, "Chrome"));
                focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "Chrome"));
                template.Triggers.Add(focus);
            }
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style TextBoxStyle()
        {
            Style style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, InputBorder));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(9, 5, 9, 5)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            ControlTemplate template = new ControlTemplate(typeof(TextBox));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "Chrome";
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(CurrentPalette.IsAula ? 0 : 4));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ScrollViewer));
            content.Name = "PART_ContentHost";
            // TextBox already forwards Padding to its content host.
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "Chrome"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "Chrome"));
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style ComboBoxStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, aulaPalette ? Brushes.Transparent : Surface));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, aulaPalette ? Brushes.Transparent : InputBorder));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty,
                aulaPalette ? new Thickness(9, 0, 28, 0) : new Thickness(9, 5, 30, 5)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, aulaPalette ? 12.0 : 14.0));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            if (aulaPalette)
            {
                foreach (int variant in new[] { 2, 3 })
                {
                    Trigger compact = new Trigger { Property = AulaComboSkinProperty, Value = variant };
                    compact.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 21.0));
                    style.Triggers.Add(compact);
                }
            }

            ControlTemplate template = new ControlTemplate(typeof(ComboBox));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Grid));
            root.Name = "ComboRoot";
            if (aulaPalette) AddAulaComboSkin(root, template);
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "Chrome";
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 6));
            root.AppendChild(chrome);

            FrameworkElementFactory selected = new FrameworkElementFactory(typeof(ContentPresenter));
            selected.Name = "SelectionBox";
            selected.SetValue(ContentPresenter.ContentSourceProperty, "SelectionBoxItem");
            selected.SetValue(ContentPresenter.ContentTemplateProperty,
                new TemplateBindingExtension(ItemsControl.ItemTemplateProperty));
            selected.SetValue(ContentPresenter.ContentTemplateSelectorProperty,
                new TemplateBindingExtension(ItemsControl.ItemTemplateSelectorProperty));
            selected.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 28, 0));
            selected.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            selected.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            selected.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            selected.SetValue(UIElement.IsHitTestVisibleProperty, false);
            selected.SetValue(UIElement.ClipToBoundsProperty, true);
            root.AppendChild(selected);

            if (!aulaPalette)
            {
                FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock));
                arrow.SetValue(TextBlock.TextProperty, "\uE70D");
                arrow.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
                arrow.SetValue(TextBlock.FontSizeProperty, 10.0);
                arrow.SetValue(TextBlock.ForegroundProperty, Secondary);
                arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
                arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                arrow.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
                AddDropDownChevron(arrow, template, "DropDownArrow");
                root.AppendChild(arrow);
            }

            FrameworkElementFactory toggle = new FrameworkElementFactory(typeof(ToggleButton));
            toggle.SetValue(Control.BackgroundProperty, Brushes.Transparent);
            toggle.SetValue(Control.BorderThicknessProperty, new Thickness(0));
            toggle.SetValue(UIElement.FocusableProperty, false);
            toggle.SetValue(ToggleButton.ClickModeProperty, ClickMode.Press);
            toggle.Name = "DropDownToggle";
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                Mode = BindingMode.TwoWay
            });
            ControlTemplate toggleTemplate = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory hitTarget = new FrameworkElementFactory(typeof(Border));
            hitTarget.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            toggleTemplate.VisualTree = hitTarget;
            toggle.SetValue(Control.TemplateProperty, toggleTemplate);
            root.AppendChild(toggle);

            FrameworkElementFactory editableText = new FrameworkElementFactory(typeof(TextBox));
            editableText.Name = "PART_EditableTextBox";
            editableText.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            editableText.SetValue(Control.BackgroundProperty, Brushes.Transparent);
            editableText.SetValue(Control.BorderThicknessProperty, new Thickness(0));
            editableText.SetValue(Control.PaddingProperty, new Thickness(0));
            editableText.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 28, 0));
            editableText.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            editableText.SetValue(KeyboardNavigation.TabNavigationProperty, KeyboardNavigationMode.None);
            editableText.SetValue(TextBox.IsReadOnlyProperty, new TemplateBindingExtension(ComboBox.IsReadOnlyProperty));
            editableText.SetBinding(TextBox.TextProperty, new Binding("Text")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            root.AppendChild(editableText);

            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetBinding(Popup.PlacementTargetProperty, new Binding
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            popup.SetValue(Popup.IsOpenProperty, new TemplateBindingExtension(ComboBox.IsDropDownOpenProperty));
            FrameworkElementFactory popupBorder = new FrameworkElementFactory(typeof(Border));
            popupBorder.SetValue(Border.BackgroundProperty, Surface);
            popupBorder.SetValue(Border.BorderBrushProperty, InputBorder);
            popupBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            popupBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 6));
            popupBorder.SetValue(FrameworkElement.MarginProperty, new Thickness(0, aulaPalette ? 0 : 3, 0, 0));
            popupBorder.SetValue(FrameworkElement.MinWidthProperty,
                new TemplateBindingExtension(FrameworkElement.ActualWidthProperty));
            if (!aulaPalette)
                popupBorder.SetValue(UIElement.EffectProperty, new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 10,
                    ShadowDepth = 2,
                    Opacity = 0.14,
                    Color = Colors.Black
                });
            FrameworkElementFactory scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            scroll.SetValue(FrameworkElement.MaxHeightProperty,
                new TemplateBindingExtension(ComboBox.MaxDropDownHeightProperty));
            FrameworkElementFactory items = new FrameworkElementFactory(typeof(ItemsPresenter));
            items.SetValue(FrameworkElement.MarginProperty, new Thickness(aulaPalette ? 0 : 4));
            scroll.AppendChild(items);
            popupBorder.AppendChild(scroll);
            popup.AppendChild(popupBorder);
            root.AppendChild(popup);
            template.VisualTree = root;
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "Chrome"));
            template.Triggers.Add(focus);
            Trigger editable = new Trigger { Property = ComboBox.IsEditableProperty, Value = true };
            editable.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "SelectionBox"));
            editable.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "PART_EditableTextBox"));
            editable.Setters.Add(new Setter(FrameworkElement.WidthProperty, 28.0, "DropDownToggle"));
            editable.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "DropDownToggle"));
            template.Triggers.Add(editable);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Control.CursorProperty, Cursors.No));
            if (aulaPalette)
            {
                disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "ComboRoot"));
            }
            else
            {
                disabled.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
                disabled.Setters.Add(new Setter(Border.BackgroundProperty, Fill, "Chrome"));
            }
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static void AddAulaComboSkin(FrameworkElementFactory root, ControlTemplate template)
        {
            FrameworkElementFactory skin = new FrameworkElementFactory(typeof(DockPanel));
            skin.Name = "AulaComboSkin";
            skin.SetValue(UIElement.IsHitTestVisibleProperty, false);
            FrameworkElementFactory left = new FrameworkElementFactory(typeof(Border));
            left.Name = "AulaComboLeft";
            left.SetValue(FrameworkElement.WidthProperty, 3.0);
            left.SetValue(DockPanel.DockProperty, Dock.Left);
            left.SetValue(Border.BackgroundProperty, BitmapSlice(AulaComboNormal, new Int32Rect(0, 0, 3, 32)));
            skin.AppendChild(left);
            FrameworkElementFactory right = new FrameworkElementFactory(typeof(Border));
            right.Name = "AulaComboRight";
            right.SetValue(FrameworkElement.WidthProperty, 23.0);
            right.SetValue(DockPanel.DockProperty, Dock.Right);
            right.SetValue(Border.BackgroundProperty, BitmapSlice(AulaComboNormal, new Int32Rect(213, 0, 23, 32)));
            skin.AppendChild(right);
            FrameworkElementFactory fill = new FrameworkElementFactory(typeof(Border));
            fill.Name = "AulaComboFill";
            fill.SetValue(Border.BackgroundProperty, BitmapSlice(AulaComboNormal, new Int32Rect(3, 0, 210, 32)));
            skin.AppendChild(fill);
            root.AppendChild(skin);
            foreach (int variant in new[] { 2, 3 })
            {
                ImageBrush source = variant == 2 ? AulaComboCompact : AulaComboNarrow;
                int width = variant == 2 ? 196 : 130;
                Trigger compact = new Trigger { Property = AulaComboSkinProperty, Value = variant };
                compact.Setters.Add(new Setter(Border.BackgroundProperty,
                    BitmapSlice(source, new Int32Rect(0, 0, 3, 21)), "AulaComboLeft"));
                compact.Setters.Add(new Setter(Border.BackgroundProperty,
                    BitmapSlice(source, new Int32Rect(3, 0, width - 24, 21)), "AulaComboFill"));
                compact.Setters.Add(new Setter(Border.BackgroundProperty,
                    BitmapSlice(source, new Int32Rect(width - 21, 0, 21, 21)), "AulaComboRight"));
                compact.Setters.Add(new Setter(FrameworkElement.WidthProperty, 21.0, "AulaComboRight"));
                template.Triggers.Add(compact);
            }
        }

        private static Style ComboBoxItemStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.PaddingProperty,
                aulaPalette ? new Thickness(8, 2, 8, 2) : new Thickness(20, 0, 32, 0)));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, aulaPalette ? 21.0 : 34.0));
            style.Setters.Add(new Setter(Control.FontSizeProperty, aulaPalette ? 12.0 : 14.0));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            ControlTemplate template = new ControlTemplate(typeof(ComboBoxItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ItemChrome";
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(0));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(UIElement.ClipToBoundsProperty, true);
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Fill, "ItemChrome"));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            if (aulaPalette)
                selected.Setters.Add(new Setter(Border.BackgroundProperty, AccentSoft, "ItemChrome"));
            else
                selected.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, aulaPalette ? Text : Accent));
            template.Triggers.Add(selected);
            Trigger highlighted = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            highlighted.Setters.Add(new Setter(Border.BackgroundProperty, aulaPalette ? AccentSoft : Fill, "ItemChrome"));
            template.Triggers.Add(highlighted);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Control.CursorProperty, Cursors.No));
            if (aulaPalette)
                disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "ItemChrome"));
            else
            {
                disabled.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
                disabled.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.Transparent, "ItemChrome"));
            }
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style TabControlStyle()
        {
            Style style = new Style(typeof(TabControl));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            return style;
        }

        private static Style TabItemStyle()
        {
            Style style = new Style(typeof(TabItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Secondary));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 9, 12, 8)));
            ControlTemplate template = new ControlTemplate(typeof(TabItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "TabChrome";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0, 0, 0, 2));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, Fill));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.ForegroundProperty, Accent));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
            template.Triggers.Add(selected);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style ListBoxStyle()
        {
            Style style = new Style(typeof(ListBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4)));
            return style;
        }

        private static Style ListBoxItemStyle()
        {
            return ItemStyle(typeof(ListBoxItem));
        }

        private static Style ListViewItemStyle()
        {
            Style style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(9, 7, 9, 7)));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, Fill));
            style.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, AccentSoft));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, Accent));
            style.Triggers.Add(selected);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48));
            style.Triggers.Add(disabled);
            return style;
        }

        private static Style GridViewColumnHeaderStyle()
        {
            Style style = new Style(typeof(GridViewColumnHeader));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 0, 1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 7, 12, 7)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));

            ControlTemplate template = new ControlTemplate(typeof(GridViewColumnHeader));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "HeaderChrome";
            chrome.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentProperty,
                new TemplateBindingExtension(ContentControl.ContentProperty));
            presenter.SetValue(ContentPresenter.ContentTemplateProperty,
                new TemplateBindingExtension(ContentControl.ContentTemplateProperty));
            presenter.SetValue(ContentPresenter.ContentStringFormatProperty,
                new TemplateBindingExtension(ContentControl.ContentStringFormatProperty));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            chrome.AppendChild(presenter);
            template.VisualTree = chrome;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, Fill));
            template.Triggers.Add(hover);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style ItemStyle(Type targetType)
        {
            Style style = new Style(targetType);
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(9, 7, 9, 7)));
            ControlTemplate template = new ControlTemplate(targetType);
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ItemChrome";
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Fill, "ItemChrome"));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, AccentSoft, "ItemChrome"));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, Accent));
            template.Triggers.Add(selected);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "ItemChrome"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "ItemChrome"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "ItemChrome"));
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style CheckBoxStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(CheckBox));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 26.0));
            style.Setters.Add(new Setter(Control.CursorProperty, System.Windows.Input.Cursors.Hand));
            ControlTemplate template = new ControlTemplate(typeof(CheckBox));
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(StackPanel));
            row.Name = "CheckRoot";
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border));
            box.Name = "CheckChrome";
            box.SetValue(FrameworkElement.WidthProperty, CurrentPalette.IsAula ? 13.0 : 16.0);
            box.SetValue(FrameworkElement.HeightProperty, CurrentPalette.IsAula ? 13.0 : 16.0);
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.SetValue(Border.BackgroundProperty, aulaPalette ? AulaCheckNormal : Surface);
            box.SetValue(Border.BorderBrushProperty, InputBorder);
            box.SetValue(Border.BorderThicknessProperty,
                CurrentPalette.IsAula ? new Thickness(0) : new Thickness(1));
            box.SetValue(Border.CornerRadiusProperty,
                CurrentPalette.IsAula ? new CornerRadius(0) : new CornerRadius(3));
            FrameworkElementFactory mark = new FrameworkElementFactory(typeof(TextBlock));
            mark.Name = "CheckMark";
            mark.SetValue(TextBlock.TextProperty, "\uE73E");
            mark.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            mark.SetValue(TextBlock.FontSizeProperty, 10.0);
            mark.SetValue(TextBlock.ForegroundProperty, OnAccent);
            mark.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            mark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            mark.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
            mark.SetValue(UIElement.RenderTransformProperty, new ScaleTransform(1, 0));
            if (CurrentPalette.IsAula)
                mark.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            box.AppendChild(mark);
            row.AppendChild(box);
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(content);
            template.VisualTree = row;
            Trigger checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(aulaPalette
                ? new Setter(Border.BackgroundProperty, AulaCheckDown, "CheckChrome")
                : new Setter(CheckChromeStateProperty, 1, "CheckChrome"));
            if (!aulaPalette)
                checkedTrigger.Setters.Add(new Setter(CheckMarkShownProperty, true, "CheckMark"));
            template.Triggers.Add(checkedTrigger);
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(aulaPalette
                ? new Setter(Control.ForegroundProperty, CurrentPalette.HoverText)
                : new Setter(CheckChromeHighlightedProperty, true, "CheckChrome"));
            template.Triggers.Add(hover);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            if (!aulaPalette)
                focus.Setters.Add(new Setter(CheckChromeHighlightedProperty, true, "CheckChrome"));
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "CheckChrome"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "CheckChrome"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "CheckRoot"));
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style RadioButtonStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(RadioButton));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 26.0));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            ControlTemplate template = new ControlTemplate(typeof(RadioButton));
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(DockPanel));
            row.Name = "RadioRoot";
            FrameworkElementFactory glyph = new FrameworkElementFactory(typeof(Border));
            glyph.Name = "RadioGlyph";
            glyph.SetValue(FrameworkElement.WidthProperty, aulaPalette ? 15.0 : 16.0);
            glyph.SetValue(FrameworkElement.HeightProperty, aulaPalette ? 15.0 : 16.0);
            glyph.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            glyph.SetValue(Border.BackgroundProperty, aulaPalette ? AulaRadioNormal : Surface);
            glyph.SetValue(Border.BorderBrushProperty, aulaPalette ? Brushes.Transparent : InputBorder);
            glyph.SetValue(Border.BorderThicknessProperty, new Thickness(aulaPalette ? 0 : 1));
            glyph.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 8));
            if (!aulaPalette)
            {
                FrameworkElementFactory dot = new FrameworkElementFactory(typeof(Border));
                dot.Name = "RadioDot";
                dot.SetValue(FrameworkElement.WidthProperty, 8.0);
                dot.SetValue(FrameworkElement.HeightProperty, 8.0);
                dot.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
                dot.SetValue(Border.BackgroundProperty, Accent);
                dot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
                glyph.AppendChild(dot);
            }
            glyph.SetValue(DockPanel.DockProperty, Dock.Left);
            row.AppendChild(glyph);
            FrameworkElementFactory label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            label.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(label);
            template.VisualTree = row;
            Trigger selected = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            selected.Setters.Add(aulaPalette
                ? new Setter(Border.BackgroundProperty, AulaRadioDown, "RadioGlyph")
                : new Setter(UIElement.VisibilityProperty, Visibility.Visible, "RadioDot"));
            if (!aulaPalette)
                selected.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "RadioGlyph"));
            template.Triggers.Add(selected);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "RadioGlyph"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "RadioGlyph"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "RadioRoot"));
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style SliderStyle()
        {
            Style style = new Style(typeof(Slider));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Accent));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Line));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
            style.Setters.Add(new Setter(Control.TemplateProperty,
                SliderTemplate(Orientation.Horizontal)));
            Trigger vertical = new Trigger { Property = Slider.OrientationProperty, Value = Orientation.Vertical };
            vertical.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0.0));
            vertical.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 32.0));
            vertical.Setters.Add(new Setter(Control.TemplateProperty,
                SliderTemplate(Orientation.Vertical)));
            style.Triggers.Add(vertical);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Control.ForegroundProperty, InputBorder));
            style.Triggers.Add(disabled);
            return style;
        }

        private static Style ScrollBarStyle()
        {
            Style style = new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0.0));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 6.0));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, Double.NaN));
            style.Setters.Add(new Setter(Control.TemplateProperty,
                ScrollBarTemplate(Orientation.Vertical)));
            Trigger horizontal = new Trigger
            {
                Property = ScrollBar.OrientationProperty,
                Value = Orientation.Horizontal
            };
            horizontal.Setters.Add(new Setter(FrameworkElement.WidthProperty, Double.NaN));
            horizontal.Setters.Add(new Setter(FrameworkElement.HeightProperty, 6.0));
            horizontal.Setters.Add(new Setter(Control.TemplateProperty,
                ScrollBarTemplate(Orientation.Horizontal)));
            style.Triggers.Add(horizontal);
            return style;
        }

        public static readonly DependencyProperty SliderThumbScaleProperty = DependencyProperty.RegisterAttached(
            "SliderThumbScale", typeof(double), typeof(DriverTheme),
            new PropertyMetadata(1.0, OnSliderThumbScaleChanged));

        public static double GetSliderThumbScale(DependencyObject target)
        {
            if (target == null) throw new ArgumentNullException("target");
            return (double)target.GetValue(SliderThumbScaleProperty);
        }

        public static void SetSliderThumbScale(DependencyObject target, double value)
        {
            if (target == null) throw new ArgumentNullException("target");
            target.SetValue(SliderThumbScaleProperty, value);
        }

        private static void OnSliderThumbScaleChanged(
            DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            FrameworkElement element = (FrameworkElement)target;
            ScaleTransform scale = element.RenderTransform as ScaleTransform;
            if (scale == null || scale.IsFrozen)
            {
                scale = new ScaleTransform(1, 1);
                element.RenderTransform = scale;
                element.RenderTransformOrigin = new Point(0.5, 0.5);
                OwnMotionTarget(element, scale);
            }
            TransitionDouble(scale, ScaleTransform.ScaleXProperty,
                (double)e.NewValue, 200, element.IsLoaded, false);
            TransitionDouble(scale, ScaleTransform.ScaleYProperty,
                (double)e.NewValue, 200, element.IsLoaded, false);
        }

        private static ControlTemplate _levelSliderTemplate;

        internal static ControlTemplate LevelSliderTemplate
        {
            get { return _levelSliderTemplate ?? (_levelSliderTemplate = SliderTemplate(Orientation.Horizontal, true)); }
        }

        private static ControlTemplate SliderTemplate(Orientation orientation, bool continuous = false)
        {
            if (!continuous && CurrentPalette.IsAula) return AulaSliderTemplate(orientation);
            bool horizontal = orientation == Orientation.Horizontal;
            string axis = horizontal ? "Horizontal" : "Vertical";
            string size = horizontal ? "Width" : "Height";
            string crossSize = horizontal ? "Height" : "Width";
            string alignment = horizontal ? "VerticalAlignment" : "HorizontalAlignment";
            string rootSize = horizontal ? "Height" : "Width";
            // Complete the colored track inside the 32px thumb hit area, up to its center.
            string thumbTrack = continuous ? @"<Border Height=""6"" Margin=""0,0,16,0"" VerticalAlignment=""Center""
                            Background=""{TemplateBinding BorderBrush}"" />" : "";
            string filledCorners = continuous ? "3,0,0,3" : "3";
            string remainder = continuous ? "Transparent" : "{TemplateBinding Background}";
            string thumbFill = continuous ? "{TemplateBinding Foreground}" : "{TemplateBinding Background}";
            string thumbSize = continuous ? "16" : "12";
            string markup = @"
<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                 xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
                 xmlns:local=""clr-namespace:PulseDrive.App;assembly=PulseDrive""
                 TargetType=""{x:Type Slider}"">
  <Grid " + rootSize + @"=""32"" Background=""Transparent"" SnapsToDevicePixels=""True"">
    <Border " + crossSize + @"=""6"" " + alignment + @"=""Center""
            Background=""{TemplateBinding Background}"" CornerRadius=""3"" />
    <Track x:Name=""PART_Track"" Orientation=""" + axis + @"""
           Minimum=""{TemplateBinding Minimum}"" Maximum=""{TemplateBinding Maximum}""
           Value=""{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}""
           IsDirectionReversed=""{TemplateBinding IsDirectionReversed}"">
      <Track.DecreaseRepeatButton>
        <RepeatButton Command=""{x:Static Slider.DecreaseLarge}"" Focusable=""False""
                      IsTabStop=""False"" Background=""{TemplateBinding Foreground}"">
          <RepeatButton.Template>
            <ControlTemplate TargetType=""{x:Type RepeatButton}"">
              <Grid Background=""Transparent"">
                <Border " + crossSize + @"=""6"" " + alignment + @"=""Center""
                        Background=""{TemplateBinding Background}"" CornerRadius=""" + filledCorners + @""" />
              </Grid>
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb x:Name=""SliderThumb"" " + size + @"=""32"" " + crossSize + @"=""32""
               Focusable=""False"" Cursor=""Hand"" Background=""{TemplateBinding Background}""
               Foreground=""{TemplateBinding BorderBrush}"" BorderBrush=""{TemplateBinding Foreground}"">
          <Thumb.Template>
            <ControlTemplate TargetType=""{x:Type Thumb}"">
              <Grid Background=""Transparent"">" + thumbTrack + @"
              <Border x:Name=""SliderThumbVisual"" Width=""" + thumbSize + @""" Height=""" + thumbSize + @"""
                      HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                      Background=""" + thumbFill + @"""
                      BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""3""
                      CornerRadius=""8"" RenderTransformOrigin=""0.5,0.5"">
                <Border.RenderTransform>
                  <ScaleTransform />
                </Border.RenderTransform>
              </Border>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property=""IsMouseOver"" Value=""True"">
                  <Setter TargetName=""SliderThumbVisual""
                          Property=""local:DriverTheme.SliderThumbScale"" Value=""1.2"" />
                </Trigger>
                <Trigger Property=""IsDragging"" Value=""True"">
                  <Setter TargetName=""SliderThumbVisual""
                          Property=""local:DriverTheme.SliderThumbScale"" Value=""1.2"" />
                </Trigger>
                <Trigger Property=""IsEnabled"" Value=""False"">
                  <Setter TargetName=""SliderThumbVisual""
                          Property=""local:DriverTheme.SliderThumbScale"" Value=""1.0"" />
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command=""{x:Static Slider.IncreaseLarge}"" Focusable=""False""
                      IsTabStop=""False"" Background=""" + remainder + @""">
          <RepeatButton.Template>
            <ControlTemplate TargetType=""{x:Type RepeatButton}"">
              <Grid Background=""Transparent"">
                <Border " + crossSize + @"=""6"" " + alignment + @"=""Center""
                        Background=""{TemplateBinding Background}"" CornerRadius=""3"" />
              </Grid>
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
</ControlTemplate>";
            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(markup);
        }

        private static ControlTemplate AulaSliderTemplate(Orientation orientation)
        {
            bool horizontal = orientation == Orientation.Horizontal;
            string axis = horizontal ? "Horizontal" : "Vertical";
            string crossSize = horizontal ? "Height" : "Width";
            string alignment = horizontal ? "VerticalAlignment" : "HorizontalAlignment";
            string markup = @"
<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                 xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
                 TargetType=""{x:Type Slider}"">
  <Grid x:Name=""SliderRoot"" Background=""Transparent"" SnapsToDevicePixels=""True"">
    <Border " + crossSize + @"=""3"" " + alignment + @"=""Center""
            Background=""{DynamicResource AulaTrack}"" />
    <Track x:Name=""PART_Track"" Orientation=""" + axis + @"""
           Minimum=""{TemplateBinding Minimum}"" Maximum=""{TemplateBinding Maximum}""
           Value=""{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}""
           IsDirectionReversed=""{TemplateBinding IsDirectionReversed}"">
      <Track.DecreaseRepeatButton>
        <RepeatButton Command=""{x:Static Slider.DecreaseLarge}"" Focusable=""False"" IsTabStop=""False"">
          <RepeatButton.Template>
            <ControlTemplate TargetType=""{x:Type RepeatButton}"">
              <Grid Background=""Transparent"">
                <Border " + crossSize + @"=""3"" " + alignment + @"=""Center""
                        Background=""{DynamicResource AulaActiveTrack}"" />
              </Grid>
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb x:Name=""SliderThumb"" Width=""32"" Height=""32"" Focusable=""False"" Cursor=""Hand"">
          <Thumb.Template>
            <ControlTemplate TargetType=""{x:Type Thumb}"">
              <Grid Background=""Transparent"">
                <Border x:Name=""SliderThumbVisual"" Width=""12"" Height=""12""
                        HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                        Background=""{DynamicResource AulaThumb}"" />
              </Grid>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command=""{x:Static Slider.IncreaseLarge}"" Focusable=""False"" IsTabStop=""False"">
          <RepeatButton.Template>
            <ControlTemplate TargetType=""{x:Type RepeatButton}"">
              <Grid Background=""Transparent"">
                <Border " + crossSize + @"=""3"" " + alignment + @"=""Center""
                        Background=""{DynamicResource AulaTrack}"" />
              </Grid>
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.IncreaseRepeatButton>
    </Track>
    <Border x:Name=""SliderFocus"" BorderBrush=""Transparent"" BorderThickness=""1"" IsHitTestVisible=""False"" />
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property=""IsKeyboardFocusWithin"" Value=""True"">
      <Setter TargetName=""SliderFocus"" Property=""BorderBrush"" Value=""#0A93FF"" />
    </Trigger>
    <Trigger Property=""IsEnabled"" Value=""False"">
      <Setter TargetName=""SliderRoot"" Property=""Opacity"" Value=""0.48"" />
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";
            ControlTemplate template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(markup);
            template.Resources["AulaTrack"] = AulaSliderTrack;
            template.Resources["AulaActiveTrack"] = AulaSliderTrackActive;
            template.Resources["AulaThumb"] = AulaSliderThumb;
            return template;
        }

        private static ControlTemplate ScrollBarTemplate(Orientation orientation)
        {
            bool vertical = orientation == Orientation.Vertical;
            string axis = vertical ? "Vertical" : "Horizontal";
            string decrease = vertical ? "PageUpCommand" : "PageLeftCommand";
            string increase = vertical ? "PageDownCommand" : "PageRightCommand";
            string markup = @"
<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                 xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
                 TargetType=""{x:Type ScrollBar}"">
  <Grid Background=""{TemplateBinding Background}"">
    <Track x:Name=""PART_Track"" Orientation=""" + axis + @"""
           Minimum=""{TemplateBinding Minimum}"" Maximum=""{TemplateBinding Maximum}""
           Value=""{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}""
           ViewportSize=""{TemplateBinding ViewportSize}"" IsDirectionReversed=""" +
                (vertical ? "True" : "False") + @""">
      <Track.DecreaseRepeatButton>
        <RepeatButton Command=""{x:Static ScrollBar." + decrease + @"}""
                      Focusable=""False"" IsTabStop=""False"" ClickMode=""Press"">
          <RepeatButton.Template>
            <ControlTemplate TargetType=""{x:Type RepeatButton}"">
              <Border Background=""Transparent"" />
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb x:Name=""ScrollBarThumb"" Focusable=""False"" Cursor=""Hand""
               Background=""{TemplateBinding Foreground}"" MinWidth=""16"" MinHeight=""16"">
          <Thumb.Template>
            <ControlTemplate TargetType=""{x:Type Thumb}"">
              <Border x:Name=""ScrollBarThumbVisual""
                      Background=""{TemplateBinding Background}"" CornerRadius=""3"" Opacity=""0.3"" />
              <ControlTemplate.Triggers>
                <Trigger Property=""IsMouseOver"" Value=""True"">
                  <Setter TargetName=""ScrollBarThumbVisual"" Property=""Opacity"" Value=""0.5"" />
                </Trigger>
                <Trigger Property=""IsDragging"" Value=""True"">
                  <Setter TargetName=""ScrollBarThumbVisual"" Property=""Opacity"" Value=""0.5"" />
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command=""{x:Static ScrollBar." + increase + @"}""
                      Focusable=""False"" IsTabStop=""False"" ClickMode=""Press"">
          <RepeatButton.Template>
            <ControlTemplate TargetType=""{x:Type RepeatButton}"">
              <Border Background=""Transparent"" />
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
</ControlTemplate>";
            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(markup);
        }

        private static Style TextBlockStyle()
        {
            // Inherit the foreground so selected buttons and RGB keys retain readable labels.
            return new Style(typeof(TextBlock));
        }

        private static Style ContextMenuStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(ContextMenu));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, aulaPalette ? Brush("#474747") : InputBorder));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(aulaPalette ? 2 : 4)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, aulaPalette ? 12.0 : 13.0));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 120.0));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            ControlTemplate template = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "ContextMenuChrome";
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 8));
            chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            if (!aulaPalette)
                chrome.SetValue(UIElement.EffectProperty, new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 12,
                    ShadowDepth = 2,
                    Opacity = 0.14,
                    Color = Colors.Black
                });
            FrameworkElementFactory scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            FrameworkElementFactory items = new FrameworkElementFactory(typeof(ItemsPresenter));
            scroll.AppendChild(items);
            chrome.AppendChild(scroll);
            template.VisualTree = chrome;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            if (!aulaPalette)
                style.Setters.Add(new EventSetter(ContextMenu.OpenedEvent,
                    new RoutedEventHandler(OnContextMenuOpened)));
            return style;
        }

        private static Style MenuItemStyle()
        {
            bool aulaPalette = CurrentPalette.IsAula;
            Style style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.PaddingProperty,
                aulaPalette ? new Thickness(8, 3, 8, 3) : new Thickness(12, 6, 12, 6)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, aulaPalette ? 12.0 : 13.0));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, aulaPalette ? 24.0 : 32.0));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            ControlTemplate template = new ControlTemplate(typeof(MenuItem));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "MenuItemChrome";
            chrome.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 4));
            chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetValue(DockPanel.LastChildFillProperty, true);
            FrameworkElementFactory iconSlot = new FrameworkElementFactory(typeof(Grid));
            iconSlot.Name = "MenuIconSlot";
            iconSlot.SetValue(FrameworkElement.WidthProperty, 16.0);
            iconSlot.SetValue(FrameworkElement.HeightProperty, 16.0);
            iconSlot.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            iconSlot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            FrameworkElementFactory icon = new FrameworkElementFactory(typeof(ContentPresenter));
            icon.Name = "MenuIcon";
            icon.SetValue(ContentPresenter.ContentSourceProperty, "Icon");
            icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            FrameworkElementFactory iconScale = new FrameworkElementFactory(typeof(Viewbox));
            iconScale.SetValue(FrameworkElement.WidthProperty, 16.0);
            iconScale.SetValue(FrameworkElement.HeightProperty, 16.0);
            iconScale.SetValue(Viewbox.StretchProperty, Stretch.Uniform);
            iconScale.AppendChild(icon);
            iconSlot.AppendChild(iconScale);
            FrameworkElementFactory check = new FrameworkElementFactory(typeof(TextBlock));
            check.Name = "MenuCheck";
            check.SetValue(TextBlock.TextProperty, "\uE73E");
            check.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            check.SetValue(TextBlock.FontSizeProperty, 12.0);
            check.SetValue(TextBlock.ForegroundProperty, Accent);
            check.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            iconSlot.AppendChild(check);
            FrameworkElementFactory gesture = new FrameworkElementFactory(typeof(TextBlock));
            gesture.Name = "MenuGesture";
            gesture.SetBinding(TextBlock.TextProperty, new Binding("InputGestureText")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            gesture.SetValue(TextBlock.ForegroundProperty, Muted);
            gesture.SetValue(FrameworkElement.MarginProperty, new Thickness(18, 0, 10, 0));
            gesture.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            gesture.SetValue(DockPanel.DockProperty, Dock.Right);
            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.Name = "MenuSubmenuArrow";
            arrow.SetValue(TextBlock.TextProperty, "\uE76C");
            arrow.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            arrow.SetValue(TextBlock.FontSizeProperty, 9.0);
            arrow.SetValue(TextBlock.ForegroundProperty, Muted);
            arrow.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(DockPanel.DockProperty, Dock.Right);
            row.AppendChild(arrow);
            row.AppendChild(gesture);
            iconSlot.SetValue(DockPanel.DockProperty, Dock.Left);
            row.AppendChild(iconSlot);
            FrameworkElementFactory header = new FrameworkElementFactory(typeof(ContentPresenter));
            header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            header.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            header.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            row.AppendChild(header);
            chrome.AppendChild(row);

            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Right);
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            popup.SetValue(Popup.StaysOpenProperty, true);
            popup.SetValue(Popup.IsOpenProperty, new TemplateBindingExtension(MenuItem.IsSubmenuOpenProperty));
            FrameworkElementFactory submenuBorder = new FrameworkElementFactory(typeof(Border));
            submenuBorder.SetValue(Border.BackgroundProperty, Surface);
            submenuBorder.SetValue(Border.BorderBrushProperty, aulaPalette ? Brush("#474747") : InputBorder);
            submenuBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            submenuBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(aulaPalette ? 0 : 8));
            submenuBorder.SetValue(Border.PaddingProperty, new Thickness(aulaPalette ? 2 : 4));
            submenuBorder.SetValue(FrameworkElement.MinWidthProperty, 120.0);
            FrameworkElementFactory submenuItems = new FrameworkElementFactory(typeof(ItemsPresenter));
            submenuBorder.AppendChild(submenuItems);
            popup.AppendChild(submenuBorder);
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Grid));
            root.AppendChild(chrome);
            root.AppendChild(popup);
            template.VisualTree = root;

            Trigger highlighted = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            highlighted.Setters.Add(new Setter(Border.BackgroundProperty, aulaPalette ? AccentSoft : Fill, "MenuItemChrome"));
            highlighted.Setters.Add(new Setter(Control.ForegroundProperty, aulaPalette ? Text : Accent));
            template.Triggers.Add(highlighted);
            Trigger noIcon = new Trigger { Property = MenuItem.IconProperty, Value = null };
            noIcon.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "MenuIconSlot"));
            template.Triggers.Add(noIcon);
            Trigger noGesture = new Trigger { Property = MenuItem.InputGestureTextProperty, Value = String.Empty };
            noGesture.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "MenuGesture"));
            template.Triggers.Add(noGesture);
            Trigger selected = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
            selected.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "MenuIconSlot"));
            selected.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "MenuIcon"));
            selected.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "MenuCheck"));
            template.Triggers.Add(selected);
            Trigger hasItems = new Trigger { Property = ItemsControl.HasItemsProperty, Value = true };
            hasItems.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "MenuSubmenuArrow"));
            template.Triggers.Add(hasItems);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48));
            disabled.Setters.Add(new Setter(Control.CursorProperty, Cursors.No));
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static Style SeparatorStyle()
        {
            Style style = new Style(typeof(Separator));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 9.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            ControlTemplate template = new ControlTemplate(typeof(Separator));
            FrameworkElementFactory line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(Border.HeightProperty, 1.0);
            line.SetValue(Border.BackgroundProperty, Line);
            line.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 8, 0));
            line.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            template.VisualTree = line;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static void OnContextMenuOpened(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = sender as ContextMenu;
            if (menu == null || menu.Template == null) return;
            Border chrome = menu.Template.FindName("ContextMenuChrome", menu) as Border;
            if (chrome == null) return;
            MotionState state = GetMotionState(chrome);
            if (state.MenuTranslation == null)
            {
                state.MenuTranslation = new TranslateTransform();
                AppendMotionTransform(chrome, state.MenuTranslation);
            }
            bool animate = CanAnimate(chrome, true, 150);
            TransitionDouble(chrome, UIElement.OpacityProperty, animate ? 0 : 1, 0, false, false);
            TransitionDouble(state.MenuTranslation, TranslateTransform.YProperty,
                animate ? -4 : 0, 0, false, false);
            TransitionDouble(chrome, UIElement.OpacityProperty, 1, 150, animate, false);
            TransitionDouble(state.MenuTranslation, TranslateTransform.YProperty, 0, 150, animate, false);
        }
    }
}
