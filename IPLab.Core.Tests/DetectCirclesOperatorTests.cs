using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class DetectCirclesOperatorTests
{
    private static readonly DetectCirclesOperator Op = new();
    private static readonly string CoinsImagePath =
        Path.Combine(AppContext.BaseDirectory, "TestImages", "watershed_coins_01.jpg");
    private static readonly string MarkThroughHoleImagePath =
        Path.Combine(AppContext.BaseDirectory, "TestImages", "mark_through_hole.jpg");
    private static readonly string MarkBlindHoleImagePath =
        Path.Combine(AppContext.BaseDirectory, "TestImages", "mark_blind_hole.jpg");

    private static CircleSegment[] Execute(Mat image,
        double minDist = 20.0, double param1 = 100.0, double param2 = 30.0,
        int minRadius = 0, int maxRadius = 0,
        double roiCX = 0, double roiCY = 0, double roiW = 0, double roiH = 0, double roiAngle = 0)
    {
        var outputs = Op.Execute(new Dictionary<string, object?>
        {
            ["Image"]     = image,
            ["MinDist"]   = minDist,
            ["Param1"]    = param1,
            ["Param2"]    = param2,
            ["MinRadius"] = minRadius,
            ["MaxRadius"] = maxRadius,
            ["RoiCX"]     = roiCX,
            ["RoiCY"]     = roiCY,
            ["RoiW"]      = roiW,
            ["RoiH"]      = roiH,
            ["RoiAngle"]  = roiAngle,
        });
        return (CircleSegment[])outputs["Circles"]!;
    }

    // A clean, noise-free synthetic disc clears the Hough accumulator threshold at a much
    // lower Param2 than a real photo does — there's no competing texture/noise gradient
    // support, so the accumulator peak for the one true circle is comparatively weak.
    // Param2=15 is used throughout these synthetic-image tests for that reason; the coins
    // photo test below uses Param2=30, the value tuned against real image noise.
    private const double SyntheticParam2 = 15.0;

    [Fact]
    public void Execute_MissingParameters_FallBackToSchemaDefaults()
    {
        // A hand-written flow (or a freshly dropped node) that omits every optional
        // parameter must still run using the schema's DefaultValue for each — not throw,
        // and not silently coerce to 0 for values where that would change behavior
        // (MinDist=0 is invalid; Param1/Param2=0 make HoughCircles reject everything).
        // Verified by requiring identical output to explicitly passing those defaults.
        using var color = Cv2.ImRead(CoinsImagePath, ImreadModes.Color);
        using var gray  = new Mat();
        Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);

        var withExplicitDefaults = Execute(gray, minDist: 20, param1: 100, param2: 30, minRadius: 0, maxRadius: 0);
        var withOmittedParams = (CircleSegment[])Op.Execute(new Dictionary<string, object?> { ["Image"] = gray })["Circles"]!;

        Assert.NotEmpty(withExplicitDefaults);
        Assert.Equal(withExplicitDefaults, withOmittedParams);
    }

    [Fact]
    public void Execute_SingleSyntheticCircle_IsDetected()
    {
        using var image = new Mat(200, 200, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(100, 100), 40, Scalar.White, -1);

        var circles = Execute(image, minDist: 20, param1: 100, param2: SyntheticParam2, minRadius: 15, maxRadius: 55);

        Assert.Single(circles);
        Assert.InRange(circles[0].Radius, 30, 50);
    }

    [Fact]
    public void Execute_NoCircles_ReturnsEmptyArray()
    {
        using var image = new Mat(100, 100, MatType.CV_8UC1, Scalar.Black);
        var circles = Execute(image, param2: SyntheticParam2);
        Assert.Empty(circles);
    }

    [Fact]
    public void Execute_RoiEntirelyOutsideBounds_ReturnsEmptyArray()
    {
        using var image = new Mat(50, 50, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(25, 25), 15, Scalar.White, -1);

        var circles = Execute(image, param2: SyntheticParam2, roiCX: 200, roiCY: 200, roiW: 20, roiH: 20);
        Assert.Empty(circles);
    }

    [Fact]
    public void Execute_RoiRestrictsDetectionToRegion()
    {
        // Two circles far apart; an ROI around only the first must hide the second.
        using var image = new Mat(200, 400, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(60, 100), 30, Scalar.White, -1);
        Cv2.Circle(image, new Point(300, 100), 30, Scalar.White, -1);

        var circles = Execute(image, minDist: 20, param1: 100, param2: SyntheticParam2, minRadius: 15, maxRadius: 45,
            roiCX: 60, roiCY: 100, roiW: 120, roiH: 120);

        Assert.Single(circles);
        Assert.InRange(circles[0].Center.X, 45, 75);
    }

    // ── Real photo: nine coins, touching but not overlapping ───────────────────

    [Fact]
    public void Execute_TouchingCoinsPhoto_FindsAllNineCoins()
    {
        using var color = Cv2.ImRead(CoinsImagePath, ImreadModes.Color);
        using var gray  = new Mat();
        Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);
        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(9, 9), 2);

        // Unlike SimpleBlobDetector, HoughCircles doesn't need object boundaries to be
        // separated by background — it matches the circular edge shape directly, so
        // touching same-brightness coins are still found as distinct circles.
        var circles = Execute(blurred, minDist: 30, param1: 100, param2: 30, minRadius: 15, maxRadius: 55);

        Assert.Equal(9, circles.Length);
        foreach (var c in circles)
            Assert.InRange(c.Radius, 15, 55);
    }

    // ── Real photos: ~136px mark near image center, surrounded by scratches, fiber
    //    debris, and (for the blind-hole image) a heavily textured surface region ──

    // Restricting Min/MaxRadius to bracket the known mark size is what excludes all of
    // that noise — with the default unrestricted radius range, HoughCircles also matches
    // many spurious small-radius circles in the scratches/texture.

    [Fact]
    public void Execute_MarkThroughHolePhoto_FindsSingleCircleWithoutNoise()
    {
        using var color = Cv2.ImRead(MarkThroughHoleImagePath, ImreadModes.Color);
        using var gray  = new Mat();
        Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);
        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(9, 9), 0);

        var circles = Execute(blurred, minDist: 500, param1: 100, param2: 50, minRadius: 110, maxRadius: 160);

        Assert.Single(circles);
        Assert.InRange(circles[0].Center.X, 2520, 2600);
        Assert.InRange(circles[0].Center.Y, 2520, 2600);
        Assert.InRange(circles[0].Radius, 125, 145);
    }

    [Fact]
    public void Execute_MarkBlindHolePhoto_FindsSingleCircleWithoutNoise()
    {
        using var color = Cv2.ImRead(MarkBlindHoleImagePath, ImreadModes.Color);
        using var gray  = new Mat();
        Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);
        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(9, 9), 0);

        var circles = Execute(blurred, minDist: 500, param1: 100, param2: 50, minRadius: 110, maxRadius: 160);

        Assert.Single(circles);
        Assert.InRange(circles[0].Center.X, 2520, 2620);
        Assert.InRange(circles[0].Center.Y, 2520, 2620);
        Assert.InRange(circles[0].Radius, 110, 130);
    }
}
