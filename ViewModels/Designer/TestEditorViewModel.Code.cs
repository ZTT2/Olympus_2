namespace Olympus_2.ViewModels;

/// <summary>The form's part of the Code view of Tests and Outline (redesign C1, stage 3).</summary>
public partial class TestEditorViewModel
{
    /// <summary>False for a checklist or informational test: the Code view offers no result and limit boxes for it.</summary>
    public bool CodeEditable => !Test.IsChecklist && !Test.IsInformational;

    /// <summary>"pass when result >=", or "&gt;" for an exclusive minimum.</summary>
    public string CodeMinText => Test.Limits?.MinExclusive == true ? "pass when result >" : "pass when result >=";

    /// <summary>"pass when result &lt;=", or "&lt;" for an exclusive maximum.</summary>
    public string CodeMaxText => Test.Limits?.MaxExclusive == true ? "pass when result <" : "pass when result <=";
}
