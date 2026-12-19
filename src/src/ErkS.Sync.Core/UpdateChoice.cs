using System.Text.Json;

namespace ErkS.Sync.Core;

/// <summary>
/// What the person answered about a Studio version: «Дараа сануулах (маргааш)» or «Энэ хувилбарыг алгасах».
/// Read by Studio and by Erk-S Sync alike - Sync updates the same install while Studio is closed, and an answer
/// only one of them kept would not be an answer. A newer version is a new question.
/// </summary>
public sealed class UpdateChoice
{
    public string SkippedVersion { get; set; } = "";

    public string PostponedVersion { get; set; } = "";

    public DateTimeOffset PostponedUntilUtc { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Erk-S Studio", "update-choice.json");

    /// <summary>Whether this version is to be left alone now.</summary>
    public bool Holds(string? version, DateTimeOffset nowUtc)
    {
        string asked = Plain(version);
        return asked.Length > 0 &&
            (asked.Equals(Plain(SkippedVersion), StringComparison.OrdinalIgnoreCase) ||
             (asked.Equals(Plain(PostponedVersion), StringComparison.OrdinalIgnoreCase) && nowUtc < PostponedUntilUtc));
    }

    /// <summary>Tomorrow at nine in the morning of this computer, so the reminder never comes in the night.</summary>
    public static DateTimeOffset Tomorrow(DateTimeOffset now)
    {
        DateTime morning = now.LocalDateTime.Date.AddDays(1).AddHours(9);
        return new DateTimeOffset(morning).ToUniversalTime();
    }

    public static UpdateChoice Read(string? path = null)
    {
        try
        {
            string file = path ?? DefaultPath;
            return File.Exists(file) ? JsonSerializer.Deserialize<UpdateChoice>(File.ReadAllText(file)) ?? new() : new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(); // an unreadable answer is no answer: the person is asked again
        }
    }

    public void Save(string? path = null)
    {
        string file = path ?? DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(this));
    }

    private static string Plain(string? version) => (version ?? "").Trim().TrimStart('v', 'V');
}
