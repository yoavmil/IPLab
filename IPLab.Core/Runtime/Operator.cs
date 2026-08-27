using IPLab.Core.Interfaces;
using IPLab.Core.Models;

namespace IPLab.Core.Runtime;

/// <summary>
/// Concrete operator instance constructed by the serializer or flow builder.
/// The identity fields <see cref="Id"/>, <see cref="Type"/>, and <see cref="Dependencies"/> are fixed after construction.
/// <see cref="Parameters"/> itself is editable by name like a dictionary (add, remove, or replace entries), and
/// each entry's <see cref="ParameterValue.Value"/>/<see cref="ParameterValue.Source"/> can be changed directly —
/// use either to drive a flow programmatically before passing it to <see cref="Runtime.FlowEx"/>.
/// </summary>
public class Operator : IOperator
{
    /// <inheritdoc/>
    public required string Id { get; init; }
    /// <inheritdoc/>
    public required string DisplayName { get; init; }
    /// <inheritdoc/>
    public required IOperatorType Type { get; init; }
    /// <inheritdoc/>
    public required ParameterValueCollection Parameters { get; init; }
    /// <inheritdoc/>
    public required IReadOnlyList<Dependency> Dependencies { get; init; }
}
