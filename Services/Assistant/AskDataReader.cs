using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Ask;

namespace Olympus_2.Services.Assistant;

/// <summary>
/// B5.29: writes the query for an Ask-your-data question (RES.06 pattern). With a Claude API key on this computer, the Claude API
/// writes it from the question's words and the views' names and columns (nothing from the database, no site, unit or patient data;
/// the question is scrubbed first, <see cref="AssistantPrivacy.Scrub"/>); a query that fails <see cref="AskData.Check"/>, a failed
/// call or no key gives the rules' query instead (<see cref="AskData.ByRules"/>). A query the Claude API wrote is marked AI-made.
/// </summary>
public static class AskDataReader
{
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(45);

    public static string Instructions =>
        "You write one read-only SQLite query for a question about a medical physics practice's records. Answer with one JSON object only: " +
        "{\"sql\": \"SELECT ...\"}. Use only these tables and columns, nothing else, one SELECT statement, no comments:\n" + AskData.SchemaText() +
        "\nDates are text yyyy-MM-dd. IsOpen and Signed are 0 or 1. Use LIKE for names. Add ORDER BY where it helps reading.";

    public static async Task<AskQuery?> ReadAsync(string question, CancellationToken cancel = default)
    {
        var rules = AskData.ByRules(question);
        if (!ClaudeClient.HasKey) return rules;
        try
        {
            var text = await ClaudeClient.AskAsync(Instructions, "Question: " + AssistantPrivacy.Scrub(question).Text, 1024, Timeout, "low", cancel).ConfigureAwait(false);
            if (ClaudeClient.FirstJson(text, '{') is JsonObject o && o["sql"]?.GetValue<string>() is { } sql)
            {
                if (AskData.Check(sql) is null) return new AskQuery(sql.Trim().TrimEnd(';'), true, null);
                return (rules ?? new AskQuery(string.Empty, false, null)) with { Note = "the Claude API's query was not a plain read of the views, so the rules read the question" };
            }

            return rules is null ? null : rules with { Note = "the Claude API could not write a query, so the rules did" };
        }
        catch (ClaudeApiException e)
        {
            LogService.Warn("Ask your data: the Claude API gave no answer", e);
            return rules is null ? null : rules with { Note = "the Claude API could not be reached, so the rules read it" };
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            LogService.Warn("Ask your data: the Claude API did not answer in time", e);
            return rules is null ? null : rules with { Note = "the Claude API did not answer in time, so the rules read it" };
        }
    }
}
