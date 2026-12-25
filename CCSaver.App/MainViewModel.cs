using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CCSaver.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CCSaver.App;

public partial class PromptButton(string label, IRelayCommand command)
{
    public string Label { get; } = label;
    public IRelayCommand Command { get; } = command;
}

public partial class MissingItem(MissingFile file) : ObservableObject
{
    public string RelPath { get; } = file.RelPath;
    public string SizeText { get; } = file.Size >= 1024 * 1024
        ? $"{file.Size / (1024.0 * 1024):0.0} MB"
        : $"{Math.Max(1, file.Size / 1024)} KB";
    [ObservableProperty] private bool _isChecked = true;
}

/// <summary>The window's state, and the Avalonia side of <see cref="IUi"/>.</summary>
public partial class MainViewModel : ObservableObject, IUi
{
    private readonly Store _store = Store.Default();
    private readonly Controller _controller;
    private TaskCompletionSource<int>? _prompt;
    private TaskCompletionSource<IReadOnlyList<string>>? _list;

    public Func<IStorageProvider?>? StorageProvider { get; set; }
    public Action? QuitApp { get; set; }

    [ObservableProperty] private string _statusText = "Starting…";
    [ObservableProperty] private string _downloadsText = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanPlay), nameof(ShowPlay))] private bool _busy = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanPlay), nameof(ShowPlay))] private bool _promptVisible;
    [ObservableProperty] private string _promptTitle = "";
    [ObservableProperty] private string _promptMessage = "";
    public ObservableCollection<PromptButton> PromptButtons { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanPlay), nameof(ShowPlay))] private bool _listVisible;
    [ObservableProperty] private string _listHeader = "";
    [ObservableProperty] private string _changedText = "";
    [ObservableProperty] private bool _hasChanged;
    public ObservableCollection<MissingItem> MissingItems { get; } = new();

    public bool ShowPlay => !PromptVisible && !ListVisible;
    public bool CanPlay => ShowPlay && !Busy;

    public MainViewModel()
    {
        _controller = new Controller(this, _store);
    }

    public async Task StartAsync()
    {
        Busy = true;
        var ok = await RunSafely(_controller.StartupAsync);
        DownloadsText = _controller.Downloads is { } d ? $"Downloads: {d}" : "";
        if (!ok) { QuitApp?.Invoke(); return; }
        Busy = false;
    }

    [RelayCommand]
    private async Task Play()
    {
        Busy = true;
        await RunSafely(async () => { await _controller.PlayAsync(); return true; });
        Busy = false;
    }

    /// <summary>Last line of defence: anything unexpected is still reported in plain English.</summary>
    private async Task<bool> RunSafely(Func<Task<bool>> work)
    {
        try { return await work(); }
        catch (Exception ex)
        {
            _store.Log($"Unexpected error: {ex}");
            await Ask("Something went wrong",
                "CC Saver ran into a problem it didn't expect:\n\n" + ex.Message +
                "\n\nNothing in your Downloads was removed. If a game session was in progress, " +
                "CC Saver will offer to check it next time it opens. Details are in the log.", "OK");
            StatusText = "Click Play to start The Sims 2.";
            return true;
        }
    }

    [RelayCommand]
    private void OpenLog()
    {
        if (File.Exists(_store.LogFile)) Process.Start("/usr/bin/open", ["-R", _store.LogFile]);
    }

    // ---------------- IUi

    public void Status(string text) => Dispatcher.UIThread.Post(() => StatusText = text);

    public Task<int> Ask(string title, string message, params string[] buttons)
    {
        _prompt = new TaskCompletionSource<int>();
        PromptTitle = title;
        PromptMessage = message;
        PromptButtons.Clear();
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            PromptButtons.Add(new PromptButton(buttons[i], new RelayCommand(() =>
            {
                PromptVisible = false;
                _prompt?.TrySetResult(index);
            })));
        }
        PromptVisible = true;
        return _prompt.Task;
    }

    public Task<IReadOnlyList<string>> ChooseFilesToPutBack(IReadOnlyList<MissingFile> missing, IReadOnlyList<string> changed)
    {
        _list = new TaskCompletionSource<IReadOnlyList<string>>();
        MissingItems.Clear();
        foreach (var m in missing) MissingItems.Add(new MissingItem(m));
        ListHeader = $"These {missing.Count} file{(missing.Count == 1 ? " was" : "s were")} removed from Downloads while you played. " +
                     "Untick any you deleted on purpose, then click Put Them Back.";
        HasChanged = changed.Count > 0;
        ChangedText = HasChanged
            ? "Changed while you played (for your information; CC Saver never overwrites files):\n" + string.Join("\n", changed)
            : "";
        ListVisible = true;
        return _list.Task;
    }

    [RelayCommand]
    private void PutBack()
    {
        ListVisible = false;
        _list?.TrySetResult(MissingItems.Where(i => i.IsChecked).Select(i => i.RelPath).ToList());
    }

    [RelayCommand] private void SelectAll() { foreach (var i in MissingItems) i.IsChecked = true; }
    [RelayCommand] private void SelectNone() { foreach (var i in MissingItems) i.IsChecked = false; }

    public async Task<string?> PickFolder(string title)
    {
        var sp = StorageProvider?.Invoke();
        if (sp == null) return null;
        var picked = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }
}
