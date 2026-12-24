# Acrylic Theme

The Acrylic theme puts dark, translucent controls over a blurred image. It covers the Mosaic controls and, when `Native="True"` is set, the built-in WPF controls.

The image is a fixed material, not a live view of what is behind the window. It is blurred, darkened, and rendered once, so moving the window does not change it. The accent colors come from the image as well.

## Quick Start

If your app already uses `ThemeManager`, change its `Theme` in `App.xaml`:

```xml
<mosaic:ThemeManager
    Native="True"
    SystemColors="True"
    Theme="Acrylic" />
```

Then check two things in each window:

1. The window's `Background` uses `MosaicTheme.WindowBackgroundBrush`. This is the brush that paints the image.
2. Nothing opaque covers the window. See [Update Your Own Views](#update-your-own-views).

If your app does not use Mosaic yet, follow [Getting Started](../README.md#getting-started) first.

| Setting | Recommended value | Why |
|---|---|---|
| `Native` | `True` | Without it, built-in WPF controls keep their default Windows look. |
| `SystemColors` | `True` | Makes elements that use the `SystemColors` brushes translucent too. |

## Set Up the Window

This is a complete window. The window has the image, and the content uses translucent brushes on top of it.

```xml
<Window
    x:Class="YourApp.MainWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:mosaic="http://schemas.apexgate.net/wpf/mosaic-ui"
    Title="Your App"
    Width="1000"
    Height="600"
    mosaic:WindowChromeBehavior.CaptionHeight="0"
    mosaic:WindowChromeBehavior.CornerRadius="10"
    mosaic:WindowChromeBehavior.IsEnabled="True"
    mosaic:WindowChromeBehavior.ResizeBorderThickness="5"
    Background="{DynamicResource {x:Static mosaic:MosaicTheme.WindowBackgroundBrush}}"
    Foreground="{DynamicResource {x:Static mosaic:MosaicTheme.WindowForegroundBrush}}">

    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="35" />
            <RowDefinition Height="*" />
        </Grid.RowDefinitions>

        <mosaic:WindowTitleBar Grid.Row="0" />

        <!--  A card: a light tint that lets the image through  -->
        <Border
            Grid.Row="1"
            Margin="12"
            Padding="12"
            Background="{DynamicResource {x:Static mosaic:MosaicTheme.ControlBackgroundBrush}}"
            BorderBrush="{DynamicResource {x:Static mosaic:MosaicTheme.ControlBorderBrush}}"
            BorderThickness="1"
            CornerRadius="6">
            <TextBox VerticalAlignment="Top" Text="Text boxes are darker insets." />
        </Border>
    </Grid>
</Window>
```

You do not need `AllowsTransparency`, because the window itself is opaque.

## Choose the Image

### Desktop wallpaper (default)

With no other settings, the theme uses the current desktop wallpaper. If there is no wallpaper file it can read, it uses the Windows accent color.

The wallpaper is read when the theme is applied. To pick up a wallpaper that changed while your app was running, call `RefreshAcrylic()`:

```csharp
AppServices.GetRequiredService<ThemeManager>().RefreshAcrylic();
```

### Windows accent color

This creates a gradient from the accent color and ignores the wallpaper:

```xml
<mosaic:ThemeManager
    AcrylicSource="SystemAccent"
    Native="True"
    SystemColors="True"
    Theme="Acrylic" />
```

### Your own image

Add the image to your project as a resource:

```xml
<ItemGroup>
    <Resource Include="Assets\backdrop.jpg" />
</ItemGroup>
```

Then set `AcrylicImage`:

```xml
<mosaic:ThemeManager
    AcrylicImage="/Assets/backdrop.jpg"
    Native="True"
    SystemColors="True"
    Theme="Acrylic" />
```

`AcrylicImage` takes priority over `AcrylicSource`. Set it back to `null` to return to the source.

Tips for choosing an image:

- Large areas of color work best. Fine detail disappears in the blur.
- A small image is enough. The theme scales it down before blurring it.
- Bright images are fine. The theme darkens them so white text stays readable.
- The most prominent hue in the image becomes the accent color.

### An image the user picks

Load the file at a small size, and freeze it. A frozen image is processed only once, so later theme switches are faster.

```csharp
using System.Windows.Media.Imaging;
using Argus.Memory;
using Mosaic.UI.Wpf.Themes;

private static void UseBackdrop(string path)
{
    var image = new BitmapImage();
    image.BeginInit();
    image.CacheOption = BitmapCacheOption.OnLoad; // Does not keep the file locked.
    image.DecodePixelWidth = 480;                 // The image is blurred, so this is enough.
    image.UriSource = new Uri(path);
    image.EndInit();
    image.Freeze();

    AppServices.GetRequiredService<ThemeManager>().AcrylicImage = image;
}
```

`EndInit` throws an exception if the file is missing or is not an image, so handle errors when the path comes from a user.

## Switch Themes at Runtime

```csharp
using Argus.Memory;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Themes;

var themes = AppServices.GetRequiredService<ThemeManager>();

themes.Theme = MosaicThemeMode.Acrylic;
themes.AcrylicSource = AcrylicBackdropSource.SystemAccent;
```

Changes apply immediately to anything that uses `DynamicResource`. `CycleTheme()` includes Acrylic, between Blackest and Blue.

`ThemeManager` does not save the theme or the image. To restore them the next time your app starts, store the theme and the image path in your own settings and set them again at startup.

## Update Your Own Views

Mosaic controls need no changes. Your own panels and popups might, because other themes use one opaque color for windows, panels, and popups, and Acrylic does not.

| Where | Brush |
|---|---|
| The window | `WindowBackgroundBrush` |
| A panel or page inside the window | `SurfaceBackgroundBrush` |
| A card or raised area | `ControlBackgroundBrush` or `ControlBackgroundLightBrush` |
| A text input, list, or editor | `ControlTextBackgroundBrush` |
| A popup or floating panel | `PopupBackgroundBrush` |
| A popup that would otherwise use `ControlBackgroundBrush` | `PopupControlBackgroundBrush` |
| A popup that would otherwise use `ControlTextBackgroundBrush` | `PopupTextBackgroundBrush` |

These work in every theme. Outside Acrylic, the surface and popup brushes match the regular window, control, and text input colors.

### Panels

Do not use `WindowBackgroundBrush` on a panel. In Acrylic it paints a second copy of the image, scaled to that panel, and the edges do not line up with the window.

```xml
<!--  Paints a second copy of the image  -->
<Grid Background="{DynamicResource {x:Static mosaic:MosaicTheme.WindowBackgroundBrush}}" />

<!--  Lets the window's image through  -->
<Grid Background="{DynamicResource {x:Static mosaic:MosaicTheme.SurfaceBackgroundBrush}}" />
```

### Popups

Popups float over other content, so they need an opaque brush. With a translucent one, the text underneath shows through.

```xml
<Popup AllowsTransparency="True">
    <Border
        Padding="10"
        Background="{DynamicResource {x:Static mosaic:MosaicTheme.PopupBackgroundBrush}}"
        BorderBrush="{DynamicResource {x:Static mosaic:MosaicTheme.ControlBorderBrush}}"
        BorderThickness="1"
        CornerRadius="4">
        <TextBlock Text="Popup content" />
    </Border>
</Popup>
```

### Use DynamicResource

Reference theme brushes with `DynamicResource`. A `StaticResource` keeps the brush from the theme that was active when the view loaded.

## Troubleshooting

| Problem | Cause and fix |
|---|---|
| The image does not show | An opaque element covers the window. Look for hard-coded colors, and replace them with the brushes above. |
| The image repeats inside a panel | The panel uses `WindowBackgroundBrush`. Use `SurfaceBackgroundBrush`. |
| Text shows through a popup | The popup uses a translucent brush. Use one of the `Popup...` brushes. |
| Buttons or lists look like plain Windows controls | Set `Native="True"`. |
| The backdrop is a plain gradient | The wallpaper or image could not be read, so the theme used the accent color. The reason is written to the trace output, which Visual Studio shows in the Output window. |
| The backdrop shows an old wallpaper | Call `RefreshAcrylic()`. |
| `UseRoundedButtons` does nothing | Acrylic has its own rounded buttons and ignores this setting. |

## Reference

These members are on `ThemeManager`. The image settings have no effect in other themes.

| Member | Type | Default | Description |
|---|---|---|---|
| `Theme` | `MosaicThemeMode` | | Set to `Acrylic` to use this theme. |
| `AcrylicImage` | `ImageSource?` | `null` | The image to blur. When it is `null` or cannot be read, `AcrylicSource` is used. |
| `AcrylicSource` | `AcrylicBackdropSource` | `DesktopWallpaper` | `DesktopWallpaper` or `SystemAccent`. |
| `RefreshAcrylic()` | method | | Rebuilds the theme if Acrylic is active. |

To try the theme, run `MosaicWpfDemo` and open **Theme Settings**. Choose **Acrylic**, then use **Acrylic Backdrop** to change the image.
