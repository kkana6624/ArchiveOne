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

/// <summary>
/// Main view model for the application.
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IDriveDetectionService _driveDetectionService;
    private readonly ILogger<MainViewModel> _logger;
    private readonly ILoggerFactory _loggerFactory;

    // Existing properties for backward compatibility / existing tab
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

    // New Child ViewModels
    public CdRipperViewModel CdRipperVM { get; }
    public MetadataViewModel MetadataVM { get; }
    public SettingsViewModel SettingsVM { get; }

    /// <summary>
    /// Initializes a new instance of the MainViewModel class.
    /// </summary>
    public MainViewModel(
        IDriveDetectionService driveDetectionService,
        IMetadataService metadataService,
        ILogger<MainViewModel> logger,
        ILoggerFactory loggerFactory)
    {
        _driveDetectionService = driveDetectionService;
        _logger = logger;
        _loggerFactory = loggerFactory;

        // Initialize Child ViewModels (pass-through metadataService)
        CdRipperVM = new CdRipperViewModel(
            driveDetectionService,
            metadataService,
            loggerFactory.CreateLogger<CdRipperViewModel>(),
            loggerFactory);

        MetadataVM = new MetadataViewModel(
            metadataService,
            loggerFactory.CreateLogger<MetadataViewModel>());

        SettingsVM = new SettingsViewModel(
            loggerFactory.CreateLogger<SettingsViewModel>());

        // Set default output directory
        OutputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            "ArchiveOne");

        // Initialize encoder configurations
        InitializeEncoderConfigs();
    }

    /// <summary>
    /// Initializes the encoder configuration collection.
    /// </summary>
    private void InitializeEncoderConfigs()
    {
        EncoderConfigs.Add(EncoderConfigViewModel.CreateWavConfig());
        EncoderConfigs.Add(EncoderConfigViewModel.CreateFlacConfig());
        EncoderConfigs.Add(EncoderConfigViewModel.CreateMp3Config());
    }

    /// <summary>
    /// Gets the number of selected tracks.
    /// </summary>
    public int SelectedTrackCount => Tracks.Count(t => t.IsSelected && t.IsAudioTrack);

    /// <summary>
    /// Gets the number of enabled encoders.
    /// </summary>
    public int EnabledEncoderCount => EncoderConfigs.Count(e => e.IsEnabled);

    /// <summary>
    /// Loads available CD drives.
    /// </summary>
    [RelayCommand]
    private async Task LoadDrivesAsync()
    {
        try
        {
            IsLoading = true;
            StatusMessage = "Loading drives...";
            
            _logger.LogInformation("Loading available CD drives");
            System.Diagnostics.Debug.WriteLine("[MainViewModel] LoadDrivesAsync - Started");
            
            var result = await _driveDetectionService.GetAvailableDrivesAsync();
            
            System.Diagnostics.Debug.WriteLine($"[MainViewModel] LoadDrivesAsync - Result: IsSuccess={result.IsSuccess}");
            
            if (result.IsFailure)
            {
                AvailableDrives.Clear();
                CanLoadDisc = false;
                StatusMessage = result.Error!.Value.Message;
                _logger.LogWarning("No CD drives found");
                System.Diagnostics.Debug.WriteLine($"[MainViewModel] LoadDrivesAsync - Failed: {result.Error!.Value.Message}");
                return;
            }

            var drives = result.Value;
            
            System.Diagnostics.Debug.WriteLine($"[MainViewModel] LoadDrivesAsync - Found {drives.Count} drives");
            
            AvailableDrives.Clear();
            foreach (var drive in drives)
            {
                System.Diagnostics.Debug.WriteLine($"[MainViewModel] Adding drive: {drive.DisplayName}");
                AvailableDrives.Add(drive);
            }

            if (AvailableDrives.Any())
            {
                SelectedDrive = AvailableDrives.First();
                CanLoadDisc = true;
                StatusMessage = $"Found {AvailableDrives.Count} CD drive(s)";
                _logger.LogInformation("Found {Count} drives", AvailableDrives.Count);
                System.Diagnostics.Debug.WriteLine($"[MainViewModel] LoadDrivesAsync - Success: {AvailableDrives.Count} drives, CanLoadDisc={CanLoadDisc}");
            }
            else
            {
                CanLoadDisc = false;
                StatusMessage = "No CD drives found";
                _logger.LogWarning("No CD drives found");
                System.Diagnostics.Debug.WriteLine("[MainViewModel] LoadDrivesAsync - No drives found");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load drives");
            StatusMessage = $"Error: {ex.Message}";
            CanLoadDisc = false;
            System.Diagnostics.Debug.WriteLine($"[MainViewModel] LoadDrivesAsync - Exception: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
            System.Diagnostics.Debug.WriteLine($"[MainViewModel] LoadDrivesAsync - Completed, IsLoading={IsLoading}");
        }
    }

    /// <summary>
    /// Loads disc information from the selected drive.
    /// </summary>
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

            // Create CD drive adapter
            var cdDrive = new WindowsCdDriveAdapter(SelectedDrive);

            // Check if disc is present
            var isPresent = await cdDrive.IsDiscPresentAsync();
            if (!isPresent)
            {
                StatusMessage = "No disc in drive";
                _logger.LogWarning("No disc present in drive");
                return;
            }

            // Read TOC
            var tocResult = await cdDrive.ReadTocAsync();
            if (tocResult.IsFailure)
            {
                StatusMessage = $"Failed to read disc: {tocResult.Error!.Value.Message}";
                _logger.LogError("Failed to read TOC: {Error}", tocResult.Error.Value.Message);
                return;
            }

            var disc = tocResult.Value;
            LoadedDisc = disc;

            // Create track view models
            Tracks.Clear();
            foreach (var track in disc.Tracks.Where(t => t.IsAudioTrack))
            {
                Tracks.Add(new TrackViewModel(track));
            }

            CanStartRip = Tracks.Count > 0;
            StatusMessage = $"Loaded: {Tracks.Count} audio track(s), Total: {disc.TotalDuration:mm\\:ss}";
            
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

    /// <summary>
    /// Starts ripping the selected tracks.
    /// </summary>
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

        // Create cancellation token source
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

            // Create output directory
            Directory.CreateDirectory(OutputDirectory);

            // Create CD drive adapter
            var cdDrive = new WindowsCdDriveAdapter(SelectedDrive);

            // Create ripping pipeline
            var ripperLogger = _loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);

            var pipelineLogger = _loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            // Rip each selected track
            for (int i = 0; i < selectedTracks.Count; i++)
            {
                // Check for cancellation before starting each track
                if (cancellationToken.IsCancellationRequested)
                {
                    _logger.LogInformation("Ripping cancelled by user");
                    break;
                }

                var trackVm = selectedTracks[i];
                
                // Reset track state before starting (clears previous run data)
                trackVm.Reset();
                
                // Initialize encoder statuses for this track
                var enabledEncoderNames = enabledEncoders.Select(e => e.EncoderName).ToList();
                trackVm.InitializeEncoderStatuses(enabledEncoderNames);
                trackVm.Status = "Starting...";

                // Create encoders and output paths for this track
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

                // Progress reporter with per-encoder tracking
                var progress = new Progress<PipelineProgress>(p =>
                {
                    if (p.CurrentStage == PipelineStage.Ripping)
                    {
                        // Update ripping progress
                        trackVm.UpdateRippingProgress(p.RippingProgress.PercentComplete);
                    }
                    else if (p.CurrentStage == PipelineStage.Encoding)
                    {
                        // Update each encoder's progress individually
                        foreach (var encodingProgress in p.EncodingProgress)
                        {
                            trackVm.UpdateEncoderProgress(
                                encodingProgress.EncoderName, 
                                encodingProgress.PercentComplete);
                        }
                    }

                    // Update overall progress across all tracks
                    var trackProgress = trackVm.Progress;
                    OverallProgress = ((i * 100) + trackProgress) / (double)selectedTracks.Count;
                });

                // Execute ripping with cancellation support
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
                        
                        // Delete incomplete files for this track
                        DeleteIncompleteFiles(outputPaths.Values);
                        
                        break; // Exit loop on cancellation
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
                    
                    // Delete incomplete files for this track
                    DeleteIncompleteFiles(outputPaths.Values);
                    
                    break; // Exit loop on cancellation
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

            // Update final status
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

    /// <summary>
    /// Cancels the current ripping operation.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsRipping))]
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
    /// Deletes incomplete files that were created during a cancelled operation.
    /// </summary>
    /// <param name="filePaths">Collection of file paths to delete.</param>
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

    /// <summary>
    /// Selects all tracks.
    /// </summary>
    [RelayCommand]
    private void SelectAllTracks()
    {
        foreach (var track in Tracks)
        {
            track.IsSelected = true;
        }
        OnPropertyChanged(nameof(SelectedTrackCount));
    }

    /// <summary>
    /// Deselects all tracks.
    /// </summary>
    [RelayCommand]
    private void DeselectAllTracks()
    {
        foreach (var track in Tracks)
        {
            track.IsSelected = false;
        }
        OnPropertyChanged(nameof(SelectedTrackCount));
    }

    /// <summary>
    /// Browses for output directory.
    /// </summary>
    [RelayCommand]
    private async Task BrowseOutputDirectoryAsync()
    {
        // TODO: Implement folder picker dialog
        // For now, just log
        _logger.LogInformation("Browse output directory requested");
        await Task.CompletedTask;
    }

    partial void OnSelectedDriveChanged(CdDriveInfo? value)
    {
        // Clear loaded disc when drive changes
        LoadedDisc = null;
        Tracks.Clear();
        CanStartRip = false;
        StatusMessage = value != null ? $"Selected: {value.DisplayName}" : "No drive selected";
    }

    /// <summary>
    /// Releases all resources used by the MainViewModel.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
            return;

        _logger.LogInformation("Disposing MainViewModel");
        System.Diagnostics.Debug.WriteLine("[MainViewModel] Dispose called");

        // Dispose child view models
        CdRipperVM.Dispose();

        // Cancel any ongoing operations
        if (_cancellationTokenSource != null && !_cancellationTokenSource.IsCancellationRequested)
        {
            _cancellationTokenSource.Cancel();
        }

        // Dispose cancellation token source
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;

        _isDisposed = true;
        System.Diagnostics.Debug.WriteLine("[MainViewModel] Dispose completed");

        // Suppress finalization since Dispose has been called
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Finalizer to detect resource leaks.
    /// </summary>
    ~MainViewModel()
    {
        System.Diagnostics.Debug.WriteLine("[MainViewModel] Finalizer called - potential resource leak detected!");
        _logger.LogWarning("MainViewModel finalizer called - Dispose was not called properly");
    }
}
