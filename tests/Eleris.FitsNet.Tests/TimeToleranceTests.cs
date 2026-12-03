using Eleris.FitsNet.Wcs;

namespace Eleris.FitsNet.Tests;

/// <summary>
/// A time keyword that cannot be read is left out and reported when it only informs; it still throws when the conversion of the time
/// values depends on it.
/// </summary>
public class TimeToleranceTests
{
    private static FitsHeader H(params (string Key, object? Value)[] cards)
    {
        var header = new FitsHeader();
        foreach (var (key, value) in cards) header.Set(key, value);
        return header;
    }

    private static string[] Ignored(TimeFrame frame) => frame.IgnoredKeywords.Select(i => i.Keyword).ToArray();

    [Theory]
    [InlineData("2020-01-01 12:00:00")]
    [InlineData("2020-01-01T12:00:00Z")]
    [InlineData("01/01/99")]
    [InlineData("not a date")]
    public void A_date_that_is_not_a_fits_datetime_is_ignored_and_reported(string text)
    {
        var frame = TimeFrame.FromHeader(H(("DATE-OBS", text), ("TSTART", 100L), ("DATE-END", "2020-01-02")));
        Assert.Null(frame.Observation);
        Assert.NotNull(frame.End);
        Assert.NotNull(frame.Start);
        var issue = Assert.Single(frame.IgnoredKeywords);
        Assert.Equal("DATE-OBS", issue.Keyword);
        Assert.Contains("DATE-OBS", issue.Message);
    }

    [Fact]
    public void An_unreadable_mjd_leaves_the_date_to_be_used()
    {
        var frame = TimeFrame.FromHeader(H(("MJD-OBS", "soon"), ("DATE-OBS", "2020-01-01T00:00:00")));
        Assert.Equal("2020-01-01T00:00:00", frame.Observation!.Value.ToIsoString(0));
        Assert.Equal(["MJD-OBS"], Ignored(frame));
    }

    [Theory]
    [InlineData("MJD-OBS", 1e20)]
    [InlineData("TSTART", 1e30)]
    [InlineData("TSTOP", 1e30)]
    [InlineData("JEPOCH", 1e30)]
    [InlineData("BEPOCH", 1e30)]
    [InlineData("XPOSURE", "long")]
    [InlineData("TELAPSE", true)]
    [InlineData("TIMEDEL", "fine")]
    [InlineData("TIMSYER", "small")]
    [InlineData("TIMRDER", "small")]
    [InlineData("TIMEPIXR", 1.5)]
    [InlineData("TIMEPIXR", "middle")]
    [InlineData("DATE-BEG", 5L)]
    public void An_unusable_optional_keyword_is_ignored_and_reported(string keyword, object value)
    {
        var frame = TimeFrame.FromHeader(H(("TIMESYS", "TT"), (keyword, value)));
        Assert.Equal([keyword], Ignored(frame));
        Assert.Null(frame.Observation);
        Assert.Null(frame.Begin);
        Assert.Null(frame.Start);
        Assert.Null(frame.Stop);
        Assert.Null(frame.JulianEpoch);
        Assert.Null(frame.BesselianEpoch);
        Assert.Null(frame.Exposure);
        Assert.Null(frame.ElapsedTime);
        Assert.Null(frame.TimeResolution);
        Assert.Equal(0.0, frame.SystematicError);
        Assert.Equal(0.0, frame.RandomError);
        Assert.Equal(0.5, frame.TimePixelReference);
    }

    [Fact]
    public void An_unreadable_error_of_an_axis_or_column_falls_back_on_the_global_one()
    {
        var h = H(("CTYPE1", "TT"), ("TIMSYER", 2.0), ("TIMRDER", 3.0), ("CSYER1", "x"), ("TCRDE1", "y"));
        var axis = TimeFrame.ForAxis(h, 1);
        Assert.Equal(2.0, axis.SystematicError);
        Assert.Equal(["CSYER1"], Ignored(axis));
        var column = TimeFrame.ForColumn(h, 1);
        Assert.Equal(3.0, column.RandomError);
        Assert.Equal(["TCRDE1"], Ignored(column));
    }

    [Fact]
    public void A_unit_or_scale_that_is_not_a_string_is_never_replaced_by_the_default()
    {
        Assert.Throws<FitsException>(() => TimeFrame.FromHeader(H(("TIMEUNIT", 5L))));
        Assert.Throws<FitsException>(() => TimeFrame.FromHeader(H(("TIMESYS", 5L))));
        Assert.Throws<FitsException>(() => TimeFrame.ForAxis(H(("CTYPE1", "TIME"), ("CUNIT1", 5L)), 1));
        Assert.Throws<FitsException>(() => TimeFrame.ForColumn(H(("TCUNI1", 5L)), 1));
        Assert.Throws<FitsException>(() => TimeFrame.ForColumn(H(("TCTYP1", 5L)), 1));
        Assert.Equal("s", TimeFrame.FromHeader(H(("TIMEUNIT", null), ("TIMESYS", null))).Unit);
        Assert.Throws<ArgumentException>(() => TimeFrame.ForAxis(H(("CTYPE1", null)), 1));
    }

    [Fact]
    public void An_offset_out_of_range_is_refused_when_the_frame_is_built()
    {
        Assert.Throws<FitsException>(() => TimeFrame.FromHeader(H(("TIMEOFFS", 1e300))));
        Assert.Throws<FitsException>(() => TimeFrame.FromHeader(H(("TIMEOFFS", 1e300), ("TSTART", 1L))));
    }

    [Fact]
    public void What_a_scale_without_dates_or_reference_leaves_out_is_reported()
    {
        var unknown = TimeFrame.FromHeader(H(("TIMESYS", "UCT"), ("DATE-OBS", "2020-01-01"), ("MJD-END", 55000.0), ("TSTART", 1L)));
        Assert.Null(unknown.Observation);
        Assert.Null(unknown.End);
        Assert.Null(unknown.Start);
        Assert.Equal(["DATE-OBS", "MJD-END", "TSTART"], Ignored(unknown));
    }

    [Fact]
    public void Texts_that_are_not_strings_and_durations_that_overflow_are_reported()
    {
        var frame = TimeFrame.FromHeader(H(("TREFPOS", 1L), ("TREFDIR", 2L), ("PLEPHEM", 3L), ("TIMEUNIT", "d"), ("XPOSURE", 1e308)));
        Assert.Equal("TOPOCENTER", frame.ReferencePosition);
        Assert.Equal("DE405", frame.Ephemeris);
        Assert.Null(frame.Exposure);
        Assert.Equal(["TREFPOS", "TREFDIR", "PLEPHEM", "XPOSURE"], Ignored(frame));
        var column = TimeFrame.ForColumn(H(("TRPOS1", 1L), ("TREFPOS", "GEOCENTER"), ("TRDIR1", 2L)), 1);
        Assert.Equal("GEOCENTER", column.ReferencePosition);
        Assert.Equal(["TRPOS1", "TRDIR1"], Ignored(column));
    }

    [Fact]
    public void An_undefined_value_is_an_absent_keyword()
    {
        var frame = TimeFrame.FromHeader(H(("MJD-OBS", null), ("DATE-OBS", null), ("XPOSURE", null), ("MJDREF", null), ("JDREF", 2455197.5),
            ("TIMEOFFS", null), ("DATEREF", null)));
        Assert.Empty(frame.IgnoredKeywords);
        Assert.Null(frame.Observation);
        Assert.Null(frame.Exposure);
        Assert.Equal(55197.0, frame.ReferenceTime!.Value.Mjd);
        Assert.Equal(0.0, frame.TimeOffset);
        Assert.False(TimeFrame.FromHeader(H(("MJDREF", null))).HasExplicitReference);
    }

    [Theory]
    [InlineData("TIMEUNIT", "fortnight")]
    [InlineData("MJDREF", "yesterday")]
    [InlineData("MJDREFI", "x")]
    [InlineData("JDREF", "x")]
    [InlineData("DATEREF", "not a date")]
    [InlineData("DATEREF", 5L)]
    [InlineData("TIMEOFFS", "x")]
    public void A_keyword_the_time_values_depend_on_still_throws(string keyword, object value) =>
        Assert.Throws<FitsException>(() => TimeFrame.FromHeader(H(("TIMESYS", "TT"), (keyword, value))));
}
