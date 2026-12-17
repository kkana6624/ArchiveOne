using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class ReleaseViewModelTests
{
    [Fact]
    public void DisplayTextShowsTitleArtistDateAndCountry()
    {
        var release = new ReleaseViewModel(new Release
        {
            Id = "r1", Title = "Abbey Road", Artist = "The Beatles", Recordings = [],
            ReleaseDate = new DateTime(1969, 9, 26), Country = "GB"
        });

        release.DisplayText.Should().Be("Abbey Road - The Beatles (1969-09-26, GB)");
        release.ToString().Should().Be(release.DisplayText);
    }

    [Fact]
    public void DisplayTextShowsUnknownForAMissingDateAndCountry()
    {
        var release = new ReleaseViewModel(new Release { Id = "r1", Title = "Demo", Artist = "Band", Recordings = [] });

        release.DisplayText.Should().Be("Demo - Band (Unknown, Unknown)");
    }

    [Fact]
    public void ConstructorRejectsANullRelease()
    {
        var act = () => new ReleaseViewModel(null!);

        act.Should().Throw<ArgumentNullException>().WithParameterName("release");
    }
}
