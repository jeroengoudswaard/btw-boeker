using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BtwBoeker.Application.Bank;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Bank;
using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.App.ViewModels.Boekhouding;

/// <summary>Subtabbladen Bank en Boekingsregels.</summary>
public sealed partial class BoekhoudingViewModel
{
    private BankDienst? _bankdienst;
    private bool _mutatieWordtGezet;

    private BankDienst Bankdienst => _bankdienst ??= new BankDienst(_sessie, _tijd);

    public Verzameling<MutatieRegel> Mutaties { get; } = [];

    public ObservableCollection<BoekingsregelRegel> Boekingsregels { get; } = [];

    public IReadOnlyList<MutatieFilterKeuze> Bankfilters { get; } =
    [
        new(MutatieFilter.TeVerwerken, "Te verwerken"), new(MutatieFilter.Concept, "Concept"), new(MutatieFilter.Geboekt, "Geboekt"), new(MutatieFilter.Alle, "Alle"),
    ];

    public IReadOnlyList<Richting> Richtingen { get; } = Enum.GetValues<Richting>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeeftMeerdereBankrekeningen))]
    public partial IReadOnlyList<Dagboek> Bankrekeningen { get; private set; } = [];

    /// <summary>De keuze van de bankrekening alleen als er meer dan één is.</summary>
    public bool HeeftMeerdereBankrekeningen => Bankrekeningen.Count > 1;

    /// <summary>De knop toont hoeveel er te doen is.</summary>
    public string ConceptenBoekenTekst => $"{Woorden["Knop.ConceptenBoeken"]} ({AantalConceptAlleRekeningen})";

    public string RegelsToepassenTekst => $"Regels _toepassen ({AantalTeVerwerken})";

    [ObservableProperty]
    public partial Dagboek? GekozenBankrekening { get; set; }

    [ObservableProperty]
    public partial MutatieFilter Bankfilter { get; set; }

    [ObservableProperty]
    public partial MutatieRegel? GeselecteerdeMutatie { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Grootboekrekening> Toewijsrekeningen { get; private set; } = [];

    [ObservableProperty]
    public partial Grootboekrekening? ToewijsRekening { get; set; }

    [ObservableProperty]
    public partial string ToewijsOmschrijving { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RegelsToepassenTekst))]
    public partial int AantalTeVerwerken { get; private set; }

    [ObservableProperty]
    public partial int AantalConcept { get; private set; }

    /// <summary><i>Concepten boeken</i> boekt alle concepten, dus de knop toont dit aantal en niet dat van de gekozen bankrekening.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConceptenBoekenTekst), nameof(IsBoekenBijBankZichtbaar))]
    public partial int AantalConceptAlleRekeningen { get; private set; }

    /// <summary>Eerst alles indelen, dan pas boeken: zo is er op deze pagina steeds één volgende stap.</summary>
    public bool IsBoekenBijBankZichtbaar => AantalConceptAlleRekeningen > 0 && TeVerwerkenPerRekening.Count == 0;

    /// <summary>Per bankrekening (dagboek-Id) het aantal te verwerken; de keuzelijst toont het achter de naam.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBoekenBijBankZichtbaar))]
    public partial IReadOnlyDictionary<int, int> TeVerwerkenPerRekening { get; private set; } = new Dictionary<int, int>();

    [ObservableProperty]
    public partial string Banksaldotekst { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBankAangesloten { get; private set; } = true;

    [ObservableProperty]
    public partial bool HeeftBankrekeningen { get; private set; }

    [ObservableProperty]
    public partial BoekingsregelRegel? GeselecteerdeRegel { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TransactiecodeKeuze> Transactiecodekeuzes { get; private set; } = [];

    // ---- Inlezen -----------------------------------------------------------------------------

    /// <summary>Bestand › Importeren › Bankafschrift (CAMT.053)…</summary>
    [RelayCommand]
    private async Task BankInlezenAsync()
    {
        if (_stand is null || !IsIngericht)
        {
            _dialogen.ToonInformatie("Bankafschrift inlezen", "Richt eerst de boekhouding in (kies Beginnen voor een vakantiehuis).");
            return;
        }

        if (_dialogen.KiesCamtBestanden() is not { Count: > 0 } paden)
        {
            return;
        }

        var wizard = new BankImportViewModel(Bankdienst, _stand, Soort, paden);
        _dialogen.ToonBankImport(wizard);
        if (!wizard.IsKlaar || wizard.Resultaat is not { } resultaat)
        {
            return;
        }

        ShellLog.BankafschriftIngelezen(_logger, Soort.ToString(), resultaat.Nieuw, resultaat.Herkend, resultaat.Werkvoorraad);
        await VoerUitAsync(async () =>
        {
            await HerlaadAsync(Editor?.Id);
            Subtab = BoekhoudingSubtab.Bank;
            Melding = wizard.Samenvatting;
        }, "De boekhouding kon niet worden geladen.");
    }

    // ---- Werkvoorraad -------------------------------------------------------------------------

    private bool KanToewijzen() => !IsBezig && GeselecteerdeMutatie is { IsTeVerwerken: true } && ToewijsRekening is not null && ToewijsBtw is not null;

    [RelayCommand(CanExecute = nameof(KanToewijzen))]
    private Task ToewijzenAsync()
    {
        var mutatie = GeselecteerdeMutatie!;
        var rekening = ToewijsRekening!;
        var btw = ToewijsBtw!.Percentage;
        var volgende = Mutaties.SkipWhile(m => m.Id != mutatie.Id).Skip(1).FirstOrDefault()?.Id;
        return VoerUitAsync(async () =>
        {
            if (btw is > 0)
            {
                await _dienst.ZorgVoorRekeningenAsync(Soort, [Domain.Financien.Btw.BtwRegels.RolVoor(Domain.Financien.Btw.BtwRegels.SoortVoor(rekening))]);
            }

            await Bankdienst.WijsToeAsync(Soort, mutatie.Id, rekening.Id, string.IsNullOrWhiteSpace(ToewijsOmschrijving) ? null : ToewijsOmschrijving, btw);
            await HerlaadAsync(Editor?.Id);
            KiesMutatie(volgende);
        }, null);
    }

    /// <summary>
    /// Ctrl+B: alle concepten boeken na controle, ook die niet van de bank komen (besluit 52). Wat openstaat wordt eerst bewaard,
    /// want een geboekte boeking is niet meer te wijzigen; klopt het nog niet, dan wordt er niets geboekt.
    /// </summary>
    [RelayCommand]
    private async Task ConceptenBoekenAsync()
    {
        var isGewijzigd = HeeftOnopgeslagenWijzigingen;
        var reden = Editor is { IsGewijzigd: true } editor ? editor.Boekmelding : EenvoudigeBoeking is { IsGewijzigd: true } boeking ? boeking.Fout : null;
        if (reden is not null)
        {
            Foutmelding = $"Er is niets geboekt. Maak eerst de boeking af die openstaat: {reden}";
            return;
        }

        var aantal = (_stand?.Posten.Count(p => !p.IsGeboekt) ?? 0)
            + (Editor is { IsGewijzigd: true, Id: null } || EenvoudigeBoeking is { IsGewijzigd: true } ? 1 : 0);
        if (aantal == 0)
        {
            Melding = Woorden["Melding.GeenBankconcepten"];
            return;
        }

        if (!_dialogen.Bevestig("Concepten boeken",
                string.Create(CultureInfo.CurrentCulture, $"{(isGewijzigd ? "Uw wijzigingen worden eerst bewaard. " : string.Empty)}Wilt u {aantal} {(aantal == 1 ? "concept" : "concepten")} boeken? Een geboekte boeking kan alleen nog worden teruggedraaid.")))
        {
            return;
        }

        if (isGewijzigd && !await BewaarAsync())
        {
            Foutmelding ??= "Er is niets geboekt: nog niet alles kon worden opgeslagen.";
            return;
        }

        await VoerUitAsync(async () =>
        {
            var uitkomst = await Bankdienst.BoekAllesAsync(Soort);
            await HerlaadAsync(Editor?.Id);
            Melding = $"{Woorden.Aantal(uitkomst.Aantal, "Post", "Posten")} {Woorden["Melding.Geboekt"]}.";
            if (uitkomst.Fouten.Count > 0)
            {
                Foutmelding = string.Create(CultureInfo.CurrentCulture, $"{uitkomst.Fouten.Count} niet geboekt; bijvoorbeeld {uitkomst.Fouten[0]}");
            }
        }, null);
    }

    [RelayCommand]
    private Task PasRegelsToeAsync() =>
        VoerUitAsync(async () =>
        {
            var aantal = await Bankdienst.PasRegelsToeAsync(Soort);
            await HerlaadAsync(Editor?.Id);
            Melding = string.Create(CultureInfo.CurrentCulture, $"{aantal} {(aantal == 1 ? "transactie" : "transacties")} uit de werkvoorraad herkend.");
        }, null);

    /// <summary>"Regel maken van deze boeking": een nieuwe boekingsregel met tegen-IBAN en richting van de transactie.</summary>
    [RelayCommand]
    private void RegelMaken()
    {
        if (GeselecteerdeMutatie is not { } regel)
        {
            return;
        }

        var mutatie = regel.Mutatie;
        var rekening = ToewijsRekening ?? Rekeningvan(mutatie);
        var nieuw = new BoekingsregelRegel(null, rekening, BoekingsregelVoorwaarden.Van(mutatie))
        {
            Woorden = Woorden,
            Naam = mutatie.Tegennaam ?? mutatie.Code.Omschrijving,
            GekozenBtwtarief = BoekingsregelRegel.Btwtarieven.First(t => t.Percentage == (mutatie.PostId is null ? ToewijsBtw?.Percentage : Btwvan(mutatie))),
        };
        VoegRegelToe(nieuw);
    }

    private Grootboekrekening? Rekeningvan(Bankmutatie mutatie) => Tegenregelvan(mutatie)?.Rekening;

    /// <summary>Het tarief waarmee de transactie is geboekt; <c>null</c> is geen btw.</summary>
    private int? Btwvan(Bankmutatie mutatie) => Tegenregelvan(mutatie)?.Btw is { HeeftBtw: true } btw ? btw.Percentage : null;

    private Journaalregel? Tegenregelvan(Bankmutatie mutatie)
    {
        var bank = mutatie.Dagboek.Rekening;
        return mutatie.PostId is { } id && _stand?.Posten.FirstOrDefault(p => p.Id == id) is { } post
            ? post.Regels.FirstOrDefault(r => bank is null || r.Rekening.Id != bank.Id)
            : null;
    }

    partial void OnGekozenBankrekeningChanged(Dagboek? value) => ToonMutaties(GeselecteerdeMutatie?.Id);

    partial void OnBankfilterChanged(MutatieFilter value) => ToonMutaties(GeselecteerdeMutatie?.Id);

    partial void OnGeselecteerdeMutatieChanged(MutatieRegel? value)
    {
        ToewijzenCommand.NotifyCanExecuteChanged();
        MeldDetail();
        if (_mutatieWordtGezet)
        {
            return;
        }

        ToewijsRekening = value is null ? null : Rekeningvan(value.Mutatie);
        ToewijsOmschrijving = string.Empty;
    }

    partial void OnToewijsRekeningChanged(Grootboekrekening? value)
    {
        StelToewijsBtwVoor();
        ToewijzenCommand.NotifyCanExecuteChanged();
        MeldStatus();
    }

    private void LaadBank()
    {
        if (_stand is null)
        {
            return;
        }

        var gekozen = GekozenBankrekening?.Id;
        Bankrekeningen = [.. _stand.Dagboeken.Where(d => d.Soort == DagboekSoort.Bank).OrderBy(d => d.Code, StringComparer.Ordinal)];
        HeeftBankrekeningen = Bankrekeningen.Count > 0;
        Toewijsrekeningen = [.. _stand.Rekeningen.Where(r => r.IsActief).OrderBy(r => r.Nummer)];
        Transactiecodekeuzes = [.. _stand.Bankmutaties
            .SelectMany(m => new[] { (Code: m.Code.Iso, m.Code.Omschrijving), (Code: m.Code.EigenSleutel, m.Code.Omschrijving) })
            .Where(c => c.Code is not null)
            .DistinctBy(c => c.Code)
            .OrderBy(c => c.Code, StringComparer.Ordinal)
            .Select(c => new TransactiecodeKeuze(c.Code!, c.Omschrijving))];
        _mutatieWordtGezet = true;
        try
        {
            GekozenBankrekening = Bankrekeningen.FirstOrDefault(d => d.Id == gekozen) ?? (Bankrekeningen.Count > 0 ? Bankrekeningen[0] : null);
        }
        finally
        {
            _mutatieWordtGezet = false;
        }

        ToonMutaties(GeselecteerdeMutatie?.Id);
        LaadRegels();
    }

    private void ToonMutaties(Guid? selectie)
    {
        if (_stand is null)
        {
            return;
        }

        var dagboek = GekozenBankrekening;
        var alle = _stand.Bankmutaties
            .Where(m => dagboek is not null && (m.Dagboek.Id == dagboek.Id || ReferenceEquals(m.Dagboek, dagboek)))
            .Select(m =>
            {
                var status = Bankoverzicht.Status(_stand, m);
                var post = m.PostId is { } id ? _stand.Posten.FirstOrDefault(p => p.Id == id) : null;
                return new MutatieRegel(m, status, post?.IsGeboekt == true ? post.Nummer : null);
            })
            .ToList();
        AantalTeVerwerken = alle.Count(m => m.Statuswaarde == MutatieStatus.TeVerwerken);
        TeVerwerkenPerRekening = _stand.Bankmutaties
            .Where(m => Bankoverzicht.Status(_stand, m) == MutatieStatus.TeVerwerken)
            .GroupBy(m => m.Dagboek.Id)
            .ToDictionary(g => g.Key, g => g.Count());
        AantalConcept = alle.Count(m => m.Statuswaarde == MutatieStatus.Concept);
        AantalConceptAlleRekeningen = _stand.Posten.Count(p => !p.IsGeboekt); // zelfde telling als ConceptenBoekenAsync
        var zichtbaar = alle
            .Where(m => Bankfilter switch
            {
                MutatieFilter.TeVerwerken => m.Statuswaarde == MutatieStatus.TeVerwerken,
                MutatieFilter.Concept => m.Statuswaarde == MutatieStatus.Concept,
                MutatieFilter.Geboekt => m.Statuswaarde == MutatieStatus.Geboekt,
                _ => true,
            })
            .OrderBy(m => m.DatumWaarde).ThenBy(m => m.Mutatie.Sleutel, StringComparer.Ordinal);
        Mutaties.Vervang(zichtbaar);

        KiesMutatie(selectie);
        if (dagboek is null)
        {
            Banksaldotekst = string.Empty;
            IsBankAangesloten = true;
            return;
        }

        // Besluit 38: het saldo als één getal; een verschil met de boekhouding alleen als ⚠ met de oorzaak.
        var saldi = Bankoverzicht.Saldi(_stand, dagboek);
        IsBankAangesloten = saldi.IsAangesloten;
        Banksaldotekst = saldi.Bank is { } bank
            ? $"Saldo {new Bedrag(bank)} · afschrift {Weergave.Datum(saldi.Datum)}"
            : "Nog geen afschriften ingelezen.";
        // Besluit 55: zolang er transacties wachten is een verschil normaal; pas daarna is het een waarschuwing.
        Bankverschiltekst = saldi.Bank is { } metAfschrift && !saldi.IsAangesloten && AantalTeVerwerken == 0
            ? $"⚠ De boekhouding wijkt {new Bedrag(Math.Abs(metAfschrift - saldi.MetConcepten))} af van de bank."
            : null;
    }

    /// <summary>Alleen bij een verschil tussen bank en boekhouding, met de oorzaak die de gebruiker kan oplossen.</summary>
    [ObservableProperty]
    public partial string? Bankverschiltekst { get; private set; }

    private void KiesMutatie(Guid? id)
    {
        // Besluit 38: geen vanzelf gekozen eerste regel; het detail opent pas bij een keuze.
        GeselecteerdeMutatie = Mutaties.FirstOrDefault(m => m.Id == id);
    }

    // ---- Boekingsregels ----------------------------------------------------------------------

    [RelayCommand]
    private void NieuweRegel() => VoegRegelToe(new BoekingsregelRegel(null, null) { Woorden = Woorden });

    private void VoegRegelToe(BoekingsregelRegel regel)
    {
        regel.Rekeningen = Toewijsrekeningen;
        regel.PropertyChanged += RegelGewijzigd;
        Boekingsregels.Add(regel);
        GeselecteerdeRegel = regel;
        Subtab = BoekhoudingSubtab.Boekingsregels;
        CommandsVernieuwen();
    }

    private bool KanRegelVerplaatsen() => !IsBezig && GeselecteerdeRegel is { IsNieuw: false } && !Boekingsregels.Any(r => r.IsGewijzigd);

    /// <summary>Alt+↑.</summary>
    [RelayCommand(CanExecute = nameof(KanRegelVerplaatsen))]
    private Task RegelOmhoogAsync() => VerplaatsAsync(-1);

    /// <summary>Alt+↓.</summary>
    [RelayCommand(CanExecute = nameof(KanRegelVerplaatsen))]
    private Task RegelOmlaagAsync() => VerplaatsAsync(1);

    private Task VerplaatsAsync(int stap)
    {
        var id = GeselecteerdeRegel!.Id!.Value;
        return VoerUitAsync(async () =>
        {
            await Bankdienst.VerplaatsRegelAsync(Soort, id, stap);
            await HerlaadAsync(Editor?.Id);
            GeselecteerdeRegel = Boekingsregels.FirstOrDefault(r => r.Id == id);
        }, null);
    }

    [RelayCommand]
    private async Task VerwijderRegelAsync()
    {
        if (GeselecteerdeRegel is not { } regel)
        {
            return;
        }

        if (regel.IsNieuw)
        {
            regel.PropertyChanged -= RegelGewijzigd;
            Boekingsregels.Remove(regel);
            CommandsVernieuwen();
            return;
        }

        if (!_dialogen.Bevestig("Boekingsregel verwijderen", $"Wilt u de regel \"{regel.Naam}\" verwijderen? Al gemaakte boekingen blijven bestaan."))
        {
            return;
        }

        await VoerUitAsync(async () =>
        {
            await Bankdienst.VerwijderRegelAsync(Soort, regel.Id!.Value);
            await HerlaadAsync(Editor?.Id);
        }, null);
    }

    /// <summary>Niet-opgeslagen regels die de lopende Ctrl+S overleven; alleen gevuld tijdens <see cref="BewaarAsync"/>.</summary>
    private List<BoekingsregelRegel> _halveRegels = [];

    private void LaadRegels()
    {
        foreach (var regel in Boekingsregels)
        {
            regel.PropertyChanged -= RegelGewijzigd;
        }

        var gekozen = GeselecteerdeRegel;
        Boekingsregels.Clear();
        foreach (var regel in _stand!.Boekingsregels.OrderBy(r => r.Volgorde).ThenBy(r => r.Id))
        {
            var rij = _halveRegels.Find(r => r.Id == regel.Id)
                ?? new BoekingsregelRegel(regel, Toewijsrekeningen.FirstOrDefault(r => r.Id == regel.Rekening.Id) ?? regel.Rekening) { Woorden = Woorden };
            VoegGeladenRegelToe(rij);
        }

        foreach (var nieuw in _halveRegels.Where(r => r.IsNieuw))
        {
            VoegGeladenRegelToe(nieuw);
        }

        GeselecteerdeRegel = Boekingsregels.FirstOrDefault(r => ReferenceEquals(r, gekozen) || (!r.IsNieuw && r.Id == gekozen?.Id));
    }

    private void VoegGeladenRegelToe(BoekingsregelRegel rij)
    {
        // Een behouden regel wijst nog naar een object uit de vorige stand; de keuzelijst toont alleen objecten uit zijn eigen lijst.
        rij.Rekeningen = Toewijsrekeningen;
        if (rij.GekozenRekening is { } rekening && Toewijsrekeningen.FirstOrDefault(r => r.Id == rekening.Id) is { } actueel)
        {
            rij.GekozenRekening = actueel;
        }

        rij.PropertyChanged += RegelGewijzigd;
        Boekingsregels.Add(rij);
    }

    private void RegelGewijzigd(object? sender, PropertyChangedEventArgs e) => CommandsVernieuwen();

    partial void OnGeselecteerdeRegelChanged(BoekingsregelRegel? value)
    {
        CommandsVernieuwen();
        MeldDetail();
    }

    /// <returns>Het aantal bewaarde regels.</returns>
    private async Task<int> BewaarRegelsAsync()
    {
        var bewaren = Boekingsregels.Where(r => r.IsGewijzigd && r.Fout is null).ToList();
        foreach (var regel in bewaren)
        {
            await Bankdienst.BewaarRegelAsync(Soort, regel.Invoer);
        }

        return bewaren.Count;
    }

    private void BankCommandsVernieuwen()
    {
        ToewijzenCommand.NotifyCanExecuteChanged();
        RegelOmhoogCommand.NotifyCanExecuteChanged();
        RegelOmlaagCommand.NotifyCanExecuteChanged();
    }
}
