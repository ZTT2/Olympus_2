using System;
using System.Collections.Generic;
using System.Linq;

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

    public static IReadOnlyList<DataReference> DataReferences(Expr root)
    {
        var found = new List<DataReference>();
        void Visit(Expr e, bool rowOnly)
        {
            if (e is VariableExpr { Kind: VariableKind.Data } v) { found.Add(DataReference.From(v,rowOnly)); return; }
            switch (e)
            {
                case CallExpr c:
                    foreach (var arg in c.Args) Visit(arg,rowOnly || c.Name == "count"); break;
                case GroupExpr g: Visit(g.Inner,rowOnly); break;
                case UnaryExpr u: Visit(u.Operand,rowOnly); break;
                case BinaryExpr b: Visit(b.Left,rowOnly); Visit(b.Right,rowOnly); break;
                case BigOperatorExpr b: Visit(b.Lower,rowOnly); Visit(b.Upper,rowOnly); Visit(b.Body,rowOnly); break;
                case CasesExpr c:
                    foreach (var branch in c.Branches) { Visit(branch.Value,rowOnly); if (branch.Condition is { } condition) Visit(condition,rowOnly); } break;
                case SubscriptExpr sub: Visit(sub.Base,rowOnly); Visit(sub.Subscript,rowOnly); break;
            }
        }
        Visit(root,false); return found;
    }
    public static IReadOnlyList<VariableExpr> RowReferences(Expr root)
    {
        var found = new List<VariableExpr>(); Walk(root,e => { if (e is VariableExpr { Kind: VariableKind.Row } v) found.Add(v); }); return found;
    }
}

/// <summary>A page variable and whether it needs values or only row positions.</summary>
public sealed record DataReference(string Page, string? Table, string Item, string? Property, bool RowReference, string Raw)
{
    public bool IsRows => Table is not null && Item == "rows" && Property is null;
    public bool IsRow => Table is not null && RowToken.IsMatch(Item);
    private static readonly System.Text.RegularExpressions.Regex RowToken = new("^r[0-9]+$", System.Text.RegularExpressions.RegexOptions.Compiled);
    public string NodeId => Page + "." + (Table is null ? Item : Table + "." + Item);
    public static DataReference From(VariableExpr v, bool rowOnly = false)
    {
        var p = v.Raw.Split('.');
        return new(p.Length > 1 ? p[1] : "",p.Length >= 4 ? p[2] : null,p.Length >= 4 ? p[3] : p.Length > 2 ? p[2] : "",p.Length >= 5 ? string.Join(".",p.Skip(4)) : null,
            rowOnly || p.Length == 4 && p[3] == "rows" || p.Length == 5 && p[3].StartsWith('r') && p[4] == "count",v.Raw);
    }
}
