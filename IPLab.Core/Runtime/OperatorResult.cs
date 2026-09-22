using IPLab.Core.Interfaces;

namespace IPLab.Core.Runtime;

/// <param name="Outputs">The operator's output-port dictionary. Empty when <paramref name="Exception"/> is non-null.</param>
/// <param name="Duration">Wall-clock time spent inside <c>Execute</c>, excluding queue wait.</param>
/// <param name="Exception">The exception thrown by <c>Execute</c>, if the operator failed; <see langword="null"/> on success.</param>
public sealed record OperatorResult(
    IReadOnlyDictionary<string, object?> Outputs,
    TimeSpan Duration,
    Exception? Exception) : IOperatorResult;
