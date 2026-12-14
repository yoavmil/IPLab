using IPLab.Core.Operators;
using IPLab.Core.Spatial;
using OpenCvSharp;

namespace IPLab.Core.Tests;

/// Tests for the Gaussian-derivative edge kernel (<c>Kernel = Gaussian</c>) of
/// FindStripeEdges and DetectLinearEdge.
public class FindStripeEdgesGaussianKernelTests
{
    private static Dictionary<string, object?> Run(Mat image, double cx, double cy, double w, double h,
        int filterSize, string polarity = "Both", int maxEdges = 1, double threshVal = 10.0,
        string kernel = "Gaussian", double angleDeg = 0.0) =>
        (Dictionary<string, object?>)new FindStripeEdgesOperator().Execute(
            new Dictionary<string, object?>
            {
                ["Image"]          = image,
                ["RoiCX"]          = cx,
                ["RoiCY"]          = cy,
                ["RoiW"]           = w,
                ["RoiH"]           = h,
                ["RoiAngle"]       = angleDeg,
                ["FilterSize"]     = filterSize,
                ["Kernel"]         = kernel,
                ["Threshold"]      = "Manual",
                ["ThresholdValue"] = threshVal,
                ["Polarity"]       = polarity,
                ["MaxEdges"]       = maxEdges,
            })!;

    // Float image whose columns hold the exact pixel-area integral of a 1-D intensity function:
    // pixel x covers [x − 0.5, x + 0.5]. `coverage(a, b)` returns the bright fraction of that interval.
    private static Mat MakeColumnImage(int width, int height, double low, double high, Func<double, double, double> coverage)
    {
        var mat = new Mat(height, width, MatType.CV_32FC1);
        var idx = mat.GetGenericIndexer<float>();
        for (int x = 0; x < width; x++)
        {
            float v = (float)(low + (high - low) * coverage(x - 0.5, x + 0.5));
            for (int y = 0; y < height; y++) idx[y, x] = v;
        }
        return mat;
    }

    private static double Overlap(double a, double b, double lo, double hi) =>
        Math.Max(0.0, Math.Min(b, hi) - Math.Max(a, lo));

    // Ideal rising step at `edge`: dark left of it, bright right of it.
    private static Mat MakeStep(double edge, int width = 300, int height = 10, double low = 40, double high = 200) =>
        MakeColumnImage(width, height, low, high, (a, b) => Overlap(a, b, edge, double.MaxValue));

    // ── Ideal step: sub-pixel accuracy with no pixel locking ──────────────────────

    private static double MaxStepErrorOverOnePixel(int filterSize)
    {
        // Sweeping the true edge through one full pixel catches pixel locking: a locked estimator
        // pulls towards whole (or half) pixels and shows errors that grow with the fractional offset.
        double maxErr = 0.0;
        for (int k = 0; k < 20; k++)
        {
            double edge = 150.0 + k / 20.0;
            using var img = MakeStep(edge);
            var pts = (Point2f[])Run(img, 149.5, 5, 300, 10, filterSize)["Points"]!;
            Assert.Single(pts);
            maxErr = Math.Max(maxErr, Math.Abs(pts[0].X - edge));
        }
        return maxErr;
    }

    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(60)]
    public void IdealStep_SubPixelError_Below001_AcrossFractionalOffsets(int filterSize)
    {
        double maxErr = MaxStepErrorOverOnePixel(filterSize);
        Assert.True(maxErr < 0.01, $"max sub-pixel error {maxErr:F4} px for FilterSize {filterSize}");
    }

    [Theory]
    [InlineData(8, 0.05)]
    [InlineData(12, 0.025)]
    public void IdealStep_SmallSigma_ParabolaBiasBounded(int filterSize, double bound)
    {
        // With σ = FilterSize / 6 below about 3 px the response peak spans only a few samples, and the
        // three-point parabola refinement carries a small periodic bias.
        double maxErr = MaxStepErrorOverOnePixel(filterSize);
        Assert.True(maxErr < bound, $"max sub-pixel error {maxErr:F4} px for FilterSize {filterSize}");
    }

    [Fact]
    public void IdealStep_ScoreIsContrastInGrayLevels()
    {
        // The response is normalized so that a step of height A scores about A: ThresholdValue is a contrast in gray levels.
        using var img = MakeStep(150.3, low: 100, high: 150);
        var result = Run(img, 149.5, 5, 300, 10, filterSize: 30, polarity: "DarkToBright");
        double score = ((double[])result["Score"]!)[0];
        Assert.InRange(score, 49.0, 51.5);

        Assert.Single((Point2f[])Run(img, 149.5, 5, 300, 10, 30, "DarkToBright", threshVal: 45)["Points"]!);
        Assert.Empty((Point2f[])Run(img, 149.5, 5, 300, 10, 30, "DarkToBright", threshVal: 55)["Points"]!);
    }

    [Fact]
    public void IdealStep_ReportsPolarity()
    {
        using var rising = MakeStep(150.3);
        using var falling = MakeStep(150.3, low: 200, high: 40);

        Assert.Equal("DarkToBright", ((string[])Run(rising, 149.5, 5, 300, 10, 12)["Polarity"]!)[0]);
        Assert.Equal("BrightToDark", ((string[])Run(falling, 149.5, 5, 300, 10, 12)["Polarity"]!)[0]);
        Assert.Empty((Point2f[])Run(rising, 149.5, 5, 300, 10, 12, "BrightToDark")["Points"]!);
    }

    // ── Narrow bar: centre preserved when the kernel is much wider than the bar ──

    [Theory]
    [InlineData(102.25, 3.0, 30)]
    [InlineData(150.6, 4.0, 60)]
    [InlineData(80.1, 8.0, 20)]
    public void NarrowBar_CentrePreserved(double centre, double barWidth, int filterSize)
    {
        double left = centre - barWidth / 2, right = centre + barWidth / 2;
        using var img = MakeColumnImage(300, 10, 50, 180, (a, b) => Overlap(a, b, left, right));

        var result = Run(img, 149.5, 5, 300, 10, filterSize, polarity: "Both", maxEdges: 2);
        var pts = (Point2f[])result["Points"]!;
        var pol = (string[])result["Polarity"]!;

        Assert.Equal(2, pts.Length);
        double rise = pts[Array.IndexOf(pol, "DarkToBright")].X;
        double fall = pts[Array.IndexOf(pol, "BrightToDark")].X;
        Assert.True(rise < fall);
        Assert.InRange((rise + fall) / 2, centre - 0.01, centre + 0.01);
    }

    // ── Border edges: replicated profile ends keep edges a few pixels from the border ──

    [Theory]
    [InlineData(3.3, "DarkToBright")]
    [InlineData(2.05, "DarkToBright")]
    [InlineData(5.8, "BrightToDark")]
    public void EdgeNearLeftBorder_FoundAccurately(double edge, string polarity)
    {
        double low = polarity == "DarkToBright" ? 40 : 200, high = polarity == "DarkToBright" ? 200 : 40;
        using var img = MakeStep(edge, width: 200, low: low, high: high);

        var pts = (Point2f[])Run(img, 99.5, 5, 200, 10, filterSize: 60, polarity: polarity, maxEdges: 5)["Points"]!;

        Assert.Single(pts);
        Assert.InRange(pts[0].X, edge - 0.01, edge + 0.01);
    }

    [Fact]
    public void EdgeNearRightBorder_FoundAccurately()
    {
        const double edge = 196.4;
        using var img = MakeStep(edge, width: 200, low: 200, high: 40);

        var pts = (Point2f[])Run(img, 99.5, 5, 200, 10, filterSize: 60, polarity: "BrightToDark", maxEdges: 5)["Points"]!;

        Assert.Single(pts);
        Assert.InRange(pts[0].X, edge - 0.01, edge + 0.01);
    }

    [Fact]
    public void EdgeNearBorder_NotFoundByBoxKernel()
    {
        // The box kernel cannot respond within FilterSize/2 of the profile ends; the Gaussian kernel can.
        using var img = MakeStep(3.3, width: 200);
        Assert.Empty((Point2f[])Run(img, 99.5, 5, 200, 10, filterSize: 60, kernel: "Box")["Points"]!);
        Assert.Single((Point2f[])Run(img, 99.5, 5, 200, 10, filterSize: 60, kernel: "Gaussian")["Points"]!);
    }

    [Fact]
    public void UniformImage_NoEdges()
    {
        using var img = new Mat(10, 200, MatType.CV_8UC1, Scalar.All(128));
        Assert.Empty((Point2f[])Run(img, 99.5, 5, 200, 10, filterSize: 60, maxEdges: 5)["Points"]!);
    }

    // ── Rotated ROI ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(30.0)]
    [InlineData(-45.0)]
    public void RotatedRoi_EdgeAtStripeCentre_WithinImageBounds(double angleDeg)
    {
        const int size = 200;
        const double cx = 100.2, cy = 99.7;
        double rad = angleDeg * Math.PI / 180.0, cosA = Math.Cos(rad), sinA = Math.Sin(rad);
        using var img = new Mat(size, size, MatType.CV_8UC1);
        var idx = img.GetGenericIndexer<byte>();
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                idx[y, x] = (byte)(((x - cx) * cosA - (y - cy) * sinA >= 0) ? 220 : 30);

        var pts = (Point2f[])Run(img, cx, cy, 120, 20, filterSize: 12, angleDeg: angleDeg)["Points"]!;

        Assert.Single(pts);
        Assert.InRange(pts[0].X, 0, size - 1);
        Assert.InRange(pts[0].Y, 0, size - 1);
        double along = (pts[0].X - cx) * cosA - (pts[0].Y - cy) * sinA;
        Assert.InRange(along, -0.5, 0.5);
    }

    // ── DetectLinearEdge ─────────────────────────────────────────────────────────

    [Fact]
    public void DetectLinearEdge_GaussianKernel_FitsIdealStepLine()
    {
        const double edge = 120.37;
        using var img = MakeStep(edge, width: 240, height: 200);

        var result = new DetectLinearEdgeOperator().Execute(new Dictionary<string, object?>
        {
            ["Image"]          = img,
            ["RoiCX"]          = 119.5,
            ["RoiCY"]          = 100.0,
            ["RoiW"]           = 200.0,
            ["RoiH"]           = 160.0,
            ["RoiAngle"]       = 0.0,
            ["StripeCount"]    = 5,
            ["StripeWidth"]    = 8,
            ["FilterSize"]     = 20,
            ["Kernel"]         = "Gaussian",
            ["Threshold"]      = "Manual",
            ["ThresholdValue"] = 30.0,
            ["Polarity"]       = "DarkToBright",
        });

        var line = (LineSegment2f)result["Line"]!;
        Assert.InRange(line.P1.X, edge - 0.01, edge + 0.01);
        Assert.InRange(line.P2.X, edge - 0.01, edge + 0.01);
        Assert.Equal(5, ((Point2f[])result["Points"]!).Length);
    }
}
