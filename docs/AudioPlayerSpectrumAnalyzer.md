# AudioPlayerSpectrumAnalyzer

A real-time spectrum analyzer designed to pair with the AudioPlayer control. It captures audio from the default Windows output device.

Set `DisplayType` in XAML or bind it to change the visualization during playback.

| Mode | Appearance |
| --- | --- |
| `Bars` (default) | Vertical frequency bars with optional peak markers and an intensity gradient. |
| `Flames` | Layered contours rise and fall with the frequency bands. `BarBrush` sets the flame color. |
| `Acrylic` | Bass, mids, and treble pulse behind a translucent sheen drawn over `Background`. The glows use `BarBrush`, with `IntensityBrush` tinting the mids and treble when `UseColorIntensity` is enabled. |

```xml
<mosaic:AudioPlayerSpectrumAnalyzer Height="140" DisplayType="Flames" />
```

Use the **Visualization** dropdown in the Audio Player demo to switch modes while a track is playing.

![AudioPlayerSpectrumAnalyzer](./images/AudioPlayerSpectrumAnalyzer.png)

