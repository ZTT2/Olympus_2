namespace Olympus_2.Models.Testing.Formulas;

/// <summary>What a formula can look up while it is evaluated.</summary>
public interface IFormulaScope
{
    /// <summary>False when there is no such input.</summary>
    bool TryGetInput(string id, out InputValues values);

    /// <summary>False when there is no such test; true with a null result when the test is Incomplete or Not performed.</summary>
    bool TryGetTestResult(string id, out double? result);

    /// <summary>False when the unit has no such attribute.</summary>
    bool TryGetUnitAttribute(string name, out FormulaValue value);

    /// <summary>False when there is no such constant. Includes pi and e.</summary>
    bool TryGetConstant(string id, out double value);
}
