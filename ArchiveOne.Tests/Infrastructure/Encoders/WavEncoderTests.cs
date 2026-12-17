using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

public sealed class WavEncoderTests : IDisposable
{
    private readonly ILogger<WavEncoder> _mockLogger;
    private readonly WavEncoder _encoder;
    private readonly TempDirectory _testOutputDirectory = new("WavEncoderTests");

    public WavEncoderTests()
    {
        _mockLogger = Substitute.For<ILogger<WavEncoder>>();
        _encoder = new WavEncoder(_mockLogger);
    }

    public void Dispose() => _testOutputDirectory.Dispose();

    [Fact]
    public void EncoderName_ShouldBeWAV()
    {
        // Act & Assert
        _encoder.EncoderName.Should().Be("WAV");
    }

    [Fact]
    public void FileExtension_ShouldBeWav()
    {
        // Act & Assert
        _encoder.FileExtension.Should().Be(".wav");
    }

    [Fact]
    public async Task BeginStreamAsync_ShouldReturnEncoderStream()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var outputPath = _testOutputDirectory.Combine("stream_test.wav");
        var totalBytes = 1000L;

        // Act
        var result = await _encoder.BeginStreamAsync(outputPath, format, totalBytes);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        // Cleanup
        await result.Value.DisposeAsync();
    }

    [Fact]
    public async Task StreamEncoding_ShouldWriteDataInChunks()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var outputPath = _testOutputDirectory.Combine("chunked_test.wav");
        var chunk1 = new byte[] { 0x11, 0x22, 0x33 };
        var chunk2 = new byte[] { 0x44, 0x55, 0x66 };
        var totalBytes = chunk1.Length + chunk2.Length;

        // Act
        var streamResult = await _encoder.BeginStreamAsync(outputPath, format, totalBytes);
        var stream = streamResult.Value;

        var write1 = await stream.WriteAsync(chunk1);
        var write2 = await stream.WriteAsync(chunk2);
        var complete = await stream.CompleteAsync();

        await stream.DisposeAsync();

        // Assert
        write1.IsSuccess.Should().BeTrue();
        write2.IsSuccess.Should().BeTrue();
        complete.IsSuccess.Should().BeTrue();

        var fileBytes = await File.ReadAllBytesAsync(outputPath);
        fileBytes[44].Should().Be(0x11);
        fileBytes[45].Should().Be(0x22);
        fileBytes[46].Should().Be(0x33);
        fileBytes[47].Should().Be(0x44);
        fileBytes[48].Should().Be(0x55);
        fileBytes[49].Should().Be(0x66);
    }

    [Fact]
    public async Task StreamEncoding_ShouldUpdateHeaderAfterCompletion()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var outputPath = _testOutputDirectory.Combine("header_update_test.wav");
        var audioData = CreateTestAudioData(500);

        // Act
        var streamResult = await _encoder.BeginStreamAsync(outputPath, format, audioData.Length);
        var stream = streamResult.Value;

        await stream.WriteAsync(audioData);
        await stream.CompleteAsync();
        await stream.DisposeAsync();

        // Assert
        var fileBytes = await File.ReadAllBytesAsync(outputPath);
        
        // Verify data size in header matches actual data
        ReadInt32(fileBytes, 40).Should().Be(500);
        
        // Verify file size in RIFF header
        var expectedFileSize = 500 + 36;
        ReadInt32(fileBytes, 4).Should().Be(expectedFileSize);
    }

    [Fact]
    public async Task StreamEncoding_ShouldReportProgressForEachWrite()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var outputPath = _testOutputDirectory.Combine("stream_progress_test.wav");
        var chunk1 = CreateTestAudioData(100);
        var chunk2 = CreateTestAudioData(200);

        var progressReports = new List<EncodingProgress>();
        var progress = new InlineProgress<EncodingProgress>(p => progressReports.Add(p));

        // Act
        var streamResult = await _encoder.BeginStreamAsync(outputPath, format, 300);
        var stream = streamResult.Value;

        await stream.WriteAsync(chunk1, progress);
        await stream.WriteAsync(chunk2, progress);
        await stream.CompleteAsync();
        await stream.DisposeAsync();

        // Assert
        progressReports.Should().HaveCount(2);
        progressReports[0].ProcessedBytes.Should().Be(100);
        progressReports[1].ProcessedBytes.Should().Be(300);
        progressReports.All(p => p.EncoderName == "WAV").Should().BeTrue();
    }

    // Canonical 44-byte PCM header for CD audio with a 500-byte data chunk.
    private static readonly byte[] ExpectedCdAudioHeaderFor500Bytes =
    [
        0x52, 0x49, 0x46, 0x46, // "RIFF"
        0x18, 0x02, 0x00, 0x00, // 536 = 500 + 36
        0x57, 0x41, 0x56, 0x45, // "WAVE"
        0x66, 0x6D, 0x74, 0x20, // "fmt "
        0x10, 0x00, 0x00, 0x00, // fmt chunk size 16
        0x01, 0x00,             // PCM
        0x02, 0x00,             // 2 channels
        0x44, 0xAC, 0x00, 0x00, // 44100 Hz
        0x10, 0xB1, 0x02, 0x00, // 176400 bytes/s
        0x04, 0x00,             // block align 4
        0x10, 0x00,             // 16 bits per sample
        0x64, 0x61, 0x74, 0x61, // "data"
        0xF4, 0x01, 0x00, 0x00  // 500
    ];

    [Fact]
    public async Task StreamEncoding_ShouldWriteExactCanonicalHeader_WhenExpectedSizeDiffers()
    {
        // Arrange: announce a different size; the header is rewritten with the actual size
        var outputPath = _testOutputDirectory.Combine("exact_header_stream.wav");
        var audioData = CreateTestAudioData(500);

        // Act
        var streamResult = await _encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, 1000);
        await using (var stream = streamResult.Value)
        {
            await stream.WriteAsync(audioData);
            (await stream.CompleteAsync()).IsSuccess.Should().BeTrue();
        }

        // Assert
        var fileBytes = await File.ReadAllBytesAsync(outputPath);
        fileBytes.Take(44).Should().Equal(ExpectedCdAudioHeaderFor500Bytes);
        fileBytes.Skip(44).Should().Equal(audioData);
    }

    [Fact]
    public async Task StreamEncoding_ShouldCreateDirectoryIfNotExists()
    {
        // Arrange
        var subDirectory = _testOutputDirectory.Combine("subdir", "nested");
        var outputPath = Path.Combine(subDirectory, "test.wav");
        var audioData = CreateTestAudioData(100);

        // Act
        var streamResult = await _encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, audioData.Length);
        streamResult.IsSuccess.Should().BeTrue();
        await using (var stream = streamResult.Value)
        {
            await stream.WriteAsync(audioData);
            (await stream.CompleteAsync()).IsSuccess.Should().BeTrue();
        }

        // Assert
        Directory.Exists(subDirectory).Should().BeTrue();
        new FileInfo(outputPath).Length.Should().Be(44 + audioData.Length);
    }

    [Fact]
    public async Task BeginStreamAsync_ShouldFail_WhenExpectedSizeExceedsWavLimit()
    {
        // Arrange
        var outputPath = _testOutputDirectory.Combine("too_large.wav");

        // Act
        var result = await _encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, (long)int.MaxValue + 1);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ArchiveOne.Domain.Common.ErrorCodes.EncoderInitializationFailed);
        result.Error.Value.Message.Should().Contain("exceeds WAV format limit (2GB)");
    }

    private static byte[] CreateTestAudioData(int size)
    {
        var data = new byte[size];
        for (int i = 0; i < size; i++)
        {
            data[i] = (byte)(i % 256);
        }
        return data;
    }

    private static int ReadInt32(byte[] buffer, int offset)
    {
        return buffer[offset] |
               (buffer[offset + 1] << 8) |
               (buffer[offset + 2] << 16) |
               (buffer[offset + 3] << 24);
    }
}
