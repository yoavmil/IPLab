using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>
/// Measures image sharpness/focus as a single scalar score. Currently implements the variance-of-Laplacian
/// method (higher score = sharper); the <c>Method</c> parameter is an enum with one option today so that
/// additional methods (e.g. Tenengrad) can be added later without breaking saved flows. Requires a
/// single-channel (grayscale) input. Supports ROI to measure sharpness within a sub-region.
/// </summary>
/// <seealso href="https://docs.opencv.org/4.x/d4/d86/group__imgproc__filter.html#gad78703e4c8fe703d479c1860d76429e6">OpenCV: Laplacian</seealso>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#sharpness">Operator reference</seealso>
public class SharpnessOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName  => "Sharpness";
    /// <inheritdoc/>
    public string Category  => "Tools";
    /// <inheritdoc/>
    public string Icon      => "sharpness";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",            Label = "Image",             ConnectableType = typeof(Mat) },
        new() { Name = "Method",           Label = "Method",            Type = ParameterType.Enum,
                DefaultValue = "LaplacianVariance", Options = ["LaplacianVariance"] },
        new() { Name = "KernelSize",       Label = "Kernel Size",       Type = ParameterType.Int,
                DefaultValue = 1, Min = 1.0, Max = 31.0 },
        new() { Name = "OutputDebugImage", Label = "Output Debug Image",Type = ParameterType.Bool, DefaultValue = false },
        ..RoiParameters.Schema,
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Score",      DataType = typeof(double) },
        new() { Name = "DebugImage", DataType = typeof(Mat), IsDisplayImage = true },
        ..RoiParameters.OutputPorts,
    ];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image  = (Mat)parameters["Image"]!;
        var kernelSize = Convert.ToInt32(parameters.GetValueOrDefault("KernelSize") ?? 1);
        var outputDebugImage = parameters.GetValueOrDefault("OutputDebugImage") is true;

        if (kernelSize < 1) kernelSize = 1;
        if (kernelSize % 2 == 0) kernelSize++;

        if (image.Channels() != 1)
            throw new ArgumentException("Sharpness requires a single-channel (grayscale) image.");

        var roi = RoiParameters.Extract(parameters);
        using var warped = roi is { Angle: not 0.0 } ? RoiParameters.WarpForRoi(image, roi) : null;
        var effectiveImg = warped ?? image;

        var roiRect = roi is not null ? (Rect?)RoiParameters.Clamp(roi, effectiveImg.Width, effectiveImg.Height) : null;
        if (roiRect is { Width: <= 0 } or { Height: <= 0 })
        {
            var empty = new Dictionary<string, object?> { ["Score"] = 0.0, ["DebugImage"] = null };
            RoiParameters.AddToOutputs(empty, parameters);
            return empty;
        }

        var rect = roiRect ?? default;
        using var crop = roiRect.HasValue ? new Mat(effectiveImg, rect) : null;
        var       src  = crop ?? effectiveImg;

        using var laplacian = new Mat();
        Cv2.Laplacian(src, laplacian, MatType.CV_64F, ksize: kernelSize);
        Cv2.MeanStdDev(laplacian, out _, out var stdDev);
        double score = stdDev.Val0 * stdDev.Val0;

        Mat? debugImage = null;
        if (outputDebugImage)
        {
            debugImage = new Mat();
            Cv2.ConvertScaleAbs(laplacian, debugImage);
        }

        var outputs = new Dictionary<string, object?> { ["Score"] = score, ["DebugImage"] = debugImage };
        RoiParameters.AddToOutputs(outputs, parameters);
        return outputs;
    }
}
