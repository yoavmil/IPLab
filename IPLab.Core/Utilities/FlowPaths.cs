namespace IPLab.Core.Utilities;

/// <summary>Resolves the file paths a flow's parameters hold, the same way for the runtime and for editor UIs.</summary>
public static class FlowPaths
{
    /// <summary>
    /// Returns the full path a <see cref="Models.ParameterType.FilePath"/> parameter refers to. A relative path
    /// resolves against <paramref name="baseDirectory"/> (the folder of the flow file), or against the
    /// application's folder when the flow has no file. Exactly one folder is tried, never the working
    /// directory, so the result does not depend on how the application was started. An empty path is
    /// returned unchanged.
    /// </summary>
    public static string Resolve(string path, string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        return Path.GetFullPath(Path.Combine(baseDirectory ?? AppContext.BaseDirectory, path));
    }
}
