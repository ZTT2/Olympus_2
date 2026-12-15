using System.Linq;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

public class PhysicsTermsTests
{
    [Fact]
    public void The_term_file_loads_with_about_sixty_complete_unique_terms()
    {
        var all = PhysicsTerms.All;
        Assert.InRange(all.Count, 55, 80);
        Assert.All(all, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Meaning));
            Assert.NotEmpty(t.Match);
            Assert.False(string.IsNullOrWhiteSpace(t.Cbt));
        });
        Assert.Equal(all.Count, all.Select(t => t.Term).Distinct().Count());
    }

    [Fact]
    public void Only_the_first_occurrence_of_each_term_is_found_and_never_inside_a_word()
    {
        var hits = PhysicsTerms.Find("Air kerma at 80 kVp. The kerma was stable; kVp again. Skerma is no word.");
        Assert.Equal(["Air kerma", "kVp"], hits.Select(h => h.Term.Term).ToList());   // "Air kerma" wins over "Kerma"; each once
        Assert.Equal(0, hits[0].Start);
    }

    [Fact]
    public void Capital_matches_keep_their_case_and_lowercase_matches_ignore_it()
    {
        Assert.Empty(PhysicsTerms.Find("the agd value"));
        Assert.Contains(PhysicsTerms.Find("The AGD value"), h => h.Term.Term == "AGD");
        Assert.Contains(PhysicsTerms.Find("Collimator check"), h => h.Term.Term == "Collimator");
        Assert.Contains(PhysicsTerms.Find("CTDIvol and mAs"), h => h.Term.Term == "CTDIvol");
        Assert.DoesNotContain(PhysicsTerms.Find("CTDIvol"), h => h.Term.Term == "CTDI");
    }

    [Fact]
    public void A_cbt_section_is_found_by_title_and_nothing_when_the_library_has_none()
    {
        var term = PhysicsTerms.All.First(t => t.Term == "Kerma");
        CbtNode Node(int id, string title, string kind = CbtKinds.Section) => new(id, CbtLibraries.Physics, null, kind, title);
        var nodes = new[] { Node(1, "Dose and Kerma basics"), Node(2, "Kerma"), Node(3, "Kerma notes", CbtKinds.Text) };
        Assert.Equal(2, PhysicsTerms.CbtSectionFor(term, nodes)!.Id);
        Assert.Null(PhysicsTerms.CbtSectionFor(term, [Node(9, "Other")]));
    }
}
