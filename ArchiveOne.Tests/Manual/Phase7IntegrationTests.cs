using Xunit.Abstractions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Services;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual integration tests for Phase 7 - Multi-encoder functionality.
/// These tests verify "Read Once, Encode Many" capability.
/// REQUIRES: Physical CD drive with an audio CD.
/// </summary>
public sealed class Phase7IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public Phase7IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    #region Test 1: WAV + FLAC Dual Encoding

    // [Fact]
    [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Test1_WavAndFlac_ShouldCreateBothFiles()
    {
        _output.WriteLine("=== Test 1: WAV + FLAC Dual Encoding ===");
        _output.WriteLine("Objective: Verify 'Read Once, Encode Many' with 2 encoders");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOne_Phase7_Test1");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Arrange: Setup drive and load disc
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();
            drivesResult.IsSuccess.Should().BeTrue();

            var selectedDrive = drivesResult.Value.First();
            using var cdDrive = new WindowsCdDriveAdapter(selectedDrive);

            var tocResult = await cdDrive.ReadTocAsync();
            tocResult.IsSuccess.Should().BeTrue();

            var disc = tocResult.Value;
            var firstTrack = disc.Tracks.First(t => t.IsAudioTrack);

            // Create pipeline with 2 encoders
            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var wavEncoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var flacEncoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            var wavPath = Path.Combine(outputDir, "Track01.wav");
            var flacPath = Path.Combine(outputDir, "Track01.flac");

            IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string>
            {
                [wavEncoder] = wavPath,
                [flacEncoder] = flacPath
            };

            // Act: Execute ripping
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await pipeline.RipAndEncodeTrackAsync(firstTrack, outputPaths);
            sw.Stop();

            // Assert: Verify results
            _output.WriteLine($"Completed in {sw.Elapsed.TotalSeconds:F2} seconds");

            result.IsSuccess.Should().BeTrue("ripping should succeed");
            File.Exists(wavPath).Should().BeTrue("WAV file should exist");
            File.Exists(flacPath).Should().BeTrue("FLAC file should exist");

            var wavSize = new FileInfo(wavPath).Length;
            var flacSize = new FileInfo(flacPath).Length;

            _output.WriteLine($"WAV size: {wavSize:N0} bytes");
            _output.WriteLine($"FLAC size: {flacSize:N0} bytes");
            _output.WriteLine($"Compression ratio: {(1 - flacSize / (double)wavSize) * 100:F1}%");

            flacSize.Should().BeLessThan(wavSize, "FLAC should be compressed");

            _output.WriteLine("? Test 1: PASSED");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }

    #endregion

    #region Test 2: WAV + FLAC + MP3 Triple Encoding

    [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Test2_WavFlacMp3_ShouldCreateAllThreeFiles()
    {
        _output.WriteLine("=== Test 2: WAV + FLAC + MP3 Triple Encoding ===");
        _output.WriteLine("Objective: Verify 'Read Once, Encode Many' with 3 encoders");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOne_Phase7_Test2");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Arrange
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();
            var selectedDrive = drivesResult.Value.First();

            using var cdDrive = new WindowsCdDriveAdapter(selectedDrive);
            var tocResult = await cdDrive.ReadTocAsync();
            var disc = tocResult.Value;
            var firstTrack = disc.Tracks.First(t => t.IsAudioTrack);

            // Create pipeline with 3 encoders
            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var wavEncoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var flacEncoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance);
            // TODO: Phase 7.2 - Uncomment when Mp3Encoder is implemented
            // var mp3Encoder = new Mp3Encoder(NullLogger<Mp3Encoder>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            var wavPath = Path.Combine(outputDir, "Track01.wav");
            var flacPath = Path.Combine(outputDir, "Track01.flac");
            var mp3Path = Path.Combine(outputDir, "Track01.mp3");

            IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string>
            {
                [wavEncoder] = wavPath,
                [flacEncoder] = flacPath,
                // TODO: Phase 7.2 - Add mp3Encoder when implemented
                // [mp3Encoder] = mp3Path
            };

            // Act
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await pipeline.RipAndEncodeTrackAsync(firstTrack, outputPaths);
            sw.Stop();

            // Assert
            _output.WriteLine($"Completed in {sw.Elapsed.TotalSeconds:F2} seconds");

            result.IsSuccess.Should().BeTrue();
            File.Exists(wavPath).Should().BeTrue();
            File.Exists(flacPath).Should().BeTrue();
            File.Exists(mp3Path).Should().BeTrue();

            _output.WriteLine($"WAV:  {new FileInfo(wavPath).Length:N0} bytes");
            _output.WriteLine($"FLAC: {new FileInfo(flacPath).Length:N0} bytes");
            _output.WriteLine($"MP3:  {new FileInfo(mp3Path).Length:N0} bytes");

            _output.WriteLine("? Test 2: PASSED");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }

    #endregion

    #region Test 3: FLAC Compression Levels

    // [Fact]
    [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Test3_FlacCompressionLevels_ShouldAffectFileSize()
    {
        _output.WriteLine("=== Test 3: FLAC Compression Levels ===");
        _output.WriteLine("Objective: Verify compression level affects file size");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOne_Phase7_Test3");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Arrange
            var driveDetection = new WindowsDriveDetectionService();
            var drivesResult = await driveDetection.GetAvailableDrivesAsync();
            var selectedDrive = drivesResult.Value.First();

            using var cdDrive = new WindowsCdDriveAdapter(selectedDrive);
            var tocResult = await cdDrive.ReadTocAsync();
            var disc = tocResult.Value;
            var firstTrack = disc.Tracks.First(t => t.IsAudioTrack);

            // Create small track for quick test
            var smallTrack = new Track
            {
                Number = firstTrack.Number,
                StartFrame = firstTrack.StartFrame,
                EndFrame = firstTrack.StartFrame + 100,
                Type = TrackType.Audio
            };

            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            var results = new List<(int Level, long FileSize, double Time)>();

            // Test compression levels 0, 5, 8
            foreach (var level in new[] { 0, 5, 8 })
            {
                var flacEncoder = new FlacEncoder(
                    NullLogger<FlacEncoder>.Instance,
                    new FlacEncoderOptions { CompressionLevel = level });

                var outputPath = Path.Combine(outputDir, $"Track01_Level{level}.flac");
                IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string>
                {
                    [flacEncoder] = outputPath
                };

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = await pipeline.RipAndEncodeTrackAsync(smallTrack, outputPaths);
                sw.Stop();

                result.IsSuccess.Should().BeTrue();
                var fileSize = new FileInfo(outputPath).Length;
                results.Add((level, fileSize, sw.Elapsed.TotalSeconds));

                _output.WriteLine($"Level {level}: {fileSize:N0} bytes in {sw.Elapsed.TotalSeconds:F2}s");
            }

            // Verify: Higher compression = smaller file
            results[0].FileSize.Should().BeGreaterThan(results[2].FileSize,
                "Level 0 (fastest) should be larger than Level 8 (best)");

            _output.WriteLine("? Test 3: PASSED");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }

    #endregion

    #region Test 4: Progress Reporting with Multiple Encoders

    // [Fact]
    [Fact(Skip = "Manual test - requires physical CD drive with audio CD")]
    public async Task Test4_MultipleEncoders_ShouldReportProgressAccurately()
    {
        _output.WriteLine("=== Test 4: Progress Reporting with Multiple Encoders ===");
        _output.WriteLine("Objective: Verify progress aggregation with multiple encoders");

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOne_Phase7_Test4");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Arrange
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

            var ripper = new SecureRipperService(cdDrive, NullLogger<SecureRipperService>.Instance);
            var wavEncoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var flacEncoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance);
            var pipeline = new RippingPipeline(ripper, NullLogger<RippingPipeline>.Instance);

            IReadOnlyDictionary<IEncoder, string> outputPaths = new Dictionary<IEncoder, string>
            {
                [wavEncoder] = Path.Combine(outputDir, "Track01.wav"),
                [flacEncoder] = Path.Combine(outputDir, "Track01.flac")
            };

            // Track progress
            var progressReports = new List<PipelineProgress>();
            var progress = new Progress<PipelineProgress>(p => progressReports.Add(p));

            // Act
            var result = await pipeline.RipAndEncodeTrackAsync(smallTrack, outputPaths, progress);

            // Assert
            result.IsSuccess.Should().BeTrue();
            progressReports.Should().NotBeEmpty();

            var encodingReports = progressReports.Where(p => p.CurrentStage == PipelineStage.Encoding).ToList();
            encodingReports.Should().NotBeEmpty("should have encoding progress");

            // Verify that we have progress for both encoders
            var encoderNames = encodingReports
                .SelectMany(p => p.EncodingProgress.Select(e => e.EncoderName))
                .Distinct()
                .ToList();

            encoderNames.Should().Contain("WAV");
            encoderNames.Should().Contain("FLAC");

            _output.WriteLine($"Total progress reports: {progressReports.Count}");
            _output.WriteLine($"Encoders tracked: {string.Join(", ", encoderNames)}");

            _output.WriteLine("? Test 4: PASSED");
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); } catch { }
            }
        }
    }

    #endregion
}
