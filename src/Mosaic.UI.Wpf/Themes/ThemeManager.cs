/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Mosaic.UI.Wpf.Interfaces;
using System.Windows.Media.Imaging;

namespace Mosaic.UI.Wpf.Themes
{
    /// <summary>
    /// Manages Mosaic theme resources and supports runtime theme switching.
    /// </summary>
    /// <remarks>
    /// This dictionary is self-contained and updates its own <see cref="ResourceDictionary.MergedDictionaries"/>
    /// collection only. This lets consumers scope theme resources at the application, window, or control level
    /// without mutating unrelated resource dictionaries.
    /// </remarks>
    public class ThemeManager : ResourceDictionary, ISupportInitialize
    {
        private bool _updating;
        private bool _initializing;
        private readonly List<ResourceDictionary> _managedDictionaries = new();

        private MosaicThemeMode _theme = MosaicThemeMode.Light;
        private bool _native;
        private bool _systemColors = true;
        private bool _typography = true;
        private bool _controlTemplates = true;
        private bool _useRoundedButtons;
        private ImageSource? _acrylicImage;
        private AcrylicBackdropSource _acrylicSource;

        /// <summary>
        /// Gets or sets the active theme mode.
        /// </summary>
        public MosaicThemeMode Theme
        {
            get => _theme;
            set
            {
                if (_theme == value)
                {
                    return;
                }

                _theme = value;

                if (!_initializing)
                {
                    UpdateMergedDictionaries();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether native WPF controls should be restyled.
        /// </summary>
        public bool Native
        {
            get => _native;
            set
            {
                if (_native == value)
                {
                    return;
                }

                _native = value;

                if (!_initializing)
                {
                    UpdateMergedDictionaries();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether themed buttons use subtle rounding, a one-DIP border, and a softer palette.
        /// </summary>
        /// <remarks>
        /// Set this on the application theme manager to apply the treatment throughout the application.
        /// Native WPF buttons also require <see cref="Native"/>. High Contrast keeps its original colors.
        /// Acrylic always uses its own rounded buttons, so this setting does not change them.
        /// </remarks>
        /// <value><see langword="true"/> to use rounded buttons. The default is <see langword="false"/>.</value>
        public bool UseRoundedButtons
        {
            get => _useRoundedButtons;
            set
            {
                if (_useRoundedButtons == value)
                {
                    return;
                }

                _useRoundedButtons = value;

                if (!_initializing)
                {
                    UpdateMergedDictionaries();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether system color keys should be overridden.
        /// </summary>
        public bool SystemColors
        {
            get => _systemColors;
            set
            {
                if (_systemColors == value)
                {
                    return;
                }

                _systemColors = value;

                if (!_initializing)
                {
                    UpdateMergedDictionaries();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether Mosaic typography resources are loaded.
        /// </summary>
        public bool Typography
        {
            get => _typography;
            set
            {
                if (_typography == value)
                {
                    return;
                }

                _typography = value;

                if (!_initializing)
                {
                    UpdateMergedDictionaries();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether Mosaic control template dictionaries are loaded.
        /// </summary>
        public bool ControlTemplates
        {
            get => _controlTemplates;
            set
            {
                if (_controlTemplates == value)
                {
                    return;
                }

                _controlTemplates = value;

                if (!_initializing)
                {
                    UpdateMergedDictionaries();
                }
            }
        }

        /// <summary>
        /// Gets or sets the image that the Acrylic theme blurs and darkens behind its windows. Other themes ignore it.
        /// </summary>
        /// <remarks>
        /// When this is <see langword="null"/> or the image cannot be read, <see cref="AcrylicSource"/> supplies the
        /// image. Accent colors are chosen from the image. A frozen image is analyzed only once.
        /// </remarks>
        /// <value>The image, or <see langword="null"/>. The default is <see langword="null"/>.</value>
        public ImageSource? AcrylicImage
        {
            get => _acrylicImage;
            set
            {
                if (ReferenceEquals(_acrylicImage, value))
                {
                    return;
                }

                if (_acrylicImage is BitmapSource { IsFrozen: false } previous)
                {
                    previous.DownloadCompleted -= this.AcrylicImage_OnDownloadCompleted;
                }

                _acrylicImage = value;

                if (value is BitmapSource { IsFrozen: false, IsDownloading: true } downloading)
                {
                    downloading.DownloadCompleted += this.AcrylicImage_OnDownloadCompleted;
                }

                this.RefreshAcrylic();
            }
        }

        /// <summary>
        /// Gets or sets where the Acrylic theme finds its image when <see cref="AcrylicImage"/> is not set.
        /// </summary>
        /// <value>One of the enumeration values. The default is <see cref="AcrylicBackdropSource.DesktopWallpaper"/>.</value>
        public AcrylicBackdropSource AcrylicSource
        {
            get => _acrylicSource;
            set
            {
                if (_acrylicSource == value)
                {
                    return;
                }

                _acrylicSource = value;
                this.RefreshAcrylic();
            }
        }

        /// <summary>
        /// Rebuilds the theme when Acrylic is active. Call this to pick up a wallpaper that changed while the application was running.
        /// </summary>
        public void RefreshAcrylic()
        {
            if (!_initializing && Theme == MosaicThemeMode.Acrylic)
            {
                UpdateMergedDictionaries();
            }
        }

        private void AcrylicImage_OnDownloadCompleted(object? sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _acrylicImage))
            {
                this.RefreshAcrylic();
            }
        }

        /// <summary>
        /// Event that is raised when the active theme mode changes.
        /// </summary>
        public static event EventHandler<MosaicThemeMode>? ThemeChanged;

        /// <summary>
        /// Invokes the <see cref="ThemeChanged"/> event.
        /// </summary>
        internal static void OnThemeChanged(MosaicThemeMode mosaicThemeMode)
        {
            ThemeChanged?.Invoke(null, mosaicThemeMode);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ThemeManager"/> class.
        /// </summary>
        public ThemeManager()
        {
            if (!AppServices.IsSingletonRegistered<ThemeManager>())
            {
                AppServices.AddSingleton(this);
            }
        }

        /// <summary>
        /// Called before XAML property initialization.
        /// </summary>
        public new void BeginInit()
        {
            _initializing = true;
            base.BeginInit();
        }

        void ISupportInitialize.BeginInit()
        {
            BeginInit();
        }

        /// <summary>
        /// Called after XAML property initialization.
        /// </summary>
        public new void EndInit()
        {
            base.EndInit();
            _initializing = false;
            UpdateMergedDictionaries();
        }

        void ISupportInitialize.EndInit()
        {
            EndInit();
        }

        private void UpdateMergedDictionaries()
        {
            if (_updating)
            {
                return;
            }

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.Invoke(UpdateMergedDictionaries);
                return;
            }

            _updating = true;

            try
            {
                var existingManagedDictionaries = _managedDictionaries.ToList();
                var nextManagedDictionaries = BuildManagedDictionaries();

                // Add first so lookups never see a transient "resource not found" gap while switching themes.
                foreach (var dictionary in nextManagedDictionaries)
                {
                    MergedDictionaries.Add(dictionary);
                }

                foreach (var dictionary in existingManagedDictionaries)
                {
                    MergedDictionaries.Remove(dictionary);
                }

                _managedDictionaries.Clear();
                _managedDictionaries.AddRange(nextManagedDictionaries);

                OnThemeChanged(Theme);
            }
            finally
            {
                _updating = false;
            }
        }

        private List<ResourceDictionary> BuildManagedDictionaries()
        {
            var dictionaries = new List<ResourceDictionary>
            {
                CreateDictionary(ThemeDictionaryUris.Palette)
            };

            if (Typography)
            {
                dictionaries.Add(CreateDictionary(ThemeDictionaryUris.Typography));
            }

            if (SystemColors)
            {
                dictionaries.Add(CreateDictionary(ThemeDictionaryUris.GetSystemColorsUri(Theme)));
            }

            dictionaries.Add(CreateDictionary(ThemeDictionaryUris.GetThemeUri(Theme)));

            if (Theme == MosaicThemeMode.Acrylic)
            {
                dictionaries.Add(AcrylicBackdrop.Get(AcrylicImage, AcrylicSource).CreateResources());
            }

            dictionaries.Add(CreateDictionary(ThemeDictionaryUris.WindowChrome));

            if (UseRoundedButtons && Theme != MosaicThemeMode.Acrylic)
            {
                dictionaries.Add(CreateRoundedButtonDictionary());
            }

            if (ControlTemplates)
            {
                dictionaries.Add(CreateDictionary(ThemeDictionaryUris.Generic));
            }

            if (Native)
            {
                dictionaries.Add(CreateDictionary(ThemeDictionaryUris.Native));
            }

            return dictionaries;
        }

        private static ResourceDictionary CreateDictionary(Uri source)
        {
            return new ResourceDictionary { Source = source };
        }

        private ResourceDictionary CreateRoundedButtonDictionary()
        {
            var dictionary = new ResourceDictionary
            {
                [MosaicTheme.ButtonCornerRadius] = new CornerRadius(3),
                [MosaicTheme.ButtonBorderThickness] = new Thickness(1)
            };

            var paletteUri = ThemeDictionaryUris.GetRoundedButtonPaletteUri(Theme);
            if (paletteUri is not null)
            {
                var palette = CreateDictionary(paletteUri);
                dictionary["SplitButton.Open.Background"] = palette["Button.Pressed.Background"];
                dictionary["SplitButton.Open.Border"] = palette["Button.Pressed.Border"];
                dictionary.MergedDictionaries.Add(palette);
            }

            return dictionary;
        }

        /// <summary>
        /// Toggles between light and dark themes.
        /// </summary>
        public void ToggleTheme()
        {
            Theme = Theme switch
            {
                MosaicThemeMode.Light => MosaicThemeMode.Dark,
                MosaicThemeMode.Dark => MosaicThemeMode.Light,
                MosaicThemeMode.Blue => MosaicThemeMode.Light,
                MosaicThemeMode.Black or MosaicThemeMode.Blackest or MosaicThemeMode.Acrylic => MosaicThemeMode.Light,
                MosaicThemeMode.HighContrast => MosaicThemeMode.Light,
                _ => MosaicThemeMode.Light
            };

            var appSettings = AppServices.GetService<IAppSettings>();
            appSettings?.Theme = Theme;
        }

        /// <summary>
        /// Cycles through Light, Dark, Black, Blackest, Acrylic, Blue, and HighContrast themes.
        /// </summary>
        public void CycleTheme()
        {
            Theme = Theme switch
            {
                MosaicThemeMode.Light => MosaicThemeMode.Dark,
                MosaicThemeMode.Dark => MosaicThemeMode.Black,
                MosaicThemeMode.Black => MosaicThemeMode.Blackest,
                MosaicThemeMode.Blackest => MosaicThemeMode.Acrylic,
                MosaicThemeMode.Acrylic => MosaicThemeMode.Blue,
                MosaicThemeMode.Blue => MosaicThemeMode.HighContrast,
                MosaicThemeMode.HighContrast => MosaicThemeMode.Light,
                _ => MosaicThemeMode.Light
            };

            var appSettings = AppServices.GetService<IAppSettings>();
            appSettings?.Theme = Theme;
        }
    }
}
