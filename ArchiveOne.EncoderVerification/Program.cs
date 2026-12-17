using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Enums;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Simple encoder verification program.
/// Tests that encoders are correctly installed and can encode a simple audio sample.
/// </summary>
class EncoderVerification
{
    static async Task Main(string[] args)
    {
        Console.WriteLine("========================================");
        Console.WriteLine("ArchiveOne Encoder Verification");
        Console.WriteLine("========================================");
        Console.WriteLine();

        var outputDir = Path.Combine(Path.GetTempPath(), "ArchiveOne_EncoderVerification");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Create a simple test audio data (1 second of audio)
            var sampleRate = 44100;
            var channels = 2;
            var bitsPerSample = 16;
            var duration = 1.0; // seconds

            var sampleCount = (int)(sampleRate * duration);
            var audioData = new byte[sampleCount * channels * (bitsPerSample / 8)];
            
            // Generate a simple sine wave (440 Hz = A4 note)
            for (int i = 0; i < sampleCount; i++)
            {
                var sample = (short)(Math.Sin(2 * Math.PI * 440 * i / sampleRate) * 32767 * 0.5);
                var offset = i * 4; // 2 channels * 2 bytes
                
                // Left channel
                audioData[offset] = (byte)(sample & 0xFF);
                audioData[offset + 1] = (byte)((sample >> 8) & 0xFF);
                
                // Right channel (same as left)
                audioData[offset + 2] = (byte)(sample & 0xFF);
                audioData[offset + 3] = (byte)((sample >> 8) & 0xFF);
            }

            var format = new AudioFormat
            {
                SampleRate = sampleRate,
                Channels = channels,
                BitsPerSample = bitsPerSample
            };

            Console.WriteLine($"Test audio: {duration}s, {sampleRate}Hz, {channels}ch, {bitsPerSample}bit");
            Console.WriteLine($"Audio data size: {audioData.Length:N0} bytes");
            Console.WriteLine($"Byte rate: {format.ByteRate:N0} bytes/sec");
            Console.WriteLine($"Block align: {format.BlockAlign} bytes");
            Console.WriteLine();

            long wavSize = 0;

            // Test WAV Encoder
            Console.WriteLine("Testing WAV Encoder...");
            var wavEncoder = new WavEncoder(NullLogger<WavEncoder>.Instance);
            var wavPath = Path.Combine(outputDir, "test.wav");
            var wavResult = await wavEncoder.EncodeAsync(audioData, wavPath, format);
            
            if (wavResult.IsSuccess && File.Exists(wavPath))
            {
                wavSize = new FileInfo(wavPath).Length;
                Console.WriteLine($"  [OK] WAV encoding successful: {wavPath}");
                Console.WriteLine($"       File size: {wavSize:N0} bytes");
            }
            else
            {
                Console.WriteLine($"  [FAIL] WAV encoding failed: {wavResult.Error?.Message}");
                return;
            }
            Console.WriteLine();

            // Test FLAC Encoder
            Console.WriteLine("Testing FLAC Encoder...");
            try
            {
                var flacEncoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance, 
                    new FlacEncoderOptions { CompressionLevel = 5 });
                var flacPath = Path.Combine(outputDir, "test.flac");
                var flacResult = await flacEncoder.EncodeAsync(audioData, flacPath, format);
                
                if (flacResult.IsSuccess && File.Exists(flacPath))
                {
                    var flacSize = new FileInfo(flacPath).Length;
                    var compressionRatio = (1 - flacSize / (double)wavSize) * 100;
                    Console.WriteLine($"  [OK] FLAC encoding successful: {flacPath}");
                    Console.WriteLine($"       File size: {flacSize:N0} bytes");
                    Console.WriteLine($"       Compression ratio: {compressionRatio:F1}%");
                }
                else
                {
                    Console.WriteLine($"  [FAIL] FLAC encoding failed: {flacResult.Error?.Message}");
                }
            }
            catch (FileNotFoundException ex)
            {
                Console.WriteLine($"  [ERROR] {ex.Message}");
            }
            Console.WriteLine();

            // Test MP3 Encoder
            Console.WriteLine("Testing MP3 Encoder...");
            try
            {
                var mp3Encoder = new Mp3Encoder(NullLogger<Mp3Encoder>.Instance,
                    new Mp3EncoderOptions 
                    { 
                        Mode = Mp3EncodingMode.CBR,
                        Bitrate = 320
                    });
                var mp3Path = Path.Combine(outputDir, "test.mp3");
                var mp3Result = await mp3Encoder.EncodeAsync(audioData, mp3Path, format);
                
                if (mp3Result.IsSuccess && File.Exists(mp3Path))
                {
                    var mp3Size = new FileInfo(mp3Path).Length;
                    Console.WriteLine($"  [OK] MP3 encoding successful: {mp3Path}");
                    Console.WriteLine($"       File size: {mp3Size:N0} bytes");
                }
                else
                {
                    Console.WriteLine($"  [FAIL] MP3 encoding failed: {mp3Result.Error?.Message}");
                }
            }
            catch (FileNotFoundException ex)
            {
                Console.WriteLine($"  [ERROR] {ex.Message}");
            }
            Console.WriteLine();

            Console.WriteLine("========================================");
            Console.WriteLine("Verification Complete!");
            Console.WriteLine($"Output directory: {outputDir}");
            Console.WriteLine("========================================");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ERROR] Verification failed: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }

        Console.WriteLine();
        Console.WriteLine("Press any key to exit...");
        Console.ReadKey();
    }
}
