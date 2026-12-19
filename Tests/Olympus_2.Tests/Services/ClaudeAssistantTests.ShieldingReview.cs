using System.Net;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Tests.Services;

public partial class ClaudeAssistantTests
{
    private static ShieldingDesign ReviewDesign() => new()
    {
        Name = "Secret Name", Designer = "Dr Hidden", Notes = "MRN 12345", CalculationMethod = ShieldingOptions.MethodRadiographic,
        PatientsPerWeek = 100, WorkloadPerPatient = 2,
        Barriers = { new ShieldingBarrier { BarrierType = "Secondary", AdjacentArea = "Dr Patel's corridor", Material = "Lead", Distance = 3, OccupancyFactor = 0.2, DesignGoal = 0.02 } }
    };

    [Fact]
    public async Task Review_questions_come_from_the_api_only_with_a_key_and_send_no_names()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("```json\n[\"Is the corridor occupancy realistic?\", \"\", \"What is above the room?\"]\n```"));
        await WithClient(true, handler, async () =>
        {
            var (questions, note) = await ShieldingReviewQuestions.AskAsync(ReviewDesign(), TestContext.Current.CancellationToken);
            Assert.Null(note);
            Assert.Equal(["Is the corridor occupancy realistic?", "What is above the room?"], questions);
            var (_, body) = Assert.Single(handler.Requests);
            Assert.DoesNotContain("Secret Name", body);
            Assert.DoesNotContain("Dr Hidden", body);
            Assert.DoesNotContain("12345", body);
            Assert.DoesNotContain("Patel", body);
            Assert.Contains("corridor", body);
        });
    }

    [Fact]
    public async Task Review_questions_without_a_key_or_with_a_failing_api_give_a_note_and_no_questions()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("[]"));
        await WithClient(false, handler, async () =>
        {
            var (questions, note) = await ShieldingReviewQuestions.AskAsync(ReviewDesign(), TestContext.Current.CancellationToken);
            Assert.Empty(questions);
            Assert.Contains("No Claude API key", note);
            Assert.Empty(handler.Requests);
        });
        await WithClient(true, new FakeHandler(HttpStatusCode.InternalServerError, "{}"), async () =>
        {
            var (questions, note) = await ShieldingReviewQuestions.AskAsync(ReviewDesign(), TestContext.Current.CancellationToken);
            Assert.Empty(questions);
            Assert.Contains("rules review", note);
        });
    }
}
