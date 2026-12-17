using FluentAssertions;
using ArchiveOne.Infrastructure.Services;

namespace ArchiveOne.Tests.Infrastructure.Services;

public sealed class LocalFileStorageServiceTests : IDisposable
{
    private readonly TempDirectory _directory = new("LocalFileStorageServiceTests");
    private readonly LocalFileStorageService _storage = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task MoveFileAsync_ShouldMoveTheFile_WhenTheDestinationIsFree()
    {
        var source = _directory.Combine("source.wav");
        var destination = _directory.Combine("Track01.wav");
        await File.WriteAllTextAsync(source, "new");

        await _storage.MoveFileAsync(source, destination);

        File.Exists(source).Should().BeFalse();
        (await File.ReadAllTextAsync(destination)).Should().Be("new");
    }

    [Fact]
    public async Task MoveFileAsync_ShouldNotOverwriteAnExistingDestination()
    {
        var source = _directory.Combine("source.wav");
        var destination = _directory.Combine("Track01.wav");
        await File.WriteAllTextAsync(source, "new");
        await File.WriteAllTextAsync(destination, "archived");

        var act = () => _storage.MoveFileAsync(source, destination);

        await act.Should().ThrowAsync<IOException>();
        (await File.ReadAllTextAsync(destination)).Should().Be("archived");
        File.Exists(source).Should().BeTrue();
    }

    [Fact]
    public async Task CreateDirectoryAsync_ShouldCreateNestedDirectories_AndTolerateExistingOnes()
    {
        var path = _directory.Combine("a", "b");

        await _storage.CreateDirectoryAsync(path);
        await _storage.CreateDirectoryAsync(path);

        Directory.Exists(path).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteFileAsync_ShouldDeleteTheFile_AndIgnoreAMissingOne()
    {
        var path = _directory.Combine("temp.wav");
        await File.WriteAllTextAsync(path, "x");

        await _storage.DeleteFileAsync(path);
        await _storage.DeleteFileAsync(path);

        File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public async Task ExistsAsync_ShouldReportFilesOnly()
    {
        var file = _directory.Combine("file.wav");
        await File.WriteAllTextAsync(file, "x");

        (await _storage.ExistsAsync(file)).Should().BeTrue();
        (await _storage.ExistsAsync(_directory.Combine("missing.wav"))).Should().BeFalse();
        (await _storage.ExistsAsync(_directory.Path)).Should().BeFalse();
    }
}
