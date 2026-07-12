using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class DistanceTransformOperatorTests
{
    private static readonly DistanceTransformOperator Op = new();

    private static IReadOnlyDictionary<string, object?> Execute(
        Mat image, string distanceType = "L2", string maskSize = "5")
        => Op.Execute(new Dictionary<string, object?>
        {
            ["Image"]        = image,
            ["DistanceType"] = distanceType,
            ["MaskSize"]     = maskSize,
        });

    [Fact]
    public void Execute_OutputTypesAndSizesMatchInput()
    {
        using var src = new Mat(40, 60, MatType.CV_8UC1, Scalar.Black);
        Cv2.Rectangle(src, new Rect(20, 10, 20, 20), Scalar.White, -1);

        var outputs = Execute(src);
        using var display  = (Mat)outputs["Image"]!;
        using var distance = (Mat)outputs["Distance"]!;

        Assert.Equal(MatType.CV_8UC1,  display.Type());
        Assert.Equal(MatType.CV_32FC1, distance.Type());
        Assert.Equal(src.Size(), display.Size());
        Assert.Equal(src.Size(), distance.Size());
        Assert.IsType<double>(outputs["MaxDistance"]);
    }

    [Fact]
    public void Execute_AllBackground_ReturnsZeroDistances()
    {
        using var src = new Mat(20, 20, MatType.CV_8UC1, Scalar.Black);

        var outputs = Execute(src);
        using var display  = (Mat)outputs["Image"]!;
        using var distance = (Mat)outputs["Distance"]!;

        Assert.Equal(0.0, (double)outputs["MaxDistance"]!);
        Cv2.MinMaxLoc(distance, out _, out double distMax);
        Cv2.MinMaxLoc(display,  out _, out double dispMax);
        Assert.Equal(0.0, distMax);
        Assert.Equal(0.0, dispMax);
    }

    [Fact]
    public void Execute_CenteredSquare_PeaksAtCenterWithHalfWidthDistance()
    {
        // 20×20 white square at (10,10)–(29,29) inside a 40×40 black image.
        // The deepest pixel sits ~10 px from the nearest edge.
        using var src = new Mat(40, 40, MatType.CV_8UC1, Scalar.Black);
        Cv2.Rectangle(src, new Rect(10, 10, 20, 20), Scalar.White, -1);

        var outputs = Execute(src);
        using var display  = (Mat)outputs["Image"]!;
        using var distance = (Mat)outputs["Distance"]!;
        var maxDistance    = (double)outputs["MaxDistance"]!;

        Assert.InRange(maxDistance, 9.0, 11.0);

        // Border pixel of the blob is 1 px from background; center is the global peak.
        Assert.InRange(distance.At<float>(10, 10), 0.5f, 1.5f);
        Cv2.MinMaxLoc(distance, out _, out _, out _, out OpenCvSharp.Point peak);
        Assert.InRange(peak.X, 18, 21);
        Assert.InRange(peak.Y, 18, 21);

        // Display image is scaled so the peak hits exactly 255.
        Cv2.MinMaxLoc(display, out _, out double dispMax);
        Assert.Equal(255.0, dispMax);
        Assert.Equal(0, display.At<byte>(0, 0));
    }

    [Theory]
    [InlineData("L2", "3")]
    [InlineData("L2", "Precise")]
    [InlineData("L1", "3")]
    [InlineData("L1", "5")]
    [InlineData("C",  "3")]
    public void Execute_AllDistanceTypeAndMaskCombinations_Run(string distanceType, string maskSize)
    {
        using var src = new Mat(30, 30, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(src, new OpenCvSharp.Point(15, 15), 8, Scalar.White, -1);

        var outputs = Execute(src, distanceType, maskSize);
        using var display  = (Mat)outputs["Image"]!;
        using var distance = (Mat)outputs["Distance"]!;

        Assert.InRange((double)outputs["MaxDistance"]!, 6.0, 10.0);
    }

    [Fact]
    public void Execute_ColorInput_Throws()
    {
        using var src = new Mat(20, 20, MatType.CV_8UC3, Scalar.Black);
        Assert.Throws<InvalidOperationException>(() => Execute(src));
    }

    [Fact]
    public void Execute_TouchingBlobs_SeparableByThresholdingDisplayImage()
    {
        // Two overlapping circles form one connected blob, but each keeps its own
        // distance peak — thresholding the display image at 70% splits them again.
        using var src = new Mat(40, 60, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(src, new OpenCvSharp.Point(20, 20), 8, Scalar.White, -1);
        Cv2.Circle(src, new OpenCvSharp.Point(35, 20), 8, Scalar.White, -1);

        using var mergedLabels = new Mat();
        Assert.Equal(2, Cv2.ConnectedComponents(src, mergedLabels)); // background + one merged blob

        var outputs = Execute(src);
        using var display = (Mat)outputs["Image"]!;

        using var seeds = new Mat();
        Cv2.Threshold(display, seeds, 0.7 * 255, 255, ThresholdTypes.Binary);
        using var seedLabels = new Mat();
        Assert.Equal(3, Cv2.ConnectedComponents(seeds, seedLabels)); // background + two separate seeds
    }
}
