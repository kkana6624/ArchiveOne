using Xunit.Abstractions;
using FluentAssertions;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual integration tests for Step 3.2 - C2 support detection.
/// These tests require a physical CD drive.
/// </summary>
public sealed class Step32IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public Step32IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive")]
    public async Task SupportsC2Async_ShouldReturnFalse_ConservativeImplementation()
    {
        _output.WriteLine("=== Step 3.2 Integration Test: C2 Support Detection ===");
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

        // Act
        _output.WriteLine("Checking C2 support...");
        var supportsC2 = await adapter.SupportsC2Async();

        // Assert
        _output.WriteLine($"Drive supports C2: {supportsC2}");
        _output.WriteLine("");
        _output.WriteLine("Expected: false (conservative implementation)");
        
        supportsC2.Should().BeFalse("conservative implementation always returns false");
        
        _output.WriteLine("");
        _output.WriteLine("? Step 3.2 Test Complete: C2 support detection implemented");
        _output.WriteLine("   Note: This is a conservative implementation.");
        _output.WriteLine("   Step 3.3 will use multiple-read verification strategy.");
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive")]
    public async Task SupportsC2Async_ShouldWorkWithoutDisc()
    {
        _output.WriteLine("=== Step 3.2 Integration Test: C2 Support Without Disc ===");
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
        _output.WriteLine($"Disc present: {hasDisc}");

        // Act - Should work even without disc
        var supportsC2 = await adapter.SupportsC2Async();

        // Assert
        _output.WriteLine($"Drive supports C2: {supportsC2}");
        supportsC2.Should().BeFalse();
        
        _output.WriteLine("");
        _output.WriteLine("? C2 support check works regardless of disc presence");
    }

    [Fact]
    // [Fact(Skip = "Manual test - requires physical CD drive")]
    public async Task SupportsC2Async_ShouldBeConsistent()
    {
        _output.WriteLine("=== Step 3.2 Integration Test: C2 Support Consistency ===");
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

        // Act - Call multiple times
        _output.WriteLine("Calling SupportsC2Async multiple times...");
        var result1 = await adapter.SupportsC2Async();
        var result2 = await adapter.SupportsC2Async();
        var result3 = await adapter.SupportsC2Async();

        // Assert
        _output.WriteLine($"Result 1: {result1}");
        _output.WriteLine($"Result 2: {result2}");
        _output.WriteLine($"Result 3: {result3}");

        result1.Should().Be(result2);
        result2.Should().Be(result3);
        
        _output.WriteLine("");
        _output.WriteLine("? C2 support check is consistent across multiple calls");
    }
}
