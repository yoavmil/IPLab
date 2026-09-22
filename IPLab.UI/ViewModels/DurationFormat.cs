namespace IPLab.UI.ViewModels;

internal static class DurationFormat
{
    internal static string Format(TimeSpan d) =>
        d.TotalMilliseconds < 1000 ? $"{d.TotalMilliseconds:F0} ms" : $"{d.TotalSeconds:F2} s";
}
