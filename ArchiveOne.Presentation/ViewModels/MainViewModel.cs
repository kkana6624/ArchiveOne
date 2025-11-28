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
public partial class MainViewModel : ObservableObject
{
    private readonly IDriveDetectionService _driveDetectionService;
    private readonly ILogger<MainViewModel> _logger;
    private readonly ILoggerFactory _loggerFactory;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private ObservableCollection<CdDriveInfo> _availableDrives = new();

    [ObservableProperty]
    private CdDriveInfo? _selectedDrive;

    [ObservableProperty]
    private Disc? _loadedDisc;

    [ObservableProperty]
    private ObservableCollection<TrackViewModel> _tracks = new();

    [ObservableProperty]
    private double _overallProgress;

    [ObservableProperty]
    private string _outputDirectory = string.Empty;

    [ObservableProperty]
    private bool _canLoadDisc;

    [ObservableProperty]
    private bool _canStartRip;

    /// <summary>
    /// Initializes a new instance of the MainViewModel class.
    /// </summary>
    public MainViewModel(
        IDriveDetectionService driveDetectionService,
        ILogger<MainViewModel> logger,
        ILoggerFactory loggerFactory)
    {
        _driveDetectionService = driveDetectionService;
        _logger = logger;
        _loggerFactory = loggerFactory;

        // Set default output directory
        OutputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            "ArchiveOne");
    }

    /// <summary>
    /// Gets the number of selected tracks.
    /// </summary>
    public int SelectedTrackCount => Tracks.Count(t => t.IsSelected && t.IsAudioTrack);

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

            CanStartRip = Tracks.Any();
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

        try
        {
            IsLoading = true;
            CanStartRip = false;
            StatusMessage = $"Ripping {selectedTracks.Count} track(s)...";

            _logger.LogInformation("Starting rip of {Count} tracks to {OutputDir}", 
                selectedTracks.Count, OutputDirectory);

            // Create output directory
            Directory.CreateDirectory(OutputDirectory);

            // Create CD drive adapter
            var cdDrive = new WindowsCdDriveAdapter(SelectedDrive);

            // Create ripping pipeline components
            var ripperLogger = _loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);

            var encoderLogger = _loggerFactory.CreateLogger<WavEncoder>();
            var encoder = new WavEncoder(encoderLogger);

            var pipelineLogger = _loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            // Rip each selected track
            for (int i = 0; i < selectedTracks.Count; i++)
            {
                var trackVm = selectedTracks[i];
                trackVm.Status = "Ripping...";

                var outputPath = Path.Combine(OutputDirectory, $"Track{trackVm.TrackNumber:D2}.wav");
                IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string>
                {
                    [encoder] = outputPath
                };

                // Progress reporter
                var progress = new Progress<PipelineProgress>(p =>
                {
                    if (p.CurrentStage == PipelineStage.Ripping)
                    {
                        trackVm.UpdateProgress(p.RippingProgress.PercentComplete);
                    }
                    else if (p.CurrentStage == PipelineStage.Encoding)
                    {
                        var encodingProgress = p.EncodingProgress.FirstOrDefault();
                        trackVm.UpdateProgress(encodingProgress.PercentComplete);
                    }

                    // Update overall progress
                    OverallProgress = ((i * 100) + trackVm.Progress) / (double)selectedTracks.Count;
                });

                // Execute ripping
                var result = await pipeline.RipAndEncodeTrackAsync(trackVm.Track, outputPaths, progress);

                if (result.IsSuccess)
                {
                    trackVm.Status = "Completed";
                    _logger.LogInformation("Completed track {Number}", trackVm.TrackNumber);
                }
                else
                {
                    trackVm.SetError(result.Error!.Value.Message);
                    _logger.LogError("Failed to rip track {Number}: {Error}", 
                        trackVm.TrackNumber, result.Error.Value.Message);
                }
            }

            var successCount = selectedTracks.Count(t => t.Status == "Completed");
            if (successCount == selectedTracks.Count)
            {
                StatusMessage = $"Completed! {successCount} track(s) ripped to {OutputDirectory}";
            }
            else
            {
                StatusMessage = $"Completed with errors: {successCount}/{selectedTracks.Count} track(s) ripped";
            }
            
            _logger.LogInformation("Ripping completed: {Success}/{Total} tracks", successCount, selectedTracks.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rip tracks");
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            CanStartRip = true;
            OverallProgress = 0;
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
}
