using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>
/// Marker-based watershed segmentation that grows seed labels to full object boundaries, splitting touching objects.
/// Takes a color image, a seed label map (e.g. the Labels output of ConnectedComponents), and a binary foreground mask;
/// prepares the markers in the classic OpenCV-tutorial way (background = 1, seeds = 2..N+1, uncertain band = 0) before flooding,
/// then extracts one contour per separated object from the result.
/// </summary>
/// <seealso href="https://docs.opencv.org/4.x/d3/d47/group__imgproc__segmentation.html#ga3267243e4d3f95165d55a618c65ac6e1">OpenCV: watershed</seealso>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#watershed">Operator reference</seealso>
public class WatershedOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName => "Watershed";
    /// <inheritdoc/>
    public string Category => "Detection";
    /// <inheritdoc/>
    public string Icon     => "watershed";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",              Label = "Image",               ConnectableType = typeof(Mat) },
        new() { Name = "Markers",            Label = "Markers",             ConnectableType = typeof(Mat) },
        new() { Name = "Mask",               Label = "Mask",                ConnectableType = typeof(Mat) },
        new() { Name = "BackgroundDilation", Label = "Background Dilation", Type = ParameterType.Int,
                DefaultValue = 3, Min = 0, Max = 50 },
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Contours", DataType = typeof(Point[][]) },
        new() { Name = "Labels",   DataType = typeof(Mat) },
        new() { Name = "Count",    DataType = typeof(int) },
    ];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image       = (Mat)parameters["Image"]!;
        var markers     = (Mat)parameters["Markers"]!;
        var mask        = (Mat)parameters["Mask"]!;
        var dilateIters = Convert.ToInt32(parameters.GetValueOrDefault("BackgroundDilation") ?? 3);

        if (markers.Type() != MatType.CV_32SC1)
            throw new InvalidOperationException(
                "Watershed Markers must be a CV_32S label map — wire the Labels output of ConnectedComponents.");
        if (mask.Channels() != 1)
            throw new InvalidOperationException(
                "Watershed Mask must be a single-channel binary image (the foreground mask the seeds were derived from).");

        // cv::watershed requires an 8-bit 3-channel image; promote grayscale inputs for convenience.
        using var bgrOwned = new Mat();
        Mat bgr = image;
        if (image.Channels() == 1)
        {
            Cv2.CvtColor(image, bgrOwned, ColorConversionCodes.GRAY2BGR);
            bgr = bgrOwned;
        }

        // Seed count is the highest label in the input map (0 = background).
        Cv2.MinMaxLoc(markers, out _, out double maxLabel);
        int count = (int)maxLabel;

        // Classic marker preparation:
        //   labels + 1  → background becomes sure label 1, seeds become 2..N+1
        //   dilate(mask) minus the seeds → uncertain band set to 0 for watershed to resolve
        var labels = new Mat();
        Cv2.Add(markers, Scalar.All(1), labels);

        using var maskBin = new Mat();
        Cv2.Compare(mask, 0, maskBin, CmpTypes.GT);
        using var sureBg = new Mat();
        if (dilateIters > 0)
        {
            using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 3));
            Cv2.Dilate(maskBin, sureBg, kernel, iterations: dilateIters);
        }
        else
        {
            maskBin.CopyTo(sureBg);
        }

        using var seedMask = new Mat();
        Cv2.Compare(markers, 0, seedMask, CmpTypes.GT);
        using var notSeed = new Mat();
        Cv2.BitwiseNot(seedMask, notSeed);
        using var unknown = new Mat();
        Cv2.BitwiseAnd(sureBg, notSeed, unknown);
        labels.SetTo(Scalar.All(0), unknown);

        Cv2.Watershed(bgr, labels);

        // Extract contours per label rather than binarizing "labels>1" into one mask: the -1
        // boundary between two objects is only one pixel wide, and where it runs diagonally it
        // doesn't block 8-connectivity — FindContours' 8-connected tracing would otherwise bridge
        // across the diagonal gap and merge two genuinely distinct label regions into one contour.
        var contours = new List<Point[]>();
        for (int label = 2; label <= count + 1; label++)
        {
            using var labelMask = new Mat();
            Cv2.Compare(labels, Scalar.All(label), labelMask, CmpTypes.EQ);
            Cv2.FindContours(labelMask, out Point[][] labelContours, out _,
                RetrievalModes.External, ContourApproximationModes.ApproxSimple);
            contours.AddRange(labelContours);
        }

        return new Dictionary<string, object?>
        {
            ["Contours"] = contours.ToArray(),
            ["Labels"]   = labels,
            ["Count"]    = count,
        };
    }
}
