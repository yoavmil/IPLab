namespace IPLab.Core.Interfaces;

/// <summary>
/// An operator type that can prepare expensive resources (e.g. compile a script) before its first
/// <see cref="IOperatorType.Execute"/>. <see cref="IFlowEx.PreloadAsync"/> calls it for every operator in a flow.
/// </summary>
public interface IPreloadable
{
    /// <summary>
    /// Prepares what <see cref="IOperatorType.Execute"/> would otherwise prepare on its first call. Receives the
    /// operator's literal parameter values, file paths resolved as for <c>Execute</c>; wired parameters are absent.
    /// Must be cheap when everything is already prepared, and safe to call concurrently with <c>Execute</c>.
    /// Throws when the preparation fails (e.g. a script does not compile).
    /// </summary>
    void Preload(IReadOnlyDictionary<string, object?> parameters);
}
