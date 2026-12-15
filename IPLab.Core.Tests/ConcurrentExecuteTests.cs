using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using IPLab.Core.Models;
using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

// Execute must be safe to call concurrently on one shared operator instance with shared, read-only input Mats:
// OperatorRegistry keeps one instance per operator type and FlowEx runs independent branches in parallel.
// Each test computes single-threaded reference results first, then calls Execute from many threads while a
// background thread keeps forcing garbage collections (so finalizers of unreferenced OpenCvSharp temporaries run
// mid-call), and requires every concurrent call to succeed and return exactly its reference.
// The tests load every core and force constant collections, so they run alone: alongside other tests they
// would skew timing-based tests such as FlowExLoopTests.
[Trait("Category", "Stress")]
[Collection(nameof(ConcurrentExecuteTests))]
public class ConcurrentExecuteTests
{
    [CollectionDefinition(nameof(ConcurrentExecuteTests), DisableParallelization = true)]
    public sealed class RunAlone;

    private const int FindStripeEdgesCalls = 20_000;
    private const int DetectLinearEdgeCalls = 300;
    private const int UndistortCalls = 400;

    // One image shared by all edge tests: a bright background with a dark band whose left edge (bright→dark)
    // and right edge (dark→bright) lean slightly, plus fixed-seed noise, so every polarity finds a sub-pixel edge
    // and every stripe of DetectLinearEdge sees a different position.
    private static readonly Lazy<Mat> EdgeImage = new(CreateEdgeImage);

    public static TheoryData<string, string> StripeCases()
    {
        var data = new TheoryData<string, string>();
        foreach (var kernel in new[] { "Box", "Gaussian" })
        foreach (var polarity in new[] { "DarkToBright", "BrightToDark", "Both" })
            data.Add(kernel, polarity);
        return data;
    }

    [Theory]
    [MemberData(nameof(StripeCases))]
    public void FindStripeEdges_SharedInstance_ConcurrentCallsMatchSingleThreaded(string kernel, string polarity)
    {
        var op = new FindStripeEdgesOperator();
        var parameters = new Dictionary<string, object?>
        {
            ["Image"] = EdgeImage.Value, ["RoiCX"] = 320.0, ["RoiCY"] = 1200.0, ["RoiW"] = 320.0, ["RoiH"] = 8.0,
            ["RoiAngle"] = 0.0, ["FilterSize"] = 40, ["Threshold"] = "Manual", ["ThresholdValue"] = 2.0,
            ["Polarity"] = polarity, ["MaxEdges"] = 2, ["EdgeSelect"] = "Strongest", ["Kernel"] = kernel,
        };
        string Call() => Describe(op.Execute(parameters), "Points", "Score", "Polarity");

        AssertConcurrentCallsMatch(FindStripeEdgesCalls, [Call()], _ => Call());
    }

    [Theory]
    [InlineData("BrightToDark")]
    [InlineData("DarkToBright")]
    public void DetectLinearEdge_SharedInstance_ConcurrentCallsMatchSingleThreaded(string polarity)
    {
        var op = new DetectLinearEdgeOperator();
        var parameters = new Dictionary<string, object?>
        {
            ["Image"] = EdgeImage.Value, ["RoiCX"] = 320.0, ["RoiCY"] = 1200.0, ["RoiW"] = 320.0, ["RoiH"] = 2304.0,
            ["RoiAngle"] = 0.0, ["StripeCount"] = 250, ["StripeWidth"] = 8, ["FilterSize"] = 40, ["Kernel"] = "Gaussian",
            ["Threshold"] = "Manual", ["ThresholdValue"] = 2.0, ["Polarity"] = polarity, ["EdgeSelect"] = "Strongest",
            ["MinScore"] = 0.4,
        };
        string Call() => Describe(op.Execute(parameters), "Line", "Points", "Score");

        AssertConcurrentCallsMatch(DetectLinearEdgeCalls, [Call()], _ => Call());
    }

    // Two calibration files alternate on one shared instance, so the instance's cached remap tables are
    // replaced while other calls are still remapping with the previous ones.
    [Fact]
    public void Undistort_SharedInstance_AlternatingCalibrations_ConcurrentCallsMatchSingleThreaded()
    {
        const int w = 160, h = 120;
        string[] paths = [WriteCalibration(w, h, anchorX: 0.45), WriteCalibration(w, h, anchorX: 0.55)];
        try
        {
            using var image = new Mat(h, w, MatType.CV_8UC1);
            Cv2.Randu(image, Scalar.All(0), Scalar.All(256));
            var op = new UndistortOperator();
            string Call(int i)
            {
                var result = op.Execute(new Dictionary<string, object?> { ["Image"] = image, ["CalibFilePath"] = paths[i % 2] });
                using var dst = (Mat)result["Image"]!;
                return Hash(dst);
            }

            string[] references = [Call(0), Call(1)];
            Assert.NotEqual(references[0], references[1]);
            AssertConcurrentCallsMatch(UndistortCalls, references, Call);
        }
        finally
        {
            foreach (var path in paths) File.Delete(path);
        }
    }

    // Runs call(i) for i in [0, calls) in parallel under GC pressure; call i must return references[i % references.Length].
    private static void AssertConcurrentCallsMatch(int calls, string[] references, Func<int, string> call)
    {
        var failures = new ConcurrentQueue<string>();
        using (new GcPressure())
        {
            Parallel.For(0, calls, i =>
            {
                try
                {
                    if (call(i) != references[i % references.Length])
                        failures.Enqueue("result differs from the single-threaded reference");
                }
                catch (Exception e)
                {
                    failures.Enqueue($"{e.GetType().Name}: {e.Message}");
                }
            });
        }

        Assert.True(failures.IsEmpty,
            $"{failures.Count} of {calls} concurrent calls failed: " +
            string.Join("; ", failures.GroupBy(f => f).Select(g => $"{g.Count()} × {g.Key}")));
    }

    // Allocates, forces full collections and runs pending finalizers in a loop until disposed.
    private sealed class GcPressure : IDisposable
    {
        private volatile bool _stop;
        private readonly Thread _thread;

        public GcPressure()
        {
            _thread = new Thread(() =>
            {
                var keep = new List<byte[]>();
                while (!_stop)
                {
                    for (int i = 0; i < 200; i++) keep.Add(new byte[1024 + i]);
                    if (keep.Count > 20_000) keep.Clear();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
            }) { IsBackground = true };
            _thread.Start();
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join();
        }
    }

    private static Mat CreateEdgeImage()
    {
        const int w = 640, h = 2400;
        var pixels = new byte[w * h];
        var random = new Random(1);
        for (int y = 0; y < h; y++)
        {
            double left = 280 + 0.01 * y, right = 360 + 0.01 * y;
            for (int x = 0; x < w; x++)
            {
                double value = x < left || x >= right ? 200 : 50;
                pixels[y * w + x] = (byte)Math.Min(255, Math.Max(0, value + random.Next(-10, 11)));
            }
        }

        var image = new Mat(h, w, MatType.CV_8UC1);
        image.SetArray(pixels);
        Cv2.GaussianBlur(image, image, new Size(5, 5), 1.0);
        return image;
    }

    // A 9×9 grid of corners at pitch 20 around the anchor: enough to remap the middle of the image.
    private static string WriteCalibration(int w, int h, double anchorX)
    {
        const float pitch = 20f;
        float ax = (float)(anchorX * w), ay = 0.5f * h;
        var corners = new List<CornerRecord>();
        for (int col = 0; col <= 8; col++)
        for (int row = 0; row <= 8; row++)
            corners.Add(new CornerRecord { Col = col, Row = row, ImgX = ax + (col - 4) * pitch * 1.01, ImgY = ay - (row - 4) * pitch * 0.99 });

        var data = new CalibrationData
        {
            ImageWidth = w, ImageHeight = h, AnchorX = anchorX, AnchorY = 0.5, Pitch = pitch,
            MeanCol = 4f, MeanRow = 4f, Corners = corners,
        };
        var path = Path.Combine(Path.GetTempPath(), $"iplab_concurrent_calib_{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return path;
    }

    private static string Hash(Mat mat)
    {
        mat.GetArray(out byte[] bytes);
        return Convert.ToBase64String(SHA256.HashData(bytes));
    }

    private static string Describe(IReadOnlyDictionary<string, object?> result, params string[] ports) =>
        string.Join("|", ports.Select(port => result[port] switch
        {
            Point2f[] a => string.Join(";", a.Select(p => $"{p.X:R},{p.Y:R}")),
            double[] a => string.Join(";", a.Select(v => v.ToString("R"))),
            string[] a => string.Join(";", a),
            null => "null",
            object o => o.ToString()!,
        }));
}
