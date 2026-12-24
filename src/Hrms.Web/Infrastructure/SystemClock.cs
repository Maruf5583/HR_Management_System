using Hrms.Shared.Abstractions;

namespace Hrms.Web.Infrastructure;

/// <summary>The company clock. Times are stored in UTC and shown in the company.timezone setting.</summary>
public class SystemClock : IClock
{
    private static volatile TimeZoneInfo _zone = Find("Asia/Dhaka") ?? Find("Bangladesh Standard Time") ?? TimeZoneInfo.Local;

    /// <summary>Called at startup and whenever the setting is saved. Unknown IDs keep the current zone.</summary>
    public static void UseTimeZone(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && Find(id.Trim()) is { } zone)
        {
            _zone = zone;
        }
    }

    public static string ZoneId => _zone.Id;

    public static DateTime Now => Convert(DateTime.UtcNow);

    public static DateOnly Today => DateOnly.FromDateTime(Now);

    public static DateTime Convert(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly TodayLocal => Today;

    public DateTime ToLocal(DateTime utc) => Convert(utc);

    public DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _zone);

    private static TimeZoneInfo? Find(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}

public static class CompanyTimeExtensions
{
    public static DateTime ToCompanyTime(this DateTime utc) => SystemClock.Convert(utc);
}
