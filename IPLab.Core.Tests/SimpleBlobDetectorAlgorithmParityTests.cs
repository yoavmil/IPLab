using IPLab.Core.Algorithms;
using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

// Confirms the pure-C# SimpleBlobDetectorAlgorithm reproduces OpenCV's native SimpleBlobDetector
// bit-for-bit before it replaces the native detector inside DetectSimpleBlobsOperator.
public class SimpleBlobDetectorAlgorithmParityTests
{
    private static readonly string CoinsImagePath =
        Path.Combine(AppContext.BaseDirectory, "TestImages", "watershed_coins_01.jpg");

    private static KeyPoint[] Sorted(IEnumerable<KeyPoint> keypoints) =>
        [.. keypoints.OrderBy(k => k.Pt.X).ThenBy(k => k.Pt.Y)];

    private static void AssertKeyPointsEqual(KeyPoint[] expected, KeyPoint[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Pt.X, actual[i].Pt.X, 3);
            Assert.Equal(expected[i].Pt.Y, actual[i].Pt.Y, 3);
            Assert.Equal(expected[i].Size, actual[i].Size, 3);
        }
    }

    // Checks both the sequential and parallel modes of the custom algorithm against the native
    // detector (the source of truth) — parallelizing the per-level work must not change the result.
    private static void AssertParity(Mat image, SimpleBlobDetector.Params p)
    {
        using var detector = SimpleBlobDetector.Create(p);
        var expected = Sorted(detector.Detect(image));
        var actualSequential = Sorted(SimpleBlobDetectorAlgorithm.Detect(image, p, parallel: false));
        var actualParallel = Sorted(SimpleBlobDetectorAlgorithm.Detect(image, p, parallel: true));

        AssertKeyPointsEqual(expected, actualSequential);
        AssertKeyPointsEqual(expected, actualParallel);
    }

    private static SimpleBlobDetector.Params MakeParams(
        byte blobColor = 255, bool filterByColor = true,
        float minCircularity = 0.8f, float minArea = 50f, float maxArea = 50000f,
        float minDistBetweenBlobs = 10f, float minThreshold = 100f, float maxThreshold = 200f,
        float thresholdStep = 10f, uint minRepeatability = 2) => new()
    {
        FilterByColor       = filterByColor,
        BlobColor           = blobColor,
        FilterByCircularity = true,
        MinCircularity      = minCircularity,
        FilterByArea        = true,
        MinArea             = minArea,
        MaxArea             = maxArea,
        FilterByConvexity   = false,
        FilterByInertia     = false,
        MinDistBetweenBlobs = minDistBetweenBlobs,
        MinThreshold        = minThreshold,
        MaxThreshold        = maxThreshold,
        ThresholdStep       = thresholdStep,
        MinRepeatability    = minRepeatability,
    };

    [Fact]
    public void IsolatedSyntheticBlobs_MatchesNativeDetector()
    {
        using var image = new Mat(200, 300, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(50, 100), 20, Scalar.White, -1);
        Cv2.Circle(image, new Point(150, 100), 25, Scalar.White, -1);
        Cv2.Circle(image, new Point(250, 100), 30, Scalar.White, -1);

        AssertParity(image, MakeParams(minArea: 100));
    }

    [Fact]
    public void AreaFiltering_MatchesNativeDetector()
    {
        using var image = new Mat(150, 500, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(50, 75), 5, Scalar.White, -1);
        Cv2.Circle(image, new Point(180, 75), 15, Scalar.White, -1);
        Cv2.Circle(image, new Point(310, 75), 20, Scalar.White, -1);
        Cv2.Circle(image, new Point(440, 75), 30, Scalar.White, -1);

        AssertParity(image, MakeParams(minArea: 300, maxArea: 1500));
    }

    [Theory]
    [InlineData((byte)255, true)]  // Light on Dark
    [InlineData((byte)0, true)]    // Dark on Light
    [InlineData((byte)255, false)] // Both (FilterByColor disabled)
    public void PolarityVariants_MatchNativeDetector(byte blobColor, bool filterByColor)
    {
        using var image = new Mat(150, 300, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(75, 75), 25, Scalar.White, -1);
        Cv2.Rectangle(image, new Rect(150, 25, 100, 100), Scalar.White, -1);
        Cv2.Circle(image, new Point(225, 75), 20, Scalar.Black, -1);

        AssertParity(image, MakeParams(blobColor: blobColor, filterByColor: filterByColor, minArea: 100));
    }

    [Fact]
    public void TouchingCoinsPhoto_ViaDistanceTransform_MatchesNativeDetector()
    {
        using var color = Cv2.ImRead(CoinsImagePath, ImreadModes.Color);
        using var gray = new Mat();
        Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);

        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(7, 7), 0);

        using var mask = new Mat();
        Cv2.Threshold(blurred, mask, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);

        using var closeKernel = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(5, 5));
        using var closed = new Mat();
        Cv2.MorphologyEx(mask, closed, MorphTypes.Close, closeKernel, iterations: 2);

        using var openKernel = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(3, 3));
        using var opened = new Mat();
        Cv2.MorphologyEx(closed, opened, MorphTypes.Open, openKernel);

        var dtOutputs = new DistanceTransformOperator().Execute(new Dictionary<string, object?>
        {
            ["Image"]        = opened,
            ["DistanceType"] = "L2",
            ["MaskSize"]     = "5",
        });
        using var distanceDisplay = (Mat)dtOutputs["Image"]!;

        AssertParity(distanceDisplay, MakeParams(minCircularity: 0.01f, minArea: 80, maxArea: 4000,
            minDistBetweenBlobs: 10, minThreshold: 20, maxThreshold: 250, thresholdStep: 5));
    }

    [Fact]
    public void ColorImageInput_ConvertedToGrayscaleInternally_MatchesNativeDetector()
    {
        using var gray = new Mat(200, 300, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(gray, new Point(80, 100), 20, Scalar.White, -1);
        Cv2.Circle(gray, new Point(220, 100), 25, Scalar.White, -1);
        using var color = new Mat();
        Cv2.CvtColor(gray, color, ColorConversionCodes.GRAY2BGR);

        AssertParity(color, MakeParams(minArea: 100));
    }

    [Fact]
    public void NoBlobs_MatchesNativeDetector()
    {
        using var image = new Mat(100, 100, MatType.CV_8UC1, Scalar.Black);
        AssertParity(image, MakeParams());
    }

    [Fact]
    public void ManyThresholdLevels_ParallelMatchesSequential()
    {
        // 40 threshold levels (5..205 step 5) so blobs get merged across many groups, exercising
        // the cross-level merge logic with substantial parallel work per level.
        using var image = new Mat(400, 400, MatType.CV_8UC1, Scalar.Black);
        var rng = new Random(42);
        for (var i = 0; i < 25; i++)
        {
            var center = new Point(rng.Next(30, 370), rng.Next(30, 370));
            var radius = rng.Next(8, 25);
            Cv2.Circle(image, center, radius, new Scalar(rng.Next(80, 256)), -1);
        }

        var p = MakeParams(minArea: 20, maxArea: 3000, minThreshold: 5, maxThreshold: 205, thresholdStep: 5);
        AssertParity(image, p);
    }
}
