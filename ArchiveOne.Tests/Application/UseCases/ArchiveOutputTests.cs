using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.UseCases;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Infrastructure.Metadata;
using ArchiveOne.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace ArchiveOne.Tests.Application.UseCases;

/// <summary>Uses the real WAV encoder, filesystem and tag writer, with only CD I/O simulated.</summary>
public sealed class ArchiveOutputTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ArchiveOne-output-" + Guid.NewGuid().ToString("N"));
    private readonly ICdDriveFactory _drives = Substitute.For<ICdDriveFactory>();
    private readonly IEncoderFactory _encoders = Substitute.For<IEncoderFactory>();
    private readonly byte[] _pcm = Enumerable.Range(0, 26 * 2352).Select(i => (byte)(i % 251)).ToArray();
    private readonly TagLibWriter _tags = new(NullLogger<TagLibWriter>.Instance);
    private readonly TrackMetadata _metadata = new()
    {
        Title = "Edited track", Artist = "Track artist", Album = "Album", TrackNumber = 1,
        ArchiveOneId = Guid.NewGuid(), DiscNumber = 2, TotalDiscs = 3
    };

    public ArchiveOutputTests()
    {
        Directory.CreateDirectory(_directory);
        var drive = Substitute.For<ICdDrive>();
        drive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        drive.ReadSectorsAsync(0, 26, Arg.Any<CancellationToken>()).Returns(Result<byte[]>.Success(_pcm));
        _drives.Create(Arg.Any<CdDriveInfo>()).Returns(drive);
        _encoders.Create(Arg.Any<EncoderSettings>()).Returns(_ => new WavEncoder(NullLogger<WavEncoder>.Instance));
    }

    private Task<Result> ExecuteAsync(ITagWriter tags) => new RipDiscUseCase(_drives, _encoders,
        new LocalFileStorageService(), NullLogger<RipDiscUseCase>.Instance, NullLoggerFactory.Instance, tags)
        .ExecuteAsync(new CdDriveInfo("D:", "Fake drive"), [Track.Create(1, 0, 26).Value],
            [new EncoderSettings("WAV", ".wav")], _directory, null, CancellationToken.None,
            new Dictionary<int, TrackMetadata> { [1] = _metadata });

    [Fact]
    public async Task CompletedWavContainsEditedMetadataAndUuidWithoutChangingPcm()
    {
        var result = await ExecuteAsync(_tags);
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        var path = Path.Combine(_directory, "Track01.wav");
        Directory.GetFiles(_directory).Should().Equal(path);
        var readBack = _tags.ReadMetadata(path);
        readBack.IsSuccess.Should().BeTrue(readBack.Error?.Message);
        readBack.Value.Title.Should().Be(_metadata.Title);
        readBack.Value.Artist.Should().Be(_metadata.Artist);
        readBack.Value.ArchiveOneId.Should().Be(_metadata.ArchiveOneId);
        readBack.Value.DiscNumber.Should().Be(2);
        readBack.Value.TotalDiscs.Should().Be(3);
        ReadPcm(path).Should().Equal(_pcm);
    }

    [Fact]
    public async Task TagFailureRemovesTemporaryOutputAndDoesNotCommitArchive()
    {
        var tags = Substitute.For<ITagWriter>();
        tags.WriteMetadata(Arg.Any<string>(), Arg.Any<TrackMetadata>())
            .Returns(Result.Failure(new Error(ErrorCodes.TagWriteError, "tag error")));
        var result = await ExecuteAsync(tags);
        result.Error!.Value.Code.Should().Be(ErrorCodes.TagWriteError);
        Directory.GetFiles(_directory).Should().BeEmpty();
    }

    [Fact]
    public async Task FileCreatedByAnotherWriterBeforeCommitIsNeverReplacedOrDeleted()
    {
        var destination = Path.Combine(_directory, "Track01.wav");
        var tags = Substitute.For<ITagWriter>();
        tags.WriteMetadata(Arg.Any<string>(), Arg.Any<TrackMetadata>()).Returns(_ =>
        {
            File.WriteAllText(destination, "existing archive");
            return Result.Success();
        });
        var result = await ExecuteAsync(tags);
        result.IsFailure.Should().BeTrue();
        File.ReadAllText(destination).Should().Be("existing archive");
        Directory.GetFiles(_directory).Should().Equal(destination);
    }

    private static byte[] ReadPcm(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        reader.BaseStream.Position = 12;
        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            var type = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
            var length = reader.ReadUInt32();
            if (type == "data") return reader.ReadBytes(checked((int)length));
            reader.BaseStream.Seek(length + (length % 2), SeekOrigin.Current);
        }
        throw new InvalidDataException("No WAV data chunk");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
