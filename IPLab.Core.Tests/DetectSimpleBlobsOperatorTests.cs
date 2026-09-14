using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class DetectSimpleBlobsOperatorTests
{
    private static readonly DetectSimpleBlobsOperator Op = new();
    private static readonly string CoinsImagePath =
        Path.Combine(AppContext.BaseDirectory, "TestImages", "watershed_coins_01.jpg");

    private static KeyPoint[] Execute(Mat image,
        string polarity = "Light on Dark", double minCircularity = 0.8,
        double minArea = 50.0, double maxArea = 50000.0, double minDistBetweenBlobs = 10.0,
        double minThreshold = 100.0, double maxThreshold = 200.0, double thresholdStep = 10.0,
        int minRepeatability = 2,
        double roiCX = 0, double roiCY = 0, double roiW = 0, double roiH = 0, double roiAngle = 0)
    {
        var outputs = Op.Execute(new Dictionary<string, object?>
        {
            ["Image"]               = image,
            ["Polarity"]            = polarity,
            ["MinCircularity"]      = minCircularity,
            ["MinArea"]             = minArea,
            ["MaxArea"]             = maxArea,
            ["MinDistBetweenBlobs"] = minDistBetweenBlobs,
            ["MinThreshold"]        = minThreshold,
            ["MaxThreshold"]        = maxThreshold,
            ["ThresholdStep"]       = thresholdStep,
            ["MinRepeatability"]    = minRepeatability,
            ["RoiCX"]               = roiCX,
            ["RoiCY"]               = roiCY,
            ["RoiW"]                = roiW,
            ["RoiH"]                = roiH,
            ["RoiAngle"]            = roiAngle,
        });
        return (KeyPoint[])outputs["Blobs"]!;
    }

    [Fact]
    public void Execute_IsolatedSyntheticBlobs_AreAllDetected()
    {
        using var image = new Mat(200, 300, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(50,  100), 20, Scalar.White, -1);
        Cv2.Circle(image, new Point(150, 100), 25, Scalar.White, -1);
        Cv2.Circle(image, new Point(250, 100), 30, Scalar.White, -1);

        var blobs = Execute(image, minCircularity: 0.8, minArea: 100, minDistBetweenBlobs: 10);

        Assert.Equal(3, blobs.Length);
        var ordered = blobs.OrderBy(b => b.Pt.X).ToArray();
        Assert.InRange(ordered[0].Size, 35, 45);  // diameter ≈ 2×radius 20
        Assert.InRange(ordered[1].Size, 45, 55);  // diameter ≈ 2×radius 25
        Assert.InRange(ordered[2].Size, 55, 65);  // diameter ≈ 2×radius 30
    }

    [Fact]
    public void Execute_AreaFiltering_KeepsOnlyBlobsWithinMinMaxArea()
    {
        // MinArea=300, MaxArea=1500 (px²) ≈ radius bounds of ~9.8–21.9 px.
        // One circle below MinArea, two within bounds, one above MaxArea.
        using var image = new Mat(150, 500, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(50,  75), 5,  Scalar.White, -1); // area ≈ 79   — too small
        Cv2.Circle(image, new Point(180, 75), 15, Scalar.White, -1); // area ≈ 707  — within bounds
        Cv2.Circle(image, new Point(310, 75), 20, Scalar.White, -1); // area ≈ 1257 — within bounds
        Cv2.Circle(image, new Point(440, 75), 30, Scalar.White, -1); // area ≈ 2827 — too large

        var blobs = Execute(image, minCircularity: 0.8, minArea: 300, maxArea: 1500, minDistBetweenBlobs: 10);

        Assert.Equal(2, blobs.Length);
        var ordered = blobs.OrderBy(b => b.Pt.X).ToArray();
        Assert.InRange(ordered[0].Pt.X, 170, 190); // the radius-15 circle
        Assert.InRange(ordered[1].Pt.X, 300, 320); // the radius-20 circle
        Assert.InRange(ordered[0].Size, 25, 35);   // diameter ≈ 2×15
        Assert.InRange(ordered[1].Size, 35, 45);   // diameter ≈ 2×20
    }

    [Fact]
    public void Execute_PolarityBoth_DetectsLightAndDarkBlobsTogether()
    {
        // A white blob on black (Light on Dark topology) and a black hole inside a white patch
        // (Dark on Light topology) side by side. Neither single-polarity setting can find both.
        using var image = new Mat(150, 300, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(75, 75), 25, Scalar.White, -1);

        Cv2.Rectangle(image, new Rect(150, 25, 100, 100), Scalar.White, -1);
        Cv2.Circle(image, new Point(225, 75), 20, Scalar.Black, -1);

        var lightOnly = Execute(image, polarity: "Light on Dark", minCircularity: 0.8, minArea: 100);
        var darkOnly  = Execute(image, polarity: "Dark on Light", minCircularity: 0.8, minArea: 100);
        var both      = Execute(image, polarity: "Both",          minCircularity: 0.8, minArea: 100);

        Assert.Single(lightOnly);
        Assert.Single(darkOnly);
        Assert.Equal(2, both.Length);
    }

    [Fact]
    public void Execute_NoBlobs_ReturnsEmptyArray()
    {
        using var image = new Mat(100, 100, MatType.CV_8UC1, Scalar.Black);
        var blobs = Execute(image);
        Assert.Empty(blobs);
    }

    [Fact]
    public void Execute_RoiEntirelyOutsideBounds_ReturnsEmptyArray()
    {
        using var image = new Mat(50, 50, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(25, 25), 15, Scalar.White, -1);

        var blobs = Execute(image, roiCX: 200, roiCY: 200, roiW: 20, roiH: 20);
        Assert.Empty(blobs);
    }

    [Fact]
    public void Execute_MinCircularityZero_DoesNotThrow()
    {
        // Regression test: the schema used to allow MinCircularity down to 0.0, but OpenCV's
        // native SimpleBlobDetector constructor requires it strictly > 0 and throws
        // OpenCvSharp.OpenCVException("0<minCircularity<=maxCircularity") otherwise.
        // Execute clamps defensively so old saved flows with a literal 0.0 keep working.
        using var image = new Mat(100, 100, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(50, 50), 20, Scalar.White, -1);

        var blobs = Execute(image, minCircularity: 0.0, minArea: 100);

        Assert.Single(blobs);
    }

    [Fact]
    public void Execute_TouchingCoinsPhoto_ViaDistanceTransform_FindsAllNineCoins()
    {
        // The technique that actually separates touching same-brightness objects:
        // detect peaks in the DistanceTransform output (each coin keeps its own local
        // maximum near its center, even where it touches a neighbour) instead of
        // detecting blobs in the original binarized image.
        using var color = Cv2.ImRead(CoinsImagePath, ImreadModes.Color);
        using var gray  = new Mat();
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

        var blobs = Execute(distanceDisplay, minCircularity: 0.01, minArea: 80, maxArea: 4000,
            minDistBetweenBlobs: 10, minThreshold: 20, maxThreshold: 250, thresholdStep: 5);

        Assert.Equal(9, blobs.Length);
    }
}
