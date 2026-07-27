using IPLab.Core.Operators;
using OpenCvSharp;
using Xunit.Abstractions;

namespace IPLab.Core.Tests;

public class CircleFitOperatorTests
{
    private readonly ITestOutputHelper _output;
    public CircleFitOperatorTests(ITestOutputHelper output) => _output = output;

    private static Dictionary<string, object?> Run(Mat image,
        double centerX, double centerY, double radiusMin, double radiusMax,
        int stripeCount = 16, int stripeWidth = 8, double threshVal = 10.0,
        string polarity = "DarkToBright", string edgeSelect = "Strongest",
        double consensus = 0.8, double minCircularity = 0.5) =>
        (Dictionary<string, object?>)new CircleFitOperator().Execute(
            new Dictionary<string, object?>
            {
                ["Image"]          = image,
                ["CenterX"]        = centerX,
                ["CenterY"]        = centerY,
                ["RadiusMin"]      = radiusMin,
                ["RadiusMax"]      = radiusMax,
                ["StripeCount"]    = stripeCount,
                ["StripeWidth"]    = stripeWidth,
                ["FilterSize"]     = 4,
                ["Threshold"]      = "Manual",
                ["ThresholdValue"] = threshVal,
                ["Polarity"]       = polarity,
                ["EdgeSelect"]     = edgeSelect,
                ["Consensus"]      = consensus,
                ["MinCircularity"] = minCircularity,
            })!;

    // White background with a filled black disc: scanning outward from inside the disc to
    // outside crosses a Dark(inside) -> Bright(outside) transition at the disc radius.
    private static Mat MakeFilledDiscImage(int cx, int cy, int radius, int size = 400)
    {
        var mat = new Mat(size, size, MatType.CV_8UC1, new Scalar(230));
        Cv2.Circle(mat, new Point(cx, cy), radius, Scalar.Black, thickness: -1, LineTypes.AntiAlias);
        return mat;
    }

    // White background with a filled black square: scanning outward from inside the square to
    // outside crosses a Dark(inside) -> Bright(outside) transition, but at a radius that varies
    // with angle (apothem at edge midpoints, apothem*sqrt(2) at corners) unlike a true disc.
    private static Mat MakeFilledSquareImage(int cx, int cy, int halfSide, int size = 400)
    {
        var mat = new Mat(size, size, MatType.CV_8UC1, new Scalar(230));
        Cv2.Rectangle(mat, new Rect(cx - halfSide, cy - halfSide, 2 * halfSide, 2 * halfSide),
                      Scalar.Black, thickness: -1);
        return mat;
    }

    // ── Found / not-found ────────────────────────────────────────────────────────

    [Fact]
    public void Found_WhenClearCircle()
    {
        using var image = MakeFilledDiscImage(cx: 200, cy: 200, radius: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 100);

        Assert.True((bool)result["Found"]!);
        Assert.Single((CircleSegment[])result["Circles"]!);

        var center = (Point2f)result["Center"]!;
        var radius = (double)result["Radius"]!;
        _output.WriteLine($"Center=({center.X:F3},{center.Y:F3}) Radius={radius:F3}");

        Assert.InRange(center.X, 199.0, 201.0);
        Assert.InRange(center.Y, 199.0, 201.0);
        Assert.InRange(radius, 79.0, 81.0);
    }

    [Fact]
    public void NotFound_WhenUniformImage()
    {
        using var image = new Mat(400, 400, MatType.CV_8UC1, new Scalar(128));
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 100);

        Assert.False((bool)result["Found"]!);
        Assert.Empty((CircleSegment[])result["Circles"]!);
        Assert.Empty((Point2f[])result["Points"]!);
        Assert.Equal(0.0, (double)result["Radius"]!);
    }

    [Fact]
    public void NotFound_WhenRadiusMaxNotGreaterThanRadiusMin()
    {
        using var image = MakeFilledDiscImage(cx: 200, cy: 200, radius: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 80, radiusMax: 80);

        Assert.False((bool)result["Found"]!);
        Assert.Empty((CircleSegment[])result["Circles"]!);
    }

    // ── Center / radius accuracy ─────────────────────────────────────────────────

    [Theory]
    [InlineData(200, 200, 80)]
    [InlineData(150, 250, 50)]
    [InlineData(300, 150, 100)]
    public void FitsCenterAndRadius_NearGroundTruth(int trueCx, int trueCy, int trueR)
    {
        using var image = MakeFilledDiscImage(cx: trueCx, cy: trueCy, radius: trueR, size: 500);
        // Estimated center deliberately offset from ground truth.
        var result = Run(image, centerX: trueCx + 5, centerY: trueCy - 5,
                         radiusMin: trueR - 20, radiusMax: trueR + 20);

        Assert.True((bool)result["Found"]!);
        var center = (Point2f)result["Center"]!;
        var radius = (double)result["Radius"]!;

        _output.WriteLine($"True=({trueCx},{trueCy},r={trueR})  Fitted=({center.X:F3},{center.Y:F3},r={radius:F3})  " +
                           $"Error=(dx={center.X - trueCx:F3}, dy={center.Y - trueCy:F3}, dr={radius - trueR:F3})");

        Assert.InRange(center.X, trueCx - 2.0, trueCx + 2.0);
        Assert.InRange(center.Y, trueCy - 2.0, trueCy + 2.0);
        Assert.InRange(radius, trueR - 2.0, trueR + 2.0);

        var circle = ((CircleSegment[])result["Circles"]!)[0];
        Assert.Equal(center.X, circle.Center.X, precision: 3);
        Assert.Equal(center.Y, circle.Center.Y, precision: 3);
        Assert.Equal((float)radius, circle.Radius, precision: 3);
    }

    // ── Circularity ──────────────────────────────────────────────────────────────

    // A square scores ~0.915 (measured): points sampled at even angles land at varying
    // radii (apothem at edge midpoints, apothem*sqrt(2) at corners), giving a real but
    // moderate RMS radial error relative to the compromise fitted radius.
    [Fact]
    public void NotFound_ForSquare_WhenMinCircularityTooHigh()
    {
        using var image = MakeFilledSquareImage(cx: 200, cy: 200, halfSide: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 130,
                         minCircularity: 0.95);

        Assert.False((bool)result["Found"]!);
    }

    [Fact]
    public void Found_ForSquare_WhenMinCircularityLenient()
    {
        using var image = MakeFilledSquareImage(cx: 200, cy: 200, halfSide: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 130,
                         minCircularity: 0.85);

        Assert.True((bool)result["Found"]!);
    }

    [Fact]
    public void Circularity_HighForCleanCircle()
    {
        using var image = MakeFilledDiscImage(cx: 200, cy: 200, radius: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 100);

        Assert.True((bool)result["Found"]!);
        Assert.InRange((double)result["Circularity"]!, 0.8, 1.0);
    }

    [Fact]
    public void NotFound_WhenMinCircularityUnreachable()
    {
        using var image = MakeFilledDiscImage(cx: 200, cy: 200, radius: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 100,
                         minCircularity: 1.01);

        Assert.False((bool)result["Found"]!);
    }

    // ── Consensus trimming robustness ────────────────────────────────────────────

    [Fact]
    public void FitsAccurately_DespiteBumpOutlier()
    {
        const int cx = 200, cy = 200, r = 80;
        using var image = MakeFilledDiscImage(cx, cy, r);
        // Add a bump protruding well outside the true circle at one angular position (0 rad),
        // large enough to pull a single spoke's edge far from the true radius.
        Cv2.Circle(image, new Point(cx + r, cy), 15, Scalar.Black, thickness: -1, LineTypes.AntiAlias);

        var result = Run(image, centerX: cx, centerY: cy, radiusMin: 60, radiusMax: 110,
                         stripeCount: 16, consensus: 0.8);

        Assert.True((bool)result["Found"]!);
        var radius = (double)result["Radius"]!;
        // With ~1/16 spokes corrupted and Consensus=0.8 (trims ~20%), the fit should stay
        // close to the true radius rather than being pulled toward the bump.
        Assert.InRange(radius, r - 4.0, r + 4.0);
    }

    // ── Points output ────────────────────────────────────────────────────────────

    [Fact]
    public void Points_CountMatchesConsensusFraction()
    {
        using var image = MakeFilledDiscImage(cx: 200, cy: 200, radius: 80);
        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 100,
                         stripeCount: 20, consensus: 0.8);

        var points = (Point2f[])result["Points"]!;
        Assert.True((bool)result["Found"]!);
        Assert.InRange(points.Length, 15, 20); // ~80% of 20 stripes, allowing for missed edges
    }

    // ── Polarity ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Polarity_BrightToDark_FindsInvertedDisc()
    {
        // Black background, white filled disc: Bright(inside) -> Dark(outside).
        var image = new Mat(400, 400, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(image, new Point(200, 200), 80, new Scalar(230), thickness: -1, LineTypes.AntiAlias);
        using var _ = image;

        var result = Run(image, centerX: 200, centerY: 200, radiusMin: 60, radiusMax: 100,
                         polarity: "BrightToDark");

        Assert.True((bool)result["Found"]!);
        Assert.InRange((double)result["Radius"]!, 78.0, 82.0);
    }
}
