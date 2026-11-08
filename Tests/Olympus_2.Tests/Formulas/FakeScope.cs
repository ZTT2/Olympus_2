using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

/// <summary>An in-memory <see cref="IFormulaScope"/> for formula tests; configure it with the With… methods.</summary>
public sealed class FakeScope : IFormulaScope
{
    private readonly Dictionary<string, InputValues> _inputs = new();
    private readonly Dictionary<string, double?> _results = new();
    private readonly Dictionary<string, FormulaValue> _attributes = new();
    private readonly Dictionary<string, double> _constants = new();

    /// <summary>A scope that already has the constants pi and e.</summary>
    public static FakeScope Standard() =>
        new FakeScope().WithConstant("pi", Math.PI).WithConstant("e", Math.E);

    public FakeScope WithInput(string id, double? target, params double[] readings)
    {
        _inputs[id] = new InputValues(readings, target);
        return this;
    }

    public FakeScope WithResult(string id, double? result)
    {
        _results[id] = result;
        return this;
    }

    public FakeScope WithAttribute(string name, FormulaValue value)
    {
        _attributes[name] = value;
        return this;
    }

    public FakeScope WithConstant(string id, double value)
    {
        _constants[id] = value;
        return this;
    }

    public bool TryGetInput(string id, out InputValues values)
    {
        if (_inputs.TryGetValue(id, out var found))
        {
            values = found;
            return true;
        }
        values = new InputValues(Array.Empty<double>(), null);
        return false;
    }

    public bool TryGetTestResult(string id, out double? result) => _results.TryGetValue(id, out result);

    public bool TryGetUnitAttribute(string name, out FormulaValue value)
    {
        if (_attributes.TryGetValue(name, out var found))
        {
            value = found;
            return true;
        }
        value = new TextValue(string.Empty);
        return false;
    }

    public bool TryGetConstant(string id, out double value) => _constants.TryGetValue(id, out value);
}
