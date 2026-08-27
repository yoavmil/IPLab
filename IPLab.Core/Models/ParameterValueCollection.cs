using System.Collections.ObjectModel;

namespace IPLab.Core.Models;

/// <summary>An <see cref="Runtime.Operator"/>'s parameter list, addressable and editable by <see cref="ParameterValue.Name"/> like a dictionary.</summary>
public class ParameterValueCollection : KeyedCollection<string, ParameterValue>
{
    /// <summary>Initializes an empty collection.</summary>
    public ParameterValueCollection() { }

    /// <summary>Initializes the collection from existing parameter values.</summary>
    public ParameterValueCollection(IEnumerable<ParameterValue> items)
    {
        foreach (var item in items) Add(item);
    }

    /// <inheritdoc/>
    protected override string GetKeyForItem(ParameterValue item) => item.Name;

    /// <summary>Gets the parameter named <paramref name="name"/>, if present.</summary>
    // KeyedCollection<TKey,TItem>.TryGetValue exists on net8.0's BCL but not net48's — `new` is only valid where it hides something.
#if NET8_0_OR_GREATER
    public new bool TryGetValue(string name, out ParameterValue? value)
#else
    public bool TryGetValue(string name, out ParameterValue? value)
#endif
    {
        if (Contains(name))
        {
            value = this[name];
            return true;
        }
        value = null;
        return false;
    }

    /// <summary>Adds <paramref name="param"/>, replacing any existing entry with the same <see cref="ParameterValue.Name"/>.</summary>
    public void Set(ParameterValue param)
    {
        if (Contains(param.Name)) Remove(param.Name);
        Add(param);
    }
}
