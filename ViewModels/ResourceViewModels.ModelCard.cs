using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Print Model Card (RES.16): the selected reference model as a one-page PDF on the practice letterhead; Compare Models (RES.02):
/// it beside the other models of the tab.
/// </summary>
public partial class ModalityResourcesViewModel
{
    /// <summary>Share with Sites (RES.14): which client sites can read the selected document.</summary>
    [RelayCommand]
    private void ShareDocument()
    {
        if (!CanChange || SelectedResource is not { Id: { } id } document) return;
        _ = Loading.Run("the sites", () => (Sites: EquipmentManager.GetAllSites(), Shared: Olympus_2.Models.Documents.DocumentShares.SitesOf(id)), read =>
            _page.Dialog.CreateDialog(new ShareDocumentViewModel(_page.Dialog, document, read.Sites, read.Shared)).Dismissible().Show());
    }

    [RelayCommand]
    private void CompareModels()
    {
        if (SelectedModel is not { } model) return;
        _page.Dialog.CreateDialog(new CompareModelsViewModel(_page.Dialog, model, Models.ToList())).Dismissible().Show();
    }

    [RelayCommand]
    private Task PrintModelCard(Control? anchor)
    {
        if (SelectedModel is not { } model) return Task.CompletedTask;
        var units = _page.Usage.CountOf(model);
        return TryAsync("Print Model Card", async () =>
        {
            var card = ModelCard.For(model, units, PracticeBrandManager.LoadLetterhead(), DateTime.Now);
            var saved = await ExportService.SaveAsync(anchor, "Save model card", ModelCardService.FileName(card), ExportService.PdfFile,
                () => Task.Run(() => ModelCardService.GeneratePdf(card)));
            if (saved is not null) NotifyUser("Print Model Card", $"Model card saved: {saved}");
        }, failure: "Could not make the model card.");
    }
}
