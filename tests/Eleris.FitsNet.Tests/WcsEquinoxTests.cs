using Eleris.FitsNet.Wcs;

namespace Eleris.FitsNet.Tests;

/// <summary>The default equinox of the standard (section 8.3): B1950 for FK4, J2000 for FK5, none for ICRS.</summary>
public class WcsEquinoxTests
{
    private static FitsHeader Header(string longitude = "RA---TAN", string latitude = "DEC--TAN") =>
        new FitsHeader().Set("NAXIS", 2).Set("CTYPE1", longitude).Set("CTYPE2", latitude);

    [Theory]
    [InlineData("FK4", 1950.0)]
    [InlineData("FK4-NO-E", 1950.0)]
    [InlineData("FK5", 2000.0)]
    [InlineData("ICRS", null)]
    [InlineData("GAPPT", null)]
    public void The_equinox_of_a_reference_system_has_the_default_of_the_standard(string system, double? expected) =>
        Assert.Equal(expected, WorldCoordinateSystem.FromHeader(Header().Set("RADESYS", system)).Equinox);

    [Fact]
    public void A_given_equinox_is_kept_and_none_is_invented_without_a_reference_system_that_has_one()
    {
        Assert.Equal(1975.0, WorldCoordinateSystem.FromHeader(Header().Set("RADESYS", "FK4").Set("EQUINOX", 1975.0)).Equinox);
        Assert.Null(WorldCoordinateSystem.FromHeader(Header()).Equinox);
        Assert.Null(WorldCoordinateSystem.FromHeader(Header("GLON-TAN", "GLAT-TAN")).Equinox);
    }
}
