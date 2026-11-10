using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One line of the pattern list in the Suggest From Pattern dialog: a <see cref="TestPattern"/> with its on-screen name and description.</summary>
public sealed record PatternChoice(TestPattern Pattern, string Name, string Description);

/// <summary>
/// The Suggest From Pattern dialog of the test designer (spec section 8.3): the administrator picks one of the eight
/// patterns, fills in the fields the pattern uses, sees the formula and limits it will write, and creates a ready suite test.
/// </summary>
public sealed partial class NewTestPatternViewModel : ViewModelBase
{
    private static readonly Regex IdPattern = new("^[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);

    // The properties a change of which can change the preview, the validation text or whether Create is allowed.
    private static readonly HashSet<string> InputNames = new(StringComparer.Ordinal)
    {
        nameof(Name), nameof(TestId), nameof(Section), nameof(InputId), nameof(InputLabel), nameof(Unit), nameof(Target),
        nameof(Percent), nameof(Limit), nameof(ResultUnit), nameof(Decimals), nameof(SecondInputId), nameof(SelectedPatternItem)
    };

    private readonly DialogManager _dialog;
    private readonly HashSet<string> _existingIds;
    private readonly Action<SuiteTest> _created;
    private bool _updatingId;
    private bool _idIsManual;

    /// <summary>Opens the dialog.</summary>
    /// <param name="dialog">The dialog manager that shows and closes this dialog.</param>
    /// <param name="sections">The sections the draft already has; the Section box offers them (and accepts a new name).</param>
    /// <param name="existingTestIds">The ids of the tests the draft already has; the new test's id never equals one of them.</param>
    /// <param name="created">Called with the new suite test when the administrator chooses Create Test.</param>
    public NewTestPatternViewModel(DialogManager dialog, IEnumerable<string> sections, IEnumerable<string> existingTestIds, Action<SuiteTest> created)
    {
        _dialog = dialog;
        _created = created;
        _existingIds = new HashSet<string>(existingTestIds.Where(i => !string.IsNullOrWhiteSpace(i)), StringComparer.OrdinalIgnoreCase);
        Sections = sections.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Patterns = TestPatternInfo.All.Select(p => new PatternChoice(p, TestPatternInfo.DisplayName(p), TestPatternInfo.Description(p))).ToList();
        _selectedPatternItem = Patterns[0];
        _section = Sections.Count > 0 ? Sections[0] : "General";
    }

    /// <summary>The window title.</summary>
    public string Title => "Suggest From Pattern";

    /// <summary>The eight patterns, in the order the list shows them.</summary>
    public IReadOnlyList<PatternChoice> Patterns { get; }

    /// <summary>The sections the Section box offers.</summary>
    public IReadOnlyList<string> Sections { get; }

    /// <summary>The pattern chosen in the list.</summary>
    [ObservableProperty] private PatternChoice? _selectedPatternItem;

    /// <summary>The chosen pattern; setting it selects the matching line of the list.</summary>
    public TestPattern SelectedPattern
    {
        get => SelectedPatternItem?.Pattern ?? Patterns[0].Pattern;
        set => SelectedPatternItem = Patterns.First(p => p.Pattern == value);
    }

    /// <summary>The name of the new test.</summary>
    [ObservableProperty] private string _name = string.Empty;

    /// <summary>The id of the new test: follows the name until it is edited by hand, and is made unique when the test is created.</summary>
    [ObservableProperty] private string _testId = string.Empty;

    /// <summary>The section of the new test; an existing section or a new one.</summary>
    [ObservableProperty] private string _section;

    /// <summary>The formula variable name of the main input.</summary>
    [ObservableProperty] private string _inputId = "x";

    /// <summary>The label of the main input; empty means the test name.</summary>
    [ObservableProperty] private string _inputLabel = string.Empty;

    /// <summary>The unit of the main input.</summary>
    [ObservableProperty] private string _unit = string.Empty;

    /// <summary>The target (nominal) of the main input, as typed; empty means none.</summary>
    [ObservableProperty] private string _target = string.Empty;

    /// <summary>The p of the percent patterns, as typed.</summary>
    [ObservableProperty] private string _percent = "5";

    /// <summary>The numeric limit of Deviation Vs Target and Coefficient Of Variation, as typed; empty means the pattern's default.</summary>
    [ObservableProperty] private string _limit = string.Empty;

    /// <summary>The unit of the result.</summary>
    [ObservableProperty] private string _resultUnit = string.Empty;

    /// <summary>The decimals the result is shown with, as typed.</summary>
    [ObservableProperty] private string _decimals = "2";

    /// <summary>The formula variable name of the second input: Linearity's setting, Interpolated Half-Value's reading.</summary>
    [ObservableProperty] private string _secondInputId = string.Empty;

    /// <summary>True when the pattern has a main input (every pattern except Checklist and Interpolated Half-Value).</summary>
    public bool ShowInputId => SelectedPattern is not (TestPattern.Checklist or TestPattern.InterpolatedHalfValue);

    /// <summary>True when the main input's label is asked for.</summary>
    public bool ShowInputLabel => ShowInputId;

    /// <summary>True when the main input's unit is asked for.</summary>
    public bool ShowUnit => ShowInputId;

    /// <summary>True when the main input's target is asked for.</summary>
    public bool ShowTarget => SelectedPattern is TestPattern.PercentErrorVsTarget or TestPattern.DeviationVsTarget or TestPattern.WithinPercentOfTarget;

    /// <summary>True when the percent p is asked for.</summary>
    public bool ShowPercent => SelectedPattern is TestPattern.PercentErrorVsTarget or TestPattern.WithinPercentOfTarget;

    /// <summary>True when a numeric limit is asked for.</summary>
    public bool ShowLimit => SelectedPattern is TestPattern.CoefficientOfVariation or TestPattern.DeviationVsTarget;

    /// <summary>True when a second input id is asked for (Linearity and Interpolated Half-Value).</summary>
    public bool ShowSecondInput => SelectedPattern is TestPattern.Linearity or TestPattern.InterpolatedHalfValue;

    /// <summary>True when the result unit is asked for.</summary>
    public bool ShowResultUnit => SelectedPattern != TestPattern.Checklist;

    /// <summary>True when the decimals are asked for.</summary>
    public bool ShowDecimals => SelectedPattern != TestPattern.Checklist;

    /// <summary>The label of the main input's id field.</summary>
    public string InputIdLabel => SelectedPattern == TestPattern.Linearity ? "Output id" : "Input id";

    /// <summary>The label of the second input's id field.</summary>
    public string SecondInputLabel => SelectedPattern == TestPattern.InterpolatedHalfValue ? "Reading id" : "Setting id";

    /// <summary>The label of the percent field.</summary>
    public string PercentLabel => SelectedPattern == TestPattern.WithinPercentOfTarget ? "Percent of target on each side" : "Limit (minus and plus percent)";

    /// <summary>The label of the numeric limit field.</summary>
    public string LimitLabel => SelectedPattern == TestPattern.CoefficientOfVariation ? "Maximum (percent)" : "Limit (minus and plus, in the result unit)";

    /// <summary>The grey hint in the numeric limit field: the value used when it is left empty.</summary>
    public string LimitHint => SelectedPattern == TestPattern.CoefficientOfVariation ? "2" : "1";

    /// <summary>The formula and limits the chosen pattern will write; empty while a field is not valid.</summary>
    public string Preview
    {
        get
        {
            var options = TryBuildOptions(out _);
            if (options is null) return string.Empty;
            var test = TestPatterns.Create(SelectedPattern, options);
            var text = new StringBuilder();
            if (test.IsChecklist)
            {
                text.Append("Checklist test with ").Append(test.Inputs.Count.ToString(CultureInfo.InvariantCulture)).Append(" placeholder items.");
                return text.ToString();
            }
            text.Append("Formula: ").Append(test.Formula);
            if (test.IsInformational) text.Append('\n').Append("No limits: the result is Recorded.");
            else text.Append('\n').Append("Minimum: ").Append(Shown(test.Limits?.Min)).Append('\n').Append("Maximum: ").Append(Shown(test.Limits?.Max));
            return text.ToString();
        }
    }

    /// <summary>Why Create Test is not available yet (a plain sentence), or empty when it is.</summary>
    public string ValidationMessage
    {
        get
        {
            TryBuildOptions(out var problem);
            return problem ?? string.Empty;
        }
    }

    /// <summary>True when the name is typed and every number the pattern asks for is readable.</summary>
    public bool CanCreate => TryBuildOptions(out _) is not null;

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } n && InputNames.Contains(n))
        {
            OnPropertyChanged(nameof(Preview));
            OnPropertyChanged(nameof(ValidationMessage));
            OnPropertyChanged(nameof(CanCreate));
            CreateCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnSelectedPatternItemChanged(PatternChoice? value)
    {
        SecondInputId = SelectedPattern switch
        {
            TestPattern.Linearity => "setting",
            TestPattern.InterpolatedHalfValue => "reading",
            _ => string.Empty
        };
        foreach (var name in new[]
                 {
                     nameof(SelectedPattern), nameof(ShowInputId), nameof(ShowInputLabel), nameof(ShowUnit), nameof(ShowTarget), nameof(ShowPercent),
                     nameof(ShowLimit), nameof(ShowSecondInput), nameof(ShowResultUnit), nameof(ShowDecimals), nameof(InputIdLabel),
                     nameof(SecondInputLabel), nameof(PercentLabel), nameof(LimitLabel), nameof(LimitHint)
                 })
            OnPropertyChanged(name);
        if (!_idIsManual) UpdateAutoId();
    }

    partial void OnNameChanged(string value)
    {
        if (!_idIsManual) UpdateAutoId();
    }

    partial void OnTestIdChanged(string value)
    {
        if (_updatingId) return;
        _idIsManual = !string.IsNullOrWhiteSpace(value);
        if (!_idIsManual) UpdateAutoId();
    }

    private void UpdateAutoId()
    {
        _updatingId = true;
        try
        {
            TestId = string.IsNullOrWhiteSpace(Name) ? string.Empty : MakeUnique(DerivedId(Name));
        }
        finally
        {
            _updatingId = false;
        }
    }

    /// <summary>The id the model derives from a name (lower camel case).</summary>
    private string DerivedId(string name) => TestPatterns.Create(SelectedPattern, new PatternOptions { Name = name }).Id;

    /// <summary>The id with 2, 3 and so on appended until no existing test has it.</summary>
    private string MakeUnique(string id)
    {
        if (!_existingIds.Contains(id)) return id;
        for (var n = 2; ; n++)
        {
            var candidate = id + n.ToString(CultureInfo.InvariantCulture);
            if (!_existingIds.Contains(candidate)) return candidate;
        }
    }

    /// <summary>Reads the fields into the options of the pattern, or returns null and says what is wrong.</summary>
    private PatternOptions? TryBuildOptions(out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            problem = "Type a name for the test.";
            return null;
        }

        double? target = null;
        var percent = 5.0;
        double? limit = null;
        var decimals = 2;
        if (ShowInputId && !IdPattern.IsMatch(InputId.Trim()))
        {
            problem = $"The {InputIdLabel.ToLowerInvariant()} must start with a letter and use only letters and digits.";
            return null;
        }
        if (ShowSecondInput && !IdPattern.IsMatch(SecondInputId.Trim()))
        {
            problem = $"The {SecondInputLabel.ToLowerInvariant()} must start with a letter and use only letters and digits.";
            return null;
        }
        if (ShowSecondInput)
        {
            // Half-value always writes its first input as "thickness"; Linearity's first input is the typed output id.
            var first = SelectedPattern == TestPattern.InterpolatedHalfValue ? "thickness" : InputId.Trim();
            if (string.Equals(first, SecondInputId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                problem = $"The {SecondInputLabel.ToLowerInvariant()} must differ from the {(SelectedPattern == TestPattern.InterpolatedHalfValue ? "thickness id" : InputIdLabel.ToLowerInvariant())} '{first}'.";
                return null;
            }
        }
        if (ShowTarget && !string.IsNullOrWhiteSpace(Target))
        {
            if (!TestFormat.TryParse(Target, out var t) || !double.IsFinite(t))
            {
                problem = "The target is not a number.";
                return null;
            }
            target = t;
        }
        if (ShowPercent && (!TestFormat.TryParse(Percent, out percent) || !double.IsFinite(percent) || percent < 0))
        {
            problem = "The percent must be a number of zero or more.";
            return null;
        }
        if (ShowLimit && !string.IsNullOrWhiteSpace(Limit))
        {
            if (!TestFormat.TryParse(Limit, out var l) || !double.IsFinite(l) || l < 0)
            {
                problem = "The limit must be a number of zero or more.";
                return null;
            }
            limit = l;
        }
        if (ShowDecimals && (!int.TryParse(Decimals.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out decimals) || decimals > 10))
        {
            problem = "The decimals must be a whole number from 0 to 10.";
            return null;
        }

        return new PatternOptions
        {
            Name = Name.Trim(),
            Section = string.IsNullOrWhiteSpace(Section) ? "General" : Section.Trim(),
            InputId = ShowInputId ? InputId.Trim() : "x",
            InputLabel = ShowInputLabel && !string.IsNullOrWhiteSpace(InputLabel) ? InputLabel.Trim() : null,
            Unit = ShowUnit && !string.IsNullOrWhiteSpace(Unit) ? Unit.Trim() : null,
            Nominal = target,
            Percent = percent,
            Limit = limit,
            ResultUnit = ShowResultUnit && !string.IsNullOrWhiteSpace(ResultUnit) ? ResultUnit.Trim() : null,
            Decimals = decimals,
            SecondInputId = ShowSecondInput ? SecondInputId.Trim() : null
        };
    }

    private static string Shown(string? limit) => string.IsNullOrEmpty(limit) ? "none" : limit;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        var options = TryBuildOptions(out _);
        if (options is null) return;
        var baseId = string.IsNullOrWhiteSpace(TestId) ? DerivedId(Name) : TestId.Trim();
        var test = TestPatterns.Create(SelectedPattern, options with { Id = MakeUnique(baseId) });
        _created(test);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
