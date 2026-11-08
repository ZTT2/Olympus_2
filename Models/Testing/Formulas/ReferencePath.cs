using System;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// The parts of a <c>{path}</c> reference. Input: <c>Id</c> is the input id and <c>Property</c> is
/// the optional property (<c>"average"</c>, <c>"1"</c>, <c>"i"</c> …, or null for the readings).
/// Test: <c>Id</c> is the test id and <c>Property</c> is <c>"result"</c>. Unit: <c>Id</c> is the
/// attribute. Const: <c>Id</c> is the constant. <c>Start</c>/<c>Length</c> cover the braces.
/// </summary>
public sealed record ReferencePath(ReferenceKind Kind, string Id, string? Property, int Start, int Length)
{
    /// <summary>
    /// Splits a Reference token's path on <c>.</c>. Returns null and sets <paramref name="error"/>
    /// when the path is empty, has an empty part, or has the wrong number of parts for its kind
    /// (a test reference must end in <c>.result</c>). Purely syntactic: whether the id or property
    /// exists is the validator's job.
    /// </summary>
    public static ReferencePath? Parse(FormulaToken token, out FormulaError? error)
    {
        ArgumentNullException.ThrowIfNull(token);
        error = null;
        var path = token.Text ?? string.Empty;
        var kind = token.Reference ?? ReferenceKind.Input;

        if (path.Length == 0)
            return Fail(token, "A reference needs a name inside the braces, for example {kvp80}", out error);

        var parts = path.Split('.');
        foreach (var part in parts)
        {
            if (part.Length == 0)
                return Fail(token, $"The reference {{{path}}} has an empty part", out error);
        }

        switch (kind)
        {
            case ReferenceKind.Test:
                if (parts.Length != 3 || parts[2] != "result")
                    return Fail(token, "A test reference needs \".result\": {test.hvl.result}", out error);
                return new ReferencePath(kind, parts[1], parts[2], token.Start, token.Length);

            case ReferenceKind.Unit:
                if (parts.Length != 2)
                    return Fail(token, "A unit reference names one attribute: {unit.kvpMax}", out error);
                return new ReferencePath(kind, parts[1], null, token.Start, token.Length);

            case ReferenceKind.Const:
                if (parts.Length != 2)
                    return Fail(token, "A constant reference names one constant: {const.pi}", out error);
                return new ReferencePath(kind, parts[1], null, token.Start, token.Length);

            default:
                if (parts.Length > 2)
                    return Fail(token, "An input reference has at most two parts: {kvp80.average}", out error);
                return new ReferencePath(ReferenceKind.Input, parts[0], parts.Length == 2 ? parts[1] : null,
                    token.Start, token.Length);
        }
    }

    private static ReferencePath? Fail(FormulaToken token, string message, out FormulaError? error)
    {
        error = new FormulaError(token.Start, token.Length, message);
        return null;
    }
}
