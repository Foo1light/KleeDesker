using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OpenDesker.Interop;
using OpenDesker.Services;

namespace OpenDesker.Views;

public sealed class SearchResultItem
{
    public string BoxTitle { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
}

public partial class QuickSearchWindow : Window
{
    private readonly FenceManager _manager;
    private readonly ShellIconService _iconService;
    private readonly List<(string BoxTitle, string FilePath, string DisplayName)> _index = new();

    public QuickSearchWindow(FenceManager manager, ShellIconService iconService)
    {
        InitializeComponent();
        _manager = manager;
        _iconService = iconService;

        var loc = LocalizationService.Instance;
        PlaceholderText.Text = loc["QuickSearchPlaceholder"];
        HintText.Text = loc["QuickSearchHint"];

        foreach (var (box, path) in _manager.EnumerateAllSearchableItems())
        {
            _index.Add((box, path, ShellIconService.GetDisplayName(path, _manager.Config.ShowFileExtensions)));
        }

        Loaded += (_, _) =>
        {
            UpdateResults(string.Empty);
            SearchBox.Focus();
        };
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        PlaceholderText.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        UpdateResults(SearchBox.Text.Trim());
    }

    private void UpdateResults(string query)
    {
        IEnumerable<(string BoxTitle, string FilePath, string DisplayName)> matches;
        if (string.IsNullOrEmpty(query))
        {
            matches = _index.Take(12);
        }
        else
        {
            matches = _index
                .Where(x => x.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            x.BoxTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            Path.GetFileName(x.FilePath).Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.DisplayName.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                .ThenBy(x => x.DisplayName)
                .Take(20);
        }

        var items = matches.Select(x => new SearchResultItem
        {
            BoxTitle = x.BoxTitle,
            DisplayName = x.DisplayName,
            FullPath = x.FilePath,
            Icon = _iconService.GetIcon(x.FilePath, 32)
        }).ToList();

        ResultsList.ItemsSource = items;
        if (items.Count > 0) ResultsList.SelectedIndex = 0;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            if (ResultsList.Items.Count > 0)
            {
                ResultsList.SelectedIndex = Math.Min(ResultsList.Items.Count - 1, ResultsList.SelectedIndex + 1);
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (ResultsList.Items.Count > 0)
            {
                ResultsList.SelectedIndex = Math.Max(0, ResultsList.SelectedIndex - 1);
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            bool openLocation = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            LaunchSelected(openLocation);
            e.Handled = true;
        }
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => LaunchSelected(false);

    private void LaunchSelected(bool openLocation)
    {
        if (ResultsList.SelectedItem is not SearchResultItem item) return;
        try
        {
            if (openLocation)
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.FullPath}\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true });
        }
        catch { }
        Close();
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        try { Close(); } catch { }
    }
}
