using IPLab.Core.Models;

namespace IPLab.Core.Interfaces;

/// <summary>Async runtime executor for a processing flow.</summary>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/scripts/Waviness/Program.cs">Programmatic usage example (Waviness script)</seealso>
public interface IFlowEx
{
    /// <summary>The flow being executed.</summary>
    IFlowDef Flow { get; }
    /// <summary>Runs all operators respecting dependency order, executing independent operators in parallel.</summary>
    Task RunAllAsync(CancellationToken ct = default);
    /// <summary>Runs a single operator by ID without re-running its predecessors.</summary>
    Task RunSingleAsync(string operatorId, CancellationToken ct = default);
    /// <summary>
    /// Prepares, before the first run, what operators would otherwise prepare on their first <c>Execute</c>,
    /// such as compiling every C# script the flow references (see <see cref="IPreloadable"/>). Uses literal
    /// parameter values only; a wired value exists only during a run. Work already done is skipped: an operator
    /// sharing a script with another compiles nothing more, and calling this again after a script path or a
    /// script file changed compiles only what changed. After preparing everything it can, throws an
    /// <see cref="AggregateException"/> listing each operator that could not be prepared (e.g. a script with
    /// compile errors).
    /// </summary>
    Task PreloadAsync(CancellationToken ct = default);
    /// <summary>
    /// Intermediate results keyed by operator ID. Each entry carries the operator's output-port
    /// dictionary, its <c>Execute</c> call duration, and its exception if it failed.
    /// </summary>
    IReadOnlyDictionary<string, IOperatorResult> IntermediateResults { get; }
    /// <summary>Current execution status for each operator, keyed by operator ID.</summary>
    IReadOnlyDictionary<string, OperatorStatus> Statuses { get; }
    /// <summary>Clears all cached results and resets all operator statuses to <see cref="OperatorStatus.NotRun"/>.</summary>
    void ClearResults();

    /// <summary>
    /// Fired on every status transition.
    /// Subscriber signature: <c>(string operatorId, OperatorStatus status, Exception? exception)</c>.
    /// The <c>exception</c> argument is non-null only when <c>status</c> is <see cref="OperatorStatus.Failed"/>.
    /// </summary>
    event Action<string, OperatorStatus, Exception?> StatusChanged;
}
