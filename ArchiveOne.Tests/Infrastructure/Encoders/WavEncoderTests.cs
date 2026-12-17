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
    private readonly string _testOutputDirectory;

    public WavEncoderTests()
    {
        _mockLogger = Substitute.For<ILogger<WavEncoder>>();
        _encoder = new WavEncoder(_mockLogger);
        _testOutputDirectory = Path.Combine(Path.GetTempPath(), $"WavEncoderTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testOutputDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testOutputDirectory))
        {
            try
            {
                Directory.Delete(_testOutputDirectory, recursive: true);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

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
    public async Task EncodeAsync_ShouldCreateValidWavFile()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var audioData = CreateTestAudioData(1000); // 1000 bytes
        var outputPath = Path.Combine(_testOutputDirectory, "test.wav");

        // Act
        var result = await _encoder.EncodeAsync(audioData, outputPath, format);

        // Assert
        result.IsSuccess.Should().BeTrue();
        File.Exists(outputPath).Should().BeTrue();

        // Verify file size (44 bytes header + 1000 bytes data)
        var fileInfo = new FileInfo(outputPath);
        fileInfo.Length.Should().Be(1044);
    }

    [Fact]
    public async Task EncodeAsync_ShouldWriteCorrectWavHeader()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var audioData = CreateTestAudioData(1000);
        var outputPath = Path.Combine(_testOutputDirectory, "header_test.wav");

        // Act
        await _encoder.EncodeAsync(audioData, outputPath, format);

        // Assert
        var fileBytes = await File.ReadAllBytesAsync(outputPath);
        fileBytes.Length.Should().BeGreaterThanOrEqualTo(44);

        // Verify RIFF header
        ReadString(fileBytes, 0, 4).Should().Be("RIFF");
        ReadString(fileBytes, 8, 4).Should().Be("WAVE");

        // Verify fmt chunk
        ReadString(fileBytes, 12, 4).Should().Be("fmt ");
        ReadInt32(fileBytes, 16).Should().Be(16); // fmt size
        ReadInt16(fileBytes, 20).Should().Be(1);  // PCM format

        // Verify format details
        ReadInt16(fileBytes, 22).Should().Be((short)format.Channels);
        ReadInt32(fileBytes, 24).Should().Be(format.SampleRate);
        ReadInt32(fileBytes, 28).Should().Be(format.ByteRate);
        ReadInt16(fileBytes, 32).Should().Be((short)format.BlockAlign);
        ReadInt16(fileBytes, 34).Should().Be((short)format.BitsPerSample);

        // Verify data chunk
        ReadString(fileBytes, 36, 4).Should().Be("data");
        ReadInt32(fileBytes, 40).Should().Be(1000); // data size
    }

    [Fact]
    public async Task EncodeAsync_ShouldWriteAudioData()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var audioData = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF };
        var outputPath = Path.Combine(_testOutputDirectory, "data_test.wav");

        // Act
        await _encoder.EncodeAsync(audioData, outputPath, format);

        // Assert
        var fileBytes = await File.ReadAllBytesAsync(outputPath);
        
        // Audio data starts at offset 44
        fileBytes[44].Should().Be(0xAA);
        fileBytes[45].Should().Be(0xBB);
        fileBytes[46].Should().Be(0xCC);
        fileBytes[47].Should().Be(0xDD);
        fileBytes[48].Should().Be(0xEE);
        fileBytes[49].Should().Be(0xFF);
    }

    [Fact]
    public async Task EncodeAsync_ShouldReportProgress()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var audioData = CreateTestAudioData(1000);
        var outputPath = Path.Combine(_testOutputDirectory, "progress_test.wav");

        var progressReports = new List<EncodingProgress>();
        var progress = new ArchiveOne.Tests.Application.Services.InlineProgress<EncodingProgress>(p => progressReports.Add(p));

        // Act
        await _encoder.EncodeAsync(audioData, outputPath, format, progress);

        // Assert
        progressReports.Should().NotBeEmpty();
        progressReports.Should().Contain(p => p.IsComplete);
        progressReports.Last().ProcessedBytes.Should().Be(1000);
        progressReports.Last().TotalBytes.Should().Be(1000);
    }

    [Fact]
    public async Task EncodeAsync_ShouldCreateDirectoryIfNotExists()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var audioData = CreateTestAudioData(100);
        var subDirectory = Path.Combine(_testOutputDirectory, "subdir", "nested");
        var outputPath = Path.Combine(subDirectory, "test.wav");

        // Act
        var result = await _encoder.EncodeAsync(audioData, outputPath, format);

        // Assert
        result.IsSuccess.Should().BeTrue();
        Directory.Exists(subDirectory).Should().BeTrue();
        File.Exists(outputPath).Should().BeTrue();
    }

    [Fact]
    public async Task BeginStreamAsync_ShouldReturnEncoderStream()
    {
        // Arrange
        var format = AudioFormat.CdAudio;
        var outputPath = Path.Combine(_testOutputDirectory, "stream_test.wav");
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
        var outputPath = Path.Combine(_testOutputDirectory, "chunked_test.wav");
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
        var outputPath = Path.Combine(_testOutputDirectory, "header_update_test.wav");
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
        var outputPath = Path.Combine(_testOutputDirectory, "stream_progress_test.wav");
        var chunk1 = CreateTestAudioData(100);
        var chunk2 = CreateTestAudioData(200);

        var progressReports = new List<EncodingProgress>();
        var progress = new ArchiveOne.Tests.Application.Services.InlineProgress<EncodingProgress>(p => progressReports.Add(p));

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
    public async Task EncodeAsync_ShouldWriteExactCanonicalHeader()
    {
        // Arrange
        var outputPath = Path.Combine(_testOutputDirectory, "exact_header_encode.wav");
        var audioData = CreateTestAudioData(500);

        // Act
        var result = await _encoder.EncodeAsync(audioData, outputPath, AudioFormat.CdAudio);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var fileBytes = await File.ReadAllBytesAsync(outputPath);
        fileBytes.Take(44).Should().Equal(ExpectedCdAudioHeaderFor500Bytes);
        fileBytes.Skip(44).Should().Equal(audioData);
    }

    [Fact]
    public async Task StreamEncoding_ShouldWriteExactCanonicalHeader_WhenExpectedSizeDiffers()
    {
        // Arrange: announce a different size; the header is rewritten with the actual size
        var outputPath = Path.Combine(_testOutputDirectory, "exact_header_stream.wav");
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
    public async Task BeginStreamAsync_ShouldFail_WhenExpectedSizeExceedsWavLimit()
    {
        // Arrange
        var outputPath = Path.Combine(_testOutputDirectory, "too_large.wav");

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

    private static string ReadString(byte[] buffer, int offset, int length)
    {
        return System.Text.Encoding.ASCII.GetString(buffer, offset, length);
    }

    private static short ReadInt16(byte[] buffer, int offset)
    {
        return (short)(buffer[offset] | (buffer[offset + 1] << 8));
    }

    private static int ReadInt32(byte[] buffer, int offset)
    {
        return buffer[offset] |
               (buffer[offset + 1] << 8) |
               (buffer[offset + 2] << 16) |
               (buffer[offset + 3] << 24);
    }
}
