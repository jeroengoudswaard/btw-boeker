using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BtwBoeker.Application.Bijlagen;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.App.ViewModels.Boekhouding;

/// <summary>Kosten die van een inkomst zijn ingehouden, zoals commissie of schoonmaak.</summary>
public sealed partial class InhoudingRegel(BoekhoudingStand stand) : ObservableObject
{
    private BoekhoudingStand _stand = stand;

    public IReadOnlyList<Grootboekrekening> Rekeningen { get; private set; } = Kosten(stand);

    private static List<Grootboekrekening> Kosten(BoekhoudingStand stand) =>
        [.. stand.Rekeningen.Where(r => r.IsActief && r.Soort == RekeningSoort.Resultaat && r.Kant != ResultaatKant.Baten).OrderBy(r => r.Nummer)];

    /// <summary>Na opnieuw laden: de actuele rekeningen, met dezelfde keuzes.</summary>
    internal void Vernieuw(BoekhoudingStand stand)
    {
        var (rekening, tarief, isEigen) = (GekozenRekening?.Id, GekozenBtwtarief, _isEigenTarief);
        _stand = stand;
        Rekeningen = Kosten(stand);
        OnPropertyChanged(nameof(Rekeningen));
        _isEigenTarief = true; // het tarief staat even vast
        GekozenRekening = Rekeningen.FirstOrDefault(r => r.Id == rekening);
        GekozenBtwtarief = tarief;
        _isEigenTarief = isEigen;
    }

    [ObservableProperty]
    public partial string Bedragtekst { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Grootboekrekening? GekozenRekening { get; set; }

    [ObservableProperty]
    public partial Btwtarief? GekozenBtwtarief { get; set; }

    internal long? Totaal => Bedrag.TryParse(Bedragtekst, out var bedrag) && bedrag.Centen > 0 ? bedrag.Centen : null;

    internal string? Fout => Totaal is null ? "Vul bij de ingehouden kosten een bedrag in."
        : GekozenRekening is null ? "Kies waar de ingehouden kosten voor waren."
        : GekozenBtwtarief is null ? "Kies of er btw op de ingehouden kosten zit." : null;

    internal Inhouding Inhouding => new(GekozenRekening!.Id, Totaal!.Value, GekozenBtwtarief!.Percentage is { } p ? [Btwdeel.Van(Totaal.Value, p)] : []);

    private bool _isEigenTarief;
    private bool _isVoorstel;

    partial void OnGekozenBtwtariefChanged(Btwtarief? value) => _isEigenTarief = !_isVoorstel && value is not null;

    partial void OnGekozenRekeningChanged(Grootboekrekening? value)
    {
        if (_isEigenTarief)
        {
            return;
        }

        _isVoorstel = true;
        GekozenBtwtarief = value is not null && Btwgewoonte.Voor(_stand, value) is { IsBekend: true } gewoonte
            ? BoekingsregelRegel.Btwtarieven.First(t => t.Percentage == gewoonte.Percentage)
            : null;
        _isVoorstel = false;
    }
}

/// <summary>
/// Besluit 52: een nieuwe boeking in gewone woorden. Uitgave of inkomst, hoeveel, waarvoor, btw en hoe betaald. De app maakt er
/// debet en credit van en laat onder <i>Zo wordt het geboekt</i> zien hoe.
/// </summary>
public sealed partial class EenvoudigeBoekingViewModel : ObservableObject
{
    private BoekhoudingStand _stand;
    private readonly IReadOnlyList<(int Percentage, long Btw)> _btwVanBon;
    private IReadOnlyList<Btwdeel> _delenVanBon = [];
    private readonly string _beginstand;

    /// <summary>De gebruiker koos het tarief zelf; dan verandert de app het niet meer (besluit 12).</summary>
    private bool _isEigenTarief;
    private bool _isVoorstel;
    private bool _isBtwBevestigd;

    /// <param name="stand">De boekhouding: voor de rekeningen en het laatst gebruikte tarief.</param>
    /// <param name="vandaag">De datum van een boeking zonder bon.</param>
    /// <param name="bon">De bon waar deze boeking van komt (besluit 53), of <c>null</c>.</param>
    /// <param name="btwVanBon">De btw per tarief zoals gelezen van de bon.</param>
    public EenvoudigeBoekingViewModel(BoekhoudingStand stand, DateOnly vandaag, BonRegel? bon = null, IReadOnlyList<(int Percentage, long Btw)>? btwVanBon = null)
    {
        ArgumentNullException.ThrowIfNull(stand);
        _stand = stand;
        Bon = bon;
        _btwVanBon = btwVanBon ?? [];
        HeeftKas = stand.Dagboeken.Any(d => d.Soort == DagboekSoort.Kas);
        // Een bon zonder gelezen datum vraagt erom: de datum bepaalt in welke aangifte de btw valt.
        Datum = bon is null ? vandaag.ToDateTime(TimeOnly.MinValue) : bon.Datum;
        Omschrijving = bon is null ? string.Empty : Path.GetFileNameWithoutExtension(bon.Bijlage.Bestandsnaam);
        Bedragtekst = bon?.Bedragtekst ?? string.Empty;
        LeesBtwVanBon();
        _beginstand = Momentopname();
    }

    public BonRegel? Bon { get; }

    public string Titel => Bon is null ? "Nieuwe boeking" : "Boeking van deze bon";

    public bool HeeftKas { get; }

    [ObservableProperty]
    public partial bool IsInkomst { get; set; }

    public bool IsUitgave
    {
        get => !IsInkomst;
        set => IsInkomst = !value;
    }

    [ObservableProperty]
    public partial DateTime? Datum { get; set; }

    /// <summary>Inclusief btw; met een minteken is het een creditnota.</summary>
    [ObservableProperty]
    public partial string Bedragtekst { get; set; }

    [ObservableProperty]
    public partial string Omschrijving { get; set; }

    [ObservableProperty]
    public partial Grootboekrekening? GekozenRekening { get; set; }

    /// <summary>Bewust leeg zolang de app het niet weet: btw vergeten kost geld.</summary>
    [ObservableProperty]
    public partial Btwtarief? GekozenBtwtarief { get; set; }

    [ObservableProperty]
    public partial Betaalwijze Betaald { get; set; }

    /// <summary>Besluit 52: bij een afrekening van de verhuurorganisatie is er vaak al iets van de huur af.</summary>
    public ObservableCollection<InhoudingRegel> Inhoudingen { get; } = [];

    /// <summary>Wat er na de inhoudingen op de bank komt; zo is te controleren of het klopt met de afrekening.</summary>
    public string? Nettotekst => IsInkomst && Inhoudingen.Count > 0 && Totaal is { } totaal && Inhoudingen.All(i => i.Totaal is not null)
        ? $"Op de bank komt {Euro(totaal - Inhoudingen.Sum(i => i.Totaal!.Value))}." : null;

    [RelayCommand]
    private void InhoudingToevoegen()
    {
        var regel = new InhoudingRegel(_stand);
        regel.PropertyChanged += (_, _) => Meld();
        Inhoudingen.Add(regel);
        Meld();
    }

    [RelayCommand]
    private void InhoudingVerwijderen(InhoudingRegel? regel)
    {
        if (regel is not null && Inhoudingen.Remove(regel))
        {
            Meld();
        }
    }

    /// <summary>Alleen kosten bij een uitgave en alleen opbrengsten bij een inkomst.</summary>
    public IReadOnlyList<Grootboekrekening> Rekeningen =>
        [.. _stand.Rekeningen.Where(r => r.IsActief && r.Soort == RekeningSoort.Resultaat && (r.Kant == ResultaatKant.Baten) == IsInkomst).OrderBy(r => r.Nummer)];

    public string Rekeninglabel => IsInkomst ? "Waarvan is het?" : "Waarvoor was het?";

    public string Datumlabel => IsInkomst ? "_Datum op de afrekening" : "_Datum op de bon";

    public string Betaaldtekst => IsInkomst ? "Hoe ontvangt u het?" : "Hoe is het betaald?";

    public string Banktekst => IsInkomst ? "Via de bank" : "Via de bank, of nog niet betaald";

    public string Privetekst => IsInkomst ? "Op uw privérekening" : "Uit eigen zak";

    private long? Totaal => BonHerkenning.TryParseBedrag(Bedragtekst, out var bedrag) && bedrag.Centen != 0 ? bedrag.Centen : null;

    private IReadOnlyList<Btwdeel> Delen => _delenVanBon.Count > 0 ? _delenVanBon
        : Totaal is { } totaal && GekozenBtwtarief?.Percentage is { } percentage ? [Btwdeel.Van(totaal, percentage)] : [];

    /// <summary>Wat er met de btw gebeurt, in één zin.</summary>
    public string? Btwuitleg
    {
        get
        {
            var delen = Delen.Where(d => d.Btw != 0).ToList();
            if (delen.Count == 0)
            {
                return null;
            }

            var per = delen.Count > 1 || _delenVanBon.Count > 1 ? $" ({string.Join(" en ", delen.Select(d => $"{d.Percentage} % {Euro(d.Btw)}"))}, van de bon)" : string.Empty;
            return $"Waarvan {Euro(delen.Sum(d => d.Btw))} btw{per}; die {(IsInkomst ? "draagt u af" : "krijgt u terug")}.";
        }
    }

    public string? Btwfout => _delenVanBon.Count == 0 && GekozenBtwtarief is null ? "Kies of er btw op de bon staat."
        : IsBtwTeBevestigen ? $"Op de bon is alleen btw gelezen over {Euro(_delenVanBon.Where(d => d.Percentage is not null).Sum(d => d.Totaal))} van de {Euro(_delenVanBon.Sum(d => d.Totaal))}. Klopt dat? Kies anders zelf de btw."
        : null;

    /// <summary>Van een deel van het bedrag is geen btw gelezen; de app boekt dat pas zonder btw als de gebruiker het bevestigt.</summary>
    public bool IsBtwTeBevestigen => !_isBtwBevestigd && _delenVanBon.Any(d => d.Percentage is null);

    [RelayCommand]
    private void BtwBevestigen()
    {
        _isBtwBevestigd = true;
        Meld();
    }

    /// <summary>Wat er nog ontbreekt; <c>null</c> als de boeking kan worden bewaard.</summary>
    public string? Fout =>
        Totaal is null ? "Vul het bedrag in, inclusief btw."
        : Datum is null ? "Vul de datum in."
        : GekozenRekening is null ? (IsInkomst ? "Kies waar het geld van is." : "Kies waar het voor was.")
        : Btwfout ?? Inhoudingen.Select(i => i.Fout).FirstOrDefault(f => f is not null)
            ?? (Inhoudingen.Sum(i => i.Totaal ?? 0) >= Totaal && Inhoudingen.Count > 0 ? "Er kan niet meer zijn ingehouden dan het bedrag zelf." : null)
            ?? (string.IsNullOrWhiteSpace(Omschrijving) ? "Vul een korte omschrijving in." : null);

    public bool KanBewaren => Fout is null;

    public bool IsGewijzigd => Momentopname() != _beginstand;

    /// <summary>
    /// De journaalpost in gewone woorden, met debet en credit erachter: om te leren, niet om in te vullen.
    /// </summary>
    public IReadOnlyList<string> Voorbeeld
    {
        get
        {
            if (Totaal is not { } totaal || GekozenRekening is not { } rekening)
            {
                return [];
            }

            var plus = totaal > 0;
            var (eigen, tegen) = IsInkomst == plus ? ("credit", "debet") : ("debet", "credit");
            var delen = Delen;
            var richting = plus ? "erbij" : "eraf";
            List<string> regels = [$"{rekening}: {richting} {Euro(totaal - delen.Sum(d => d.Btw))} ({eigen})"];
            if (delen.Sum(d => d.Btw) is var btw and not 0)
            {
                regels.Add($"{(IsInkomst ? "Te betalen btw" : "Voorbelasting")}: {richting} {Euro(btw)} ({eigen})");
            }

            foreach (var i in Inhoudingen.Where(i => i.Fout is null).Select(i => (i.GekozenRekening, i.Inhouding)))
            {
                var btw2 = i.Inhouding.Btw.Sum(b => b.Btw);
                regels.Add($"{i.GekozenRekening}: erbij {Euro(i.Inhouding.Totaal - btw2)} (debet)" + (btw2 == 0 ? string.Empty : $", Voorbelasting: erbij {Euro(btw2)} (debet)"));
            }

            var netto = Euro(totaal - Inhoudingen.Sum(i => i.Totaal ?? 0));
            regels.Add(Betaald switch
            {
                Betaalwijze.Contant => $"Kas: {(IsInkomst == plus ? "erbij" : "eraf")} {netto} ({tegen})",
                Betaalwijze.Prive => $"Privé: {(IsInkomst == plus ? "naar u" : "van u")} {netto} ({tegen})",
                _ => $"{(IsInkomst ? "Debiteuren, nog te ontvangen" : "Crediteuren, nog te betalen")}: {netto} ({tegen})",
            });
            return regels;
        }
    }

    internal EenvoudigeBoeking Boeking => new(
        IsUitgave, DateOnly.FromDateTime(Datum!.Value), Totaal!.Value, GekozenRekening!.Id,
        Delen, Betaald, Omschrijving.Trim())
    {
        Inhoudingen = [.. Inhoudingen.Select(i => i.Inhouding)],
    };

    partial void OnIsInkomstChanged(bool value)
    {
        GekozenRekening = Rekeningen.Count == 1 && value ? Rekeningen[0] : null;
        Inhoudingen.Clear();
        StelTariefVoor();
        Meld();
    }

    partial void OnDatumChanged(DateTime? value)
    {
        if (IsInkomst)
        {
            StelTariefVoor();
        }

        Meld();
    }

    partial void OnBedragtekstChanged(string value)
    {
        LeesBtwVanBon();
        Meld();
    }

    partial void OnGekozenRekeningChanged(Grootboekrekening? value)
    {
        StelTariefVoor();
        Meld();
    }

    partial void OnGekozenBtwtariefChanged(Btwtarief? value)
    {
        _isEigenTarief = !_isVoorstel && value is not null;
        if (value is not null)
        {
            _delenVanBon = _delenVanBon.Count == 1 && _delenVanBon[0].Percentage == value.Percentage ? _delenVanBon : [];
        }

        Meld();
    }

    partial void OnBetaaldChanged(Betaalwijze value) => Meld();

    partial void OnOmschrijvingChanged(string value) => Meld();

    /// <summary>De btw van de bon geldt alleen bij het bedrag van de bon.</summary>
    private void LeesBtwVanBon()
    {
        if (_btwVanBon is not { Count: > 0 })
        {
            return;
        }

        _delenVanBon = [];
        _isBtwBevestigd = false;
        if (_isEigenTarief)
        {
            return;
        }

        var delen = Bon is not null && Totaal is { } totaal && Bon.Bedrag?.Centen == totaal ? Btwdeel.Verdeel(totaal, _btwVanBon) : [];
        ZetVoorstel(delen.Count == 1, delen.Count == 1 ? delen[0].Percentage : null);
        _delenVanBon = delen;
    }

    private void ZetVoorstel(bool isBekend, int? percentage)
    {
        _isVoorstel = true;
        GekozenBtwtarief = isBekend ? BoekingsregelRegel.Btwtarieven.First(t => t.Percentage == percentage) : null;
        _isVoorstel = false;
    }

    /// <summary>
    /// Besluit 12 voor de verhuur; anders het tarief van de vorige keer op deze rekening. Wat van de bon komt of zelf is gekozen
    /// blijft staan; een eerder voorstel dat niet meer past verdwijnt.
    /// </summary>
    private void StelTariefVoor()
    {
        if (_isEigenTarief || _delenVanBon.Count > 0)
        {
            return;
        }

        var (isBekend, percentage) = IsInkomst
                ? Datum is { } datum ? (true, BtwTarieven.Logies(DateOnly.FromDateTime(datum)).Percentage) : (false, null)
            : GekozenRekening is { } rekening ? Btwgewoonte.Voor(_stand, rekening)
            : (false, null);
        ZetVoorstel(isBekend, percentage);
    }

    /// <summary>
    /// Na opnieuw laden: de actuele rekeningen, zodat een net gemaakte rekening te kiezen is. Wat is ingevuld blijft staan. Eerst de
    /// lijst en dan de keuze, want een keuzelijst wist een keuze die niet in de lijst staat.
    /// </summary>
    internal void Vernieuw(BoekhoudingStand stand)
    {
        var (rekening, tarief, isEigen) = (GekozenRekening?.Id, GekozenBtwtarief, _isEigenTarief);
        _stand = stand;
        OnPropertyChanged(nameof(Rekeningen));
        _isEigenTarief = true; // het tarief staat even vast
        GekozenRekening = Rekeningen.FirstOrDefault(r => r.Id == rekening);
        GekozenBtwtarief = tarief;
        _isEigenTarief = isEigen;
        foreach (var inhouding in Inhoudingen)
        {
            inhouding.Vernieuw(stand);
        }

        Meld();
    }

    private void Meld()
    {
        foreach (var naam in new[]
                 {
                     nameof(IsUitgave), nameof(Nettotekst), nameof(Rekeningen), nameof(Rekeninglabel), nameof(Datumlabel), nameof(Banktekst), nameof(Betaaldtekst), nameof(Privetekst), nameof(Btwuitleg), nameof(Btwfout), nameof(IsBtwTeBevestigen), nameof(Fout),
                     nameof(KanBewaren), nameof(IsGewijzigd), nameof(Voorbeeld),
                 })
        {
            OnPropertyChanged(naam);
        }
    }

    private string Momentopname() => string.Join('|', IsInkomst, Datum, Bedragtekst, Omschrijving, GekozenRekening?.Id, GekozenBtwtarief?.Tekst, Betaald, Inhoudingen.Count);

    private static string Euro(long centen) => new Bedrag(Math.Abs(centen)).ToString();
}
