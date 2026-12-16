using IPLab.Core.Models;
using IPLab.Core.Utilities;
using IPLab.UI.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;

namespace IPLab.UI.ViewModels;

public class ParameterEditViewModel : ViewModelBase
{
    public string                     Name        { get; }
    public string                     Label       { get; }
    public ParameterType              Type            { get; }
    public Type?                      ConnectableType { get; }
    public IReadOnlyList<string>      Options         { get; }
    public bool                       CanBeWired      { get; }
    public bool                       IsEnum       => Type == ParameterType.Enum;
    public bool                       IsStringList => Type == ParameterType.StringList;
    public bool                       IsBool       => Type == ParameterType.Bool;
    public bool                       IsFilePath   => Type == ParameterType.FilePath;

    // The folder of the open flow file (null for an unsaved flow); relative file paths resolve against it.
    private readonly Func<string?> _baseDirectory;

    // The full path the runtime will use for a literal FilePath value, resolved exactly as FlowEx resolves it.
    public string ResolvedPath => FlowPaths.Resolve(ValueText, _baseDirectory());
    public string ResolvedPathNote => File.Exists(ResolvedPath) ? string.Empty : " (not found)";
    public bool   ShowResolvedPath => IsFilePath && !IsWired && !string.IsNullOrWhiteSpace(ValueText);
    public ICommand ShowInExplorerCommand { get; }

    // Returns fullPath relative to the flow file's folder when the file is inside that folder, so the flow can
    // move together with it; otherwise (outside the folder, or an unsaved flow with no folder) fullPath itself.
    public string ToFlowRelativePath(string fullPath)
    {
        if (_baseDirectory() is not { } folder) return fullPath;
        var relative = Path.GetRelativePath(folder, fullPath);
        bool outside = Path.IsPathRooted(relative) || relative == ".." ||
                       relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return outside ? fullPath : relative;
    }

    // Re-reads the resolved path, e.g. after the flow was saved to another folder.
    public void RefreshResolvedPath()
    {
        if (!IsFilePath) return;
        RaisePropertyChanged(nameof(ResolvedPath));
        RaisePropertyChanged(nameof(ResolvedPathNote));
        RaisePropertyChanged(nameof(ShowResolvedPath));
    }

    public ObservableCollection<string> FileList { get; } = [];
    public string FileListSummary => $"{FileList.Count} file(s)";

    private readonly double? _min;
    private readonly double? _max;

    public ObservableCollection<SourceRefViewModel> AvailableSources { get; }

    private bool _isVisible;
    public bool IsVisible
    {
        get => _isVisible;
        set { _isVisible = value; RaisePropertyChanged(); }
    }

    private bool _isWired;
    public bool IsWired
    {
        get => _isWired;
        set { _isWired = value; RaisePropertyChanged(); RefreshResolvedPath(); }
    }

    private SourceRefViewModel? _selectedSource;
    public SourceRefViewModel? SelectedSource
    {
        get => _selectedSource;
        set { _selectedSource = value; RaisePropertyChanged(); }
    }

    private string _valueText = string.Empty;
    public string ValueText
    {
        get => _valueText;
        set
        {
            _valueText = ClampText(value);
            RaisePropertyChanged();
            RefreshResolvedPath();
        }
    }

    private string _selectedOption = string.Empty;
    public string SelectedOption
    {
        get => _selectedOption;
        set { _selectedOption = value; RaisePropertyChanged(); }
    }

    private bool _boolValue;
    public bool BoolValue
    {
        get => _boolValue;
        set { _boolValue = value; RaisePropertyChanged(); }
    }

    public ParameterEditViewModel(ParameterDescriptor schema, ParameterValue? value,
                                   IEnumerable<SourceRefViewModel> availableSources,
                                   Func<string?>? baseDirectory = null)
    {
        _baseDirectory        = baseDirectory ?? (() => null);
        ShowInExplorerCommand = new RelayCommand(() => ExplorerService.ShowInExplorer(ResolvedPath));
        Name             = schema.Name;
        Label            = schema.Label;
        Type             = schema.Type;
        ConnectableType  = schema.ConnectableType;
        Options          = schema.Options ?? [];
        CanBeWired       = schema.ConnectableType != null;
        _isVisible       = !schema.IsHidden;
        AvailableSources = new ObservableCollection<SourceRefViewModel>(
            availableSources.Where(s => PortTypeCompat.IsCompatible(ConnectableType, s.DataType)));

        if (schema.Min is not null && TryParseDouble(schema.Min.ToString(), out var mn)) _min = mn;
        if (schema.Max is not null && TryParseDouble(schema.Max.ToString(), out var mx)) _max = mx;

        if (value?.Source is { } src)
        {
            _isWired        = true;
            _selectedSource = AvailableSources.FirstOrDefault(s => s.OperatorId == src.OperatorId && s.Port == src.Port);
        }
        else
        {
            var raw = value?.Value ?? schema.DefaultValue;

            if (Type == ParameterType.StringList)
            {
                if (raw is string[] arr)
                    foreach (var path in arr) FileList.Add(path);
            }
            else if (Type == ParameterType.Bool)
            {
                _boolValue = raw switch
                {
                    bool b   => b,
                    string s => bool.TryParse(s, out var parsed) && parsed,
                    _        => false
                };
            }
            else
            {
                _valueText      = ClampText(raw?.ToString() ?? string.Empty);
                _selectedOption = Type == ParameterType.Enum
                    ? (raw?.ToString() ?? Options.FirstOrDefault() ?? string.Empty)
                    : string.Empty;
            }
        }
    }

    public ParameterValue ToParameterValue()
    {
        if (IsWired && SelectedSource is { } src)
            return new ParameterValue { Name = Name, Source = new SourceRef(src.OperatorId, src.Port) };

        if (IsStringList)
            return new ParameterValue { Name = Name, Value = FileList.ToArray() };

        return new ParameterValue { Name = Name, Value = CoercedValue() };
    }

    public void StepValue(int delta)
    {
        if (int.TryParse(ValueText, out var i))
            ValueText = (i + delta).ToString();
    }

    private string ClampText(string raw)
    {
        if ((_min is null && _max is null) || !TryParseDouble(raw, out var d))
            return raw;

        var clamped = d;
        if (_min is { } lo && clamped < lo) clamped = lo;
        if (_max is { } hi && clamped > hi) clamped = hi;

        if (clamped == d) return raw; // in range — preserve raw text so "0." isn't stripped mid-edit

        return (Type == ParameterType.Int)
            ? ((int)clamped).ToString()
            : clamped.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryParseDouble(string? s, out double d) =>
        double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out d);

    private object? CoercedValue() => Type switch
    {
        ParameterType.Enum   => SelectedOption,
        ParameterType.Double => double.TryParse(ValueText, System.Globalization.NumberStyles.Any,
                                    System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0.0,
        ParameterType.Int    => int.TryParse(ValueText, out var i) ? i : 0,
        ParameterType.Bool   => BoolValue,
        _                    => ValueText
    };
}
