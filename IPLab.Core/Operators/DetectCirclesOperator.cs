using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>Detects circles using Hough Circle Transform and outputs them back-projected to original-image coordinates, with optional ROI support.</summary>
/// <seealso href="https://docs.opencv.org/4.x/dd/d1a/group__imgproc__feature.html#ga47849c3be0d0406ad3ca45db65a25d2d">OpenCV: HoughCircles</seealso>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#detectcircles">Operator reference</seealso>
public class DetectCirclesOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName  => "DetectCircles";
    /// <inheritdoc/>
    public string Category  => "Detection";
    /// <inheritdoc/>
    public string Icon      => "circle";
    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",     Label = "Image",              ConnectableType = typeof(Mat) },
        new() { Name = "MinDist",   Label = "Min Distance",       Type = ParameterType.Double, DefaultValue = 20.0,  Min = 1.0, Max = 9999.0 },
        new() { Name = "Param1",    Label = "Canny Threshold",    Type = ParameterType.Double, DefaultValue = 100.0, Min = 1.0, Max = 1000.0 },
        new() { Name = "Param2",    Label = "Accumulator Thresh", Type = ParameterType.Double, DefaultValue = 30.0,  Min = 1.0, Max = 1000.0 },
        new() { Name = "MinRadius", Label = "Min Radius",         Type = ParameterType.Int,    DefaultValue = 0,     Min = 0.0, Max = 9999.0 },
        new() { Name = "MaxRadius", Label = "Max Radius",         Type = ParameterType.Int,    DefaultValue = 0,     Min = 0.0, Max = 9999.0 },
        new() { Name = "OutputDebugImage", Label = "Output Debug Image", Type = ParameterType.Bool, DefaultValue = false },
        ..RoiParameters.Schema,
    ];
    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Circles",    DataType = typeof(CircleSegment[]) },
        new() { Name = "DebugImage", DataType = typeof(Mat), IsDisplayImage = true },
        ..RoiParameters.OutputPorts,
    ];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image     = (Mat)parameters["Image"]!;
        var minDist   = Convert.ToDouble(parameters.GetValueOrDefault("MinDist")   ?? 20.0);
        var param1    = Convert.ToDouble(parameters.GetValueOrDefault("Param1")    ?? 100.0);
        var param2    = Convert.ToDouble(parameters.GetValueOrDefault("Param2")    ?? 30.0);
        var minRadius = Convert.ToInt32(parameters.GetValueOrDefault("MinRadius")  ?? 0);
        var maxRadius = Convert.ToInt32(parameters.GetValueOrDefault("MaxRadius")  ?? 0);
        var outputDebugImage = parameters.GetValueOrDefault("OutputDebugImage") is true;

        var roi = RoiParameters.Extract(parameters);
        using var warped = roi is { Angle: not 0.0 } ? RoiParameters.WarpForRoi(image, roi) : null;
        var effectiveImg = warped ?? image;

        var roiRect = roi is not null ? (Rect?)RoiParameters.Clamp(roi, effectiveImg.Width, effectiveImg.Height) : null;
        if (roiRect is { Width: <= 0 } or { Height: <= 0 })
        {
            var empty = new Dictionary<string, object?> { ["Circles"] = Array.Empty<CircleSegment>(), ["DebugImage"] = null };
            RoiParameters.AddToOutputs(empty, parameters);
            return empty;
        }

        var rect      = roiRect ?? default;
        var transform = roiRect.HasValue ? RoiParameters.BuildTransform(roi!, rect) : null;
        using var crop = roiRect.HasValue ? new Mat(effectiveImg, rect) : null;
        var       src  = crop ?? effectiveImg;

        var circles = Cv2.HoughCircles(src, HoughModes.Gradient, dp: 1, minDist,
                                        param1: param1, param2: param2,
                                        minRadius: minRadius, maxRadius: maxRadius);

        if (transform is { } t)
            circles = [.. circles.Select(c => RoiParameters.BackProject(c, t))];

        // Same edge map HoughCircles operates on internally (threshold1=param1/2, threshold2=param1),
        // computed on the same ROI-cropped/warped src — lets you see exactly why a circle was or
        // wasn't found at the current Param1/Param2.
        Mat? debugImage = null;
        if (outputDebugImage)
        {
            debugImage = new Mat();
            Cv2.Canny(src, debugImage, param1 / 2, param1);
        }

        var outputs = new Dictionary<string, object?> { ["Circles"] = circles, ["DebugImage"] = debugImage };
        RoiParameters.AddToOutputs(outputs, parameters);
        return outputs;
    }
}
