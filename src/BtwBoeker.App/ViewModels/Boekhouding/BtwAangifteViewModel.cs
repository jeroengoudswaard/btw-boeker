using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.App.ViewModels.Boekhouding;

/// <summary>Een tijdvak in de keuzelijst; ✓ als het is aangegeven.</summary>
public sealed record TijdvakKeuze(Btwtijdvak Tijdvak, bool IsAangegeven)
{
    public override string ToString() => IsAangegeven ? Tijdvak.Naam + " ✓" : Tijdvak.Naam;
}

/// <summary>Eén regel om over te nemen: hele euro's, met de exacte bedragen in de tooltip.</summary>
public sealed record AangifteRegel(string Code, string Naam, string Omzet, string Btw, string Exact);

/// <summary>Iets wat nog niet meetelt, met de plek waar het werk ligt.</summary>
public sealed record Controlepunt(string Tekst, string Knoptekst, BoekhoudingSubtab Onderdeel);

/// <summary>
/// Besluit 51: de btw-aangifte in drie stappen: controleren, overnemen in Mijn Belastingdienst, markeren als aangegeven.
/// Gemaakt voor iemand die dit eens per kwartaal doet: elke stap zegt wat er moet gebeuren.
/// </summary>
public sealed partial class BtwAangifteViewModel : ObservableObject
{
    private static readonly CultureInfo Nederlands = CultureInfo.GetCultureInfo("nl-NL");
    private readonly AdministratieViewModel _administratie;
    private readonly Func<DateOnly> _vandaag;
    private readonly Func<Func<BoekhoudingDienst, Task>, Task> _voerUit;
    private readonly Action<BoekhoudingSubtab, int> _naar;
    private readonly Woordenboek _woorden;
    private BoekhoudingStand? _stand;

    /// <param name="administratie">Bepaalt of de aangifte per maand of per kwartaal gaat.</param>
    /// <param name="vandaag">De datum van vandaag.</param>
    /// <param name="voerUit">Voert een opdracht van de dienst uit, meldt fouten op de pagina en laadt daarna opnieuw.</param>
    /// <param name="naar">Naar een ander onderdeel, in het jaar van de aangifte.</param>
    /// <param name="woorden">De woorden van de gekozen weergave.</param>
    public BtwAangifteViewModel(
        AdministratieViewModel administratie, Func<DateOnly> vandaag, Func<Func<BoekhoudingDienst, Task>, Task> voerUit, Action<BoekhoudingSubtab, int> naar,
        Woordenboek woorden)
    {
        _administratie = administratie;
        _vandaag = vandaag;
        _voerUit = voerUit;
        _naar = naar;
        _woorden = woorden;
        administratie.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AdministratieViewModel.Btwtijdvaksoort))
            {
                GekozenTijdvak = null; // een andere soort: opnieuw de aangifte die nu moet
                Laad(_stand);
            }
        };
    }

    [ObservableProperty]
    public partial IReadOnlyList<TijdvakKeuze> Tijdvakken { get; private set; } = [];

    [ObservableProperty]
    public partial TijdvakKeuze? GekozenTijdvak { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(Regels), nameof(Controlepunten), nameof(IsAllesVerwerkt), nameof(Totaaltitel), nameof(Totaaltekst), nameof(Termijntekst), nameof(Nagekomentekst),
        nameof(IsAangegeven), nameof(KanMarkeren), nameof(KanHeropenen), nameof(Eerdertekst), nameof(Tabel))]
    public partial Btwaangifte? Aangifte { get; private set; }

    [ObservableProperty]
    public partial bool IsBtwrekeningNodig { get; private set; }

    /// <summary>Alleen de rubrieken met een bedrag, plus altijd de voorbelasting; de rest blijft in de aangifte leeg.</summary>
    public IReadOnlyList<AangifteRegel> Regels => Aangifte is not { } a ? [] :
    [
        .. a.Rubrieken.Where(r => r.Omzet != 0 || r.Btw != 0).Select(r => new AangifteRegel(r.Code, r.Naam, Euro(r.OmzetEuro), r.Code == "1e" ? string.Empty : Euro(r.BtwEuro),
            $"Precies: omzet {Centen(r.Omzet)}, btw {Centen(r.Btw)}. Naar beneden afgerond; dat mag.")),
        new AangifteRegel("5b", "Voorbelasting", string.Empty, Euro(a.VoorbelastingEuro), $"Precies: {Centen(a.Voorbelasting)}. Naar boven afgerond; dat mag."),
    ];

    public IReadOnlyList<Controlepunt> Controlepunten
    {
        get
        {
            var punten = new List<Controlepunt>();
            if (Aangifte is { } a)
            {
                Voeg(a.TeVerwerken, "banktransactie is nog niet verwerkt.", "banktransacties zijn nog niet verwerkt.", "Naar de bank", BoekhoudingSubtab.Bank);
                Voeg(a.Concepten, "boeking is nog een concept en telt niet mee.", "boekingen zijn nog een concept en tellen niet mee.", _woorden.ZonderToets("Knop.NaarJournaal"), BoekhoudingSubtab.Journaal);
                Voeg(a.Bonnen, "bon hoort nog nergens bij.", "bonnen horen nog nergens bij.", "Naar de bonnen", BoekhoudingSubtab.Postvak);
            }

            return punten;

            void Voeg(int aantal, string een, string meer, string knop, BoekhoudingSubtab onderdeel)
            {
                if (aantal > 0)
                {
                    punten.Add(new(string.Create(Nederlands, $"{aantal} {(aantal == 1 ? een : meer)}"), knop, onderdeel));
                }
            }
        }
    }

    /// <summary>De weergave is gewisseld: de knoppen noemen de schermen bij hun nieuwe naam.</summary>
    internal void WoordenGewijzigd() => OnPropertyChanged(nameof(Controlepunten));

    public bool IsAllesVerwerkt => Aangifte is not null && Controlepunten.Count == 0;

    public string Totaaltitel => Aangifte is { TeBetalenEuro: < 0 } ? "Terug te vragen" : "Te betalen";

    public string Totaaltekst => "€ " + Euro(Math.Abs(Aangifte?.TeBetalenEuro ?? 0));

    public string Termijntekst => Aangifte switch
    {
        null => string.Empty,
        { Aangegeven: { } klaar } => $"✓ Aangegeven op {Datum(DateOnly.FromDateTime(klaar.AangegevenUtc.ToLocalTime()))}.",
        { IsGedekt: true } a => $"✓ Aangegeven: {Btwaangifterekenaar.Namen(a.Eerder)}.",
        { } a when a.Tijdvak.Tot >= _vandaag() => $"Dit tijdvak loopt nog tot en met {Datum(a.Tijdvak.Tot)}; het bedrag kan nog veranderen.",
        { } a when a.Tijdvak.UiterlijkAangeven < _vandaag() => $"⚠ De uiterste datum was {Datum(a.Tijdvak.UiterlijkAangeven)}. Geef zo snel mogelijk aan.",
        { } a => $"Aangeven en betalen kan tot en met {Datum(a.Tijdvak.UiterlijkAangeven)}.",
    };

    /// <summary>Btw die na het aangeven nog in dit tijdvak is geboekt.</summary>
    public string? Nagekomentekst => Aangifte is { Nagekomen: not 0 } a
        ? $"⚠ Na het aangeven is hier nog {Centen(Math.Abs(a.Nagekomen))} btw {(a.Nagekomen > 0 ? "bij te betalen" : "terug te vragen")} bijgekomen. "
            + "Tot en met € 1.000 mag u dat verwerken in uw volgende aangifte; is het meer, doe dan een suppletie in Mijn Belastingdienst."
        : null;

    /// <summary>Besluit 59: wat in een andere soort tijdvak al is aangegeven en hier dus niet meetelt.</summary>
    public string? Eerdertekst => Aangifte is { IsGedekt: false, Eerder: { Count: > 0 } eerder }
        ? $"Al aangegeven: {Btwaangifterekenaar.Namen(eerder)}. Hieronder staat alleen de rest." : null;

    /// <summary>Alleen een markering van dit tijdvak zelf is hier weg te halen.</summary>
    public bool KanHeropenen => Aangifte is { Aangegeven: not null };

    public bool IsAangegeven => Aangifte is { IsAangegeven: true };

    public bool KanMarkeren => Aangifte is { IsAangegeven: false } a && a.Tijdvak.Tot < _vandaag();

    /// <summary>Voor afdrukken en exporteren, met hele euro's en de exacte bedragen.</summary>
    public RapportTabel? Tabel => Aangifte is { } a ? Rapporten.BtwAangifte(a, _administratie.Naam) : null;

    internal void Laad(BoekhoudingStand? stand)
    {
        _stand = stand;
        if (stand is null)
        {
            return;
        }

        IsBtwrekeningNodig = stand.IsIngericht
            && (BtwRegels.Btwrekening(stand.Rekeningen, BtwSoort.Omzet) is null || BtwRegels.Btwrekening(stand.Rekeningen, BtwSoort.Voorbelasting) is null);
        var soort = _administratie.Btwtijdvaksoort;
        var vandaag = _vandaag();
        var open = Btwaangifterekenaar.OpenTijdvakken(stand, soort, vandaag);
        var datums = stand.Posten.Where(p => p.Regels.Any(r => r.Btw.HeeftBtw)).Select(p => p.Datum).Append(vandaag);
        var keuzes = new List<TijdvakKeuze>();
        for (var t = Btwtijdvak.Rond(datums.Min(), soort); t.Van <= vandaag; t = t.Volgende)
        {
            keuzes.Insert(0, new(t, Btwaangifterekenaar.IsGedekt(stand, t)));
        }

        var gekozen = GekozenTijdvak?.Tijdvak;
        Tijdvakken = keuzes;
        GekozenTijdvak = keuzes.Find(k => k.Tijdvak == gekozen) ?? keuzes.Find(k => open.Count > 0 && k.Tijdvak == open[0]) ?? keuzes.FirstOrDefault();
        Bereken();
    }

    partial void OnGekozenTijdvakChanged(TijdvakKeuze? value) => Bereken();

    private void Bereken() => Aangifte = _stand is { } stand && GekozenTijdvak is { } keuze ? Btwaangifterekenaar.Bereken(stand, keuze.Tijdvak) : null;

    [RelayCommand]
    private Task MarkeerAsync() => Aangifte is { } a && KanMarkeren ? _voerUit(d => d.MarkeerAangegevenAsync(_administratie.Soort, a.Tijdvak)) : Task.CompletedTask;

    [RelayCommand]
    private Task HeropenAsync() => Aangifte is { Aangegeven: not null } a ? _voerUit(d => d.HeropenAangifteAsync(_administratie.Soort, a.Tijdvak)) : Task.CompletedTask;

    [RelayCommand]
    private Task MaakRekeningenAsync() => _voerUit(d => d.ZorgVoorRekeningenAsync(_administratie.Soort, [RekeningRol.TeBetalenBtw, RekeningRol.Voorbelasting]));

    [RelayCommand]
    private void Naar(Controlepunt? punt)
    {
        if (punt is not null)
        {
            _naar(punt.Onderdeel, Aangifte?.Tijdvak.Van.Year ?? _vandaag().Year);
        }
    }

    private static string Euro(long euro) => euro.ToString("N0", Nederlands);

    private static string Centen(long centen) => (centen < 0 ? "-" : string.Empty) + new Bedrag(Math.Abs(centen));

    private static string Datum(DateOnly datum) => datum.ToString("d MMMM yyyy", Nederlands);
}
