/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml;
using Mosaic.UI.Wpf.Themes;

namespace MosaicWpfDemo.Views.Examples
{
    /// <summary>
    /// A live XAML prototyping surface: markup typed into the editor is parsed with
    /// <see cref="XamlReader"/> and rendered in the preview pane whenever it is valid.
    /// </summary>
    public partial class XamlPlaygroundExample
    {
        /// <summary>
        /// The opening tag that wraps the editor content. It declares the namespaces so the
        /// user's markup can use the default, x:, mosaic: and sys: prefixes without declaring them.
        /// It ends with a line break so error line numbers can be mapped back to the editor.
        /// </summary>
        private const string WrapperOpen =
            "<Grid xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
            "xmlns:mosaic=\"http://schemas.apexgate.net/wpf/mosaic-ui\" " +
            "xmlns:sys=\"clr-namespace:System;assembly=mscorlib\">\n";

        private const string WrapperClose = "\n</Grid>";

        private const string DefaultXaml = """
        <StackPanel Margin="10">
            <mosaic:Shield
                Label="Mosaic UI"
                Value="XAML Playground"
                ValueBackgroundBrush="CornflowerBlue"
                ValueForegroundBrush="White" />
        </StackPanel>
        """;

        /// <summary>
        /// Debounces parsing so the preview is only rebuilt after the user pauses typing.
        /// </summary>
        private readonly DispatcherTimer _parseTimer;

        public XamlPlaygroundExample()
        {
            InitializeComponent();

            _parseTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            _parseTimer.Tick += this.ParseTimer_Tick;

            this.Editor.Text = DefaultXaml;
            this.Editor.TextChanged += this.Editor_TextChanged;

            this.UpdatePreview();
        }

        private void Editor_TextChanged(object? sender, EventArgs e)
        {
            _parseTimer.Stop();
            _parseTimer.Start();
        }

        private void ParseTimer_Tick(object? sender, EventArgs e)
        {
            _parseTimer.Stop();
            this.UpdatePreview();
        }

        /// <summary>
        /// Parses the editor content and, if it is valid XAML, replaces the preview with the result.
        /// On failure the previous preview is kept and the error is reported in the status line.
        /// </summary>
        private void UpdatePreview()
        {
            string text = this.Editor.Text;

            if (string.IsNullOrWhiteSpace(text))
            {
                this.PreviewHost.Content = null;
                this.SetStatus("Enter some XAML to preview.", isError: false);
                return;
            }

            try
            {
                var element = XamlReader.Parse(WrapperOpen + text + WrapperClose);

                if (element is Window)
                {
                    this.SetStatus("A Window cannot be hosted in the preview; use a panel or control instead.", isError: true);
                    return;
                }

                this.PreviewHost.Content = element;
                this.SetStatus("XAML is valid.", isError: false);
            }
            catch (XamlParseException ex)
            {
                this.SetStatus(FormatError(ex.Message, ex.LineNumber, ex.LinePosition), isError: true);
            }
            catch (XmlException ex)
            {
                this.SetStatus(FormatError(ex.Message, ex.LineNumber, ex.LinePosition), isError: true);
            }
            catch (Exception ex)
            {
                this.SetStatus(ex.Message, isError: true);
            }
        }

        /// <summary>
        /// Builds an error message whose line number refers to the editor rather than the wrapped document.
        /// </summary>
        private static string FormatError(string message, int line, int position)
        {
            // The wrapper's opening tag occupies the first line, so shift everything up by one.
            int editorLine = line - 1;

            // Both exception types embed the (unadjusted) location in their message; remove it.
            message = Regex.Replace(message, @"\s*(Line number '\d+' and line position '\d+'|Line \d+, position \d+)\.?", string.Empty).Trim();

            return editorLine >= 1
                ? $"Line {editorLine}, position {position}: {message}"
                : message;
        }

        private void SetStatus(string message, bool isError)
        {
            this.StatusText.Text = message;
            this.StatusText.SetResourceReference(ForegroundProperty,
                isError ? MosaicTheme.ErrorBrush : MosaicTheme.WindowForegroundBrush);
        }
    }
}
