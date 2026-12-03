using System.Globalization;

namespace Eleris.FitsNet.Wcs;

/// <summary>A time keyword that a <see cref="TimeFrame"/> could not use and left out.</summary>
public sealed class TimeKeywordIssue
{
    internal TimeKeywordIssue(string keyword, string message) => (Keyword, Message) = (keyword, message);

    /// <summary>The keyword.</summary>
    public string Keyword { get; }

    /// <summary>Why it could not be used.</summary>
    public string Message { get; }

    /// <summary>The message.</summary>
    public override string ToString() => Message;
}

/// <summary>
/// The time coordinate frame of an HDU (standard section 9): time scale, unit, reference time and position, errors, the global time
/// keywords, and the means to turn the time values of the data (an image axis, a table column) into <see cref="FitsTime"/> instants.
/// A keyword with an undefined value counts as absent. An unusable keyword throws a <see cref="FitsException"/> when the time values
/// depend on it (the unit, the reference time, TIMEOFFS); otherwise it is left out and listed in <see cref="IgnoredKeywords"/>.
/// </summary>
public sealed class TimeFrame
{
    private TimeFrame(FitsHeader h, string scaleName, string unit, string[] positionKeys, string[] directionKeys, string? systematicKey,
        string? randomKey, bool imageAxis)
    {
        var issues = new List<TimeKeywordIssue>();
        IgnoredKeywords = issues.AsReadOnly();

        void Ignore(string key, string reason) => issues.Add(new TimeKeywordIssue(key, reason));

        // A numeric keyword that only informs: a value that is not a number is reported, not thrown.
        double? Optional(string key)
        {
            if (!Defined(h, key)) return null;
            if (TryNumber(h, key, out double value)) return value;
            Ignore(key, $"{key} must be a number.");
            return null;
        }

        FitsTime? Instant(string key, Func<FitsTime> compute)
        {
            try
            {
                return compute();
            }
            catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException or NotSupportedException)
            {
                Ignore(key, $"The value of {key} is out of range for a time: {e.Message}");
                return null;
            }
        }

        TimeSystem = scaleName;
        Scale = TimeScales.Parse(scaleName);
        Unit = unit;
        // A text keyword that only informs: the first of the keys that holds a string.
        string? OptionalText(params string[] keys)
        {
            foreach (string key in keys)
            {
                if (!Defined(h, key)) continue;
                if (h.Get<string>(key) is { } text) return text.Trim();
                Ignore(key, $"{key} must be a string.");
            }
            return null;
        }

        ReferencePosition = OptionalText(positionKeys) ?? "TOPOCENTER";
        ReferenceDirection = OptionalText(directionKeys);
        Ephemeris = OptionalText("PLEPHEM") ?? "DE405";
        // the error of the axis or column, if it has a usable one, else the global one
        SystematicError = (systematicKey is null ? null : Optional(systematicKey)) ?? Optional("TIMSYER") ?? 0.0;
        RandomError = (randomKey is null ? null : Optional(randomKey)) ?? Optional("TIMRDER") ?? 0.0;
        // TIMEOFFS is for tables: it must not be used in images
        TimeOffset = !imageAxis && Number(h, "TIMEOFFS", out double offs) ? offs : 0.0;
        TimeResolution = Optional("TIMEDEL");
        double pixelReference = Optional("TIMEPIXR") ?? 0.5;
        if (pixelReference is < 0.0 or > 1.0)
        {
            Ignore("TIMEPIXR", string.Create(CultureInfo.InvariantCulture, $"TIMEPIXR {pixelReference} must be between 0 and 1."));
            pixelReference = 0.5;
        }
        TimePixelReference = pixelReference;

        // the reference time is only applied to the recognised scales (a local clock such as MET has its own zero)
        ReferenceTime = Scale is { } s and not TimeScale.Local ? ReadReference(h, s) : null;
        HasExplicitReference = ReferenceTime is not null && ReadReferenceIsExplicit(h);

        // TSTART, TSTOP, XPOSURE, TELAPSE and TIMEDEL are in the global unit; an axis or a column only changes the unit of its own values
        SecondsPerUnit = UnitSeconds(unit, ReferenceTime);
        double globalUnit = UnitSeconds(Text(h, "TIMEUNIT") ?? "s", ReferenceTime);
        _globalSecondsPerUnit = globalUnit;
        // an offset that leaves the range of a time would make every conversion fail: refused here
        if (ReferenceTime is { } origin) _ = origin.AddSeconds(TimeOffset * globalUnit);

        // the dates of the header are in the time system of TIMESYS
        var dateScale = TimeScales.Parse(Text(h, "TIMESYS") ?? "UTC");
        FitsTime? Global(string date, string mjd)
        {
            if (dateScale is not { } sc)
            {
                foreach (string key in new[] { mjd, date })
                    if (Defined(h, key)) Ignore(key, $"{key} needs a TIMESYS that is a recognised time scale.");
                return null;
            }
            if (Optional(mjd) is { } m && Instant(mjd, () => FitsTime.FromMjd(m, sc)) is { } fromMjd) return fromMjd;
            if (!Defined(h, date)) return null;
            if (h.Get<string>(date) is { } text && FitsTime.TryParse(text, sc, out var parsed)) return parsed;
            Ignore(date, $"{date} is not a FITS datetime.");
            return null;
        }
        Observation = Global("DATE-OBS", "MJD-OBS");
        Begin = Global("DATE-BEG", "MJD-BEG");
        Average = Global("DATE-AVG", "MJD-AVG");
        End = Global("DATE-END", "MJD-END");
        double? Duration(string key)
        {
            if (Optional(key) * globalUnit is not { } seconds) return null;
            if (double.IsFinite(seconds)) return seconds;
            Ignore(key, $"The value of {key} is out of range for a duration.");
            return null;
        }
        FitsTime? Elapsed(string key)
        {
            if (Optional(key) is not { } value) return null;
            if (ReferenceTime is not null) return Instant(key, () => ToGlobalTime(value));
            Ignore(key, $"{key} needs a recognised time scale.");
            return null;
        }
        Exposure = Duration("XPOSURE");
        ElapsedTime = Duration("TELAPSE");
        Start = Elapsed("TSTART");
        Stop = Elapsed("TSTOP");
        JulianEpoch = Optional("JEPOCH") is { } je ? Instant("JEPOCH", () => FromJulianEpoch(je)) : null;
        BesselianEpoch = Optional("BEPOCH") is { } be ? Instant("BEPOCH", () => FromBesselianEpoch(be)) : null;
    }

    /// <summary>The time keywords present in the header that could not be used and do not prevent the frame, with the reason.</summary>
    public IReadOnlyList<TimeKeywordIssue> IgnoredKeywords { get; }

    private readonly double _globalSecondsPerUnit;

    private const int MaxColumns = 999; // the largest TFIELDS of the standard

    private FitsTime ToGlobalTime(double value) => ReferenceTime!.Value.AddSeconds((TimeOffset + value) * _globalSecondsPerUnit);

    /// <summary>Whether the keyword is there with a value: an undefined value counts as absent.</summary>
    private static bool Defined(FitsHeader h, string key) => h.Find(key)?.Value is not null;

    private static bool TryNumber(FitsHeader h, string key, out double value)
    {
        switch (h.Find(key)?.Value)
        {
            case long l: value = l; return true;
            case double d: value = d; return true;
            case System.Numerics.BigInteger b: value = (double)b; return true;
            default: value = 0.0; return false;
        }
    }

    /// <summary>A numeric keyword the time values depend on: a value that is not a number is an error.</summary>
    private static bool Number(FitsHeader h, string key, out double value)
    {
        if (TryNumber(h, key, out value)) return true;
        return Defined(h, key) ? throw new FitsException($"{key} must be a number.") : false;
    }

    /// <summary>A keyword that must be a string when it has a value: never replaced by a default.</summary>
    private static string? Text(FitsHeader h, string key) =>
        !Defined(h, key) ? null : h.Get<string>(key)?.Trim() ?? throw new FitsException($"{key} must be a string.");

    private static TimeFrame Build(FitsHeader h, string scaleName, string unit, string[] positionKeys, string[] directionKeys,
        string? systematicKey, string? randomKey, bool imageAxis)
    {
        try
        {
            return new TimeFrame(h, scaleName, unit, positionKeys, directionKeys, systematicKey, randomKey, imageAxis);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException or NotSupportedException)
        {
            throw new FitsException($"A time keyword is out of range: {e.Message}", e);
        }
    }

    private static bool ReadReferenceIsExplicit(FitsHeader h) =>
        new[] { "MJDREF", "MJDREFI", "MJDREFF", "JDREF", "JDREFI", "JDREFF", "DATEREF" }.Any(k => Defined(h, k));

    /// <summary>The value of TIMESYS (or of the axis override), for example <c>UTC</c> or <c>TT(TAI)</c>.</summary>
    public string TimeSystem { get; }

    /// <summary>The recognised time scale, or null for a local or unknown scale.</summary>
    public TimeScale? Scale { get; }

    /// <summary>The time unit (TIMEUNIT, CUNITia or TCUNIn), <c>s</c> by default.</summary>
    public string Unit { get; }

    /// <summary>Length of the time unit in SI seconds (evaluated at the reference time for the tropical and Besselian years).</summary>
    public double SecondsPerUnit { get; }

    /// <summary>The reference time all times are relative to (MJDREF, JDREF or DATEREF; MJD 0 when none is given); null for a local scale.</summary>
    public FitsTime? ReferenceTime { get; }

    /// <summary>Whether the header gives a reference time (otherwise MJD 0 is assumed).</summary>
    public bool HasExplicitReference { get; }

    /// <summary>TIMEOFFS: the offset added to the reference time, in units of TIMEUNIT. It is for tables: images ignore it, as the standard requires.</summary>
    public double TimeOffset { get; }

    /// <summary>TREFPOS (or TRPOSn): where the times are valid, <c>TOPOCENTER</c> by default.</summary>
    public string ReferencePosition { get; }

    /// <summary>TREFDIR (or TRDIRn): the keywords holding the reference direction, if any.</summary>
    public string? ReferenceDirection { get; }

    /// <summary>PLEPHEM: the Solar System ephemeris, <c>DE405</c> by default.</summary>
    public string Ephemeris { get; }

    /// <summary>TIMEDEL: the time resolution in units of <see cref="Unit"/>.</summary>
    public double? TimeResolution { get; }

    /// <summary>TIMEPIXR: where in the pixel the time stamp is, from 0 to 1 (0.5 by default).</summary>
    public double TimePixelReference { get; }

    /// <summary>TIMSYER (or CSYERia): absolute time error.</summary>
    public double SystematicError { get; }

    /// <summary>TIMRDER (or CRDERia): relative time error.</summary>
    public double RandomError { get; }

    /// <summary>DATE-OBS or MJD-OBS.</summary>
    public FitsTime? Observation { get; }

    /// <summary>DATE-BEG or MJD-BEG.</summary>
    public FitsTime? Begin { get; }

    /// <summary>DATE-AVG or MJD-AVG.</summary>
    public FitsTime? Average { get; }

    /// <summary>DATE-END or MJD-END.</summary>
    public FitsTime? End { get; }

    /// <summary>TSTART as an instant.</summary>
    public FitsTime? Start { get; }

    /// <summary>TSTOP as an instant.</summary>
    public FitsTime? Stop { get; }

    /// <summary>XPOSURE in seconds.</summary>
    public double? Exposure { get; }

    /// <summary>TELAPSE in seconds.</summary>
    public double? ElapsedTime { get; }

    /// <summary>JEPOCH as an instant on the TDB scale.</summary>
    public FitsTime? JulianEpoch { get; }

    /// <summary>BEPOCH as an instant on the TT scale (ET).</summary>
    public FitsTime? BesselianEpoch { get; }

    // ---- Construction --------------------------------------------------------------------------------------------

    /// <summary>The global time frame of a header (TIMESYS, TIMEUNIT, TREFPOS, ...).</summary>
    /// <param name="header">The header.</param>
    public static TimeFrame FromHeader(FitsHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        return Build(header, Text(header, "TIMESYS") ?? "UTC", Text(header, "TIMEUNIT") ?? "s",
            ["TREFPOS"], ["TREFDIR"], null, null, imageAxis: false);
    }

    /// <summary>
    /// The frame of a time axis of an image or random groups: CTYPEia may name the time scale, CUNITia overrides the unit, CSYERia and
    /// CRDERia the errors; the global keywords supply the rest.
    /// </summary>
    /// <param name="header">The header of the image.</param>
    /// <param name="axis">The one-based number of the time axis (the <c>i</c> of <c>CTYPEi</c>), not the zero-based <see cref="WorldCoordinateSystem.TimeAxis"/>.</param>
    /// <param name="alternate">The alternate description, a space for the primary one.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not between 1 and 999.</exception>
    /// <exception cref="ArgumentException">The axis has no <c>CTYPEi</c>, or it does not name a time coordinate.</exception>
    public static TimeFrame ForAxis(FitsHeader header, int axis, char alternate = ' ')
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentOutOfRangeException.ThrowIfLessThan(axis, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(axis, HduLayout.MaxAxes);
        string a = alternate == ' ' ? "" : alternate.ToString();
        string key = $"CTYPE{axis}{a}";
        if (!Defined(header, key)) throw new ArgumentException($"There is no {key}: the axis is not a time axis.", nameof(axis));
        string ctype = header.Get<string>(key)?.Trim() ?? throw new FitsException($"{key} must be a string.");
        if (!IsTimeCoordinateType(ctype)) throw new ArgumentException($"CTYPE{axis}{a} '{ctype}' is not a time coordinate type.", nameof(axis));
        string scale = ctype.Equals("TIME", StringComparison.OrdinalIgnoreCase) ? Text(header, "TIMESYS") ?? "UTC" : ctype;
        return Build(header, scale, Text(header, $"CUNIT{axis}{a}") ?? Text(header, "TIMEUNIT") ?? "s",
            ["TREFPOS"], ["TREFDIR"],
            $"CSYER{axis}{a}", $"CRDER{axis}{a}", imageAxis: true);
    }

    /// <summary>
    /// The frame of the time axis of a coordinate description, as <see cref="ForAxis(FitsHeader, int, char)"/> builds it for the axis
    /// <see cref="WorldCoordinateSystem.TimeAxis"/> of the description <see cref="WorldCoordinateSystem.Alternate"/>.
    /// </summary>
    /// <param name="header">The header of the image.</param>
    /// <param name="wcs">A coordinate description read from this header.</param>
    /// <exception cref="ArgumentException">The description has no time axis, or the header does not have this axis as a time axis.</exception>
    public static TimeFrame ForAxis(FitsHeader header, WorldCoordinateSystem wcs)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(wcs);
        if (wcs.TimeAxis < 0) throw new ArgumentException("The coordinate description has no time axis.", nameof(wcs));
        int axis = wcs.TimeAxis + 1;
        string a = wcs.Alternate == ' ' ? "" : wcs.Alternate.ToString();
        if (!IsTimeCoordinateType(header.Get<string>($"CTYPE{axis}{a}")))
            throw new ArgumentException($"CTYPE{axis}{a} of the header is not a time axis: was the description read from this header?", nameof(wcs));
        return ForAxis(header, axis, wcs.Alternate);
    }

    /// <summary>The frame of a binary table column: TCTYPn, TCUNIn, TRPOSn and TRDIRn override the global keywords.</summary>
    /// <param name="header">The header of the binary table.</param>
    /// <param name="column">The one-based number of the column (the <c>n</c> of <c>TTYPEn</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is not between 1 and 999, or is beyond <c>TFIELDS</c> when the header has it.</exception>
    public static TimeFrame ForColumn(FitsHeader header, int column)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);
        int columns = header.TryGetValue("TFIELDS", out int fields) ? Math.Min(fields, MaxColumns) : MaxColumns;
        if (columns < 0) throw new FitsException($"Invalid TFIELDS {columns}.");
        ArgumentOutOfRangeException.ThrowIfGreaterThan(column, columns);
        string? ctype = Text(header, "TCTYP" + column);
        string scale = ctype is null || ctype.Equals("TIME", StringComparison.OrdinalIgnoreCase) ? Text(header, "TIMESYS") ?? "UTC" : ctype;
        return Build(header, scale, Text(header, "TCUNI" + column) ?? Text(header, "TIMEUNIT") ?? "s",
            ["TRPOS" + column, "TREFPOS"], ["TRDIR" + column, "TREFDIR"],
            "TCSYE" + column, "TCRDE" + column, imageAxis: false);
    }

    /// <summary>Whether a CTYPE names a time axis: <c>TIME</c> or a time scale of Table 30 of the standard.</summary>
    /// <param name="ctype">The value of a <c>CTYPEi</c> keyword.</param>
    public static bool IsTimeCoordinateType(string? ctype)
    {
        if (string.IsNullOrWhiteSpace(ctype)) return false;
        string c = ctype.Trim();
        return c.Equals("TIME", StringComparison.OrdinalIgnoreCase) || (TimeScales.Parse(c) is not null && !c.Equals("UT", StringComparison.OrdinalIgnoreCase));
    }

    // ---- Reference time --------------------------------------------------------------------------------------------

    private static FitsTime ReadReference(FitsHeader h, TimeScale scale)
    {
        bool hasM = Defined(h, "MJDREF") || Defined(h, "MJDREFI") || Defined(h, "MJDREFF");
        if (hasM)
        {
            bool parts = Number(h, "MJDREFI", out double mi) & Number(h, "MJDREFF", out double mf);
            if (parts) return FitsTime.FromMjdParts(mi, mf, scale);
            if (Number(h, "MJDREF", out double m)) return FitsTime.FromMjd(m, scale);
            return FitsTime.FromMjdParts(Number(h, "MJDREFI", out double i) ? i : 0.0, Number(h, "MJDREFF", out double f) ? f : 0.0, scale);
        }
        if (Defined(h, "JDREF") || Defined(h, "JDREFI") || Defined(h, "JDREFF"))
        {
            bool parts = Number(h, "JDREFI", out double ji) & Number(h, "JDREFF", out double jf);
            if (parts) return FitsTime.FromJdParts(ji, jf, scale);
            if (Number(h, "JDREF", out double j)) return FitsTime.FromJd(j, scale);
            return FitsTime.FromJdParts(Number(h, "JDREFI", out double i) ? i : 0.0, Number(h, "JDREFF", out double f) ? f : 0.0, scale);
        }
        if (Defined(h, "DATEREF"))
        {
            string date = h.Get<string>("DATEREF") ?? throw new FitsException("DATEREF must be a string.");
            if (!FitsTime.TryParse(date, scale, out var t)) throw new FitsException($"DATEREF '{date}' is not a FITS datetime.");
            return t;
        }
        return FitsTime.FromMjdParts(0.0, 0.0, scale);
    }

    // ---- Units ------------------------------------------------------------------------------------------------------

    private static double UnitSeconds(string unit, FitsTime? reference)
    {
        const double day = 86400.0;
        switch (unit.ToLowerInvariant())
        {
            case "s": return 1.0;
            case "min": return 60.0;
            case "h": return 3600.0;
            case "d": return day;
            case "a" or "yr": return 365.25 * day;
            case "cy": return 36525.0 * day;
            case "ta":
            {
                double t = reference is { } r ? (r.Jd - 2451545.0) / 36525.0 : 0.0; // Julian centuries since J2000
                return (365.24219040211236 - 0.00000615251349 * t - 6.0921e-10 * t * t + 2.6525e-10 * t * t * t) * day;
            }
            case "ba":
            {
                double t = reference is { } r ? (r.Jd - 2415020.0) / 36525.0 : 0.0; // Julian centuries since J1900
                return (365.2421987817 - 0.00000785423 * t) * day;
            }
            default:
                throw new FitsException($"'{unit}' is not a time unit of the standard (s, min, h, d, a, yr, cy, ta, Ba).");
        }
    }

    // ---- Values -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The instant of a time value of the data: the reference time, plus TIMEOFFS (in the global TIMEUNIT), plus <paramref name="value"/> in
    /// the unit of this frame (the unit of the axis or column when it has one).
    /// </summary>
    /// <exception cref="InvalidOperationException">The scale is local or unknown, so no reference time applies.</exception>
    /// <param name="value">A time value of the data, in the unit of this frame.</param>
    public FitsTime ToTime(double value)
    {
        if (ReferenceTime is not { } reference)
            throw new InvalidOperationException($"The time scale '{TimeSystem}' is not a recognised one: its values have no reference time.");
        return reference.AddSeconds(TimeOffset * _globalSecondsPerUnit + value * SecondsPerUnit);
    }

    /// <summary>The inverse of <see cref="ToTime"/>: the time value of the data for an instant on the same scale.</summary>
    /// <param name="time">An instant on the time scale of this frame.</param>
    public double ToValue(FitsTime time)
    {
        if (ReferenceTime is not { } reference)
            throw new InvalidOperationException($"The time scale '{TimeSystem}' is not a recognised one: its values have no reference time.");
        return (time.SecondsSince(reference) - TimeOffset * _globalSecondsPerUnit) / SecondsPerUnit;
    }

    /// <summary>Instant of a Julian epoch such as 2000.0 (TDB).</summary>
    /// <param name="epoch">The epoch, for example 2000.0.</param>
    public static FitsTime FromJulianEpoch(double epoch) => FitsTime.FromJd(2451545.0 + (epoch - 2000.0) * 365.25, TimeScale.TDB);

    /// <summary>Instant of a Besselian epoch such as 1950.0 (ET, that is TT).</summary>
    /// <param name="epoch">The epoch, for example 1950.0.</param>
    public static FitsTime FromBesselianEpoch(double epoch) => FitsTime.FromJd(2415020.31352 + (epoch - 1900.0) * 365.242198781, TimeScale.TT);
}
