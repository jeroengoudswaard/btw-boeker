using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BtwBoeker.Application.Bank;
using BtwBoeker.Application.Bijlagen;
using BtwBoeker.Application.Boekhouding;

namespace BtwBoeker.App.ViewModels.Boekhouding;

/// <summary>
/// Besluiten 52 en 53: boeken zonder debet en credit, vanuit het journaal of vanaf een bon, en het herkennen van een betaling bij
/// de bank.
/// </summary>
public sealed partial class BoekhoudingViewModel
{
    /// <summary>De boeking die nu in gewone woorden wordt ingevuld; sluit de posteditor uit.</summary>
    [ObservableProperty]
    public partial EenvoudigeBoekingViewModel? EenvoudigeBoeking { get; private set; }

    partial void OnEenvoudigeBoekingChanged(EenvoudigeBoekingViewModel? oldValue, EenvoudigeBoekingViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= BoekingGewijzigd;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += BoekingGewijzigd;
        }

        CommandsVernieuwen();
        MeldDetail();
    }

    private void BoekingGewijzigd(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommandsVernieuwen();

    /// <summary>Ctrl+N en de knop <i>Nieuwe boeking</i>.</summary>
    [RelayCommand]
    private Task NieuweBoekingAsync() => ToonBoekingAsync(null);

    /// <summary>Besluit 53: een boeking van de gekozen bon, ingevuld met wat er op de bon staat.</summary>
    [RelayCommand]
    private Task BonBoekenAsync() => GeselecteerdeBon is { Fout: null } bon ? ToonBoekingAsync(bon) : Task.CompletedTask;

    private async Task ToonBoekingAsync(BonRegel? bon)
    {
        if (_stand is not { } stand || !IsIngericht || !BevestigVerwerpen())
        {
            return;
        }

        IReadOnlyList<(int, long)> btw = [];
        if (bon is not null)
        {
            try
            {
                btw = await Bijlagedienst.BtwbedragenAsync(Soort, bon.Id);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Data.Common.DbException)
            {
                ShellLog.Mislukt(_logger, ex, "Btw van de bon lezen"); // dan kiest de gebruiker zelf het tarief
            }
        }

        Subtab = BoekhoudingSubtab.Journaal;
        _selectieWordtGezet = true;
        GeselecteerdePost = null;
        _selectieWordtGezet = false;
        ToonEditor(null, nieuw: false);
        EenvoudigeBoeking = new EenvoudigeBoekingViewModel(stand, Vandaag, bon, btw);
    }

    /// <summary>Bewaart de boeking als concept; een bon hangt er meteen aan, en dan gaat het verder met de volgende bon.</summary>
    [RelayCommand]
    private Task BewaarBoekingAsync() => EenvoudigeBoeking is { KanBewaren: true } ? VoerUitAsync(async () =>
    {
        _halveRegels = [.. Boekingsregels.Where(r => r.IsGewijzigd)]; // die wachten op Ctrl+S
        try
        {
            Waarschuwing = await BewaarBoekingZonderMeldingAsync();
        }
        finally
        {
            _halveRegels = [];
        }
    }, null) : Task.CompletedTask;

    /// <returns>Een waarschuwing als de bon intussen is verwijderd, anders <c>null</c>.</returns>
    private async Task<string?> BewaarBoekingZonderMeldingAsync()
    {
        var boeking = EenvoudigeBoeking!;
        await _dienst.BewaarEenvoudigAsync(Soort, boeking.Boeking, boeking.Bon?.Id);
        EenvoudigeBoeking = null;
        await LaadAsync(null);
        Jaar = boeking.Datum!.Value.Year;
        if (boeking.Bon is not null)
        {
            Subtab = BoekhoudingSubtab.Postvak;
        }

        Melding = $"✓ {boeking.Omschrijving.Trim()} is bewaard als concept. Het telt mee zodra u het boekt.";
        return boeking.Bon is { } bon && _stand!.Bijlagen.All(b => b.Id != bon.Id)
            ? $"{boeking.Omschrijving.Trim()} is bewaard zonder bon, want de bon is intussen verwijderd."
            : null;
    }

    // ---- Bank: btw en betalingen ----------------------------------------------------------------------

    /// <summary>De btw bij het toewijzen; leeg zolang de app het niet weet, want btw vergeten kost geld.</summary>
    [ObservableProperty]
    public partial Btwtarief? ToewijsBtw { get; set; }

    partial void OnToewijsBtwChanged(Btwtarief? value)
    {
        ToewijzenCommand.NotifyCanExecuteChanged();
        MeldStatus();
    }

    private void StelToewijsBtwVoor() =>
        ToewijsBtw = _stand is { } stand && ToewijsRekening is { } rekening && Btwgewoonte.Voor(stand, rekening) is { IsBekend: true } gewoonte
            ? BoekingsregelRegel.Btwtarieven.First(t => t.Percentage == gewoonte.Percentage)
            : null;

    private Betalingvoorstel? Betaling =>
        _stand is { } stand && GeselecteerdeMutatie is { IsTeVerwerken: true } regel ? Betalingherkenning.Bepaal(stand, regel.Mutatie) : null;

    /// <summary>"Dit lijkt de betaling van …", of <c>null</c>.</summary>
    public string? Betalingtekst => Betaling is { } b ? $"Dit lijkt de {(GeselecteerdeMutatie!.Mutatie.IsBij ? "ontvangst" : "betaling")} van {b.Omschrijving} ({Weergave.Datum(b.Datum)})." : null;

    [RelayCommand]
    private Task BetalingKoppelenAsync()
    {
        if (Betaling is not { } betaling || GeselecteerdeMutatie is not { } mutatie)
        {
            return Task.CompletedTask;
        }

        var volgende = Mutaties.SkipWhile(m => m.Id != mutatie.Id).Skip(1).FirstOrDefault()?.Id;
        return VoerUitAsync(async () =>
        {
            await Bankdienst.WijsToeAsync(Soort, mutatie.Id, betaling.Tegenrekening.Id, $"Betaling {betaling.Omschrijving}");
            await LaadAsync(Editor?.Id);
            KiesMutatie(volgende);
        }, null);
    }

    /// <summary><i>Dit is privé</i>: de transactie heeft niets met het huisje te maken.</summary>
    [RelayCommand]
    private Task PriveAsync()
    {
        if (GeselecteerdeMutatie is not { IsTeVerwerken: true } mutatie)
        {
            return Task.CompletedTask;
        }

        var volgende = Mutaties.SkipWhile(m => m.Id != mutatie.Id).Skip(1).FirstOrDefault()?.Id;
        return VoerUitAsync(async () =>
        {
            await Bankdienst.WijsToeAanPriveAsync(Soort, mutatie.Id);
            await LaadAsync(Editor?.Id);
            KiesMutatie(volgende);
        }, null);
    }
}
