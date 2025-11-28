using Xunit.Abstractions;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Services;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual integration tests for Step 5.4 - Complete ripping pipeline integration.
/// These tests verify the end-to-end integration of all components for Phase 5.
/// REQUIRES: Physical CD drive with an audio CD.
/// </summary>
public sealed class Step54IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public Step54IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Scenario1_CompletePipeline_SingleTrackRipping_ShouldSucceed()
    {
        _output.WriteLine("=== Scenario 1: Complete Pipeline - Single Track Ripping ===");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOneTest_Scenario1");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Setup
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();
            drivesResult.IsSuccess.Should().BeTrue("drive detection should succeed");

            var selectedDrive = drivesResult.Value.First();
            using var cdDrive = new WindowsCdDriveAdapter(selectedDrive);
            
            var tocResult = await cdDrive.ReadTocAsync();
            tocResult.IsSuccess.Should().BeTrue("TOC reading should succeed");
            
            var disc = tocResult.Value;
            var firstTrack = disc.Tracks.First(t => t.IsAudioTrack);

            // Create pipeline
            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var encoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            var outputPath = Path.Combine(outputDir, $"Track{firstTrack.Number:D2}.wav");
            IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string> { [encoder] = outputPath };

            // Execute
            var result = await pipeline.RipAndEncodeTrackAsync(firstTrack, outputPaths);

            // Verify
            result.IsSuccess.Should().BeTrue("ripping should succeed");
            File.Exists(outputPath).Should().BeTrue("WAV file should exist");

            _output.WriteLine($"PASSED: Created {outputPath}");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Scenario2_MultipleTracks_ShouldProcessAllSuccessfully()
    {
        _output.WriteLine("=== Scenario 2: Multiple Track Ripping ===");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOneTest_Scenario2");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Setup
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();
            var selectedDrive = drivesResult.Value.First();

            using var cdDrive = new WindowsCdDriveAdapter(selectedDrive);
            var tocResult = await cdDrive.ReadTocAsync();
            var disc = tocResult.Value;
            var audioTracks = disc.Tracks.Where(t => t.IsAudioTrack).Take(2).ToList();

            // Create pipeline
            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var encoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            // Rip each track
            foreach (var track in audioTracks)
            {
                var outputPath = Path.Combine(outputDir, $"Track{track.Number:D2}.wav");
                IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string> { [encoder] = outputPath };
                var result = await pipeline.RipAndEncodeTrackAsync(track, outputPaths);
                result.IsSuccess.Should().BeTrue($"Track {track.Number} should rip successfully");
            }

            _output.WriteLine($"PASSED: Ripped {audioTracks.Count} tracks");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Scenario3_ProgressReporting_ShouldReportAccurately()
    {
        _output.WriteLine("=== Scenario 3: Progress Reporting ===");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOneTest_Scenario3");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Setup - create small track for quick test
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();
            var selectedDrive = drivesResult.Value.First();

            using var cdDrive = new WindowsCdDriveAdapter(selectedDrive);
            var tocResult = await cdDrive.ReadTocAsync();
            var disc = tocResult.Value;
            var firstTrack = disc.Tracks.First(t => t.IsAudioTrack);

            var smallTrack = new Track
            {
                Number = firstTrack.Number,
                StartFrame = firstTrack.StartFrame,
                EndFrame = firstTrack.StartFrame + 100,
                Type = TrackType.Audio
            };

            // Create pipeline
            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var encoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            var outputPath = Path.Combine(outputDir, "TestTrack.wav");
            IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string> { [encoder] = outputPath };

            // Track progress
            var progressReports = new List<PipelineProgress>();
            var progress = new Progress<PipelineProgress>(p => progressReports.Add(p));

            // Execute
            var result = await pipeline.RipAndEncodeTrackAsync(smallTrack, outputPaths, progress);

            // Verify
            result.IsSuccess.Should().BeTrue();
            progressReports.Should().NotBeEmpty("should have progress reports");
            progressReports.Should().Contain(p => p.CurrentStage == PipelineStage.Ripping);
            progressReports.Should().Contain(p => p.CurrentStage == PipelineStage.Encoding);
            progressReports.Should().Contain(p => p.CurrentStage == PipelineStage.Completed);

            _output.WriteLine($"PASSED: Received {progressReports.Count} progress reports");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }
}
