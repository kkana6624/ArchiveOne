using Xunit.Abstractions;
using FluentAssertions;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual integration tests for Step 3.1 - Audio data reading.
/// These tests require a physical CD drive and an audio CD.
/// </summary>
public sealed class Step31IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public Step31IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [ManualFact]
    public async Task ReadSectorsAsync_ShouldReadSingleSector()
    {
        _output.WriteLine("=== Step 3.1 Integration Test: Read Single Sector ===");
        _output.WriteLine("");

        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        drivesResult.IsSuccess.Should().BeTrue(drivesResult.Error?.Message);
        drivesResult.Value.Should().NotBeEmpty("a CD drive is required");

        var firstDrive = drivesResult.Value.First();
        _output.WriteLine($"Testing drive: {firstDrive}");

        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        // Check disc presence
        var hasDisc = await adapter.IsDiscPresentAsync();
        hasDisc.Should().BeTrue("an audio CD must be in the drive");

        _output.WriteLine("? Disc detected");
        _output.WriteLine("");

        // Read TOC to get first track
        var tocResult = await adapter.ReadTocAsync();
        tocResult.IsSuccess.Should().BeTrue(tocResult.Error?.Message);

        var disc = tocResult.Value;
        var firstTrack = disc.Tracks.First(t => t.IsAudioTrack);
        _output.WriteLine($"First audio track: Track {firstTrack.Number} (Frame {firstTrack.StartFrame})");
        _output.WriteLine("");

        // Act - Read first sector of first track
        _output.WriteLine("Reading first sector...");
        var result = await adapter.ReadSectorsAsync(firstTrack.StartFrame, 1);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        _output.WriteLine($"? Successfully read 1 sector");
        _output.WriteLine($"   Data length: {result.Value.Length} bytes");
        _output.WriteLine($"   Expected: 2352 bytes (CD-DA raw sector)");

        result.Value.Length.Should().Be(2352, "CD-DA sector should be 2352 bytes");
        result.Value.Should().NotBeEmpty();

        // Display first 32 bytes as hex
        var preview = result.Value.Take(32).ToArray();
        var hex = BitConverter.ToString(preview).Replace("-", " ");
        _output.WriteLine($"   First 32 bytes: {hex}");
        _output.WriteLine("");
        _output.WriteLine("? Step 3.1 Test Complete: Single sector read successful");
    }

    [ManualFact]
    public async Task ReadSectorsAsync_ShouldReadMultipleSectors()
    {
        _output.WriteLine("=== Step 3.1 Integration Test: Read Multiple Sectors ===");
        _output.WriteLine("");

        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        drivesResult.IsSuccess.Should().BeTrue(drivesResult.Error?.Message);
        drivesResult.Value.Should().NotBeEmpty("a CD drive is required");

        var firstDrive = drivesResult.Value.First();
        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        var hasDisc = await adapter.IsDiscPresentAsync();
        hasDisc.Should().BeTrue("an audio CD must be in the drive");

        var tocResult = await adapter.ReadTocAsync();
        tocResult.IsSuccess.Should().BeTrue(tocResult.Error?.Message);

        var firstTrack = tocResult.Value.Tracks.First(t => t.IsAudioTrack);
        _output.WriteLine($"Reading 10 sectors from Track {firstTrack.Number}...");

        // Act - Read 10 sectors
        var result = await adapter.ReadSectorsAsync(firstTrack.StartFrame, 10);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        _output.WriteLine($"? Successfully read 10 sectors");
        _output.WriteLine($"   Data length: {result.Value.Length} bytes");
        _output.WriteLine($"   Expected: 23,520 bytes (10 * 2352)");

        result.Value.Length.Should().Be(23520, "10 sectors should be 23,520 bytes");
        result.Value.Should().NotBeEmpty();

        _output.WriteLine("");
        _output.WriteLine("? Step 3.1 Test Complete: Multiple sector read successful");
    }

    [ManualFact]
    public async Task ReadSectorsAsync_ShouldReadLargeBulk()
    {
        _output.WriteLine("=== Step 3.1 Integration Test: Read Large Bulk (128 sectors) ===");
        _output.WriteLine("");

        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        drivesResult.IsSuccess.Should().BeTrue(drivesResult.Error?.Message);
        drivesResult.Value.Should().NotBeEmpty("a CD drive is required");

        var firstDrive = drivesResult.Value.First();
        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        var hasDisc = await adapter.IsDiscPresentAsync();
        hasDisc.Should().BeTrue("an audio CD must be in the drive");

        var tocResult = await adapter.ReadTocAsync();
        tocResult.IsSuccess.Should().BeTrue(tocResult.Error?.Message);

        var firstTrack = tocResult.Value.Tracks.First(t => t.IsAudioTrack);
        _output.WriteLine($"Reading 128 sectors from Track {firstTrack.Number}...");

        // Act - Read 128 sectors (bulk read size for Step 3.3)
        var startTime = DateTime.Now;
        var result = await adapter.ReadSectorsAsync(firstTrack.StartFrame, 128);
        var elapsed = DateTime.Now - startTime;

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        _output.WriteLine($"? Successfully read 128 sectors");
        _output.WriteLine($"   Data length: {result.Value.Length} bytes");
        _output.WriteLine($"   Expected: 301,056 bytes (128 * 2352)");
        _output.WriteLine($"   Time elapsed: {elapsed.TotalMilliseconds:F2} ms");
        _output.WriteLine($"   Speed: {result.Value.Length / 1024.0 / elapsed.TotalSeconds:F2} KB/s");

        result.Value.Length.Should().Be(301056, "128 sectors should be 301,056 bytes");
        result.Value.Should().NotBeEmpty();

        _output.WriteLine("");
        _output.WriteLine("? Step 3.1 Test Complete: Bulk read successful");
    }
}
