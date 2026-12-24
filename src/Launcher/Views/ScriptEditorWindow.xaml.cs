/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.ComponentModel;
using Mosaic.UI.Wpf.Controls.Scripting;
using MessageBox = Mosaic.UI.Wpf.Controls.MessageBox;

namespace Launcher.Views;

/// <summary>
/// Edits an item's script. The item changes only when the user saves.
/// </summary>
public partial class ScriptEditorWindow : Window
{
    private const string DefaultName = "New script";

    private readonly Action<LaunchItem> _saved;
    private string _savedName;

    /// <param name="item">The item whose script is edited. It does not have to be in the launcher yet.</param>
    /// <param name="environment">The environment that the script runs in.</param>
    /// <param name="settings">The settings that the backdrop follows.</param>
    /// <param name="saved">Called after the name and the script were saved to the item.</param>
    public ScriptEditorWindow(LaunchItem item, ScriptEnvironment environment, AppSettings settings, Action<LaunchItem> saved)
    {
        _saved = saved;
        this.Item = item;
        this.InitializeComponent();
        this.DataContext = item;
        Shade.DataContext = settings;

        NameField.Text = _savedName = item.Name.Length > 0 ? item.Name : DefaultName;
        NameField.TextChanged += (_, _) => Status.Text = "";
        this.UpdateTitle();

        Editor.Environment = environment;
        Editor.Text = item.Script;
        Editor.MarkSaved();
        Editor.SaveTextAsync = this.SaveAsync;
        Editor.PrepareScript = text => ScriptArguments.Apply(text, ArgumentsField.Text);
        DependencyPropertyDescriptor.FromProperty(Mosaic.UI.Wpf.Controls.ScriptEditorControl.IsModifiedProperty, Editor.GetType())
            .AddValueChanged(Editor, this.Editor_OnIsModifiedChanged);

        this.Loaded += (_, _) => this.Dispatcher.BeginInvoke(() => Editor.Editor?.TextArea.Focus(), DispatcherPriority.ContextIdle);
    }

    /// <summary>
    /// Gets the item whose script is edited.
    /// </summary>
    public LaunchItem Item { get; }

    private bool IsModified => Editor.IsModified || NameField.Text.Trim() != _savedName;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || !this.IsModified)
        {
            return;
        }

        this.Activate();
        var answer = MessageBox.Show(this, $"Save the changes to {NameField.Text.Trim()}?", "Edit script", MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question, MessageBoxResult.Yes);

        if (answer == MessageBoxResult.Yes)
        {
            this.Save(Editor.Text);
        }
        else
        {
            e.Cancel = answer != MessageBoxResult.No;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        // The descriptor would otherwise keep this window in memory.
        DependencyPropertyDescriptor.FromProperty(Mosaic.UI.Wpf.Controls.ScriptEditorControl.IsModifiedProperty, Editor.GetType())
            .RemoveValueChanged(Editor, this.Editor_OnIsModifiedChanged);
    }

    private Task SaveAsync(string text, CancellationToken cancellationToken)
    {
        this.Save(text);
        return Task.CompletedTask;
    }

    private void Save(string text)
    {
        var name = NameField.Text.Trim();
        NameField.Text = _savedName = name.Length > 0 ? name : DefaultName;
        this.Item.Name = _savedName;
        this.Item.Script = text;
        this.UpdateTitle();
        Status.Text = $"Saved at {DateTime.Now:t}";
        _saved(this.Item);
    }

    private void UpdateTitle() => this.Title = $"Edit script \u2013 {_savedName}";

    private void Editor_OnIsModifiedChanged(object? sender, EventArgs e)
    {
        if (Editor.IsModified)
        {
            Status.Text = "";
        }
    }

    private void Close_OnClick(object sender, RoutedEventArgs e) => this.Close();
}
