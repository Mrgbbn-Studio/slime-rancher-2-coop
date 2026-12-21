using System.Text.Json;

namespace SR2MP.Hosting;

/// <summary>Explicit, opt-in configuration for a game client used as a host.</summary>
internal sealed class HostOptions
{
    public bool Enabled { get; set; }
    public bool AutoLoadSave { get; set; } = true;
    public string SaveId { get; set; } = string.Empty;
    public int Port { get; set; } = 1919;
    public bool EnableIPv6 { get; set; }
    public int ReadinessTimeoutSeconds { get; set; } = 180;
    public int TargetFrameRate { get; set; } = 30;

    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "enabled", "autoLoadSave", "saveId", "port", "enableIPv6", "readinessTimeoutSeconds", "targetFrameRate"
    };

    internal static HostOptions Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new FormatException("host.json must be a JSON object.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!Fields.Contains(property.Name))
                throw new FormatException($"Unknown host setting: {property.Name}.");
            if (!seen.Add(property.Name))
                throw new FormatException($"Duplicate host setting: {property.Name}.");
        }

        var options = JsonSerializer.Deserialize<HostOptions>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }) ?? throw new FormatException("Host configuration is empty.");

        options.Validate();
        return options;
    }

    internal void Validate()
    {
        if (Port < 1024 || Port > 65535)
            throw new FormatException("port must be between 1024 and 65535.");
        if (ReadinessTimeoutSeconds < 15 || ReadinessTimeoutSeconds > 1800)
            throw new FormatException("readinessTimeoutSeconds must be between 15 and 1800.");
        if (TargetFrameRate < 15 || TargetFrameRate > 120)
            throw new FormatException("targetFrameRate must be between 15 and 120.");
        if (Enabled && !IsSaveId(SaveId))
            throw new FormatException("An explicit saveId is required, without an autosave suffix or path (for example 20260722122725_36).");
    }

    internal static bool IsSaveId(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 128 || value.Length < 16)
            return false;
        // The game names a world using a fourteen-digit timestamp followed by its slot name.
        if (value[14] != '_' || value.Take(14).Any(c => c < '0' || c > '9'))
            return false;
        return value.Skip(15).All(c => char.IsLetterOrDigit(c) || c == '-' || c == ' ');
    }

    internal static string? SaveIdFromFileName(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName) || fileName.Contains('/') || fileName.Contains('\\'))
            return null;
        var name = fileName.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) ? fileName[..^4] : fileName;
        var separator = name.LastIndexOf('_');
        if (separator <= 0 || separator == name.Length - 1)
            return null;
        if (name[(separator + 1)..].Any(c => c < '0' || c > '9'))
            return null;
        var save = name[..separator];
        return IsSaveId(save) ? save : null;
    }
}
