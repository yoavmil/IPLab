namespace IPLab.Core.Interfaces;

/// <summary>The outcome of one operator's <see cref="IOperatorType.Execute"/> call: its outputs, how long the call took, and the exception if it failed.</summary>
public interface IOperatorResult
{
    /// <summary>The operator's output-port dictionary. Empty when <see cref="Exception"/> is non-null.</summary>
    IReadOnlyDictionary<string, object?> Outputs { get; }
    /// <summary>Wall-clock time spent inside <see cref="IOperatorType.Execute"/>, excluding queue wait.</summary>
    TimeSpan Duration { get; }
    /// <summary>The exception thrown by <see cref="IOperatorType.Execute"/>, if the operator failed; <see langword="null"/> on success.</summary>
    Exception? Exception { get; }
}
