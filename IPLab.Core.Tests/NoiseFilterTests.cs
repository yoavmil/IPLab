using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class NoiseFilterTests
{
    private static Mat Output(Mat image, string method, int kernelSize, double sigma = 0.0,
        double? cx = null, double? cy = null, double? w = null, double? h = null, double angle = 0.0)
    {
        var p = new Dictionary<string, object?>
        {
            ["Image"] = image, ["Method"] = method, ["KernelSize"] = kernelSize, ["Sigma"] = sigma,
        };
        if (cx is not null)
        {
            p["RoiCX"] = cx; p["RoiCY"] = cy; p["RoiW"] = w; p["RoiH"] = h; p["RoiAngle"] = angle;
        }
        return (Mat)new NoiseFilterOperator().Execute(p)["Image"]!;
    }

    private static Mat NoisyImage(int width = 120, int height = 100)
    {
        var img = new Mat(height, width, MatType.CV_8UC1);
        Cv2.Randu(img, Scalar.All(0), Scalar.All(255));
        return img;
    }

    private static double MaxDiff(Mat a, Mat b) => Cv2.Norm(a, b, NormTypes.INF);

    // ── Gaussian ─────────────────────────────────────────────────────────────

    [Fact]
    public void Gaussian_MatchesOpenCvGaussianBlur()
    {
        using var input = NoisyImage();
        using var expected = new Mat();
        Cv2.GaussianBlur(input, expected, new Size(9, 9), 2.0);

        using var output = Output(input, "Gaussian", 9, sigma: 2.0);

        Assert.Equal(0, MaxDiff(output, expected));
    }

    [Fact]
    public void Gaussian_SmoothsSharpEdge()
    {
        // 50x50 black image with a 10-pixel-wide white vertical bar in the center
        using var input = new Mat(50, 50, MatType.CV_8UC1, Scalar.Black);
        Cv2.Rectangle(input, new Rect(20, 0, 10, 50), Scalar.White, -1);

        using var output = Output(input, "Gaussian", 9, sigma: 2.0);

        Assert.Equal(input.Size(), output.Size());
        Assert.True(output.At<byte>(25, 19) > 0,   "Left  neighbour of bar should be non-zero after blur");
        Assert.True(output.At<byte>(25, 30) > 0,   "Right neighbour of bar should be non-zero after blur");
        Assert.True(output.At<byte>(25, 25) > 200, "Centre of bar should remain bright after blur");
    }

    [Fact]
    public void Gaussian_KernelSize1_IsIdentity()
    {
        using var input = NoisyImage();
        using var output = Output(input, "Gaussian", 1, sigma: 1.5);
        Assert.Equal(0, MaxDiff(output, input));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Gaussian_KernelSizeBelow1_Throws(int k)
    {
        using var input = NoisyImage();
        Assert.Throws<ArgumentOutOfRangeException>(() => Output(input, "Gaussian", k));
    }

    [Fact]
    public void Gaussian_NegativeSigma_Throws()
    {
        using var input = NoisyImage();
        Assert.Throws<ArgumentOutOfRangeException>(() => Output(input, "Gaussian", 5, sigma: -0.1));
    }

    // ── Median ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(9)]
    public void Median_MatchesOpenCvMedianBlur(int k)
    {
        using var input = NoisyImage();
        using var expected = new Mat();
        Cv2.MedianBlur(input, expected, k);

        using var output = Output(input, "Median", k);

        Assert.Equal(0, MaxDiff(output, expected));
    }

    [Fact]
    public void Median_RemovesIsolatedSaltPixels()
    {
        using var input = new Mat(50, 50, MatType.CV_8UC1, Scalar.All(60));
        input.Set(10, 10, (byte)255);
        input.Set(30, 40, (byte)255);

        using var output = Output(input, "Median", 3);

        Assert.Equal(60, output.At<byte>(10, 10));
        Assert.Equal(60, output.At<byte>(30, 40));
    }

    [Fact]
    public void Median_IgnoresSigma()
    {
        using var input = NoisyImage();
        using var a = Output(input, "Median", 5, sigma: 0.0);
        using var b = Output(input, "Median", 5, sigma: 7.0);
        Assert.Equal(0, MaxDiff(a, b));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(0)]
    public void Median_KernelSizeBelow3_Throws(int k)
    {
        using var input = NoisyImage();
        Assert.Throws<ArgumentOutOfRangeException>(() => Output(input, "Median", k));
    }

    [Fact]
    public void Median_LargeKernelOnNon8BitImage_Throws()
    {
        using var input = new Mat(20, 20, MatType.CV_16UC1, Scalar.All(1000));
        Assert.Throws<InvalidOperationException>(() => Output(input, "Median", 7));
        using var ok = Output(input, "Median", 5);
        Assert.Equal(input.Size(), ok.Size());
    }

    // ── Shared ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Gaussian")]
    [InlineData("Median")]
    public void EvenKernelSize_RoundedUpToOdd(string method)
    {
        using var input = NoisyImage();
        using var even = Output(input, method, 4, sigma: 1.0);
        using var odd  = Output(input, method, 5, sigma: 1.0);
        Assert.Equal(0, MaxDiff(even, odd));
    }

    [Fact]
    public void DefaultMethod_IsGaussian()
    {
        using var input = NoisyImage();
        using var expected = Output(input, "Gaussian", 5);
        using var output = (Mat)new NoiseFilterOperator().Execute(
            new Dictionary<string, object?> { ["Image"] = input, ["KernelSize"] = 5 })["Image"]!;
        Assert.Equal(0, MaxDiff(output, expected));
    }

    [Fact]
    public void UnknownMethod_Throws()
    {
        using var input = NoisyImage();
        Assert.Throws<ArgumentOutOfRangeException>(() => Output(input, "Bilateral", 5));
    }

    [Theory]
    [InlineData("Gaussian")]
    [InlineData("Median")]
    public void AxisAlignedRoi_OnlyRoiChanged(string method)
    {
        using var input = NoisyImage();
        using var output = Output(input, method, 5, sigma: 1.5, cx: 60, cy: 50, w: 40, h: 30);

        Assert.Equal(input.Size(), output.Size());
        // Outside the ROI (x < 40) nothing changes.
        using var leftIn = new Mat(input, new Rect(0, 0, 40, 100));
        using var leftOut = new Mat(output, new Rect(0, 0, 40, 100));
        Assert.Equal(0, MaxDiff(leftIn, leftOut));
        // Inside the ROI the noise is filtered.
        using var centreIn = new Mat(input, new Rect(50, 45, 20, 10));
        using var centreOut = new Mat(output, new Rect(50, 45, 20, 10));
        Assert.NotEqual(0, MaxDiff(centreIn, centreOut));
    }

    [Theory]
    [InlineData("Gaussian", 30.0)]
    [InlineData("Median", 30.0)]
    [InlineData("Median", -60.0)]
    public void RotatedRoi_OutputSameSize_OutsideRoiUnchanged(string method, double angle)
    {
        using var input = NoisyImage();
        using var output = Output(input, method, 5, sigma: 1.5, cx: 60, cy: 50, w: 40, h: 20, angle: angle);

        Assert.Equal(input.Size(), output.Size());
        Assert.Equal(input.Type(), output.Type());
        // Corners are far outside the rotated ROI and must be untouched.
        foreach (var (x, y) in new[] { (2, 2), (117, 2), (2, 97), (117, 97) })
            Assert.Equal(input.At<byte>(y, x), output.At<byte>(y, x));
        // The ROI centre is filtered.
        using var centreIn = new Mat(input, new Rect(55, 47, 10, 6));
        using var centreOut = new Mat(output, new Rect(55, 47, 10, 6));
        Assert.NotEqual(0, MaxDiff(centreIn, centreOut));
    }
}
