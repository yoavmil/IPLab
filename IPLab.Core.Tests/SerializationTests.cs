using IPLab.Core.Models;
using IPLab.Core.Operators;
using IPLab.Core.Runtime;
using IPLab.Core.Serialization;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class SerializationTests
{
    private static readonly string ImagePath =
        Path.Combine(AppContext.BaseDirectory, "TestImages", "RGBCircles.png");

    [Fact]
    public void StringListParam_SurvivesRoundTrip()
    {
        var paths = new string[] { @"C:\img1.png", @"C:\img2.png" };
        var flowDef = new FlowDef(
        [
            new Operator
            {
                Id           = "O1",
                DisplayName  = "Load",
                Type         = new LoadImageOperator(),
                Parameters   =
                [
                    new ParameterValue { Name = "FilePaths",   Value = paths },
                    new ParameterValue { Name = "ActiveIndex", Value = 1 }
                ],
                Dependencies = []
            }
        ]);

        var json     = FlowDefSerializer.Serialize(new Flow(flowDef, new FlowLayout([], [])));
        var restored = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());

        var p = restored.Def.Operators.Single().Parameters.ToDictionary(v => v.Name);
        var restoredPaths = (string[])p["FilePaths"].Value!;
        Assert.Equal(paths, restoredPaths);
        Assert.Equal(1, Convert.ToInt32(p["ActiveIndex"].Value));
    }

    [Fact]
    public void RoiParams_WithValues_SurviveRoundTrip()
    {
        var flowDef = new FlowDef(
        [
            new Operator
            {
                Id           = "O1",
                DisplayName  = "Morph",
                Type         = new MorphologyOperator(),
                Parameters   =
                [
                    new ParameterValue { Name = "RoiCX",    Value = 35.0 },
                    new ParameterValue { Name = "RoiCY",    Value = 40.0 },
                    new ParameterValue { Name = "RoiW",     Value = 50.0 },
                    new ParameterValue { Name = "RoiH",     Value = 40.0 },
                    new ParameterValue { Name = "RoiAngle", Value = 15.0 },
                ],
                Dependencies = []
            }
        ]);

        var json     = FlowDefSerializer.Serialize(new Flow(flowDef, new FlowLayout([], [])));
        var restored = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());

        var p = restored.Def.Operators.Single().Parameters.ToDictionary(v => v.Name);
        Assert.Equal(35.0, Convert.ToDouble(p["RoiCX"].Value));
        Assert.Equal(40.0, Convert.ToDouble(p["RoiCY"].Value));
        Assert.Equal(50.0, Convert.ToDouble(p["RoiW"].Value));
        Assert.Equal(40.0, Convert.ToDouble(p["RoiH"].Value));
        Assert.Equal(15.0, Convert.ToDouble(p["RoiAngle"].Value));
    }

    [Fact]
    public void RoiParams_Absent_ExtractReturnsNull()
    {
        var flowDef = new FlowDef(
        [
            new Operator
            {
                Id           = "O1",
                DisplayName  = "Morph",
                Type         = new MorphologyOperator(),
                Parameters   = [], // no ROI params
                Dependencies = []
            }
        ]);

        var json     = FlowDefSerializer.Serialize(new Flow(flowDef, new FlowLayout([], [])));
        var restored = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());

        var paramDict = restored.Def.Operators.Single().Parameters
            .ToDictionary(v => v.Name, v => v.Value);
        Assert.Null(RoiParameters.Extract(paramDict!));
    }

    [Fact]
    public void Deserialize_DependencyOnMissingOperator_IsPruned()
    {
        // A deleted node can leave a stale dependency edge behind in saved files;
        // deserialization must drop it rather than let graph building crash later.
        const string json = """
        {
          "operators": [
            {
              "id": "O2",
              "displayName": "ToGray",
              "type": "ConvertToGrayscale",
              "parameters": [
                { "name": "Image", "source": { "operatorId": "O5", "port": "Image" } },
                { "name": "Method", "value": "Luminance" }
              ],
              "dependencies": [
                { "dependencyId": "D_O5_O2", "operatorId": "O5" }
              ]
            }
          ]
        }
        """;

        var flow = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());

        var op = flow.Def.Operators.Single();
        Assert.Empty(op.Dependencies);
        Assert.Null(op.Parameters.Single(p => p.Name == "Image").Source);
    }

    [Fact]
    public void Deserialize_EmptyObject_ReturnsEmptyFlow()
    {
        var flow = FlowDefSerializer.Deserialize("{}", OperatorRegistry.CreateDefault());
        Assert.Empty(flow.Def.Operators);
        Assert.Empty(flow.Layout.Operators);
        Assert.Empty(flow.Layout.Dependencies);
    }

    [Fact]
    public async Task FlowRoundTrip_HsvGrayscale_DetectsAllCircles()
    {
        using var probe = Cv2.ImRead(ImagePath, ImreadModes.Color);
        var minDist = probe.Width / 10.0;

        // Build flow: Load → ConvertToGrayscale(HsvValue) → Threshold → DetectCircles
        var flowDef = new FlowDef(
        [
            new Operator
            {
                Id           = "O1",
                DisplayName  = "Load",
                Type         = new LoadImageOperator(),
                Parameters   = [new ParameterValue { Name = "FilePaths", Value = new string[] { ImagePath } }],
                Dependencies = []
            },
            new Operator
            {
                Id           = "O2",
                DisplayName  = "ToGray",
                Type         = new ConvertToGrayscaleOperator(),
                Parameters   =
                [
                    new ParameterValue { Name = "Image",  Source = new SourceRef("O1", "Image") },
                    new ParameterValue { Name = "Method", Value  = "HsvValue" }
                ],
                Dependencies = [new Dependency("D_O1_O2", "O1")]
            },
            new Operator
            {
                Id           = "O3",
                DisplayName  = "Thresh",
                Type         = new ThresholdOperator(),
                Parameters   =
                [
                    new ParameterValue { Name = "Image",  Source = new SourceRef("O2", "Image") },
                    new ParameterValue { Name = "Thresh", Value  = 128.0 }
                ],
                Dependencies = [new Dependency("D_O2_O3", "O2")]
            },
            new Operator
            {
                Id           = "O4",
                DisplayName  = "Detect",
                Type         = new DetectCirclesOperator(),
                Parameters   =
                [
                    new ParameterValue { Name = "Image",     Source = new SourceRef("O3", "Image") },
                    new ParameterValue { Name = "MinDist",   Value  = minDist },
                    new ParameterValue { Name = "Param1",    Value  = 150.0   },
                    new ParameterValue { Name = "Param2",    Value  = 10.0    },
                    new ParameterValue { Name = "MinRadius", Value  = 30      },
                    new ParameterValue { Name = "MaxRadius", Value  = 50      }
                ],
                Dependencies = [new Dependency("D_O3_O4", "O3")]
            }
        ]);

        // Non-default positions and sides to make the round-trip checks meaningful
        var layout = new FlowLayout(
            operators:
            [
                new OperatorLayout("O1", new LayoutPoint(40,  40)),
                new OperatorLayout("O2", new LayoutPoint(40,  220)),
                new OperatorLayout("O3", new LayoutPoint(280, 400)),
                new OperatorLayout("O4", new LayoutPoint(140, 580)),
            ],
            dependencies:
            [
                new DependencyLayout("D_O1_O2", ConnectionSide.Bottom, ConnectionSide.Top),
                new DependencyLayout("D_O2_O3", ConnectionSide.Right,  ConnectionSide.Left),
                new DependencyLayout("D_O3_O4", ConnectionSide.Bottom, ConnectionSide.Top),
            ]);

        // Round-trip through JSON
        var json      = FlowDefSerializer.Serialize(new Flow(flowDef, layout));
        var restored  = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());

        // ── Execution check ──────────────────────────────────────────────────
        var executor = new FlowEx(restored.Def);
        await executor.RunAllAsync();

        var circles = (CircleSegment[])((Dictionary<string, object?>)executor.IntermediateResults["O4"]!)["Circles"]!;
        Assert.Equal(8, circles.Length); // 2 red + 3 green + 3 blue

        // ── Layout round-trip check ──────────────────────────────────────────
        var restoredOps  = restored.Layout.Operators.ToDictionary(o => o.OperatorId);
        var restoredDeps = restored.Layout.Dependencies.ToDictionary(d => d.DependencyId);

        Assert.Equal(layout.Operators.Count,    restoredOps.Count);
        Assert.Equal(layout.Dependencies.Count, restoredDeps.Count);

        foreach (var orig in layout.Operators)
        {
            Assert.True(restoredOps.TryGetValue(orig.OperatorId, out var r));
            Assert.Equal(orig.Position.X, r.Position.X);
            Assert.Equal(orig.Position.Y, r.Position.Y);
        }

        foreach (var orig in layout.Dependencies)
        {
            Assert.True(restoredDeps.TryGetValue(orig.DependencyId, out var r));
            Assert.Equal(orig.SourceSide, r.SourceSide);
            Assert.Equal(orig.TargetSide, r.TargetSide);
        }
    }
}
