using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using IPLab.Core.Utilities;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>Loads one image from a file list, or accepts a pre-loaded <see cref="Mat"/> set programmatically via <c>Mode</c>, and outputs the image and its metadata.</summary>
/// <seealso href="https://docs.opencv.org/4.x/d4/da8/group__imgcodecs.html#ga288b8b3da0892bd651fce07b3bbd3a56">OpenCV: imread</seealso>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#loadimage">Operator reference</seealso>
public class LoadImageOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName  => "LoadImage";
    /// <inheritdoc/>
    public string Category  => "I/O";
    /// <inheritdoc/>
    public string Icon      => "folder";
    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "FilePaths",   Label = "File Paths",   Type = ParameterType.StringList, IsHidden = true, DefaultValue = Array.Empty<string>() },
        new() { Name = "ActiveIndex", Label = "Active Index", Type = ParameterType.Int,IsHidden = true, DefaultValue = 0, Min = 0 },
        new() { Name = "Mode", Label = "Mode", Type = ParameterType.Enum, IsHidden = true, DefaultValue = "Files", Options = ["Files", "Mat"] },
        new() { Name = "Mat",  Label = "Mat",  IsHidden = true }
    ];
    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Image",    DataType = typeof(Mat),    IsDisplayImage = true },
        new() { Name = "FilePath", DataType = typeof(string), IsDisplayImage = false },
        new() { Name = "Width",    DataType = typeof(int),    IsDisplayImage = false },
        new() { Name = "Height",   DataType = typeof(int),    IsDisplayImage = false },
        new() { Name = "Channels", DataType = typeof(int),    IsDisplayImage = false },
        new() { Name = "Depth",    DataType = typeof(string), IsDisplayImage = false }
    ];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var mode = parameters.GetValueOrDefault("Mode") as string ?? "Files";

        var (image, filePath) = mode == "Mat"
            ? (LoadFromMat(parameters), null)
            : LoadFromFiles(parameters);

        if (image is null) return new Dictionary<string, object?>();

        return new Dictionary<string, object?>
        {
            ["Image"]    = image,
            ["FilePath"] = filePath,
            ["Width"]    = image.Width,
            ["Height"]   = image.Height,
            ["Channels"] = image.Channels(),
            ["Depth"]    = DepthToString(image.Depth())
        };
    }

    private static Mat LoadFromMat(IReadOnlyDictionary<string, object?> parameters)
    {
        if (parameters.GetValueOrDefault("Mat") is not Mat mat)
            throw new InvalidOperationException(
                "LoadImage: Mode is \"Mat\" but the \"Mat\" parameter has no image. This mode is meant to be " +
                "set from code (e.g. loadOp.Parameters.First(p => p.Name == \"Mat\").Value = myMat) — it cannot " +
                "be configured by hand-editing a saved .ipl file, since a Mat has no JSON representation.");
        return mat.Clone();
    }

    private static (Mat? Image, string? FilePath) LoadFromFiles(IReadOnlyDictionary<string, object?> parameters)
    {
        var filePaths   = parameters.GetValueOrDefault("FilePaths") as string[] ?? [];
        var activeIndex = Convert.ToInt32(parameters.GetValueOrDefault("ActiveIndex") ?? 0);
        if (filePaths.Length == 0) return (null, null);
        var idx  = Math.Min(filePaths.Length - 1, Math.Max(0, activeIndex));
        var path = filePaths[idx];
        return (ImageHelper.ReadImage(path, ImreadModes.Color), path);
    }

    private static string DepthToString(int depth) => depth switch
    {
        0 => "U8",
        1 => "S8",
        2 => "U16",
        3 => "S16",
        4 => "S32",
        5 => "F32",
        6 => "F64",
        _ => $"D{depth}"
    };
}
