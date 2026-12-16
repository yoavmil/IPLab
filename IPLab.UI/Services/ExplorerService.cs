using System.Diagnostics;
using System.IO;

namespace IPLab.UI.Services;

/// <summary>Opens Windows Explorer at a file or folder.</summary>
public static class ExplorerService
{
    // Opens Explorer with the file selected; when the file does not exist, opens its folder if that exists.
    public static void ShowInExplorer(string path)
    {
        if (File.Exists(path))
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        else if (Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder))
            Process.Start("explorer.exe", $"\"{folder}\"");
    }
}
