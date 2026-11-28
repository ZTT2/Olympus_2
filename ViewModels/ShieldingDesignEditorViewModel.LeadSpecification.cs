using System.Linq;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public partial class ShieldingDesignEditorViewModel
{
    /// <summary>
    /// The hint under the barrier table when a non-lead barrier's specification reads as mm Pb ("North, Door: A
    /// lead-equivalent requirement at the design energy…"); null when none does (D125).
    /// </summary>
    public string? LeadSpecificationHintText
    {
        get
        {
            var names = Barriers.Where(b => b.HasLeadSpecificationHint).Select(b => b.Name.TextOr("Unnamed barrier")).ToList();
            return names.Count == 0 ? null : $"{string.Join(", ", names)}: {LeadSpecification.Hint}";
        }
    }
}
