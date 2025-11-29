using Xunit.Abstractions;
using FluentAssertions;
using ArchiveOne.Infrastructure.Hardware;
using System.Runtime.InteropServices;
using ArchiveOne.Domain.Entities;
using System.IO;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual integration tests for Phase 2.
/// These tests require a physical CD drive and an audio CD.
/// </summary>
public sealed class Phase2IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public Phase2IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive and audio disc")]
    public async Task ManualTest_CompletePhase2Workflow()
    {
        _output.WriteLine("=== Phase 2 Integration Test ===");
        _output.WriteLine("");

        // Step 1: Detect drives
        _output.WriteLine("Step 1: Detecting CD drives...");
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();

        if (drivesResult.IsFailure)
        {
            _output.WriteLine($"? {drivesResult.Error!.Value.Message}");
            _output.WriteLine("?? No CD-ROM drives found on this system.");
            _output.WriteLine("   Please check if you have a CD drive installed.");
            return;
        }

        _output.WriteLine($"? Found {drivesResult.Value.Count} drive(s):");
        foreach (var drive in drivesResult.Value)
        {
            _output.WriteLine($"   - {drive}");
        }
        _output.WriteLine("");

        // Step 2: Check disc presence
        var firstDrive = drivesResult.Value.First();
        _output.WriteLine($"Step 2: Checking disc in {firstDrive}...");

        using var adapter = new WindowsCdDriveAdapter(firstDrive);
        
        // Debug: Try to read TOC directly
        _output.WriteLine($"   Debug: Attempting direct TOC read...");
        var tocResult = await adapter.ReadTocAsync();
        
        if (tocResult.IsSuccess)
        {
            _output.WriteLine($"   Debug: TOC read successful!");
            var disc = tocResult.Value;
            _output.WriteLine($"? Disc detected via TOC");
            _output.WriteLine("");
            
            // Step 3: Display disc information
            _output.WriteLine("Step 3: Reading Table of Contents...");
            _output.WriteLine($"? Successfully read {disc.Tracks.Count} tracks");
            _output.WriteLine($"   Total duration: {disc.TotalDuration:mm\\:ss}");
            _output.WriteLine("");

            // Step 4: Display track information
            _output.WriteLine("Track List:");
            _output.WriteLine("  No. | Type  | Duration | Start Frame | End Frame");
            _output.WriteLine("  ----|-------|----------|-------------|----------");
            
            foreach (var track in disc.Tracks)
            {
                string type = track.IsAudioTrack ? "Audio" : "Data ";
                _output.WriteLine($"  {track.Number,2}  | {type} | {track.Duration:mm\\:ss}   | {track.StartFrame,11} | {track.EndFrame,9}");
            }

            _output.WriteLine("");
            
            // Step 5: Statistics
            var audioTracks = disc.Tracks.Count(t => t.IsAudioTrack);
            var dataTracks = disc.Tracks.Count(t => t.IsDataTrack);
            
            _output.WriteLine("Statistics:");
            _output.WriteLine($"  Total tracks:  {disc.Tracks.Count}");
            _output.WriteLine($"  Audio tracks:  {audioTracks}");
            _output.WriteLine($"  Data tracks:   {dataTracks}");
            _output.WriteLine($"  Total frames:  {disc.Tracks.Last().EndFrame}");
            _output.WriteLine($"  Total size:    ~{disc.Tracks.Last().EndFrame * 2352 / 1024 / 1024} MB (raw)");
            
            _output.WriteLine("");
            _output.WriteLine("=== Phase 2 Test Complete ===");
            
            // Assertions for automated validation
            disc.Tracks.Should().NotBeEmpty("TOC should contain at least one track");
            disc.Tracks.Should().AllSatisfy(t => 
            {
                t.Number.Should().BeGreaterThan(0, "Track number should be positive");
                t.EndFrame.Should().BeGreaterThan(t.StartFrame, "End frame should be greater than start frame");
            });
        }
        else
        {
            _output.WriteLine($"   Debug: TOC read failed");
            _output.WriteLine($"   Error: {tocResult.Error!.Value.Code} - {tocResult.Error!.Value.Message}");
            _output.WriteLine($"   Last Win32 Error: {Marshal.GetLastWin32Error()}");
            _output.WriteLine("");
            _output.WriteLine("? No disc in drive.");
            _output.WriteLine("?? Please insert an audio CD and run the test again.");
            _output.WriteLine($"   Target drive: {firstDrive}");
        }
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive")]
    public async Task ManualTest_DetectDrivesOnly()
    {
        _output.WriteLine("=== Drive Detection Test ===");
        _output.WriteLine("");
        
        // Arrange
        var service = new WindowsDriveDetectionService();

        // Act
        var result = await service.GetAvailableDrivesAsync();

        // Assert & Output
        if (result.IsSuccess)
        {
            _output.WriteLine($"? Found {result.Value.Count} CD-ROM drive(s):");
            foreach (var drive in result.Value)
            {
                _output.WriteLine($"   - {drive.DisplayName}");
                
                // Additional drive information
                try
                {
                    var sysDriveInfo = new System.IO.DriveInfo(drive.DriveLetter);
                    _output.WriteLine($"     Drive type: {sysDriveInfo.DriveType}");
                    _output.WriteLine($"     Is ready:   {sysDriveInfo.IsReady}");
                    if (sysDriveInfo.IsReady)
                    {
                        _output.WriteLine($"     Volume:     {sysDriveInfo.VolumeLabel}");
                    }
                }
                catch (Exception ex)
                {
                    _output.WriteLine($"     (Could not get details: {ex.Message})");
                }
            }
            
            result.Value.Should().NotBeEmpty("At least one CD-ROM drive should be detected");
        }
        else
        {
            _output.WriteLine($"? {result.Error!.Value.Message}");
            _output.WriteLine("?? No CD-ROM drives found. Please check your hardware.");
        }
        
        _output.WriteLine("");
        _output.WriteLine("=== Drive Detection Test Complete ===");
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive with disc")]
    public async Task ManualTest_CheckDiscPresence()
    {
        _output.WriteLine("=== Disc Presence Test ===");
        _output.WriteLine("");
        
        // Arrange
        var detectionService = new WindowsDriveDetectionService();
        var drivesResult = await detectionService.GetAvailableDrivesAsync();
        
        if (drivesResult.IsFailure)
        {
            _output.WriteLine($"? {drivesResult.Error!.Value.Message}");
            return;
        }

        var firstDrive = drivesResult.Value.First();
        _output.WriteLine($"Testing drive: {firstDrive}");
        _output.WriteLine("");
        
        using var adapter = new WindowsCdDriveAdapter(firstDrive);

        // Act
        var hasDisc = await adapter.IsDiscPresentAsync();

        // Assert & Output
        if (hasDisc)
        {
            _output.WriteLine($"? Disc is present in drive {firstDrive}");
            _output.WriteLine("   You can proceed with TOC reading tests.");
        }
        else
        {
            _output.WriteLine($"? No disc detected in drive {firstDrive}");
            _output.WriteLine("?? Please insert an audio CD to continue testing.");
        }
        
        _output.WriteLine("");
        _output.WriteLine("=== Disc Presence Test Complete ===");
    }
}
