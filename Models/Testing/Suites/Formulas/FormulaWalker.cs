using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>Helpers to look through a syntax tree.</summary>
public static class FormulaWalker
{
    /// <summary>Calls <paramref name="visit"/> for the node and every node below it, parents first.</summary>
    public static void Walk(Expr root, Action<Expr> visit)
    {
        visit(root);
        switch (root)
        {
            case GroupExpr g:
                Walk(g.Inner, visit);
                break;
            case UnaryExpr u:
                Walk(u.Operand, visit);
                break;
            case BinaryExpr b:
                Walk(b.Left, visit);
                Walk(b.Right, visit);
                break;
            case CallExpr c:
                foreach (var arg in c.Args) Walk(arg, visit);
                break;
            case BigOperatorExpr op:
                Walk(op.Lower, visit);
                Walk(op.Upper, visit);
                Walk(op.Body, visit);
                break;
            case CasesExpr cases:
                foreach (var branch in cases.Branches)
                {
                    Walk(branch.Value, visit);
                    if (branch.Condition is { } condition) Walk(condition, visit);
                }

                break;
            case SubscriptExpr sub:
                Walk(sub.Base, visit);
                Walk(sub.Subscript, visit);
                break;
        }
    }

    /// <summary>The ids of the inputs of this test that a (sub)tree reads, in first-use order.</summary>
    public static IReadOnlyList<string> InputIds(Expr root)
    {
        var ids = new List<string>();
        Walk(root, e =>
        {
            if (e is VariableExpr { Kind: VariableKind.Input } v && !ids.Contains(v.Name)) ids.Add(v.Name);
        });
        return ids;
    }

    /// <summary>The ids of the tests a (sub)tree reads through <c>{test.id.result}</c>, in first-use order.</summary>
    public static IReadOnlyList<string> TestIds(Expr root)
    {
        var ids = new List<string>();
        Walk(root, e =>
        {
            if (e is VariableExpr { Kind: VariableKind.Test } v && !ids.Contains(v.Name)) ids.Add(v.Name);
        });
        return ids;
    }
}
