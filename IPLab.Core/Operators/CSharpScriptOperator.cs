using System.Collections.Concurrent;
using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>Executes a C# script file at runtime, providing up to four wired inputs and producing up to one image and four data outputs via <see cref="ScriptGlobals"/>.</summary>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#csharpscript">Operator reference</seealso>
public class CSharpScriptOperator : IOperatorType, IPreloadable
{
    /// <inheritdoc/>
    public string TypeName => "CSharpScript";
    /// <inheritdoc/>
    public string Category => "Scripting";
    /// <inheritdoc/>
    public string Icon     => "code";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "ScriptPath", Label = "Script Path", Type = ParameterType.FilePath, DefaultValue = "" },
        new() { Name = "In1", Label = "In 1", ConnectableType = typeof(object) },
        new() { Name = "In2", Label = "In 2", ConnectableType = typeof(object) },
        new() { Name = "In3", Label = "In 3", ConnectableType = typeof(object) },
        new() { Name = "In4", Label = "In 4", ConnectableType = typeof(object) },
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Image", DataType = typeof(Mat),    IsDisplayImage = true },
        new() { Name = "Out1",  DataType = typeof(object) },
        new() { Name = "Out2",  DataType = typeof(object) },
        new() { Name = "Out3",  DataType = typeof(object) },
        new() { Name = "Out4",  DataType = typeof(object) },
        new() { Name = "Out5",  DataType = typeof(object) },
    ];

    // Compiled scripts, shared by every operator instance and flow in the process: one entry per script file,
    // replaced when the file's last-write time changes. Two operators running the same script, or a preload
    // racing a run, compile it once: Lazy makes the other callers wait for that compile.
    private static readonly ConcurrentDictionary<string, CompiledScript> _cache = new(StringComparer.OrdinalIgnoreCase);

    // How many times each script file was compiled; tests use it to check that work is not repeated.
    private static readonly ConcurrentDictionary<string, int> _compilations = new(StringComparer.OrdinalIgnoreCase);
    internal static int CompilationsOf(string path) => _compilations.GetValueOrDefault(Path.GetFullPath(path));

    private sealed class CompiledScript(DateTime modTime, Lazy<Script<object?>> script)
    {
        public DateTime                ModTime { get; } = modTime;
        public Lazy<Script<object?>>   Script  { get; } = script;
    }

    private static readonly ScriptOptions _scriptOptions = ScriptOptions.Default
        .AddImports(
            "System",
            "System.Linq",
            "System.Collections.Generic",
            "OpenCvSharp",
            "OpenCvSharp.Features2D",
            "IPLab.Core.Models",
            "IPLab.Core.Spatial"
        )
        .AddReferences(
            typeof(object).Assembly,        // System.Private.CoreLib
            typeof(Enumerable).Assembly,    // System.Linq
            typeof(Mat).Assembly,           // OpenCvSharp
            typeof(ScriptGlobals).Assembly  // IPLab.Core (ConnectedComponentInfo, etc.)
        );

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var path = parameters.GetValueOrDefault("ScriptPath") as string ?? "";

        var emptyResult = new Dictionary<string, object?>
        {
            ["Image"] = null, ["Out1"] = null, ["Out2"] = null, ["Out3"] = null, ["Out4"] = null, ["Out5"] = null,
        };

        if (string.IsNullOrWhiteSpace(path))
            return emptyResult;

        var compiled = GetCompiledScript(path);

        var globals = new ScriptGlobals
        {
            In1 = parameters.GetValueOrDefault("In1"),
            In2 = parameters.GetValueOrDefault("In2"),
            In3 = parameters.GetValueOrDefault("In3"),
            In4 = parameters.GetValueOrDefault("In4"),
        };

        compiled.RunAsync(globals).GetAwaiter().GetResult();

        return new Dictionary<string, object?>
        {
            ["Image"] = globals.Image,
            ["Out1"]  = globals.Out1,
            ["Out2"]  = globals.Out2,
            ["Out3"]  = globals.Out3,
            ["Out4"]  = globals.Out4,
            ["Out5"]  = globals.Out5,
        };
    }

    /// <inheritdoc/>
    public void Preload(IReadOnlyDictionary<string, object?> parameters)
    {
        if (parameters.GetValueOrDefault("ScriptPath") is string path && !string.IsNullOrWhiteSpace(path))
            GetCompiledScript(path);
    }

    private static Script<object?> GetCompiledScript(string path)
    {
        var fullPath = Path.GetFullPath(path);
        // Read the time before the file, so a write that lands during the compile shows as a newer time next call.
        var modTime = File.GetLastWriteTimeUtc(fullPath);
        var entry = _cache.AddOrUpdate(fullPath,
            _ => NewEntry(fullPath, modTime),
            (_, cached) => cached.ModTime == modTime ? cached : NewEntry(fullPath, modTime));
        return entry.Script.Value;
    }

    // The compile runs on first access to Script.Value. Its exception (e.g. compile errors) is kept with the
    // entry, so a broken script is not recompiled until the file changes.
    private static CompiledScript NewEntry(string fullPath, DateTime modTime) =>
        new(modTime, new Lazy<Script<object?>>(() =>
        {
            _compilations.AddOrUpdate(fullPath, 1, (_, n) => n + 1);
            var script = CSharpScript.Create<object?>(File.ReadAllText(fullPath), _scriptOptions, typeof(ScriptGlobals));

            var errors = script.Compile().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (errors.Count > 0)
                throw new InvalidOperationException(
                    "Script compile errors:\n" + string.Join("\n", errors.Select(e => e.ToString())));
            return script;
        }));
}
