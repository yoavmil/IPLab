using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using IPLab.Core.Operators;
using IPLab.Core.Runtime;

namespace IPLab.Core.Tests;

// FlowEx.PreloadAsync compiles each script a flow references once, before the first run; calling it again
// compiles only scripts whose path or file (last-write time) changed.
public sealed class ScriptPreloadTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"iplab-preload-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string WriteScript(string name, string code)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, code);
        return path;
    }

    private static Operator Script(string id, string scriptPath) => new()
    {
        Id = id, DisplayName = id, Type = new CSharpScriptOperator(),
        Parameters = [new ParameterValue { Name = "ScriptPath", Value = scriptPath }],
        Dependencies = [],
    };

    // Moves the file's last-write time forward, as an edit would; an explicit step keeps the test independent
    // of the file system's timestamp resolution.
    private static void Touch(string path, string code)
    {
        var previous = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(path, code);
        File.SetLastWriteTimeUtc(path, previous.AddSeconds(2));
    }

    [Fact]
    public async Task TwoOperatorsSharingAScript_CompileItOnce_AndTheRunReusesIt()
    {
        WriteScript("shared.cs", "Out1 = 7;");
        var flow = new FlowDef([Script("O1", "shared.cs"), Script("O2", "shared.cs")], _dir);
        var executor = new FlowEx(flow);

        await executor.PreloadAsync();
        await executor.RunAllAsync();

        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(Path.Combine(_dir, "shared.cs")));
        Assert.Equal(7, executor.IntermediateResults["O1"].Outputs["Out1"]);
        Assert.Equal(7, executor.IntermediateResults["O2"].Outputs["Out1"]);
    }

    [Fact]
    public async Task PreloadAgain_WithNothingChanged_CompilesNothing()
    {
        var path = WriteScript("same.cs", "Out1 = 1;");
        var executor = new FlowEx(new FlowDef([Script("O1", path)], _dir));

        await executor.PreloadAsync();
        await executor.PreloadAsync();

        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(path));
    }

    [Fact]
    public async Task PreloadAgain_AfterAScriptFileChanged_RecompilesOnlyThatScript()
    {
        var changed = WriteScript("changed.cs", "Out1 = 1;");
        var unchanged = WriteScript("unchanged.cs", "Out1 = 2;");
        var executor = new FlowEx(new FlowDef([Script("O1", changed), Script("O2", unchanged)], _dir));
        await executor.PreloadAsync();

        Touch(changed, "Out1 = 10;");
        await executor.PreloadAsync();
        await executor.RunAllAsync();

        Assert.Equal(2, CSharpScriptOperator.CompilationsOf(changed));
        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(unchanged));
        Assert.Equal(10, executor.IntermediateResults["O1"].Outputs["Out1"]);
    }

    [Fact]
    public async Task PreloadAgain_AfterAScriptPathChanged_CompilesOnlyTheNewScript()
    {
        var first = WriteScript("first.cs", "Out1 = 1;");
        var second = WriteScript("second.cs", "Out1 = 2;");
        var other = WriteScript("other.cs", "Out1 = 3;");
        var executor = new FlowEx(new FlowDef([Script("O1", first), Script("O2", other)], _dir));
        await executor.PreloadAsync();

        executor.UpdateFlow(new FlowDef([Script("O1", second), Script("O2", other)], _dir));
        await executor.PreloadAsync();

        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(first));
        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(second));
        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(other));
    }

    [Fact]
    public async Task ScriptWithCompileErrors_IsReported_AndTheOtherScriptsStillPreload()
    {
        var broken = WriteScript("broken.cs", "Out1 = ;");
        var good = WriteScript("good.cs", "Out1 = 1;");
        var executor = new FlowEx(new FlowDef([Script("O1", broken), Script("O2", good)], _dir));

        var error = await Assert.ThrowsAsync<AggregateException>(() => executor.PreloadAsync());

        var failure = Assert.Single(error.InnerExceptions);
        Assert.Contains("'O1'", failure.Message);
        Assert.Contains("compile errors", failure.Message);
        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(good));

        // The compile error is kept until the file changes: preloading again does not recompile it.
        await Assert.ThrowsAsync<AggregateException>(() => executor.PreloadAsync());
        Assert.Equal(1, CSharpScriptOperator.CompilationsOf(broken));
    }

    [Fact]
    public async Task WiredScriptPath_IsSkipped()
    {
        var executor = new FlowEx(new FlowDef(
        [
            new Operator
            {
                Id = "O1", DisplayName = "O1", Type = new CSharpScriptOperator(),
                Parameters = [new ParameterValue { Name = "ScriptPath", Source = new SourceRef("O0", "Out1") }],
                Dependencies = [],
            },
        ], _dir));

        await executor.PreloadAsync();
    }
}
