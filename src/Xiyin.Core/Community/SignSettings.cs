using System.Globalization;
using System.Text.Json;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public sealed record SignFailure(string RoleName, bool LoginExpired, string Message);

public sealed record SignReport(DateTimeOffset Time, IReadOnlyList<SignFailure> Failures, bool Seen);

public interface ISignSettings
{
    bool GetAutoSign();

    void SetAutoSign(bool enabled);

    DateOnly? GetLastDoneDay();

    void SetLastDoneDay(DateOnly day);

    SignReport? GetReport();

    void SetReport(SignReport report);
}

public sealed class SignSettings(ISettingStore settings) : ISignSettings
{
    private const string DayFormat = "yyyy-MM-dd";

    public bool GetAutoSign() =>
        !bool.TryParse(settings.Get(SettingKeys.CommunityAutoSign), out var enabled) || enabled;

    public void SetAutoSign(bool enabled) =>
        settings.Set(SettingKeys.CommunityAutoSign, enabled.ToString());

    public DateOnly? GetLastDoneDay() =>
        DateOnly.TryParseExact(settings.Get(SettingKeys.CommunitySignLastDone), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    public void SetLastDoneDay(DateOnly day) =>
        settings.Set(SettingKeys.CommunitySignLastDone, day.ToString(DayFormat, CultureInfo.InvariantCulture));

    public SignReport? GetReport() =>
        settings.Get(SettingKeys.CommunitySignReport) is { Length: > 0 } text ? SignReportFormat.Read(text) : null;

    public void SetReport(SignReport report) =>
        settings.Set(SettingKeys.CommunitySignReport, SignReportFormat.Write(report));
}

public static class SignReportFormat
{
    public static string Write(SignReport report)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("time", report.Time.ToUnixTimeSeconds());
            writer.WriteBoolean("seen", report.Seen);
            writer.WriteStartArray("failures");
            foreach (var failure in report.Failures)
            {
                writer.WriteStartObject();
                writer.WriteString("role", failure.RoleName);
                writer.WriteBoolean("expired", failure.LoginExpired);
                writer.WriteString("message", failure.Message);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    public static SignReport? Read(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var failures = new List<SignFailure>();
            foreach (var item in root.GetProperty("failures").EnumerateArray())
            {
                failures.Add(new SignFailure(
                    item.GetProperty("role").GetString() ?? "",
                    item.GetProperty("expired").GetBoolean(),
                    item.GetProperty("message").GetString() ?? ""));
            }

            return new SignReport(
                DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("time").GetInt64()),
                failures,
                root.GetProperty("seen").GetBoolean());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
