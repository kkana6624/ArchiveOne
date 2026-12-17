using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>Edits the real loaded disc; navigation never creates a second disc session.</summary>
public partial class MetadataViewModel : ObservableObject, IDisposable
{
    public CdRipperViewModel Session { get; }
    public ObservableCollection<TrackMetadataViewModel> TrackMetadata { get; } = [];
    [ObservableProperty] public partial string StatusMessage { get; set; } = UiText.Get("MetadataHint");
    [ObservableProperty] public partial bool IsDirty { get; set; }
    public bool CanApply => Session.CanEdit && Session.HasDisc && IsDirty;

    public MetadataViewModel(CdRipperViewModel session)
    {
        Session = session;
        session.MetadataChanged += SessionMetadataChanged;
        session.PropertyChanged += SessionPropertyChanged;
        ReloadEditors();
    }

    private void SessionPropertyChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(Session.CanEdit)) RefreshCommands(); }
    private void SessionMetadataChanged(object? sender, EventArgs args) => ReloadEditors();

    private void ReloadEditors()
    {
        foreach (var item in TrackMetadata) item.PropertyChanged -= EditChanged;
        TrackMetadata.Clear();
        foreach (var track in Session.Tracks)
        {
            var metadata = track.Metadata ?? new TrackMetadata
            {
                Title = track.DisplayTitle, Artist = string.Empty, Album = string.Empty,
                TrackNumber = track.TrackNumber, TotalTracks = Session.Tracks.Count,
                ArchiveOneId = Guid.NewGuid(), Duration = track.Duration
            };
            var editor = new TrackMetadataViewModel(metadata);
            editor.PropertyChanged += EditChanged;
            TrackMetadata.Add(editor);
        }
        IsDirty = false;
        StatusMessage = UiText.Get(Session.HasDisc ? "MetadataHint" : "MetadataNoDisc");
        RefreshCommands();
    }
    private void EditChanged(object? sender, PropertyChangedEventArgs args) { IsDirty = true; }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void ApplyEdits()
    {
        if (TrackMetadata.Any(t => string.IsNullOrWhiteSpace(t.Title) || string.IsNullOrWhiteSpace(t.Artist) || string.IsNullOrWhiteSpace(t.Album)))
        { StatusMessage = UiText.Get("MetadataRequired"); return; }
        Session.ApplyEdits(TrackMetadata.Select(t => t.ToTrackMetadata()).ToArray());
        StatusMessage = UiText.Get("MetadataApplied");
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void DiscardEdits() => ReloadEditors();

    partial void OnIsDirtyChanged(bool value)
    { Session.HasPendingMetadataEdits = value; RefreshCommands(); }
    private void RefreshCommands()
    { OnPropertyChanged(nameof(CanApply)); ApplyEditsCommand.NotifyCanExecuteChanged(); DiscardEditsCommand.NotifyCanExecuteChanged(); }

    public void Dispose()
    {
        Session.MetadataChanged -= SessionMetadataChanged;
        Session.PropertyChanged -= SessionPropertyChanged;
        foreach (var item in TrackMetadata) item.PropertyChanged -= EditChanged;
    }
}
