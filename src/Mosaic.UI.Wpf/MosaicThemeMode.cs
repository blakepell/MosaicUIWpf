namespace Mosaic.UI.Wpf
{
    /// <summary>
    /// Specifies the theme mode for an application or user interface.
    /// </summary>
    public enum MosaicThemeMode
    {
        /// <summary>
        /// Light Mode
        /// </summary>
        Light,
        /// <summary>
        /// Dark Mode
        /// </summary>
        Dark,
        /// <summary>
        /// Blue Mode
        /// </summary>
        Blue,
        /// <summary>
        /// High Contrast Mode
        /// </summary>
        HighContrast,
        /// <summary>
        /// Black Mode: true black window and text surfaces with gray borders.
        /// </summary>
        Black,
        /// <summary>
        /// Uses near-black surfaces and higher-contrast borders for rounded buttons.
        /// </summary>
        Blackest,
        /// <summary>
        /// Uses dark, translucent surfaces over a blurred image. The image does not follow what is behind the window.
        /// </summary>
        Acrylic
    }
}
