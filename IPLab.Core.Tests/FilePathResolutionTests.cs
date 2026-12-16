using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using IPLab.Core.Operators;
using IPLab.Core.Runtime;
using IPLab.Core.Serialization;
using IPLab.Core.Utilities;

namespace IPLab.Core.Tests;

// Relative FilePath parameters resolve against the flow file's folder (IFlowDef.BaseDirectory), or the
// application's folder when the flow has no file, never against the process's working directory.
public sealed class FilePathResolutionTests : IDisposable
{
    private readonly string _flowDir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"iplab-flowdir-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_flowDir, recursive: true);

    // Outputs the value its FilePath parameter received.
    private sealed class EchoPathOp : IOperatorType
    {
        public string TypeName => "EchoPath";
        public string Category => "Test";
        public string Icon => "";
        public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
            [new() { Name = "Path", Label = "Path", Type = ParameterType.FilePath, ConnectableType = typeof(string) }];
        public IReadOnlyList<OutputPortDescriptor> OutputPorts => [new() { Name = "Path", DataType = typeof(string) }];
        public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters) =>
            new Dictionary<string, object?> { ["Path"] = parameters["Path"] };
    }

    // Outputs a fixed string, to wire into a FilePath parameter.
    private sealed class ConstStringOp(string value) : IOperatorType
    {
        public string TypeName => "ConstString";
        public string Category => "Test";
        public string Icon => "";
        public IReadOnlyList<ParameterDescriptor> ParameterSchema => [];
        public IReadOnlyList<OutputPortDescriptor> OutputPorts => [new() { Name = "Value", DataType = typeof(string) }];
        public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> _) =>
            new Dictionary<string, object?> { ["Value"] = value };
    }

    // Outputs a fixed-length int[] for LoopStart to iterate.
    private sealed class ArraySourceOp(int length) : IOperatorType
    {
        public string TypeName => "ArraySource";
        public string Category => "Test";
        public string Icon => "";
        public IReadOnlyList<ParameterDescriptor> ParameterSchema => [];
        public IReadOnlyList<OutputPortDescriptor> OutputPorts => [new() { Name = "Items", DataType = typeof(int[]) }];
        public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> _) =>
            new Dictionary<string, object?> { ["Items"] = Enumerable.Range(0, length).ToArray() };
    }

    private static Operator Op(string id, IOperatorType type, IEnumerable<ParameterValue> parameters, params string[] dependsOn) => new()
    {
        Id = id, DisplayName = id, Type = type, Parameters = [.. parameters],
        Dependencies = [.. dependsOn.Select(d => new Dependency($"D_{d}_{id}", d))],
    };

    [Fact]
    public void Resolve_RelativePath_ResolvesAgainstTheBaseDirectory()
    {
        Assert.Equal(Path.Combine(_flowDir, "Scripts", "edges.cs"),
            FlowPaths.Resolve(Path.Combine("Scripts", "edges.cs"), _flowDir));
    }

    [Fact]
    public void Resolve_ParentSegments_AreNormalized()
    {
        var expected = Path.Combine(Path.GetDirectoryName(_flowDir)!, "shared", "edges.cs");
        Assert.Equal(expected, FlowPaths.Resolve(Path.Combine("..", "shared", "edges.cs"), _flowDir));
    }

    [Fact]
    public void Resolve_AbsolutePath_IsUnchanged()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "elsewhere", "edges.cs");
        Assert.Equal(absolute, FlowPaths.Resolve(absolute, _flowDir));
    }

    [Fact]
    public void Resolve_WithoutBaseDirectory_ResolvesAgainstTheApplicationFolder()
    {
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "edges.cs"), FlowPaths.Resolve("edges.cs", null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolve_EmptyPath_IsUnchanged(string path)
    {
        Assert.Equal(path, FlowPaths.Resolve(path, _flowDir));
    }

    [Fact]
    public void Load_SetsBaseDirectoryToTheFlowFileFolder()
    {
        var flowPath = Path.Combine(_flowDir, "flow.ipl");
        File.WriteAllText(flowPath, FlowDefSerializer.Serialize(new Flow(new FlowDef(), new FlowLayout([], []))));

        var flow = FlowDefSerializer.Load(flowPath, OperatorRegistry.CreateDefault());

        Assert.Equal(_flowDir, flow.Def.BaseDirectory);
    }

    // The reported case: a saved flow whose script sits next to it, referenced by a relative path, runs no
    // matter which folder the process was started from.
    [Fact]
    public async Task SavedFlow_RelativeScriptPath_RunsTheScriptNextToTheFlowFile()
    {
        Directory.CreateDirectory(Path.Combine(_flowDir, "Scripts"));
        File.WriteAllText(Path.Combine(_flowDir, "Scripts", "answer.cs"), "Out1 = 42;");
        var script = Op("O1", new CSharpScriptOperator(),
            [new ParameterValue { Name = "ScriptPath", Value = "Scripts/answer.cs" }]);
        var flowPath = Path.Combine(_flowDir, "flow.ipl");
        File.WriteAllText(flowPath, FlowDefSerializer.Serialize(new Flow(new FlowDef([script]), new FlowLayout([], []))));
        Assert.False(File.Exists(Path.Combine(Environment.CurrentDirectory, "Scripts", "answer.cs")));

        var flow = FlowDefSerializer.Load(flowPath, OperatorRegistry.CreateDefault());
        var executor = new FlowEx(flow.Def);
        await executor.RunAllAsync();

        var result = executor.IntermediateResults["O1"];
        Assert.Null(result.Exception);
        Assert.Equal(42, result.Outputs["Out1"]);
    }

    [Fact]
    public async Task WiredFilePath_IsResolvedAgainstTheFlowFolder()
    {
        var flow = new FlowDef(
        [
            Op("O1", new ConstStringOp("data/input.txt"), []),
            Op("O2", new EchoPathOp(), [new ParameterValue { Name = "Path", Source = new SourceRef("O1", "Value") }], "O1"),
        ], _flowDir);

        var executor = new FlowEx(flow);
        await executor.RunAllAsync();

        Assert.Equal(Path.Combine(_flowDir, "data", "input.txt"), executor.IntermediateResults["O2"].Outputs["Path"]);
    }

    [Fact]
    public async Task FilePathInsideLoopBody_IsResolvedAgainstTheFlowFolder()
    {
        var flow = new FlowDef(
        [
            Op("O1", new ArraySourceOp(3), []),
            Op("O2", new LoopStartOperator(),
            [
                new ParameterValue { Name = "Source", Source = new SourceRef("O1", "Items") },
                new ParameterValue { Name = "Index", Value = 0 },
                new ParameterValue { Name = "Mode", Value = "Serial" },
            ], "O1"),
            Op("O3", new EchoPathOp(), [new ParameterValue { Name = "Path", Value = "input.txt" }], "O2"),
            Op("O4", new LoopEndOperator(),
            [
                new ParameterValue { Name = "Index", Source = new SourceRef("O2", "Index") },
                new ParameterValue { Name = "In1", Source = new SourceRef("O3", "Path") },
            ], "O3"),
        ], _flowDir);

        var executor = new FlowEx(flow);
        await executor.RunAllAsync();

        var paths = (object?[])executor.IntermediateResults["O4"].Outputs["Out1"]!;
        Assert.Equal(3, paths.Length);
        Assert.All(paths, p => Assert.Equal(Path.Combine(_flowDir, "input.txt"), p));
    }

    [Theory]
    [InlineData(typeof(CSharpScriptOperator), "ScriptPath")]
    [InlineData(typeof(TemplateMatchOperator), "TemplatePath")]
    [InlineData(typeof(UndistortOperator), "CalibFilePath")]
    [InlineData(typeof(SaveImageOperator), "FilePath")]
    [InlineData(typeof(DistortionCalibrationOperator), "OutputFilePath")]
    public void PathParameters_AreDeclaredAsFilePath(Type operatorType, string parameter)
    {
        var op = (IOperatorType)Activator.CreateInstance(operatorType)!;
        Assert.Equal(ParameterType.FilePath, op.ParameterSchema.Single(p => p.Name == parameter).Type);
    }
}
