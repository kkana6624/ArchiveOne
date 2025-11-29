using Xunit.Abstractions;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual integration tests for Step 3.3 - Secure ripping service.
/// These tests require a physical CD drive with an audio CD.
/// </summary>
public sealed class Step33IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public Step33IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task ReadTrackSecurelyAsync_ShouldRipFirstTrack()
    {
        _output.WriteLine("=== Step 3.3 Integration Test: Secure Ripping ===");
        _output.WriteLine("");

        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        if (drivesResult.IsFailure || drivesResult.Value.Count == 0)
        {
            _output.WriteLine("? No CD-ROM drives found");
            return;
        }

        var firstDrive = drivesResult.Value.First();
        _output.WriteLine($"Testing drive: {firstDrive}");

        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        // Check disc presence
        var hasDisc = await adapter.IsDiscPresentAsync();
        if (!hasDisc)
        {
            _output.WriteLine("? No disc in drive");
            return;
        }

        _output.WriteLine("? Disc detected");

        // Read TOC
        var tocResult = await adapter.ReadTocAsync();
        if (tocResult.IsFailure)
        {
            _output.WriteLine($"? Failed to read TOC: {tocResult.Error!.Value.Message}");
            return;
        }

        var disc = tocResult.Value;
        _output.WriteLine($"? TOC read successfully: {disc.Tracks.Count} tracks");

        // Find first audio track
        var firstAudioTrack = disc.Tracks.FirstOrDefault(t => t.IsAudioTrack);
        if (firstAudioTrack.Number == 0)
        {
            _output.WriteLine("? No audio tracks found");
            return;
        }

        _output.WriteLine($"? First audio track: Track {firstAudioTrack.Number}");
        _output.WriteLine($"   Sectors: {firstAudioTrack.StartFrame} to {firstAudioTrack.EndFrame}");
        _output.WriteLine($"   Duration: {firstAudioTrack.Duration:mm\\:ss}");
        _output.WriteLine("");

        // Create secure ripper service
        var logger = NullLogger<SecureRipperService>.Instance;
        var service = new SecureRipperService(adapter, logger);

        // Progress tracking
        var progressReports = new List<RippingProgress>();
        var progress = new Progress<RippingProgress>(p =>
        {
            progressReports.Add(p);
            _output.WriteLine($"Progress: {p.CurrentSector}/{p.TotalSectors} sectors " +
                            $"({p.PercentComplete:F1}%) - " +
                            $"Errors: {p.ErrorCount}, Retries: {p.RetryCount}");
        });

        // Act
        _output.WriteLine("Starting secure ripping...");
        _output.WriteLine("");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = await service.ReadTrackSecurelyAsync(firstAudioTrack, progress);
        sw.Stop();

        // Assert
        _output.WriteLine("");
        _output.WriteLine($"Ripping completed in {sw.Elapsed.TotalSeconds:F2} seconds");
        _output.WriteLine("");

        result.IsSuccess.Should().BeTrue();

        if (result.IsSuccess)
        {
            var audioData = result.Value;
            var expectedSize = (firstAudioTrack.EndFrame - firstAudioTrack.StartFrame) * 2352;
            _output.WriteLine($"? Audio data size: {audioData.Length:N0} bytes");
            _output.WriteLine($"? Expected size: {expectedSize:N0} bytes");

            audioData.Length.Should().Be(expectedSize);

            // Check progress reports
            _output.WriteLine("");
            _output.WriteLine($"Progress reports: {progressReports.Count}");
            progressReports.Should().NotBeEmpty();

            var lastProgress = progressReports.Last();
            _output.WriteLine($"Final progress: {lastProgress.CurrentSector}/{lastProgress.TotalSectors}");
            _output.WriteLine($"C2 Supported: {lastProgress.C2Supported}");
            _output.WriteLine($"Strategy: {lastProgress.RippingStrategy}");
            _output.WriteLine($"Errors: {lastProgress.ErrorCount}");
            _output.WriteLine($"Retries: {lastProgress.RetryCount}");

            lastProgress.C2Supported.Should().BeFalse(); // Current implementation
            lastProgress.RippingStrategy.Should().Be("Multiple-Read Verification");
            lastProgress.CurrentSector.Should().Be(lastProgress.TotalSectors);
        }
        else
        {
            _output.WriteLine($"? Ripping failed: {result.Error!.Value.Message}");
        }

        _output.WriteLine("");
        _output.WriteLine("? Step 3.3 Integration Test Complete");
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task ReadTrackSecurelyAsync_ShouldHandlePartialTrack()
    {
        _output.WriteLine("=== Step 3.3 Integration Test: Partial Track Ripping ===");
        _output.WriteLine("");

        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        if (drivesResult.IsFailure || drivesResult.Value.Count == 0)
        {
            _output.WriteLine("? No CD-ROM drives found");
            return;
        }

        var firstDrive = drivesResult.Value.First();
        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        var hasDisc = await adapter.IsDiscPresentAsync();
        if (!hasDisc)
        {
            _output.WriteLine("? No disc in drive");
            return;
        }

        var tocResult = await adapter.ReadTocAsync();
        if (tocResult.IsFailure)
        {
            _output.WriteLine($"? Failed to read TOC");
            return;
        }

        var disc = tocResult.Value;
        var firstAudioTrack = disc.Tracks.FirstOrDefault(t => t.IsAudioTrack);
        if (firstAudioTrack.Number == 0)
        {
            _output.WriteLine("? No audio tracks found");
            return;
        }

        // Create a partial track (first 100 sectors only)
        var partialTrack = new Track
        {
            Number = firstAudioTrack.Number,
            StartFrame = firstAudioTrack.StartFrame,
            EndFrame = firstAudioTrack.StartFrame + 100, // Only 100 sectors
            Type = TrackType.Audio
        };

        _output.WriteLine($"Testing partial track: {partialTrack.EndFrame - partialTrack.StartFrame} sectors");
        _output.WriteLine("");

        var logger = NullLogger<SecureRipperService>.Instance;
        var service = new SecureRipperService(adapter, logger);

        var progress = new Progress<RippingProgress>(p =>
        {
            _output.WriteLine($"Progress: {p.PercentComplete:F1}% - " +
                            $"Strategy: {p.RippingStrategy}");
        });

        // Act
        var result = await service.ReadTrackSecurelyAsync(partialTrack, progress);

        // Assert
        result.IsSuccess.Should().BeTrue();
        if (result.IsSuccess)
        {
            result.Value.Length.Should().Be(100 * 2352);
            _output.WriteLine($"? Partial track ripped successfully: {result.Value.Length:N0} bytes");
        }

        _output.WriteLine("");
        _output.WriteLine("? Partial Track Test Complete");
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task ReadTrackSecurelyAsync_ShouldReportC2Information()
    {
        _output.WriteLine("=== Step 3.3 Integration Test: C2 Information Reporting ===");
        _output.WriteLine("");

        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        if (drivesResult.IsFailure || drivesResult.Value.Count == 0)
        {
            _output.WriteLine("? No CD-ROM drives found");
            return;
        }

        var firstDrive = drivesResult.Value.First();
        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        var hasDisc = await adapter.IsDiscPresentAsync();
        if (!hasDisc)
        {
            _output.WriteLine("? No disc in drive");
            return;
        }

        var tocResult = await adapter.ReadTocAsync();
        if (tocResult.IsFailure || !tocResult.Value.Tracks.Any(t => t.IsAudioTrack))
        {
            _output.WriteLine("? No audio tracks available");
            return;
        }

        var firstAudioTrack = tocResult.Value.Tracks.First(t => t.IsAudioTrack);

        // Create a small track for quick testing
        var smallTrack = new Track
        {
            Number = firstAudioTrack.Number,
            StartFrame = firstAudioTrack.StartFrame,
            EndFrame = firstAudioTrack.StartFrame + 26, // Only 26 sectors (1 chunk)
            Type = TrackType.Audio
        };

        var logger = NullLogger<SecureRipperService>.Instance;
        var service = new SecureRipperService(adapter, logger);

        RippingProgress? firstProgress = null;
        var allProgress = new List<RippingProgress>();
        var progress = new Progress<RippingProgress>(p =>
        {
            if (firstProgress == null)
            {
                firstProgress = p;
                _output.WriteLine($"Initial Progress Report:");
                _output.WriteLine($"  C2 Supported: {p.C2Supported}");
                _output.WriteLine($"  Strategy: {p.RippingStrategy}");
                _output.WriteLine($"  Total Sectors: {p.TotalSectors}");
            }
            allProgress.Add(p);
        });

        // Act
        var result = await service.ReadTrackSecurelyAsync(smallTrack, progress);

        // Assert
        result.IsSuccess.Should().BeTrue();

        _output.WriteLine("");
        _output.WriteLine($"Total progress reports: {allProgress.Count}");

        firstProgress.Should().NotBeNull();
        firstProgress!.Value.C2Supported.Should().BeFalse();
        firstProgress.Value.RippingStrategy.Should().Be("Multiple-Read Verification");

        // All progress reports should have consistent C2 information
        allProgress.Should().OnlyContain(p => p.C2Supported == false);
        allProgress.Should().OnlyContain(p => p.RippingStrategy == "Multiple-Read Verification");

        _output.WriteLine("? All progress reports contain C2 information");
        _output.WriteLine("");
        _output.WriteLine("? C2 Information Test Complete");
    }
}
