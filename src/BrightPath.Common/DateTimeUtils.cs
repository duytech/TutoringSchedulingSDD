using System.Globalization;

namespace BrightPath.Common;

/// <summary>Conversions between UTC instants and a time zone's local dates and times, and their text forms.</summary>
public static class DateTimeUtils
{
    /// <summary>A local date and time in the zone, as a UTC instant.</summary>
    public static DateTimeOffset ToDateTimeOffset(TimeZoneInfo zone, DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    public static DateOnly GetDateOnly(this DateTimeOffset source, TimeZoneInfo zone)
    {
        var timeInZone = source.ToTimeZone(zone);
        return DateOnly.FromDateTime(timeInZone.DateTime);
    }

    public static TimeOnly GetTimeOnly(this DateTimeOffset source, TimeZoneInfo zone)
    {
        var timeInZone = source.ToTimeZone(zone);
        return TimeOnly.FromDateTime(timeInZone.DateTime);
    }

    /// <summary>The source with the zone's offset, for showing in the API (+07:00, not UTC).</summary>
    public static DateTimeOffset ToTimeZone(this DateTimeOffset source, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(source, zone);

    /// <summary>Like <see cref="ToTimeZone(DateTimeOffset, TimeZoneInfo)"/>, but null stays null.</summary>
    public static DateTimeOffset? ToTimeZone(this DateTimeOffset? source, TimeZoneInfo zone) =>
        source is { } value ? value.ToTimeZone(zone) : null;

    /// <summary>The source as a date and time in the zone: "2026-03-06 09:00".</summary>
    public static string ToDateTimeString(this DateTimeOffset source, TimeZoneInfo zone)
    {
        var dateTimeInZone = source.ToTimeZone(zone);
        return dateTimeInZone.ToInvariant("yyyy-MM-dd HH:mm");
    }

    /// <summary>"2026-03-06".</summary>
    public static string ToDateString(this DateOnly date) => date.ToInvariant("yyyy-MM-dd");

    /// <summary>"09:00".</summary>
    public static string ToTimeString(this TimeOnly time) => time.ToInvariant("HH:mm");

    /// <summary>The value in the given format, the same on every machine whatever its culture.</summary>
    public static string ToInvariant(this IFormattable value, string format) =>
        value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>The source as a time in the zone: "09:00".</summary>
    public static string ToTimeString(this DateTimeOffset source, TimeZoneInfo zone)
    {
        var timeInZone = source.GetTimeOnly(zone);
        return timeInZone.ToTimeString();
    }
}
