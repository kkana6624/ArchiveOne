using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.ConsoleApp;

/// <summary>
/// Simple console application to test WAV ripping functionality.
/// </summary>
public class Program
{
    public static async Task Main(string[] args)
    {
        Console.WriteLine("ArchiveOne - WAV Ripper Test");
        Console.WriteLine("=============================\n");

        // Setup logging
        using var loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.AddConsole();
            builder.SetMinimumLevel(LogLevel.Information);
        });

        try
        {
            // 1. Detect CD drives
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();

            if (drivesResult.IsFailure)
            {
                Console.WriteLine($"Error: {drivesResult.Error!.Value.Message}");
                return;
            }

            var drives = drivesResult.Value;

            Console.WriteLine($"Found {drives.Count} CD drive(s):");
            foreach (var drive in drives)
            {
                Console.WriteLine($"  - {drive.DisplayName}");
            }

            // 2. Use first drive
            var firstDrive = drives[0];
            var cdDrive = new WindowsCdDriveAdapter(firstDrive.DevicePath);

            // 3. Check if disc is present
            Console.WriteLine($"\nChecking drive {firstDrive.DisplayName}...");
            var isPresent = await cdDrive.IsDiscPresentAsync();
            if (!isPresent)
            {
                Console.WriteLine("No disc in drive. Please insert an audio CD.");
                return;
            }

            // 4. Read TOC
            Console.WriteLine("Reading disc information...");
            var tocResult = await cdDrive.ReadTocAsync();
            if (tocResult.IsFailure)
            {
                Console.WriteLine($"Failed to read TOC: {tocResult.Error!.Value.Message}");
                return;
            }

            var disc = tocResult.Value;
            Console.WriteLine($"\nDisc Information:");
            Console.WriteLine($"  Total Tracks: {disc.Tracks.Count}");
            Console.WriteLine($"  Total Duration: {disc.TotalDuration:mm\\:ss}");
            Console.WriteLine();

            // Display tracks
            Console.WriteLine("Tracks:");
            foreach (var track in disc.Tracks.Where(t => t.IsAudioTrack))
            {
                Console.WriteLine($"  Track {track.Number}: {track.Duration:mm\\:ss} " +
                    $"({track.StartFrame} - {track.EndFrame})");
            }

            // 5. Select track to rip
            Console.Write("\nEnter track number to rip (or 'all' for all tracks): ");
            var input = Console.ReadLine();

            var tracksToRip = new List<Track>();
            if (input?.ToLower() == "all")
            {
                tracksToRip.AddRange(disc.Tracks.Where(t => t.IsAudioTrack));
            }
            else if (int.TryParse(input, out int trackNumber))
            {
                var track = disc.Tracks.FirstOrDefault(t => t.Number == trackNumber && t.IsAudioTrack);
                if (track.Number > 0) // Track is a struct, check if it's not default
                {
                    tracksToRip.Add(track);
                }
                else
                {
                    Console.WriteLine("Invalid track number.");
                    return;
                }
            }
            else
            {
                Console.WriteLine("Invalid input.");
                return;
            }

            // 6. Setup output directory
            Console.Write("\nEnter output directory (or press Enter for default): ");
            var customOutputDir = Console.ReadLine();
            
            string outputDir;
            if (string.IsNullOrWhiteSpace(customOutputDir))
            {
                outputDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), 
                    "ArchiveOne");
            }
            else
            {
                outputDir = customOutputDir;
            }
            
            Directory.CreateDirectory(outputDir);

            Console.WriteLine($"\nOutput directory: {outputDir}");
            Console.WriteLine($"Ripping {tracksToRip.Count} track(s)...\n");

            // 7. Create services
            var ripperLogger = loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);

            var encoderLogger = loggerFactory.CreateLogger<WavEncoder>();
            var encoder = new WavEncoder(encoderLogger);

            var pipelineLogger = loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            // 8. Rip each track
            foreach (var track in tracksToRip)
            {
                Console.WriteLine($"Processing Track {track.Number}...");

                var outputPath = Path.Combine(outputDir, $"Track{track.Number:D2}.wav");
                var outputPaths = new Dictionary<IEncoder, string>
                {
                    [encoder] = outputPath
                };

                // Progress reporting
                var progress = new Progress<PipelineProgress>(p =>
                {
                    if (p.CurrentStage == PipelineStage.Ripping)
                    {
                        Console.Write($"\r  Ripping: {p.RippingProgress.PercentComplete:F1}%");
                    }
                    else if (p.CurrentStage == PipelineStage.Encoding)
                    {
                        var encodingProgress = p.EncodingProgress.FirstOrDefault();
                        Console.Write($"\r  Encoding: {encodingProgress.PercentComplete:F1}%");
                    }
                });

                // Rip and encode
                var result = await pipeline.RipAndEncodeTrackAsync(track, outputPaths, progress);

                if (result.IsSuccess)
                {
                    Console.WriteLine($"\r  ? Completed: {outputPath}");
                }
                else
                {
                    Console.WriteLine($"\r  ? Failed: {result.Error!.Value.Message}");
                }
            }

            Console.WriteLine("\nAll tracks processed!");
            Console.WriteLine($"Files saved to: {outputDir}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\nError: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }

        Console.WriteLine("\nPress any key to exit...");
        Console.ReadKey();
    }
}
