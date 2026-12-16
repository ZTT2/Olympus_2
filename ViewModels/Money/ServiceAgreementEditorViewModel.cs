using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>What a line covers, as a choice: every unit, one modality or one unit.</summary>
public sealed record CoverChoice(AgreementScope Scope, string? Modality, int? UnitId, string Label)
{
    public override string ToString() => Label;
}

/// <summary>What one price pays for, as a choice.</summary>
public sealed record PerChoice(PricePer Per, string Label)
{
    public static IReadOnlyList<PerChoice> All { get; } = [new(PricePer.Test, "per test"), new(PricePer.Visit, "per visit"), new(PricePer.Year, "per year")];
    public override string ToString() => Label;
}

/// <summary>One line of the agreement in the editor, with its price.</summary>
public sealed partial class AgreementLineItem(string key, IReadOnlyList<CoverChoice> covers) : ObservableObject
{
    public string Key { get; } = key;
    public IReadOnlyList<CoverChoice> Covers { get; } = covers;
    public IReadOnlyList<PerChoice> Pers => PerChoice.All;

    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private CoverChoice? _cover = covers[0];
    [ObservableProperty] private string _times = "1";
    [ObservableProperty] private PerChoice? _per = PerChoice.All[0];
    [ObservableProperty] private string _price = string.Empty;
    [ObservableProperty] private bool _noTax;
}

/// <summary>Add or edit a service agreement (Q30): the client, the dates, and what is included, how often and for which price.</summary>
public sealed partial class ServiceAgreementEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ServiceAgreement? _opened;
    private readonly List<Units> _units = EquipmentManager.GetUnits().Where(u => u.id is not null && u.RetiredDate is null).ToList();
    private readonly Dictionary<int, string> _siteNames = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);

    public ServiceAgreementEditorViewModel(DialogManager dialog, ServiceAgreement? agreement)
    {
        (_dialog, _opened) = (dialog, agreement);
        var prices = agreement is null ? null : ServiceAgreements.Prices(agreement.Id);
        var clients = MoneyClient.All();
        _client = agreement is null ? clients.FirstOrDefault() : clients.FirstOrDefault(c => c.SiteId == agreement.SiteId && c.HealthSystemId == agreement.HealthSystemId);
        // An archived client is no choice, but its agreement still opens.
        if (agreement is not null && _client is null) clients.Insert(0, _client = new MoneyClient(agreement.SiteId, agreement.HealthSystemId, agreement.ClientName, null));
        Clients = clients;
        var today = DateTime.Today;
        (_agreementTitle, _start, _end, _renews) = (agreement?.Title ?? "Service agreement", agreement?.Start ?? today, agreement?.End ?? today.AddYears(1).AddDays(-1), agreement?.Renews ?? true);
        (_noticeDays, _reference, _notes) = ((agreement?.NoticeDays ?? ServiceAgreement.DefaultNoticeDays).ToString(CultureInfo.CurrentCulture), agreement?.Reference ?? string.Empty, agreement?.Notes ?? string.Empty);
        _currency = prices?.Currency ?? MoneySettings.Load().Currency;
        foreach (var line in agreement?.Lines ?? [])
        {
            var covers = CoversOf(line);
            var price = prices?.For(line.Key);
            Lines.Add(new AgreementLineItem(line.Key, covers)
            {
                Description = line.Description, Times = line.TimesPerYear?.ToString(CultureInfo.CurrentCulture) ?? string.Empty, Per = PerChoice.All.First(p => p.Per == line.Per), NoTax = price?.NoTax ?? false,
                Cover = covers.First(c => c.Scope == line.Scope && c.UnitId == line.UnitId && string.Equals(c.Modality, line.Modality, StringComparison.OrdinalIgnoreCase)),
                Price = price is null ? string.Empty : MoneyText.Plain(price.Price)
            });
        }

        if (agreement is null) AddLine();
    }

    public string Title => _opened is null ? "Add Service Agreement" : "Edit Service Agreement";
    public string Lead => "What the client's agreement includes, how often, and when it renews. Physicists see it without the prices.";
    public IReadOnlyList<MoneyClient> Clients { get; }
    public bool CanChooseClient => _opened is null;
    public IReadOnlyList<string> Currencies => MoneySettings.Currencies.Append(Currency ?? "USD").Distinct().ToList();
    public ObservableCollection<AgreementLineItem> Lines { get; } = [];

    [ObservableProperty] private MoneyClient? _client;
    [ObservableProperty] private string _agreementTitle;
    [ObservableProperty] private DateTime? _start;
    [ObservableProperty] private DateTime? _end;
    [ObservableProperty] private bool _renews;
    [ObservableProperty] private string _noticeDays;
    [ObservableProperty] private string _reference;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string? _currency;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The saved agreement; null until then.</summary>
    public int? SavedId { get; private set; }

    /// <summary>Another client has other units: lines for one unit go back to every unit.</summary>
    partial void OnClientChanged(MoneyClient? value)
    {
        var old = Lines.ToList();
        Lines.Clear();
        var covers = CoversOf(null);
        foreach (var line in old)
            Lines.Add(new AgreementLineItem(line.Key, covers)
            {
                Description = line.Description, Times = line.Times, Per = line.Per, Price = line.Price, NoTax = line.NoTax,
                Cover = covers.FirstOrDefault(c => c.Scope == line.Cover?.Scope && c.Modality == line.Cover.Modality && c.UnitId == line.Cover.UnitId) ?? covers[0]
            });
    }

    /// <summary>The choices for the client's units. What a saved line names stays a choice, also when the unit is retired or gone.</summary>
    private List<CoverChoice> CoversOf(AgreementLine? saved)
    {
        var sites = Client?.SiteIds() ?? [];
        var units = _units.Where(u => u.SiteID is { } s && sites.Contains(s)).ToList();
        string Label(Units u) => string.Join(" · ", new[] { sites.Count > 1 ? _siteNames.GetValueOrDefault(u.SiteID!.Value) : null, Units.MakeModelLabel(u), u.Room, u.SerialNumber is { Length: > 0 } n ? $"S/N {n}" : null }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var modalities = units.Select(u => u.Modality).Concat(ModalityGroup.All.Select(g => g.Name)).OfType<string>().Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);
        List<CoverChoice> choices = [new(AgreementScope.Any, null, null, "Every unit"), .. modalities.Select(m => new CoverChoice(AgreementScope.Modality, m, null, $"All {m} units")),
            .. units.Select(u => new CoverChoice(AgreementScope.Unit, null, u.id, Label(u))).OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase)];
        if (saved is not null && !choices.Any(c => c.Scope == saved.Scope && c.UnitId == saved.UnitId && string.Equals(c.Modality, saved.Modality, StringComparison.OrdinalIgnoreCase)))
            choices.Add(new CoverChoice(saved.Scope, saved.Modality, saved.UnitId, saved.Scope == AgreementScope.Unit ? "A unit that is no longer in use" : $"All {saved.Modality} units"));
        return choices;
    }

    [RelayCommand]
    private void AddLine() => Lines.Add(new AgreementLineItem(AgreementLine.NewKey(), CoversOf(null)));

    [RelayCommand]
    private void RemoveLine(AgreementLineItem? line)
    {
        if (line is not null) Lines.Remove(line);
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Attempt(() =>
        {
            if (Client is not { } client) throw new ArgumentException("Choose the client.");
            if (Start is not { } start || End is not { } end) throw new ArgumentException("Choose the first and the last day.");
            if (!int.TryParse(NoticeDays.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var notice)) throw new ArgumentException("Type the notice period as a whole number of days.");
            var prices = new Dictionary<string, AgreementPrice>();
            var lines = new List<AgreementLine>();
            foreach (var item in Lines)
            {
                var name = item.Description.NullIfBlank()?.Trim() ?? throw new ArgumentException($"Line {lines.Count + 1}: type what is included.");
                int? times = item.Times.NullIfBlank() is not { } typed ? null
                    : int.TryParse(typed.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var n) && n > 0 ? n : throw new ArgumentException($"{name}: type the times a year as a whole number, or leave it empty for \"as needed\".");
                var cover = item.Cover ?? item.Covers[0];
                lines.Add(new AgreementLine(item.Key, name, cover.Scope, cover.Modality, cover.UnitId, times, item.Per?.Per ?? PricePer.Test));
                if (item.Price.NullIfBlank() is not { } price) continue;
                prices[item.Key] = new AgreementPrice(MoneyText.Read(price) ?? throw new ArgumentException($"{name}: type the price as a number with at most 4 decimals."), item.NoTax);
            }

            SavedId = ServiceAgreements.Save(new ServiceAgreement(_opened?.Id ?? 0, AgreementTitle.Trim(), client.SiteId, client.HealthSystemId, start, end, Renews, notice, Reference.NullIfBlank(), Notes.NullIfBlank(), lines,
                client.Name), Currency ?? "USD", prices, _opened);
        }, "Could not save the agreement.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, ServiceAgreement? agreement, Action<int> saved)
    {
        UnitTabDialogs.Ensure<ServiceAgreementEditorView, ServiceAgreementEditorViewModel>(dialog);
        var editor = new ServiceAgreementEditorViewModel(dialog, agreement);
        dialog.CreateDialog(editor).WithSuccessCallback(_ => saved(editor.SavedId!.Value)).Show();
    }
}
