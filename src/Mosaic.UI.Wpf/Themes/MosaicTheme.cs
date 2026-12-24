namespace Mosaic.UI.Wpf.Themes
{
    /// <summary>
    /// ComponentResourceKeys so XAML can strongly-reference resources:
    ///   {DynamicResource {x:Static themes:MosaicTheme.ControlBackgroundBrush}}
    /// </summary>
    public static class MosaicTheme
    {
        // General Accents
        public static ComponentResourceKey AccentBrush { get; } = new(typeof(MosaicTheme), "AccentBrush");

        public static ComponentResourceKey AccentColor { get; } = new(typeof(MosaicTheme), "AccentColor");

        public static ComponentResourceKey AccentHoverBrush { get; } = new(typeof(MosaicTheme), "AccentHoverBrush");

        public static ComponentResourceKey AccentHoverColor { get; } = new(typeof(MosaicTheme), "AccentHoverColor");

        public static ComponentResourceKey FluentGreenBrush { get; } = new(typeof(MosaicTheme), "FluentGreenBrush");

        public static ComponentResourceKey FluentGreenColor { get; } = new(typeof(MosaicTheme), "FluentGreenColor");

        public static ComponentResourceKey FluentGreenHoverBrush { get; } = new(typeof(MosaicTheme), "FluentGreenHoverBrush");

        public static ComponentResourceKey FluentGreenHoverColor { get; } = new(typeof(MosaicTheme), "FluentGreenHoverColor");

        public static ComponentResourceKey FluentRedBrush { get; } = new(typeof(MosaicTheme), "FluentRedBrush");

        public static ComponentResourceKey FluentRedColor { get; } = new(typeof(MosaicTheme), "FluentRedColor");

        public static ComponentResourceKey FluentRedHoverBrush { get; } = new(typeof(MosaicTheme), "FluentRedHoverBrush");

        public static ComponentResourceKey FluentRedHoverColor { get; } = new(typeof(MosaicTheme), "FluentRedHoverColor");

        public static ComponentResourceKey AccentBorderBrush { get; } = new(typeof(MosaicTheme), "AccentBorderBrush");

        public static ComponentResourceKey AccentBorderColor { get; } = new(typeof(MosaicTheme), "AccentBorderColor");

        public static ComponentResourceKey SelectionBackgroundBrush { get; } = new(typeof(MosaicTheme), "SelectionBackgroundBrush");

        public static ComponentResourceKey SelectionBackgroundColor { get; } = new(typeof(MosaicTheme), "SelectionBackgroundColor");

        public static ComponentResourceKey SelectionForegroundBrush { get; } = new(typeof(MosaicTheme), "SelectionForegroundBrush");

        public static ComponentResourceKey SelectionForegroundColor { get; } = new(typeof(MosaicTheme), "SelectionForegroundColor");

        public static ComponentResourceKey InactiveSelectionBackgroundBrush { get; } = new(typeof(MosaicTheme), "InactiveSelectionBackgroundBrush");

        public static ComponentResourceKey InactiveSelectionBackgroundColor { get; } = new(typeof(MosaicTheme), "InactiveSelectionBackgroundColor");

        public static ComponentResourceKey InactiveSelectionBorderBrush { get; } = new(typeof(MosaicTheme), "InactiveSelectionBorderBrush");

        public static ComponentResourceKey InactiveSelectionBorderColor { get; } = new(typeof(MosaicTheme), "InactiveSelectionBorderColor");

        public static ComponentResourceKey PlaceholderTextBrush { get; } = new(typeof(MosaicTheme), "PlaceholderTextBrush");

        public static ComponentResourceKey PlaceholderTextColor { get; } = new(typeof(MosaicTheme), "PlaceholderTextColor");

        // Status / Semantics (Brush)
        public static ComponentResourceKey InfoBrush { get; } = new(typeof(MosaicTheme), "InfoBrush");

        public static ComponentResourceKey InfoColor { get; } = new(typeof(MosaicTheme), "InfoColor");

        public static ComponentResourceKey SuccessBrush { get; } = new(typeof(MosaicTheme), "SuccessBrush");

        public static ComponentResourceKey SuccessColor { get; } = new(typeof(MosaicTheme), "SuccessColor");

        public static ComponentResourceKey WarningBrush { get; } = new(typeof(MosaicTheme), "WarningBrush");

        public static ComponentResourceKey WarningColor { get; } = new(typeof(MosaicTheme), "WarningColor");

        public static ComponentResourceKey ErrorBrush { get; } = new(typeof(MosaicTheme), "ErrorBrush");

        public static ComponentResourceKey ErrorColor { get; } = new(typeof(MosaicTheme), "ErrorColor");

        // Window
        /// <summary>
        /// Gets the subtle native window border brush for the current theme.
        /// </summary>
        public static ComponentResourceKey WindowBorderBrush { get; } = new(typeof(MosaicTheme), "WindowBorderBrush");

        public static ComponentResourceKey WindowBackgroundBrush { get; } = new(typeof(MosaicTheme), "WindowBackgroundBrush");

        public static ComponentResourceKey WindowBackgroundColor { get; } = new(typeof(MosaicTheme), "WindowBackgroundColor");

        public static ComponentResourceKey WindowForegroundBrush { get; } = new(typeof(MosaicTheme), "WindowForegroundBrush");

        public static ComponentResourceKey WindowForegroundColor { get; } = new(typeof(MosaicTheme), "WindowForegroundColor");

        // Surfaces and popups

        /// <summary>
        /// Gets the resource key for the brush behind panels that fill part of a window. It matches the window background, except in Acrylic, where it lets the window's backdrop show through.
        /// </summary>
        public static ComponentResourceKey SurfaceBackgroundBrush { get; } = new(typeof(MosaicTheme), "SurfaceBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the opacity of surfaces that are colored from <see cref="WindowBackgroundColor"/> but sit inside a window. It is 1 in every opaque theme.
        /// </summary>
        public static ComponentResourceKey SurfaceOpacity { get; } = new(typeof(MosaicTheme), "SurfaceOpacity");

        /// <summary>
        /// Gets the resource key for the opaque brush behind drop-down lists and calendars.
        /// </summary>
        public static ComponentResourceKey PopupBackgroundBrush { get; } = new(typeof(MosaicTheme), "PopupBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the opaque brush behind tooltips, pickers, dialogs, and other floating panels.
        /// </summary>
        public static ComponentResourceKey PopupControlBackgroundBrush { get; } = new(typeof(MosaicTheme), "PopupControlBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the opaque brush behind suggestion and completion lists.
        /// </summary>
        public static ComponentResourceKey PopupTextBackgroundBrush { get; } = new(typeof(MosaicTheme), "PopupTextBackgroundBrush");

        /// <summary>
        /// Gets the resource key for an optional brush for the window title bar. When no dictionary defines it, the title bar uses <see cref="WindowBackgroundBrush"/>. Only Acrylic defines it.
        /// </summary>
        public static ComponentResourceKey WindowTitleBarBackgroundBrush { get; } = new(typeof(MosaicTheme), "WindowTitleBarBackgroundBrush");

        // Control
        public static ComponentResourceKey ControlBackgroundBrush { get; } = new(typeof(MosaicTheme), "ControlBackgroundBrush");

        public static ComponentResourceKey ControlBackgroundColor { get; } = new(typeof(MosaicTheme), "ControlBackgroundColor");

        public static ComponentResourceKey ControlBackgroundLightBrush { get; } = new(typeof(MosaicTheme), "ControlBackgroundLightBrush");

        public static ComponentResourceKey ControlBackgroundLightColor { get; } = new(typeof(MosaicTheme), "ControlBackgroundLightColor");

        public static ComponentResourceKey ControlForegroundBrush { get; } = new(typeof(MosaicTheme), "ControlForegroundBrush");

        public static ComponentResourceKey ControlForegroundColor { get; } = new(typeof(MosaicTheme), "ControlForegroundColor");

        // ListViewItem (alternating rows, enabled via ListViewHelper.IsAlternatingRowsEnabled)

        /// <summary>
        /// Gets the resource key for the brush used behind even rows (AlternationIndex 0) of a ListView with alternating rows enabled.
        /// </summary>
        public static ComponentResourceKey ListViewItemBackgroundBrush { get; } = new(typeof(MosaicTheme), "ListViewItemBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color used behind even rows (AlternationIndex 0) of a ListView with alternating rows enabled.
        /// </summary>
        public static ComponentResourceKey ListViewItemBackgroundColor { get; } = new(typeof(MosaicTheme), "ListViewItemBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush used behind odd rows (AlternationIndex 1) of a ListView with alternating rows enabled.
        /// </summary>
        public static ComponentResourceKey ListViewItemAlternateBackgroundBrush { get; } = new(typeof(MosaicTheme), "ListViewItemAlternateBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color used behind odd rows (AlternationIndex 1) of a ListView with alternating rows enabled.
        /// </summary>
        public static ComponentResourceKey ListViewItemAlternateBackgroundColor { get; } = new(typeof(MosaicTheme), "ListViewItemAlternateBackgroundColor");

        // MessageBox (two-tone surface: header holds the icon/message, footer holds the buttons)

        /// <summary>
        /// Gets the resource key for the brush used behind the message box header (title + icon/message) area.
        /// </summary>
        public static ComponentResourceKey MessageBoxHeaderBackgroundBrush { get; } = new(typeof(MosaicTheme), "MessageBoxHeaderBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color used behind the message box header (title + icon/message) area.
        /// </summary>
        public static ComponentResourceKey MessageBoxHeaderBackgroundColor { get; } = new(typeof(MosaicTheme), "MessageBoxHeaderBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush used behind the message box footer (button) area.
        /// </summary>
        public static ComponentResourceKey MessageBoxFooterBackgroundBrush { get; } = new(typeof(MosaicTheme), "MessageBoxFooterBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color used behind the message box footer (button) area.
        /// </summary>
        public static ComponentResourceKey MessageBoxFooterBackgroundColor { get; } = new(typeof(MosaicTheme), "MessageBoxFooterBackgroundColor");

        public static ComponentResourceKey ControlBorderBrush { get; } = new(typeof(MosaicTheme), "ControlBorderBrush");

        public static ComponentResourceKey ControlBorderColor { get; } = new(typeof(MosaicTheme), "ControlBorderColor");

        public static ComponentResourceKey ControlSelectedBorderBrush { get; } = new(typeof(MosaicTheme), "ControlSelectedBorderBrush");

        public static ComponentResourceKey ControlSelectedBorderColor { get; } = new(typeof(MosaicTheme), "ControlSelectedBorderColor");

        public static ComponentResourceKey ControlHoverBackgroundBrush { get; } = new(typeof(MosaicTheme), "ControlHoverBackgroundBrush");

        public static ComponentResourceKey ControlHoverBackgroundColor { get; } = new(typeof(MosaicTheme), "ControlHoverBackgroundColor");

        public static ComponentResourceKey ControlHoverBorderBrush { get; } = new(typeof(MosaicTheme), "ControlHoverBorderBrush");

        public static ComponentResourceKey ControlHoverBorderColor { get; } = new(typeof(MosaicTheme), "ControlHoverBorderColor");

        public static ComponentResourceKey ControlTextBackgroundBrush { get; } = new(typeof(MosaicTheme), "ControlTextBackgroundBrush");

        public static ComponentResourceKey ControlTextBackgroundColor { get; } = new(typeof(MosaicTheme), "ControlTextBackgroundColor");

        public static ComponentResourceKey ControlTextForegroundBrush { get; } = new(typeof(MosaicTheme), "ControlTextForegroundBrush");

        public static ComponentResourceKey ControlTextForegroundColor { get; } = new(typeof(MosaicTheme), "ControlTextForegroundColor");

        public static ComponentResourceKey ControlTextSecondaryForegroundBrush { get; } = new(typeof(MosaicTheme), "ControlTextSecondaryForegroundBrush");

        public static ComponentResourceKey ControlTextSecondaryForegroundColor { get; } = new(typeof(MosaicTheme), "ControlTextSecondaryForegroundColor");

        public static ComponentResourceKey ControlPressedBackgroundBrush { get; } = new(typeof(MosaicTheme), "ControlPressedBackgroundBrush");

        public static ComponentResourceKey ControlPressedBackgroundColor { get; } = new(typeof(MosaicTheme), "ControlPressedBackgroundColor");

        public static ComponentResourceKey ControlPressedBorderBrush { get; } = new(typeof(MosaicTheme), "ControlPressedBorderBrush");

        public static ComponentResourceKey ControlPressedBorderColor { get; } = new(typeof(MosaicTheme), "ControlPressedBorderColor");

        public static ComponentResourceKey ControlDisabledBackgroundBrush { get; } = new(typeof(MosaicTheme), "ControlDisabledBackgroundBrush");

        public static ComponentResourceKey ControlDisabledBackgroundColor { get; } = new(typeof(MosaicTheme), "ControlDisabledBackgroundColor");

        public static ComponentResourceKey ControlDisabledForegroundBrush { get; } = new(typeof(MosaicTheme), "ControlDisabledForegroundBrush");

        public static ComponentResourceKey ControlDisabledForegroundColor { get; } = new(typeof(MosaicTheme), "ControlDisabledForegroundColor");

        public static ComponentResourceKey ControlDisabledBorderBrush { get; } = new(typeof(MosaicTheme), "ControlDisabledBorderBrush");

        public static ComponentResourceKey ControlDisabledBorderColor { get; } = new(typeof(MosaicTheme), "ControlDisabledBorderColor");

        public static ComponentResourceKey ControlSeparatorBrush { get; } = new(typeof(MosaicTheme), "ControlSeparatorBrush");

        /// <summary>
        /// Gets the brush used for the divider above a settings item footer.
        /// </summary>
        public static ComponentResourceKey SettingsItemSeparatorBrush { get; } = new(typeof(MosaicTheme), "SettingsItemSeparatorBrush");

        public static ComponentResourceKey ControlSeparatorColor { get; } = new(typeof(MosaicTheme), "ControlSeparatorColor");

        public static ComponentResourceKey HyperLinkBrush { get; } = new(typeof(MosaicTheme), "HyperLinkBrush");

        public static ComponentResourceKey HyperLinkColor { get; } = new(typeof(MosaicTheme), "HyperLinkColor");

        public static ComponentResourceKey HyperLinkHoverBrush { get; } = new(typeof(MosaicTheme), "HyperLinkHoverBrush");

        public static ComponentResourceKey HyperLinkHoverColor { get; } = new(typeof(MosaicTheme), "HyperLinkHoverColor");

        public static ComponentResourceKey HyperLinkVisitedBrush { get; } = new(typeof(MosaicTheme), "HyperLinkVisitedBrush");

        public static ComponentResourceKey HyperLinkVisitedColor { get; } = new(typeof(MosaicTheme), "HyperLinkVisitedColor");

        public static ComponentResourceKey TabItemSelectedBackgroundBrush { get; } = new(typeof(MosaicTheme), "TabItemSelectedBackgroundBrush");

        public static ComponentResourceKey TabItemSelectedBackgroundColor { get; } = new(typeof(MosaicTheme), "TabItemSelectedBackgroundColor");

        public static ComponentResourceKey TabItemBackgroundBrush { get; } = new(typeof(MosaicTheme), "TabItemBackgroundBrush");

        public static ComponentResourceKey TabItemBackgroundColor { get; } = new(typeof(MosaicTheme), "TabItemBackgroundColor");

        public static ComponentResourceKey TabItemBorderBrush { get; } = new(typeof(MosaicTheme), "TabItemBorderBrush");

        public static ComponentResourceKey TabItemBorderColor { get; } = new(typeof(MosaicTheme), "TabItemBorderColor");

        public static ComponentResourceKey TabItemForegroundBrush { get; } = new(typeof(MosaicTheme), "TabItemForegroundBrush");

        public static ComponentResourceKey TabItemForegroundColor { get; } = new(typeof(MosaicTheme), "TabItemForegroundColor");

        /// <summary>
        /// Gets the resource key for the document tab strip background brush.
        /// </summary>
        public static ComponentResourceKey DocumentTabStripBackgroundBrush { get; } = new(typeof(MosaicTheme), "DocumentTabStripBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the document tab strip background color.
        /// </summary>
        public static ComponentResourceKey DocumentTabStripBackgroundColor { get; } = new(typeof(MosaicTheme), "DocumentTabStripBackgroundColor");

        /// <summary>
        /// Gets the resource key for the default document tab background brush.
        /// </summary>
        public static ComponentResourceKey DocumentTabBackgroundBrush { get; } = new(typeof(MosaicTheme), "DocumentTabBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the default document tab background color.
        /// </summary>
        public static ComponentResourceKey DocumentTabBackgroundColor { get; } = new(typeof(MosaicTheme), "DocumentTabBackgroundColor");

        /// <summary>
        /// Gets the resource key for the document tab pointer-over background brush.
        /// </summary>
        public static ComponentResourceKey DocumentTabHoverBackgroundBrush { get; } = new(typeof(MosaicTheme), "DocumentTabHoverBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the document tab pointer-over background color.
        /// </summary>
        public static ComponentResourceKey DocumentTabHoverBackgroundColor { get; } = new(typeof(MosaicTheme), "DocumentTabHoverBackgroundColor");

        /// <summary>
        /// Gets the resource key for the selected document tab background brush.
        /// </summary>
        public static ComponentResourceKey DocumentTabSelectedBackgroundBrush { get; } = new(typeof(MosaicTheme), "DocumentTabSelectedBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the selected document tab background color.
        /// </summary>
        public static ComponentResourceKey DocumentTabSelectedBackgroundColor { get; } = new(typeof(MosaicTheme), "DocumentTabSelectedBackgroundColor");

        /// <summary>
        /// Gets the resource key for the document tab border brush.
        /// </summary>
        public static ComponentResourceKey DocumentTabBorderBrush { get; } = new(typeof(MosaicTheme), "DocumentTabBorderBrush");

        /// <summary>
        /// Gets the resource key for the document tab border color.
        /// </summary>
        public static ComponentResourceKey DocumentTabBorderColor { get; } = new(typeof(MosaicTheme), "DocumentTabBorderColor");

        /// <summary>
        /// Gets the resource key for the document tab foreground brush.
        /// </summary>
        public static ComponentResourceKey DocumentTabForegroundBrush { get; } = new(typeof(MosaicTheme), "DocumentTabForegroundBrush");

        /// <summary>
        /// Gets the resource key for the document tab foreground color.
        /// </summary>
        public static ComponentResourceKey DocumentTabForegroundColor { get; } = new(typeof(MosaicTheme), "DocumentTabForegroundColor");

        public static ComponentResourceKey SidebarSelectedBackgroundColor { get; } = new(typeof(MosaicTheme), "SidebarSelectedBackgroundColor");

        public static ComponentResourceKey SidebarSelectedBackgroundBrush { get; } = new(typeof(MosaicTheme), "SidebarSelectedBackgroundBrush");

        // Tag (TagBox chips) - vibrant, Tailwind-inspired pill colors
        public static ComponentResourceKey TagBackgroundColor { get; } = new(typeof(MosaicTheme), "TagBackgroundColor");

        public static ComponentResourceKey TagBackgroundBrush { get; } = new(typeof(MosaicTheme), "TagBackgroundBrush");

        public static ComponentResourceKey TagForegroundColor { get; } = new(typeof(MosaicTheme), "TagForegroundColor");

        public static ComponentResourceKey TagForegroundBrush { get; } = new(typeof(MosaicTheme), "TagForegroundBrush");

        public static ComponentResourceKey TagBorderColor { get; } = new(typeof(MosaicTheme), "TagBorderColor");

        public static ComponentResourceKey TagBorderBrush { get; } = new(typeof(MosaicTheme), "TagBorderBrush");

        public static ComponentResourceKey TagDeleteHoverBackgroundColor { get; } = new(typeof(MosaicTheme), "TagDeleteHoverBackgroundColor");

        public static ComponentResourceKey TagDeleteHoverBackgroundBrush { get; } = new(typeof(MosaicTheme), "TagDeleteHoverBackgroundBrush");

        public static ComponentResourceKey ButtonBorderThickness { get; } = new(typeof(MosaicTheme), "ButtonBorderThickness");

        /// <summary>
        /// Gets the resource key for the corner radius applied to Mosaic button templates.
        /// </summary>
        public static ComponentResourceKey ButtonCornerRadius { get; } = new(typeof(MosaicTheme), "ButtonCornerRadius");

        public static ComponentResourceKey WindowTitleBarButtonStyle { get; } = new(typeof(MosaicTheme), "WindowTitleBarButtonStyle");

        public static ComponentResourceKey WindowTitleBarCloseButtonStyle { get; } = new(typeof(MosaicTheme), "WindowTitleBarCloseButtonStyle");

        /// <summary>
        /// A <see cref="System.Windows.Controls.ControlTemplate"/> for a <see cref="System.Windows.Window"/> that renders the
        /// window's own <c>BorderBrush</c>/<c>BorderThickness</c> as a rounded border whose corner radius follows the
        /// <see cref="Behaviors.WindowChromeBehavior.CornerRadiusProperty"/>, so a border set on the window follows the
        /// rounded chrome corners instead of being clipped. Applied automatically when
        /// <see cref="Behaviors.WindowChromeBehavior.RoundBorderProperty"/> is enabled.
        /// </summary>
        public static ComponentResourceKey RoundedWindowTemplate { get; } = new(typeof(MosaicTheme), "RoundedWindowTemplate");

        /// <summary>
        /// Gets the resource key for the height of a <see cref="System.Windows.Controls.DataGrid"/>
        /// column header. Override it in a local resource scope to tighten grid density without
        /// re-templating the grid.
        /// </summary>
        public static ComponentResourceKey DataGridColumnHeaderHeight { get; } = new(typeof(MosaicTheme), "DataGridColumnHeaderHeight");

        // Ribbon
        /// <summary>
        /// Gets the resource key for the color: Surface behind the Ribbon tab strip and around the command card.
        /// </summary>
        public static ComponentResourceKey RibbonTabStripBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonTabStripBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Surface behind the Ribbon tab strip and around the command card.
        /// </summary>
        public static ComponentResourceKey RibbonTabStripBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonTabStripBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of the Ribbon command card that hosts the selected tab's groups.
        /// </summary>
        public static ComponentResourceKey RibbonBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of the Ribbon command card that hosts the selected tab's groups.
        /// </summary>
        public static ComponentResourceKey RibbonBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Border of the Ribbon command card.
        /// </summary>
        public static ComponentResourceKey RibbonBorderColor { get; } = new(typeof(MosaicTheme), "RibbonBorderColor");

        /// <summary>
        /// Gets the resource key for the brush: Border of the Ribbon command card.
        /// </summary>
        public static ComponentResourceKey RibbonBorderBrush { get; } = new(typeof(MosaicTheme), "RibbonBorderBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of a Ribbon command under the pointer.
        /// </summary>
        public static ComponentResourceKey RibbonItemHoverBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonItemHoverBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of a Ribbon command under the pointer.
        /// </summary>
        public static ComponentResourceKey RibbonItemHoverBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonItemHoverBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Border of a Ribbon command under the pointer (visible in high contrast).
        /// </summary>
        public static ComponentResourceKey RibbonItemHoverBorderColor { get; } = new(typeof(MosaicTheme), "RibbonItemHoverBorderColor");

        /// <summary>
        /// Gets the resource key for the brush: Border of a Ribbon command under the pointer (visible in high contrast).
        /// </summary>
        public static ComponentResourceKey RibbonItemHoverBorderBrush { get; } = new(typeof(MosaicTheme), "RibbonItemHoverBorderBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of a pressed Ribbon command.
        /// </summary>
        public static ComponentResourceKey RibbonItemPressedBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonItemPressedBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of a pressed Ribbon command.
        /// </summary>
        public static ComponentResourceKey RibbonItemPressedBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonItemPressedBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of a checked Ribbon toggle.
        /// </summary>
        public static ComponentResourceKey RibbonItemCheckedBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonItemCheckedBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of a checked Ribbon toggle.
        /// </summary>
        public static ComponentResourceKey RibbonItemCheckedBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonItemCheckedBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Border of a checked Ribbon toggle, a non-color cue for the checked state.
        /// </summary>
        public static ComponentResourceKey RibbonItemCheckedBorderColor { get; } = new(typeof(MosaicTheme), "RibbonItemCheckedBorderColor");

        /// <summary>
        /// Gets the resource key for the brush: Border of a checked Ribbon toggle, a non-color cue for the checked state.
        /// </summary>
        public static ComponentResourceKey RibbonItemCheckedBorderBrush { get; } = new(typeof(MosaicTheme), "RibbonItemCheckedBorderBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of Ribbon drop-downs, collapsed-group and overflow popups.
        /// </summary>
        public static ComponentResourceKey RibbonPopupBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonPopupBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of Ribbon drop-downs, collapsed-group and overflow popups.
        /// </summary>
        public static ComponentResourceKey RibbonPopupBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonPopupBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Border of Ribbon popups.
        /// </summary>
        public static ComponentResourceKey RibbonPopupBorderColor { get; } = new(typeof(MosaicTheme), "RibbonPopupBorderColor");

        /// <summary>
        /// Gets the resource key for the brush: Border of Ribbon popups.
        /// </summary>
        public static ComponentResourceKey RibbonPopupBorderBrush { get; } = new(typeof(MosaicTheme), "RibbonPopupBorderBrush");

        /// <summary>
        /// Gets the resource key for the color: Foreground of the selected Ribbon tab header.
        /// </summary>
        public static ComponentResourceKey RibbonTabSelectedForegroundColor { get; } = new(typeof(MosaicTheme), "RibbonTabSelectedForegroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Foreground of the selected Ribbon tab header.
        /// </summary>
        public static ComponentResourceKey RibbonTabSelectedForegroundBrush { get; } = new(typeof(MosaicTheme), "RibbonTabSelectedForegroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Underline indicator of the selected Ribbon tab header.
        /// </summary>
        public static ComponentResourceKey RibbonTabIndicatorColor { get; } = new(typeof(MosaicTheme), "RibbonTabIndicatorColor");

        /// <summary>
        /// Gets the resource key for the brush: Underline indicator of the selected Ribbon tab header.
        /// </summary>
        public static ComponentResourceKey RibbonTabIndicatorBrush { get; } = new(typeof(MosaicTheme), "RibbonTabIndicatorBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of the Backstage navigation pane.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of the Backstage navigation pane.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Foreground of the Backstage navigation pane.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationForegroundColor { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationForegroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Foreground of the Backstage navigation pane.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationForegroundBrush { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationForegroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of a Backstage navigation entry under the pointer.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationHoverBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationHoverBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of a Backstage navigation entry under the pointer.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationHoverBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationHoverBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of the selected Backstage navigation entry.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationSelectedBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationSelectedBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of the selected Backstage navigation entry.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageNavigationSelectedBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonBackstageNavigationSelectedBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of the Backstage content area.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageContentBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonBackstageContentBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of the Backstage content area.
        /// </summary>
        public static ComponentResourceKey RibbonBackstageContentBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonBackstageContentBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Background of Ribbon key tip badges.
        /// </summary>
        public static ComponentResourceKey RibbonKeyTipBackgroundColor { get; } = new(typeof(MosaicTheme), "RibbonKeyTipBackgroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Background of Ribbon key tip badges.
        /// </summary>
        public static ComponentResourceKey RibbonKeyTipBackgroundBrush { get; } = new(typeof(MosaicTheme), "RibbonKeyTipBackgroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Foreground of Ribbon key tip badges.
        /// </summary>
        public static ComponentResourceKey RibbonKeyTipForegroundColor { get; } = new(typeof(MosaicTheme), "RibbonKeyTipForegroundColor");

        /// <summary>
        /// Gets the resource key for the brush: Foreground of Ribbon key tip badges.
        /// </summary>
        public static ComponentResourceKey RibbonKeyTipForegroundBrush { get; } = new(typeof(MosaicTheme), "RibbonKeyTipForegroundBrush");

        /// <summary>
        /// Gets the resource key for the color: Border of Ribbon key tip badges.
        /// </summary>
        public static ComponentResourceKey RibbonKeyTipBorderColor { get; } = new(typeof(MosaicTheme), "RibbonKeyTipBorderColor");

        /// <summary>
        /// Gets the resource key for the brush: Border of Ribbon key tip badges.
        /// </summary>
        public static ComponentResourceKey RibbonKeyTipBorderBrush { get; } = new(typeof(MosaicTheme), "RibbonKeyTipBorderBrush");

        // Typography
        public static ComponentResourceKey FontFamily { get; } = new(typeof(MosaicTheme), "FontFamily");

        public static ComponentResourceKey MonospaceFontFamily { get; } = new(typeof(MosaicTheme), "MonospaceFontFamily");

        public static ComponentResourceKey FontSizeSmall { get; } = new(typeof(MosaicTheme), "FontSizeSmall");

        public static ComponentResourceKey FontSizeNormal { get; } = new(typeof(MosaicTheme), "FontSizeNormal");

        public static ComponentResourceKey FontSizeLarge { get; } = new(typeof(MosaicTheme), "FontSizeLarge");

        /// <summary>
        /// Gets the resource key for the document tab header font size.
        /// </summary>
        public static ComponentResourceKey DocumentTabHeaderFontSize { get; } = new(typeof(MosaicTheme), "DocumentTabHeaderFontSize");
    }
}
