namespace IPLab.Core.Models;

/// <summary>Determines which UI control is rendered for a parameter and how its value is serialized.</summary>
public enum ParameterType
{
    /// <summary>Integer spin-box.</summary>
    Int,
    /// <summary>Floating-point spin-box.</summary>
    Double,
    /// <summary>Checkbox.</summary>
    Bool,
    /// <summary>Free-text input field.</summary>
    String,
    /// <summary>Drop-down list with a fixed set of choices declared in <see cref="ParameterDescriptor.Options"/>.</summary>
    Enum,
    /// <summary>Wire-only socket with no editable UI control. Default when <see cref="ParameterDescriptor.Type"/> is omitted.</summary>
    Object,
    /// <summary>Multi-value string list (e.g. a list of file paths).</summary>
    StringList,
    /// <summary>
    /// Free-text input holding a file path. <see cref="Runtime.FlowEx"/> resolves a relative path against
    /// <see cref="Interfaces.IFlowDef.BaseDirectory"/> before the operator runs; see <see cref="Utilities.FlowPaths"/>.
    /// </summary>
    FilePath
}

/// <summary>Execution state of an operator in the runtime.</summary>
public enum OperatorStatus
{
    /// <summary>Has not been executed in the current run.</summary>
    NotRun,
    /// <summary>Currently executing.</summary>
    Running,
    /// <summary>Completed successfully.</summary>
    Success,
    /// <summary>Threw an exception during execution.</summary>
    Failed,
    /// <summary>Excluded from execution (skipped by the executor).</summary>
    Disabled
}

/// <summary>Controls how a <c>LoopStart</c>/<c>LoopEnd</c> pair is executed across all iterations.</summary>
public enum LoopMode
{
    /// <summary>Runs the body exactly once for the user-set <c>Index</c>.</summary>
    Discrete,
    /// <summary>Runs all iterations in order, one at a time.</summary>
    Serial,
    /// <summary>Runs all iterations concurrently.</summary>
    Parallel,
}

/// <summary>Which edge of a node the visual connection wire attaches to.</summary>
public enum ConnectionSide
{
    /// <summary>Left edge.</summary>
    Left,
    /// <summary>Top edge.</summary>
    Top,
    /// <summary>Right edge.</summary>
    Right,
    /// <summary>Bottom edge.</summary>
    Bottom
}
