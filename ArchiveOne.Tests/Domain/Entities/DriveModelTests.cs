using ArchiveOne.Domain.Entities;
using FluentAssertions;

namespace ArchiveOne.Tests.Domain.Entities;

public class DriveModelTests
{
    [Fact]
    public void TryCreate_TrimsTheFixedLengthFieldPadding()
    {
        var model = DriveModel.TryCreate("PLEXTOR ", "DVDR   PX-716A  ", "1.11");

        model!.Vendor.Should().Be("PLEXTOR");
        model.Product.Should().Be("DVDR   PX-716A");
        model.Revision.Should().Be("1.11");
        model.Key.Should().Be("PLEXTOR DVDR   PX-716A");
    }

    [Fact]
    public void Key_LeavesOutTheRevision_SoAFirmwareUpdateKeepsTheSettings()
    {
        DriveModel.TryCreate("ASUS", "DRW-24D5MT", "1.00")!.Key
            .Should().Be(DriveModel.TryCreate("ASUS", "DRW-24D5MT", "1.03")!.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryCreate_ReturnsNull_WithoutAProductId(string? product)
    {
        DriveModel.TryCreate("ASUS", product, "1.00").Should().BeNull();
    }

    [Fact]
    public void TryCreate_AllowsAMissingVendorAndRevision()
    {
        var model = DriveModel.TryCreate(null, "CDDVDW SH-224DB", "  ");

        model!.Vendor.Should().BeEmpty();
        model.Revision.Should().BeNull();
        model.Key.Should().Be("CDDVDW SH-224DB");
    }
}
