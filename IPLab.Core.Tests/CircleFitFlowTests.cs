using IPLab.Core.Models;
using IPLab.Core.Operators;
using IPLab.Core.Runtime;
using IPLab.Core.Serialization;
using OpenCvSharp;
using Xunit.Abstractions;

namespace IPLab.Core.Tests;

public class CircleFitFlowTests
{
    private readonly ITestOutputHelper _output;
    public CircleFitFlowTests(ITestOutputHelper output) => _output = output;

    private static readonly string FlowPath =
        Path.Combine(AppContext.BaseDirectory, "TestFlows", "circle_fit.ipl");

    [Fact]
    public async Task CircleFit_10x10Grid_Finds100CirclesOnConstantPitchGrid()
    {
        var json     = await File.ReadAllTextAsync(FlowPath);
        var flow     = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());
        var executor = new FlowEx(flow.Def);

        await executor.RunAllAsync();

        // The loop (O6) iterates over ConnectedComponents.Stats, which includes row 0 = the
        // background component (see docs/TODO.md's LoopStart IndexBegin/IndexEnd item — not yet
        // implemented, so this flow can't skip it declaratively). CircleFit (O8) legitimately
        // throws for that one iteration (a whole-ROI bounding box yields nonsensical radius
        // bounds), which now correctly surfaces as a Failed status on the loop operators (O6-O8)
        // rather than being silently swallowed as a Found=false output — so the loop as a whole
        // is expected to report Failed even though every real grid cell succeeds.
        Assert.Equal(OperatorStatus.Failed, executor.Statuses["O6"]);

        var loopEnd = executor.IntermediateResults["O7"].Outputs as Dictionary<string, object?>;
        Assert.NotNull(loopEnd);

        var circlesPerIteration = (object?[])loopEnd["Out2"]!;
        var centers = new List<Point2f>();

        foreach (var raw in circlesPerIteration)
        {
            var circles = (CircleSegment[]?)raw ?? [];
            if (circles.Length == 1)
                centers.Add(circles[0].Center);
        }

        _output.WriteLine($"Total iterations: {circlesPerIteration.Length}, valid circles found: {centers.Count}");
        Assert.Equal(100, centers.Count);

        // Nearest-neighbor distance for each point — the grid pitch, regardless of any
        // slight rotation/skew in the photographed grid.
        var nearestDist = centers.Select(p => centers
            .Where(q => q.X != p.X || q.Y != p.Y)
            .Min(q => Math.Sqrt(Math.Pow(q.X - p.X, 2) + Math.Pow(q.Y - p.Y, 2))))
            .ToArray();

        var mean = nearestDist.Average();
        var std  = Math.Sqrt(nearestDist.Average(d => (d - mean) * (d - mean)));

        _output.WriteLine($"Nearest-neighbor pitch: mean={mean:F3} min={nearestDist.Min():F3} " +
                           $"max={nearestDist.Max():F3} std={std:F3} (std/mean={std / mean:P2})");

        // Measured std/mean is ~0.13% on this image; 5% leaves generous room for real-world
        // variation while still catching a genuinely broken/inconsistent grid.
        Assert.InRange(std / mean, 0.0, 0.05);
    }
}
