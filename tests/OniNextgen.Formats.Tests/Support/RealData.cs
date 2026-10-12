namespace OniNextgen.Formats.Tests.Support;

/// <summary>Locations of the user's own Oni data, from environment variables. Never part of the repo.</summary>
public static class RealData
{
    public const string AeVar = "ONI_DATA_AE";
    public const string VanillaVar = "ONI_DATA_VANILLA";
    public const string ReferenceVar = "ONI_REFERENCE";

    public static string? Reference => Get(ReferenceVar);

    public static IEnumerable<(string Set, string Folder)> DataSets()
    {
        if (Get(AeVar) is { } ae) yield return ("ae", ae);
        if (Get(VanillaVar) is { } vanilla) yield return ("vanilla", vanilla);
    }

    private static string? Get(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

/// <summary>A fact that is skipped unless all the given environment variables are set.</summary>
public sealed class RealDataFactAttribute : FactAttribute
{
    public RealDataFactAttribute(params string[] requiredVariables)
    {
        var missing = requiredVariables
            .Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
        if (missing.Length > 0) Skip = $"set {string.Join(", ", missing)} to run real-data tests";
    }
}
