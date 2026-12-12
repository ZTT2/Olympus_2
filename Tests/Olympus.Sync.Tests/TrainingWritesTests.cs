using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus.Sync.Tests;

/// <summary>
/// The training bench's write rules in the contracts (D318, <see cref="TrainingWrites"/>): sign-offs added only, in the signer's own
/// name, never for itself, only by a physicist or an administrator; drill results added only by their account; flashcards by their
/// own account; an administrator may only clear a sign-off's signer link.
/// </summary>
public sealed class TrainingWritesTests
{
    private const string Me = "me", Other = "other";

    private static JsonObject Link(string uid) => new() { ["uid"] = uid };

    private static JsonObject SignOff(string user, string? signer, string note = "ok") => new()
    {
        ["UserID"] = Link(user), ["Competency"] = "barrier", ["SignedByUserID"] = signer is null ? null : Link(signer), ["SignedBy"] = "x",
        ["SignedAt"] = "2026-11-08T10:00:00Z", ["Note"] = note
    };

    private static JsonObject Owned(string user) => new() { ["UserID"] = Link(user), ["CardKey"] = "ring", ["Box"] = 1 };

    [Fact]
    public void A_sign_off_is_new_in_the_signers_own_name_for_another_account_by_a_physicist_or_administrator()
    {
        Assert.Null(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, Me), null, Me, signs: true, administrator: false));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, "third"), null, Me, signs: true, administrator: false));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Me, Me), null, Me, signs: true, administrator: true));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, Me), null, Me, signs: false, administrator: false));
    }

    [Fact]
    public void A_sign_off_never_changes_except_an_administrator_clearing_the_signer_link()
    {
        var stored = SignOff(Other, Me);
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, Me, "changed"), stored, Me, signs: true, administrator: true));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, null), stored, Me, signs: true, administrator: false));
        Assert.Null(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, null), stored, "admin", signs: true, administrator: true));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.SignOffs, SignOff(Other, null, "changed"), stored, "admin", signs: true, administrator: true));
    }

    [Fact]
    public void Drill_results_and_flashcards_belong_to_the_writing_account()
    {
        Assert.Null(TrainingWrites.Problem(TrainingWrites.DrillResults, Owned(Me), null, Me, signs: false, administrator: false));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.DrillResults, Owned(Other), null, Me, signs: true, administrator: true));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.DrillResults, Owned(Me), Owned(Me), Me, signs: true, administrator: true));

        Assert.Null(TrainingWrites.Problem(TrainingWrites.Flashcards, Owned(Me), Owned(Me), Me, signs: false, administrator: false));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.Flashcards, Owned(Other), null, Me, signs: false, administrator: false));
        Assert.NotNull(TrainingWrites.Problem(TrainingWrites.Flashcards, Owned(Me), Owned(Other), Me, signs: true, administrator: false));

        Assert.True(TrainingWrites.TraineeMayWrite(TrainingWrites.DrillResults));
        Assert.True(TrainingWrites.TraineeMayWrite(TrainingWrites.Flashcards));
        Assert.False(TrainingWrites.TraineeMayWrite(TrainingWrites.SignOffs));
        Assert.False(TrainingWrites.TraineeMayWrite("TrainingCases"));
    }
}
