using Eleris.FitsNet.Wcs;

namespace Eleris.FitsNet.Tests;

/// <summary>
/// A <c>PVi_m</c> of a celestial axis that the projection does not use is left out of the transformation and listed, instead of making
/// the description unreadable (old SCAMP headers write polynomials with <c>RA---TAN</c>).
/// </summary>
public class UnusedParameterTests
{
    private static FitsHeader Sky(string code, params (string Key, double Value)[] cards)
    {
        var header = new FitsHeader()
            .Set("CRPIX1", 100.0).Set("CRPIX2", 100.0).Set("CRVAL1", 10.0).Set("CRVAL2", 20.0)
            .Set("CTYPE1", "RA---" + code).Set("CTYPE2", "DEC--" + code).Set("CDELT1", -0.01).Set("CDELT2", 0.01);
        foreach (var (key, value) in cards) header.Set(key, value);
        return header;
    }

    [Fact]
    public void Parameters_a_projection_does_not_use_are_ignored_and_listed()
    {
        var plain = WorldCoordinateSystem.FromHeader(Sky("TAN"));
        var scamp = WorldCoordinateSystem.FromHeader(Sky("TAN", ("PV1_5", 1.0), ("PV2_1", 3.0), ("PV1_37", 2.0), ("PV2_45", 4.0)));

        Assert.Empty(plain.UnusedParameters);
        Assert.Equal(["PV1_5", "PV2_1", "PV1_37", "PV2_45"], scamp.UnusedParameters);
        Assert.Equal(plain.PixelToWorld([3.0, 7.0]), scamp.PixelToWorld([3.0, 7.0]));
    }

    [Theory]
    [InlineData("AZP", 2)]
    [InlineData("SZP", 3)]
    [InlineData("SIN", 2)]
    [InlineData("AIR", 1)]
    [InlineData("CYP", 2)]
    [InlineData("CEA", 1)]
    [InlineData("COP", 2)]
    [InlineData("COE", 2)]
    [InlineData("COD", 2)]
    [InlineData("COO", 2)]
    [InlineData("BON", 1)]
    [InlineData("HPX", 2)]
    [InlineData("STG", 0)]
    [InlineData("ARC", 0)]
    [InlineData("ZEA", 0)]
    [InlineData("CAR", 0)]
    [InlineData("MER", 0)]
    [InlineData("SFL", 0)]
    [InlineData("PAR", 0)]
    [InlineData("MOL", 0)]
    [InlineData("AIT", 0)]
    [InlineData("PCO", 0)]
    [InlineData("TSC", 0)]
    [InlineData("CSC", 0)]
    [InlineData("QSC", 0)]
    public void What_each_projection_uses_is_not_listed(string code, int last)
    {
        // values that every projection accepts: theta_a = 45 for the conics, 1 for lambda and for the HEALPix H
        var used = Enumerable.Range(1, last).Select(m => ($"PV2_{m}", code.StartsWith("CO", StringComparison.Ordinal) && m == 1 ? 45.0 : 1.0));
        var wcs = WorldCoordinateSystem.FromHeader(Sky(code, [.. used, ("PV2_0", 7.0), ($"PV2_{last + 1}", 7.0)]));
        Assert.Equal(["PV2_0", $"PV2_{last + 1}"], wcs.UnusedParameters);
    }

    [Fact]
    public void The_fiducial_point_and_poles_of_the_longitude_axis_and_the_ZPN_polynomial_are_used()
    {
        var wcs = WorldCoordinateSystem.FromHeader(Sky("ZPN", ("PV2_0", 0.0), ("PV2_1", 1.0), ("PV2_9", 0.0), ("PV1_0", 0.0), ("PV1_1", 0.0),
            ("PV1_2", 90.0), ("PV1_3", 180.0), ("PV1_4", 90.0)));
        Assert.Empty(wcs.UnusedParameters);
    }

    [Fact]
    public void A_TPV_description_and_one_without_celestial_axes_list_nothing()
    {
        Assert.Empty(WorldCoordinateSystem.FromHeader(Sky("TPV", ("PV1_1", 1.0), ("PV1_5", 1e-4), ("PV2_1", 1.0))).UnusedParameters);
        Assert.Empty(WorldCoordinateSystem.FromHeader(new FitsHeader().Set("CTYPE1", "FREQ").Set("PV1_5", 1.0)).UnusedParameters);
    }

    [Fact]
    public void Only_the_description_asked_for_is_listed()
    {
        var header = Sky("TAN", ("PV1_5", 1.0))
            .Set("CTYPE1A", "RA---TAN").Set("CTYPE2A", "DEC--TAN").Set("PV1_6A", 1.0);
        Assert.Equal(["PV1_5"], WorldCoordinateSystem.FromHeader(header).UnusedParameters);
        Assert.Equal(["PV1_6A"], WorldCoordinateSystem.FromHeader(header, 'A').UnusedParameters);
    }
}
