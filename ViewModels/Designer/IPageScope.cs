using System.Collections.Generic;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;
public sealed record ScopedPage(SuitePage Page, PageOrigin Origin);
public interface IPageScope
{
    bool IsLayer { get; }
    IReadOnlyList<ScopedPage> Pages { get; }
    SuitePage? BasePage(string id);
    void Write(string pageId, SuitePage? edited);
    IReadOnlyList<string> TestIds { get; }
}
