using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;

namespace OpenDesker.Services;

/// <summary>
/// Watches User Desktop and Public Desktop directories for file creations, deletions, and renames,
/// notifying subscribers cleanly on the WPF UI thread.
/// </summary>
public sealed class DesktopWatcherService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly List<FileSystemWatcher> _watchers = new();

    public event Action<string>? ItemCreated;
    public event Action<string>? ItemDeleted;
    public event Action<string, string>? ItemRenamed;

    public DesktopWatcherService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public static IEnumerable<string> GetDesktopDirectories()
    {
        string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrEmpty(userDesktop) && Directory.Exists(userDesktop))
            yield return userDesktop;

        string publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        if (!string.IsNullOrEmpty(publicDesktop) &&
            Directory.Exists(publicDesktop) &&
            !publicDesktop.Equals(userDesktop, StringComparison.OrdinalIgnoreCase))
        {
            yield return publicDesktop;
        }
    }

    public static List<string> EnumerateDesktopItems()
    {
        var list = new List<string>();
        foreach (var dir in GetDesktopDirectories())
        {
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    if (!RuleEngine.ShouldIgnoreDesktopEntry(entry))
                        list.Add(entry);
                }
            }
            catch
            {
                // Ignore inaccessible entries
            }
        }
        return list;
    }

    public void Start()
    {
        Stop();
        foreach (var dir in GetDesktopDirectories())
        {
            try
            {
                var watcher = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    EnableRaisingEvents = true
                };

                watcher.Created += (_, e) =>
                {
                    if (!RuleEngine.ShouldIgnoreDesktopEntry(e.FullPath))
                        _dispatcher.BeginInvoke(() => ItemCreated?.Invoke(e.FullPath));
                };
                watcher.Deleted += (_, e) =>
                {
                    _dispatcher.BeginInvoke(() => ItemDeleted?.Invoke(e.FullPath));
                };
                watcher.Renamed += (_, e) =>
                {
                    if (!RuleEngine.ShouldIgnoreDesktopEntry(e.FullPath))
                        _dispatcher.BeginInvoke(() => ItemRenamed?.Invoke(e.OldFullPath, e.FullPath));
                };

                _watchers.Add(watcher);
            }
            catch
            {
                // Ignore watcher failure on restricted folder
            }
        }
    }

    public void Stop()
    {
        foreach (var w in _watchers)
        {
            w.EnableRaisingEvents = false;
            w.Dispose();
        }
        _watchers.Clear();
    }

    public void Dispose() => Stop();
}
