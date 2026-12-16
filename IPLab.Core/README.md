# IPLab.Core

The core library for [IPLab](https://github.com/yoavmil/IPLab) — a C# image-processing pipeline engine built on [OpenCvSharp4](https://github.com/shimat/opencvsharp).

It provides:
- Built-in image-processing **operators** (load, blur, threshold, detect circles, find contours, etc.)
- A **flow data model** (`FlowDef`) for defining operator graphs as JSON
- A **runtime executor** (`FlowEx`) that resolves dependencies, runs operators in topological order, and stores intermediate results

## Install

```
dotnet add package IPLab.Core
```

## Quick start

```csharp
using IPLab.Core.Operators;
using IPLab.Core.Runtime;
using IPLab.Core.Serialization;
using OpenCvSharp;

// Load a saved flow; relative file paths in it (scripts, templates, calibration files) resolve next to the flow file
var flow = FlowDefSerializer.Load("my-flow.ipl", OperatorRegistry.CreateDefault());

// Execute it; PreloadAsync compiles the flow's C# scripts up front (optional, e.g. during startup)
var executor = new FlowEx(flow.Def);
await executor.PreloadAsync();
await executor.RunAllAsync(CancellationToken.None);

// Read a result — each entry carries the operator's outputs, Execute duration, and exception (if it failed)
var image = executor.IntermediateResults["O1"].Outputs["Image"] as Mat;
```

How relative file paths resolve: [File paths](https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#file-paths).

## Building flows in code

See [`scripts/Waviness/`](../scripts/Waviness/) for a complete example: it defines and runs an IPLab flow entirely from C# code, executes it via `FlowEx`, and reads the intermediate results.

## Built-in operators

| Category | Operators |
|---|---|
| I/O | LoadImage, SaveImage |
| Color | ConvertToGrayscale, SplitChannels, InvertImage |
| Filters | Threshold, HistogramEqualization, NoiseFilter, Morphology, Thinning, Bitwise, DistanceTransform |
| Tools | DrawHistogram, Sharpness |
| Detection | DetectCircles, DetectSimpleBlobs, ConnectedComponents, FindContours, FindStripeEdges, DetectLinearEdge, CircleFit, TemplateMatch, Watershed |
| Flow | LoopStart, LoopEnd |
| Scripting | CSharpScript |

Full documentation: [docs/OPERATORS.md](https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md)

## Dependencies

- [OpenCvSharp4.Windows](https://www.nuget.org/packages/OpenCvSharp4.Windows) — OpenCV bindings for .NET
- [NetTopologySuite](https://www.nuget.org/packages/NetTopologySuite) — geometry primitives
- [Microsoft.CodeAnalysis.CSharp.Scripting](https://www.nuget.org/packages/Microsoft.CodeAnalysis.CSharp.Scripting) — Roslyn scripting for the CSharpScript operator
