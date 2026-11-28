using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingVerificationEditorViewModel
{
    // ------------------------------------------------------------------ saving, signing, amending

    /// <summary>The first field that isn't a number, or another reason the verification can't be saved.</summary>
    private string? InputProblem()
    {
        foreach (var (name, text) in new[]
                 {
                     ("background", BackgroundText), ("reference tolerance", TolerancePercentText), ("pass percentage", PassPercentText),
                     ("kVp", XrayKvpText), ("mAs", XrayMasText)
                 })
        {
            VerificationText.Parse(text, out var valid);
            if (!valid) return $"The {name} \"{text}\" isn't a number.";
        }

        if (VerificationText.Parse(PassPercentText) is { } pass && pass is <= 0 or > 100)
            return "The pass percentage must be between 0 and 100.";
        if (Date is null) return "Choose the survey date.";
        return Barriers.SelectMany(b => b.Points).Select(p => p.InvalidField()).FirstOrDefault(p => p is not null) ??
               Barriers.Select(b => b.InvalidField()).FirstOrDefault(p => p is not null);
    }

    [RelayCommand]
    private void SaveDraft() => Save(VerificationStatuses.Draft);

    [RelayCommand]
    private void Complete() => Save(VerificationStatuses.Complete);

    /// <summary>
    /// Ctrl+S (the view's <c>DialogKeys.SaveCommand</c>): saves the amendment while amending, else a draft when a
    /// draft may be saved. Never completes or signs.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveShortcut))]
    private void SaveShortcut()
    {
        if (IsAmending) SaveAmendment();
        else if (CanSaveDraft) Save(VerificationStatuses.Draft);
    }

    private bool CanSaveShortcut() => IsAmending || CanSaveDraft;

    [RelayCommand]
    private void SaveAmendment()
    {
        if (string.IsNullOrWhiteSpace(AmendmentReason))
        {
            ValidationMessage = "Give a reason for the amendment.";
            return;
        }

        Save(VerificationStatuses.Signed);
    }

    /// <summary>Saves with the given status; returns true when it was stored.</summary>
    public bool Save(string status)
    {
        ValidationMessage = null;
        InfoMessage = null;
        if (!IsEditable) return false;
        if (InputProblem() is { } problem)
        {
            ValidationMessage = problem;
            return false;
        }

        Recalculate();
        var previousStatus = _v.Status;
        _v.Status = IsSigned ? VerificationStatuses.Signed : status;
        _v.AmendmentReason = IsSigned ? AmendmentReason?.Trim() : null;
        var failed = 0;
        var notPlaced = 0;
        ValidationMessage = Attempt(() =>
        {
            notPlaced = ShieldingVerificationManager.Save(_v);
            failed = _v.IsComplete ? _v.Barriers.Count(b => b.Result == VerificationResults.Fail) : 0;
        }, "Could not save the verification.");
        if (ValidationMessage is not null)
        {
            _v.Status = previousStatus;
            return false;
        }

        HasSaved = true;
        IsNew = false;
        _context.Imported.Clear();
        var stored = _v.Id is { } id ? ShieldingVerificationManager.Get(id) : null;
        var wasAmending = IsAmending;
        IsAmending = false;
        if (stored is not null) Load(stored);
        IsDirty = false;
        InfoMessage = wasAmending ? $"Amendment saved as version {_v.Version.ToString(CultureInfo.CurrentCulture)}."
            : status == VerificationStatuses.Draft ? "Draft saved."
            : failed > 0 ? $"Completed: {_v.Result}. {failed.Plural("failed barrier")} added to Follow-ups. Sign it when you're ready."
            : $"Completed: {_v.Result}. Sign it when you're ready.";
        if (notPlaced > 0)
            InfoMessage += $" {notPlaced.Plural("photo")} couldn't be moved into this verification's folder; {(notPlaced == 1 ? "it is" : "they are")} kept and moved at the next save.";
        RaiseStateChanged();
        return true;
    }

    [RelayCommand]
    private void Sign()
    {
        ValidationMessage = null;
        if (!CanSign || _v.Id is not { } id)
        {
            ValidationMessage = IsDirty ? "Save your changes before signing." : "Complete the verification before signing it.";
            return;
        }

        var signer = new SignTestViewModel(Dialog, "Sign Shielding Verification",
            $"{_design.Name} · {_v.DateDisplay} · {_v.Result}", _v.Surveyor,
            (by, credentials) => ShieldingVerificationManager.Sign(id, by, credentials, DateTime.UtcNow));
        Dialog.CreateDialog(signer)
            .WithSuccessCallback(_ => Signed())
            .Dismissible()
            .Show();
    }

    /// <summary>After signing: reload the locked verification.</summary>
    public void Signed()
    {
        HasSaved = true;
        if (_v.Id is { } id && ShieldingVerificationManager.Get(id) is { } stored) Load(stored);
        InfoMessage = "Signed and locked. Later changes need an amendment with a reason.";
    }

    [RelayCommand]
    private void Amend()
    {
        if (!CanAmend) return;
        IsAmending = true;
        RaiseStateChanged();
        InfoMessage = $"Amending version {_v.Version.ToString(CultureInfo.CurrentCulture)}: give a reason, make the changes, then Save Amendment.";
    }

    [RelayCommand]
    private void CancelAmendment()
    {
        IsAmending = false;
        ValidationMessage = null;
        if (_v.Id is { } id && ShieldingVerificationManager.Get(id) is { } stored) Load(stored);
        InfoMessage = null;
    }

    [RelayCommand]
    private void Close()
    {
        if (IsDirty && IsEditable)
        {
            Dialog.CreateDialog("Discard unsaved changes?", "The changes since the last save will be lost.")
                .WithPrimaryButton("Discard", () =>
                {
                    Dialog.Close(true);
                    CloseNow();
                }, DialogButtonStyle.Destructive)
                .WithCancelButton("Keep Editing", () => Dialog.Close(false))
                .Dismissible()
                .Show();
            return;
        }

        CloseNow();
    }

    private void CloseNow()
    {
        DiscardUnsavedPhotos();
        _pageDialog.Close(this, new CloseDialogOptions { Success = HasSaved });
    }

    /// <summary>
    /// Deletes the files of photos added since the last save (the changes are being discarded) and the editor's
    /// staging folder. Files a stored photo still refers to are kept.
    /// </summary>
    public void DiscardUnsavedPhotos()
    {
        if (_context.Imported.Count > 0)
        {
            var stored = _v.Id is { } id ? ShieldingVerificationManager.Get(id)?.Photos.Select(p => p.FilePath).ToHashSet() : null;
            foreach (var path in _context.Imported.Where(p => stored is null || !stored.Contains(p)))
            {
                try
                {
                    if (GlobalConfig.ResolveAssetPath(path) is not { } file) continue;
                    if (GlobalConfig.IsUnder(file, VerificationPhotoStore.Root)) System.IO.File.Delete(file);
                    else LogService.Warn($"Did not delete discarded verification photo {file}: it is not in the verification photo folder");
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    LogService.Warn($"Could not delete discarded verification photo {path}", e);
                }
            }

            _context.Imported.Clear();
        }

        VerificationPhotoStore.DeleteStaging(_context.StagingSession, ShieldingVerificationManager.StagedPhotoFiles());
    }
}
