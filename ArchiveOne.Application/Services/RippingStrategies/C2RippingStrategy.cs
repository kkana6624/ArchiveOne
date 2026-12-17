using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Services.RippingStrategies;

/// <summary>
/// Ripping strategy that uses C2 error pointers for data verification.
/// </summary>
public class C2RippingStrategy : IRippingStrategy
{
    private readonly ICdDrive _drive;

    public C2RippingStrategy(ICdDrive drive)
    {
        _drive = drive ?? throw new ArgumentNullException(nameof(drive));
    }

    public string Name => "C2 Error Detection";

    public Task<Result<ChunkReadResult>> ReadChunkAsync(int sector, int count, CancellationToken cancellationToken)
    {
        // Future implementation: C2 error detection
        return Task.FromResult(Result<ChunkReadResult>.Failure(new Error(
            ErrorCodes.InvalidOperation,
            "C2 error detection not yet implemented."
        )));
    }
}
