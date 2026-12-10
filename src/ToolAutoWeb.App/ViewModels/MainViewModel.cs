using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private const int MaxActivityLogEntries = 300;

    private readonly ISessionScheduler _scheduler;
    private readonly Dictionary<string, SessionViewModel> _byId = new();

    public MainViewModel(ISessionScheduler scheduler)
    {
        _scheduler = scheduler;

        foreach (var id in scheduler.SessionIds)
        {
            var vm = new SessionViewModel(scheduler.GetConfig(id), scheduler);
            _byId[id] = vm;
            Sessions.Add(vm);
        }

        // SessionScheduler raises this from whatever background thread the
        // TaskRunner loop is on — never touch Avalonia-bound collections/properties
        // without marshalling back to the UI thread first.
        _scheduler.StatusChanged += OnStatusChanged;
    }

    public ObservableCollection<SessionViewModel> Sessions { get; } = new();

    public ObservableCollection<string> ActivityLog { get; } = new();

    [RelayCommand]
    private Task StartAllAsync() => Task.WhenAll(Sessions
        .Where(s => s.StartCommand.CanExecute(null))
        .Select(s => s.StartCommand.ExecuteAsync(null)));

    [RelayCommand]
    private Task StopAllAsync() => _scheduler.StopAllAsync();

    private void OnStatusChanged(SessionState state)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_byId.TryGetValue(state.SessionId, out var vm))
            {
                vm.Apply(state);
            }

            ActivityLog.Insert(0, $"[{state.TimestampUtc:HH:mm:ss}] {state.SessionId}: {state.Message}");
            while (ActivityLog.Count > MaxActivityLogEntries)
            {
                ActivityLog.RemoveAt(ActivityLog.Count - 1);
            }
        });
    }
}
