using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using FluentAssertions;

namespace ArchiveOne.Tests.Domain.Entities;

public class ReadOffsetTests
{
    [Theory]
    [InlineData(-2939)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(667)]
    [InlineData(2939)]
    public void Create_AcceptsOffsetsWithinPlusMinus2939(int samples)
    {
        var result = ReadOffset.Create(samples);

        result.IsSuccess.Should().BeTrue();
        result.Value.Samples.Should().Be(samples);
    }

    [Theory]
    [InlineData(-2940)]
    [InlineData(2940)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void Create_RejectsOffsetsOutsideTheRange(int samples)
    {
        var result = ReadOffset.Create(samples);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidReadOffset);
    }

    [Fact]
    public void ZeroIsAValueNotTheAbsenceOfAnOffset()
    {
        ReadOffset? notSet = null;
        ReadOffset? zero = ReadOffset.Create(0).Value;

        zero.Should().NotBe(notSet);
        zero!.Value.Samples.Should().Be(0);
    }
}
