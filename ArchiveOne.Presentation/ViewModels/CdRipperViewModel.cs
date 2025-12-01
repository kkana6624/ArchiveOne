using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Common;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Presentation.ViewModels;

public partial class CdRipperViewModel : ObservableObject, IDisposable
{
    private readonly IDriveDetectionService _driveDetectionService;
    private readonly IMetadataService _metadataService;
    private readonly ILogger<CdRipperViewModel> _logger;
    private readonly ILoggerFactory _loggerFactory;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private ObservableCollection<CdDriveInfo> _availableDrives = [];

    [ObservableProperty]
    private CdDriveInfo? _selectedDrive;

    [ObservableProperty]
    private Disc? _loadedDisc;

    [ObservableProperty]
    private ObservableCollection<TrackViewModel> _tracks = [];

    [ObservableProperty]
    private double _overallProgress;

    [ObservableProperty]
    private string _outputDirectory = string.Empty;

    [ObservableProperty]
    private bool _canLoadDisc;

    [ObservableProperty]
    private bool _canStartRip;

    [ObservableProperty]
    private ObservableCollection<EncoderConfigViewModel> _encoderConfigs = [];

    private CancellationTokenSource? _cancellationTokenSource;

    [ObservableProperty]
    private bool _isRipping;

    private bool _isDisposed;

    public CdRipperViewModel(
        IDriveDetectionService driveDetectionService,
        IMetadataService metadataService,
        ILogger<CdRipperViewModel> logger,
        ILoggerFactory loggerFactory)
    {
        _driveDetectionService = driveDetectionService;
        _metadataService = metadataService;
        _logger = logger;
        _loggerFactory = loggerFactory;

        // Set default output directory
        OutputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            "ArchiveOne");

        // Initialize encoder configurations
        InitializeEncoderConfigs();
    }

    private void InitializeEncoderConfigs()
    {
        EncoderConfigs.Add(EncoderConfigViewModel.CreateWavConfig());
        EncoderConfigs.Add(EncoderConfigViewModel.CreateFlacConfig());
        EncoderConfigs.Add(EncoderConfigViewModel.CreateMp3Config());
    }

    public int SelectedTrackCount => Tracks.Count(t => t.IsSelected && t.IsAudioTrack);

    // Helper property for UI binding
    public string SelectedTrackCountString
    {
        get
        {
            var trackCount = Tracks.Count;
            var selectedCount = SelectedTrackCount;
            if (trackCount == 0)
                return "Select tracks to rip";
            return $"{trackCount} track(s) loaded, {selectedCount} selected";
        }
    }

    public int EnabledEncoderCount => EncoderConfigs.Count(e => e.IsEnabled);

    /// <summary>
    /// Gets the album information display text (Album - Artist).
    /// Returns empty string if no tracks are loaded.
    /// </summary>
    public string AlbumDisplayText
    {
        get
        {
            if (Tracks.Count == 0)
                return string.Empty;

            var firstTrack = Tracks.FirstOrDefault();
            if (firstTrack == null || !firstTrack.HasMetadata)
                return string.Empty;

            return $"{firstTrack.DisplayAlbum} - {firstTrack.DisplayArtist}";
        }
    }

    [RelayCommand]
    private async Task LoadDrivesAsync()
    {
        try
        {
            IsLoading = true;
            StatusMessage = "Loading drives...";

            _logger.LogInformation("Loading available CD drives");

            var result = await _driveDetectionService.GetAvailableDrivesAsync();

            if (result.IsFailure)
            {
                AvailableDrives.Clear();
                CanLoadDisc = false;
                StatusMessage = result.Error!.Value.Message;
                _logger.LogWarning("No CD drives found");
                return;
            }

            var drives = result.Value;

            AvailableDrives.Clear();
            foreach (var drive in drives)
            {
                AvailableDrives.Add(drive);
            }

            if (AvailableDrives.Any())
            {
                SelectedDrive = AvailableDrives.First();
                CanLoadDisc = true;
                StatusMessage = $"Found {AvailableDrives.Count} CD drive(s)";
                _logger.LogInformation("Found {Count} drives", AvailableDrives.Count);
            }
            else
            {
                CanLoadDisc = false;
                StatusMessage = "No CD drives found";
                _logger.LogWarning("No CD drives found");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load drives");
            StatusMessage = $"Error: {ex.Message}";
            CanLoadDisc = false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanLoadDisc))]
    private async Task LoadDiscAsync()
    {
        if (SelectedDrive == null)
        {
            StatusMessage = "No drive selected";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "Reading disc...";

            _logger.LogInformation("Loading disc from drive {Drive}", SelectedDrive.DisplayName);

            var cdDrive = new WindowsCdDriveAdapter(SelectedDrive);

            var isPresent = await cdDrive.IsDiscPresentAsync();
            if (!isPresent)
            {
                StatusMessage = "No disc in drive";
                _logger.LogWarning("No disc present in drive");
                return;
            }

            var tocResult = await cdDrive.ReadTocAsync();
            if (tocResult.IsFailure)
            {
                StatusMessage = $"Failed to read disc: {tocResult.Error!.Value.Message}";
                _logger.LogError("Failed to read TOC: {Error}", tocResult.Error.Value.Message);
                return;
            }

            var disc = tocResult.Value;
            LoadedDisc = disc;

            // Automatically search for metadata
            await SearchAndApplyMetadataAsync(disc);

            CanStartRip = Tracks.Count > 0;
            StatusMessage = $"Loaded: {Tracks.Count} audio track(s), Total: {disc.TotalDuration:mm\\:ss}";

            OnPropertyChanged(nameof(SelectedTrackCountString));
            OnPropertyChanged(nameof(AlbumDisplayText)); // Notify album info changed
            _logger.LogInformation("Loaded disc with {Count} audio tracks", Tracks.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load disc");
            StatusMessage = $"Error: {ex.Message}";
            CanStartRip = false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartRip))]
    private async Task StartRipAsync()
    {
        if (SelectedDrive == null || LoadedDisc == null)
        {
            StatusMessage = "No disc loaded";
            return;
        }

        var selectedTracks = Tracks.Where(t => t.IsSelected).ToList();
        if (!selectedTracks.Any())
        {
            StatusMessage = "No tracks selected";
            return;
        }

        var enabledEncoders = EncoderConfigs.Where(e => e.IsEnabled).ToList();
        if (!enabledEncoders.Any())
        {
            StatusMessage = "No encoders enabled";
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        var cancellationToken = _cancellationTokenSource.Token;

        try
        {
            IsLoading = true;
            IsRipping = true;
            CanStartRip = false;
            StatusMessage = $"Ripping {selectedTracks.Count} track(s) to {enabledEncoders.Count} format(s)...";

            var encoderNamesList = string.Join(", ", enabledEncoders.Select(e => e.EncoderName));
            _logger.LogInformation("Starting rip of {Count} tracks to {Formats} formats: {EncoderNames}",
                selectedTracks.Count,
                enabledEncoders.Count,
                encoderNamesList);

            Directory.CreateDirectory(OutputDirectory);

            var cdDrive = new WindowsCdDriveAdapter(SelectedDrive);
            var ripperLogger = _loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);
            var pipelineLogger = _loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            for (int i = 0; i < selectedTracks.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    _logger.LogInformation("Ripping cancelled by user");
                    break;
                }

                var trackVm = selectedTracks[i];
                trackVm.Reset();
                var enabledEncoderNames = enabledEncoders.Select(e => e.EncoderName).ToList();
                trackVm.InitializeEncoderStatuses(enabledEncoderNames);
                trackVm.Status = "Starting...";

                var encoders = new Dictionary<IEncoder, string>();

                foreach (var encoderConfig in enabledEncoders)
                {
                    var fileName = $"Track{trackVm.TrackNumber:D2}{encoderConfig.FileExtension}";
                    var outputPath = Path.Combine(OutputDirectory, fileName);

                    IEncoder encoder = encoderConfig.EncoderName switch
                    {
                        "WAV" => new WavEncoder(_loggerFactory.CreateLogger<WavEncoder>()),
                        "FLAC" => new FlacEncoder(_loggerFactory.CreateLogger<FlacEncoder>(), encoderConfig.CreateFlacOptions()),
                        "MP3" => new Mp3Encoder(_loggerFactory.CreateLogger<Mp3Encoder>(), encoderConfig.CreateMp3Options()),
                        _ => throw new InvalidOperationException($"Unknown encoder: {encoderConfig.EncoderName}")
                    };

                    encoders[encoder] = outputPath;
                }

                IReadOnlyDictionary<IEncoder, string> outputPaths = encoders;

                var progress = new Progress<PipelineProgress>(p =>
                {
                    if (p.CurrentStage == PipelineStage.Ripping)
                    {
                        trackVm.UpdateRippingProgress(p.RippingProgress.PercentComplete);
                    }
                    else if (p.CurrentStage == PipelineStage.Encoding)
                    {
                        foreach (var encodingProgress in p.EncodingProgress)
                        {
                            trackVm.UpdateEncoderProgress(
                                encodingProgress.EncoderName,
                                encodingProgress.PercentComplete);
                        }
                    }

                    var trackProgress = trackVm.Progress;
                    OverallProgress = ((i * 100) + trackProgress) / (double)selectedTracks.Count;
                });

                try
                {
                    var result = await pipeline.RipAndEncodeTrackAsync(trackVm.Track, outputPaths, progress, cancellationToken);

                    if (result.IsSuccess)
                    {
                        trackVm.Status = "[OK] Completed";
                        _logger.LogInformation("Completed track {Number} ({Formats} formats)",
                            trackVm.TrackNumber, enabledEncoders.Count);
                    }
                    else if (result.Error!.Value.Code == ErrorCodes.OperationCancelled)
                    {
                        trackVm.SetCancelled();
                        _logger.LogInformation("Track {Number} cancelled", trackVm.TrackNumber);
                        DeleteIncompleteFiles(outputPaths.Values);
                        break;
                    }
                    else
                    {
                        trackVm.SetError(result.Error.Value.Message);
                        _logger.LogError("Failed to rip track {Number}: {Error}",
                            trackVm.TrackNumber, result.Error.Value.Message);
                    }
                }
                catch (OperationCanceledException)
                {
                    trackVm.SetCancelled();
                    _logger.LogInformation("Track {Number} cancelled", trackVm.TrackNumber);
                    DeleteIncompleteFiles(outputPaths.Values);
                    break;
                }
                catch (FileNotFoundException ex)
                {
                    trackVm.SetError($"Encoder not found: {ex.Message}");
                    _logger.LogError(ex, "Encoder not found for track {Number}", trackVm.TrackNumber);
                }
                catch (Exception ex)
                {
                    trackVm.SetError($"Error: {ex.Message}");
                    _logger.LogError(ex, "Failed to rip track {Number}", trackVm.TrackNumber);
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                var completedCount = selectedTracks.Count(t => t.Status == "[OK] Completed");
                StatusMessage = $"Cancelled: {completedCount}/{selectedTracks.Count} track(s) completed";
            }
            else
            {
                var successCount = selectedTracks.Count(t => t.Status == "[OK] Completed");
                if (successCount == selectedTracks.Count)
                {
                    var formatNames = string.Join(", ", enabledEncoders.Select(e => e.EncoderName));
                    StatusMessage = $"[OK] Completed! {successCount} track(s) ripped to {formatNames}";
                }
                else
                {
                    StatusMessage = $"Completed with errors: {successCount}/{selectedTracks.Count} track(s) ripped";
                }
            }

            _logger.LogInformation("Ripping completed/cancelled");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rip tracks");
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            IsRipping = false;
            CanStartRip = true;
            OverallProgress = 0;
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelRip))]
    private void CancelRip()
    {
        if (_cancellationTokenSource != null && !_cancellationTokenSource.IsCancellationRequested)
        {
            _logger.LogInformation("Cancelling ripping operation");
            StatusMessage = "Cancelling...";
            _cancellationTokenSource.Cancel();
        }
    }

    /// <summary>
    /// Determines whether the cancel rip command can execute.
    /// </summary>
    private bool CanCancelRip() => IsRipping;

    private void DeleteIncompleteFiles(IEnumerable<string> filePaths)
    {
        foreach (var filePath in filePaths)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                    _logger.LogInformation("Deleted incomplete file: {FilePath}", filePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete incomplete file: {FilePath}", filePath);
            }
        }
    }

    [RelayCommand]
    private void SelectAllTracks()
    {
        foreach (var track in Tracks)
        {
            track.IsSelected = true;
        }
        OnPropertyChanged(nameof(SelectedTrackCount));
        OnPropertyChanged(nameof(SelectedTrackCountString));
    }

    [RelayCommand]
    private void DeselectAllTracks()
    {
        foreach (var track in Tracks)
        {
            track.IsSelected = false;
        }
        OnPropertyChanged(nameof(SelectedTrackCount));
        OnPropertyChanged(nameof(SelectedTrackCountString));
    }

    partial void OnSelectedDriveChanged(CdDriveInfo? value)
    {
        LoadedDisc = null;
        Tracks.Clear();
        CanStartRip = false;

        // Update CanLoadDisc based on drive selection
        CanLoadDisc = value != null;

        StatusMessage = value != null ? $"Selected: {value.DisplayName}" : "No drive selected";
        OnPropertyChanged(nameof(SelectedTrackCountString));
        OnPropertyChanged(nameof(AlbumDisplayText)); // Clear album info when drive changes
    }

    partial void OnCanLoadDiscChanged(bool value)
    {
        // Notify that LoadDisc command's CanExecute state has changed
        LoadDiscCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanStartRipChanged(bool value)
    {
        // Notify that StartRip command's CanExecute state has changed
        StartRipCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsRippingChanged(bool value)
    {
        // Notify that CancelRip command's CanExecute state has changed
        CancelRipCommand.NotifyCanExecuteChanged();
    }

    #region Metadata Integration

    /// <summary>
    /// Searches MusicBrainz for metadata and applies it to tracks.
    /// </summary>
    /// <param name="disc">The loaded disc with TOC information.</param>
    private async Task SearchAndApplyMetadataAsync(Disc disc)
    {
        try
        {
            // Calculate MusicBrainz DiscID from TOC
            var discId = _metadataService.CalculateDiscId(disc);
            _logger.LogInformation("Calculated DiscID: {DiscId}", discId);

            StatusMessage = "Searching MusicBrainz...";

            var result = await _metadataService.SearchByDiscIdAsync(discId);

            if (result.IsFailure)
            {
                _logger.LogWarning("Metadata search failed: {Error}", result.Error!.Value.Message);
                CreateTracksWithoutMetadata(disc);
                return;
            }

            var releases = result.Value;

            if (!releases.Any())
            {
                _logger.LogInformation("No releases found for DiscID: {DiscId}", discId);
                CreateTracksWithoutMetadata(disc);
                return;
            }

            // TODO: Phase 7 - Multiple Release selection UI
            // For now, automatically select the first release
            var selectedRelease = releases.First();
            ApplyMetadataToTracks(disc, selectedRelease);

            _logger.LogInformation("Applied metadata from release: {Artist} - {Title}", 
                selectedRelease.Artist, selectedRelease.Title);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching metadata");
            CreateTracksWithoutMetadata(disc);
        }
    }

    /// <summary>
    /// Applies metadata from a Release to track view models.
    /// </summary>
    /// <param name="disc">The disc with tracks.</param>
    /// <param name="release">The MusicBrainz release.</param>
    private void ApplyMetadataToTracks(Disc disc, Release release)
    {
        var metadata = _metadataService.CreateTrackMetadata(
            release,
            disc.Tracks.Where(t => t.IsAudioTrack).ToList());

        Tracks.Clear();
        for (int i = 0; i < metadata.Count; i++)
        {
            var track = disc.Tracks.Where(t => t.IsAudioTrack).ElementAt(i);
            
            // Create TrackViewModel with metadata
            var trackVm = new TrackViewModel(track, metadata[i]);
            Tracks.Add(trackVm);
        }

        _logger.LogInformation("Applied metadata to {Count} tracks from release: {Artist} - {Album}", 
            Tracks.Count, release.Artist, release.Title);
    }

    /// <summary>
    /// Creates track view models without metadata.
    /// </summary>
    /// <param name="disc">The disc with tracks.</param>
    private void CreateTracksWithoutMetadata(Disc disc)
    {
        Tracks.Clear();
        foreach (var track in disc.Tracks.Where(t => t.IsAudioTrack))
        {
            Tracks.Add(new TrackViewModel(track));
        }

        _logger.LogInformation("Created {Count} tracks without metadata", Tracks.Count);
    }

    #endregion

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _logger.LogInformation("Disposing CdRipperViewModel");

        if (_cancellationTokenSource != null && !_cancellationTokenSource.IsCancellationRequested)
        {
            _cancellationTokenSource.Cancel();
        }

        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;

        _isDisposed = true;
        GC.SuppressFinalize(this);
    }

    ~CdRipperViewModel()
    {
        _logger.LogWarning("CdRipperViewModel finalizer called - Dispose was not called properly");
    }
}
