using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>
/// Computes, for every non-zero pixel of a binary single-channel image, the distance to the nearest zero pixel.
/// Outputs the raw float distance map plus a display image scaled so the largest distance maps to 255.
/// </summary>
/// <seealso href="https://docs.opencv.org/4.x/d7/d1b/group__imgproc__misc.html#ga8a0b7fdfcb7a13dde018988ba3a43042">OpenCV: distanceTransform</seealso>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#distancetransform">Operator reference</seealso>
public class DistanceTransformOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName => "DistanceTransform";
    /// <inheritdoc/>
    public string Category => "Filters";
    /// <inheritdoc/>
    public string Icon     => "distance";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",        Label = "Image",         ConnectableType = typeof(Mat) },
        new() { Name = "DistanceType", Label = "Distance Type", Type = ParameterType.Enum,
                DefaultValue = "L2", Options = ["L2", "L1", "C"] },
        new() { Name = "MaskSize",     Label = "Mask Size",     Type = ParameterType.Enum,
                DefaultValue = "5", Options = ["3", "5", "Precise"] },
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Image",       DataType = typeof(Mat), IsDisplayImage = true },
        new() { Name = "Distance",    DataType = typeof(Mat) },
        new() { Name = "MaxDistance", DataType = typeof(double) },
    ];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image        = (Mat)parameters["Image"]!;
        var distanceType = parameters.GetValueOrDefault("DistanceType") as string ?? "L2";
        var maskSize     = parameters.GetValueOrDefault("MaskSize")     as string ?? "5";

        if (image.Channels() != 1)
            throw new InvalidOperationException(
                "DistanceTransform requires a single-channel binary image; insert ConvertToGrayscale or Threshold before it.");

        var cvDistance = distanceType switch
        {
            "L1" => DistanceTypes.L1,
            "C"  => DistanceTypes.C,
            _    => DistanceTypes.L2,
        };

        // OpenCV forces the mask to 3 for L1/C, where a 3×3 mask is already exact.
        var cvMask = maskSize switch
        {
            "3"       => DistanceTransformMasks.Mask3,
            "Precise" => DistanceTransformMasks.Precise,
            _         => DistanceTransformMasks.Mask5,
        };

        var distance = new Mat();
        Cv2.DistanceTransform(image, distance, cvDistance, cvMask);

        Cv2.MinMaxLoc(distance, out _, out double maxDistance);

        // Display image: 255 corresponds to MaxDistance pixels.
        var display = new Mat();
        distance.ConvertTo(display, MatType.CV_8U, maxDistance > 0 ? 255.0 / maxDistance : 1.0);

        return new Dictionary<string, object?>
        {
            ["Image"]       = display,
            ["Distance"]    = distance,
            ["MaxDistance"] = maxDistance,
        };
    }
}
