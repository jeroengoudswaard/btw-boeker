using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BtwBoeker.App.ViewModels.Boekhouding;
using BtwBoeker.Application.Inrichting;
using BtwBoeker.Application.Modules;

namespace BtwBoeker.App.ViewModels;

/// <summary>Soort melding in de meldingsbalk.</summary>
public enum Statussoort
{
    Info,
    Gelukt,
    Waarschuwing,
    Fout,
}

/// <summary>
/// Navigatiebalk, meldingsbalk, menubalk en startkaarten.
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly HashSet<ModuleSoort> _meerOpen = [];
    private bool _synchroniseren;
    private bool _menubalkTijdelijk;

    /// <summary>De regels van de navigatiebalk; onderdelen alleen van de module die open is.</summary>
    public ObservableCollection<NavigatieItem> Navigatie { get; } = [];

    [ObservableProperty]
    public partial NavigatieItem? GeselecteerdeNavigatie { get; set; }

    /// <summary>In Expert altijd; in Eenvoudig alleen tijdelijk na Alt.</summary>
    public bool IsMenubalkZichtbaar => Weergave == Application.Instellingen.Weergavemodus.Expert || _menubalkTijdelijk;

    public void ToonMenubalkTijdelijk()
    {
        _menubalkTijdelijk = true;
        OnPropertyChanged(nameof(IsMenubalkZichtbaar));
    }

    public void VerbergTijdelijkeMenubalk()
    {
        _menubalkTijdelijk = false;
        OnPropertyChanged(nameof(IsMenubalkZichtbaar));
    }

    private void ZetStatus(Statussoort soort, string tekst) => Meldingsbalk.Toon(soort, tekst);

    partial void OnDatabaseNaamChanged(string? value) => BouwNavigatie();

    partial void OnGeselecteerdeNavigatieChanged(NavigatieItem? value)
    {
        if (!_synchroniseren && value is not null)
        {
            Navigeer(value);
        }
    }

    /// <summary>Klapt <i>Meer…</i> om; alleen op een bewuste actie (klik, Enter of Spatie).</summary>
    [RelayCommand]
    private void MeerWisselen(NavigatieItem? item)
    {
        if (item is not { IsMeer: true })
        {
            return;
        }

        if (!_meerOpen.Remove(item.Module))
        {
            _meerOpen.Add(item.Module);
        }

        BouwNavigatie();
    }

    private void Navigeer(NavigatieItem item)
    {
        if (item.IsMeer)
        {
            // Selecteren klapt niet om. WPF selecteert soms twee keer (bij focus en door de actie zelf), en
            // met de pijltjes kom je hier alleen langs. De selectie gaat terug naar de pagina die open is.
            SynchroniseerNavigatie();
            return;
        }

        using var meting = Meetpunt.Start(_logger, "Navigeren naar " + item.Sleutel);
        if (!KanModuleOpenen(item.Module))
        {
            SynchroniseerNavigatie();
            return;
        }

        OpenModule(item.Module);
        if (item.Onderdeel is { } onderdeel && GeselecteerdePagina is { } pagina)
        {
            pagina.Onderdeel = onderdeel;
        }

        BouwNavigatie();
    }

    /// <summary>
    /// Bouwt de navigatiebalk opnieuw op: andere weergave of geopende pagina. Besluit 33: een platte navigatie, Start · Journaal
    /// · Bank · Bonnen · Rapporten · Meer… · Instellingen; de onderdelen van de boekhouding staan er direct in, zonder de laag
    /// Boekhouding.
    /// </summary>
    private void BouwNavigatie()
    {
        var items = new List<NavigatieItem> { Module(ModuleSoort.Overzicht, "Start", "Start") };
        if (IsDatabaseOpen)
        {
            if (GeselecteerdePagina?.Module.Soort != ModuleSoort.Boekhouding)
            {
                _meerOpen.Clear(); // een andere pagina: Meer… begint weer ingeklapt
            }

            items.AddRange(Boekhoudingonderdelen());
            items.Add(Module(ModuleSoort.Instellingen, "Instellingen", "Instellingen"));
        }

        WerkNavigatieBij(items);
        SynchroniseerNavigatie();
        PasTellersToe();
    }

    /// <summary>
    /// Werkt de navigatiebalk bij in plaats van hem opnieuw op te bouwen: bestaande regels blijven dezelfde objecten, zodat
    /// de gekozen regel, de toetsenbordfocus en UI Automation (schermlezers) hun element houden. Een regel met een andere
    /// titel (andere weergave) wordt vervangen.
    /// </summary>
    private void WerkNavigatieBij(List<NavigatieItem> items)
    {
        _synchroniseren = true;
        try
        {
            for (var i = Navigatie.Count - 1; i >= 0; i--)
            {
                var regel = Navigatie[i];
                if (!items.Exists(n => n.Sleutel == regel.Sleutel && n.Titel == regel.Titel))
                {
                    Navigatie.RemoveAt(i);
                }
            }

            for (var i = 0; i < items.Count; i++)
            {
                var gewenst = items[i];
                var bestaand = Navigatie.FirstOrDefault(n => n.Sleutel == gewenst.Sleutel);
                if (bestaand is null)
                {
                    Navigatie.Insert(i, gewenst);
                    continue;
                }

                bestaand.IsUitgeklapt = gewenst.IsUitgeklapt;
                var index = Navigatie.IndexOf(bestaand);
                if (index != i)
                {
                    Navigatie.Move(index, i);
                }
            }
        }
        finally
        {
            _synchroniseren = false;
        }
    }

    /// <summary>Markeert de regel van de pagina die nu open is, zonder opnieuw te navigeren.</summary>
    private void SynchroniseerNavigatie()
    {
        var pagina = GeselecteerdePagina;
        Hulp.VolgPagina(pagina?.Navigatiesleutel ?? "Start");
        NavigatieItem? gekozen = pagina switch
        {
            null or OverzichtViewModel => Navigatie.FirstOrDefault(),
            _ => Navigatie.FirstOrDefault(n => n.Module == pagina.Module.Soort && !n.IsMeer && n.Onderdeel == pagina.Onderdeel)
                ?? Navigatie.FirstOrDefault(n => n.Module == pagina.Module.Soort && !n.IsMeer && !n.IsSubitem),
        };

        if (!ReferenceEquals(gekozen, GeselecteerdeNavigatie))
        {
            _synchroniseren = true;
            try
            {
                GeselecteerdeNavigatie = gekozen;
            }
            finally
            {
                _synchroniseren = false;
            }
        }
    }

    private List<NavigatieItem> Boekhoudingonderdelen()
    {
        var woorden = _boekhouding.Woorden;
        (int, string, string) Dagelijks(BoekhoudingSubtab o, string pictogram) => ((int)o, woorden[$"Tab.{o}"], pictogram);
        (int, string, string) Inrichting(BoekhoudingSubtab o) => ((int)o, woorden[$"Tab.{o}"], string.Empty);
        return Onderdelen(ModuleSoort.Boekhouding, "Boekhouding",
        [
            Dagelijks(BoekhoudingSubtab.Btw, Pictogrammen.Btw),
            Dagelijks(BoekhoudingSubtab.Journaal, ModuleCatalogus.Geef(ModuleSoort.Boekhouding).Pictogram),
            Dagelijks(BoekhoudingSubtab.Bank, Pictogrammen.Bank),
            Dagelijks(BoekhoudingSubtab.Postvak, Pictogrammen.Bonnen),
            Dagelijks(BoekhoudingSubtab.Rapporten, Pictogrammen.Rapporten),
        ],
        [
            Inrichting(BoekhoudingSubtab.Boekingsregels),
            Inrichting(BoekhoudingSubtab.Relaties),
            Inrichting(BoekhoudingSubtab.Rekeningschema),
            Inrichting(BoekhoudingSubtab.Grootboekkaart),
            Inrichting(BoekhoudingSubtab.Boekjaren),
        ], BoekhoudingSubtabNaam);
    }

    /// <summary>Codepunten uit Segoe Fluent Icons voor de dagelijkse onderdelen (besluit 33: elk een eigen pictogram).</summary>
    private static class Pictogrammen
    {
        public const string Btw = "\uE8EF";
        public const string Bank = "\uE825";
        public const string Bonnen = "\uE723";
        public const string Rapporten = "\uE9F9";
        public const string Meer = "\uE712";
    }

    /// <summary>
    /// De dagelijkse onderdelen, dan <i>Meer…</i> en, als die open is of de pagina daar staat, de onderdelen voor de inrichting.
    /// </summary>
    private List<NavigatieItem> Onderdelen(
        ModuleSoort module, string sleutel, IEnumerable<(int Onderdeel, string Titel, string Pictogram)> dagelijks,
        IEnumerable<(int Onderdeel, string Titel, string Pictogram)> meer, Func<int, string> naam)
    {
        var meerLijst = meer.ToList();
        if (GeselecteerdePagina is { } pagina && pagina.Module.Soort == module && pagina.Onderdeel is { } huidig && meerLijst.Exists(m => m.Onderdeel == huidig))
        {
            _meerOpen.Add(module);
        }

        var open = _meerOpen.Contains(module);
        var items = dagelijks.Select(o => new NavigatieItem($"{sleutel}.{naam(o.Onderdeel)}", Zonder_(o.Titel), o.Pictogram, module, o.Onderdeel)).ToList();
        items.Add(new NavigatieItem($"{sleutel}.Meer", "Meer…", Pictogrammen.Meer, module, null) { IsMeer = true, IsUitgeklapt = open, HeeftOnderdelen = true });
        if (open)
        {
            items.AddRange(meerLijst.Select(o => new NavigatieItem($"{sleutel}.{naam(o.Onderdeel)}", Zonder_(o.Titel), string.Empty, module, o.Onderdeel) { IsDiep = true }));
        }

        return items;
    }

    private static string BoekhoudingSubtabNaam(int onderdeel) => ((BoekhoudingSubtab)onderdeel).ToString();

    private static NavigatieItem Module(ModuleSoort soort, string sleutel, string titel, bool heeftOnderdelen = false, bool uitgeklapt = false) =>
        new(sleutel, titel, ModuleCatalogus.Geef(soort).Pictogram, soort, null) { HeeftOnderdelen = heeftOnderdelen, IsUitgeklapt = uitgeklapt };

    /// <summary>Titels uit de woordenlijst bevatten een toegangstoets ("B_ank"); de navigatiebalk toont ze zonder.</summary>
    private static string Zonder_(string titel) => titel.Replace("_", string.Empty, StringComparison.Ordinal);

    // ---- Startkaarten ----------------------------------------------------------

    private IReadOnlyList<Startkaart> _kaarten = [];
    private int _kaartenRonde;

    private async Task VernieuwStartkaartenAsync()
    {
        using var meting = Meetpunt.Start(_logger, "Startpagina (kaarten, kerncijfers, tellers)");
        var vandaag = DateOnly.FromDateTime(_tijd.GetLocalNow().DateTime);
        var ronde = ++_kaartenRonde;
        var gegevens = _sessie is null ? null : await Startkaarten.LaadAsync(_sessie, vandaag);
        if (ronde != _kaartenRonde)
        {
            return; // een latere ronde is onderweg; die heeft de nieuwste stand
        }

        _kaarten = gegevens?.Kaarten ?? [];
        _overzicht.Kaarten.Vervang(_kaarten);
        _overzicht.Inrichtkaart = _kaarten.FirstOrDefault(k => k.Soort == Startkaartsoort.Inrichting);
        _overzicht.Plan = gegevens?.Plan;

        _overzicht.Kerncijfers.Clear();
        if (gegevens is not null)
        {
            // Dezelfde geladen boekhouding als de kaarten, niet opnieuw laden.
            foreach (var regel in OverzichtViewModel.Kerncijferregels(Kerncijfers.Bepaal(gegevens.Boekhouding, vandaag), vandaag.Year))
            {
                _overzicht.Kerncijfers.Add(regel);
            }
        }

        BouwNavigatie(); // tellers, en Openstaand verschijnt of verdwijnt
    }

    // ---- Tellers bijwerken na een opslag ------------------------------------------

    private static readonly TimeSpan TellerWachttijd = TimeSpan.FromMilliseconds(400);
    private SynchronizationContext? _uiContext;
    private int _tellerOproep;

    /// <summary>Kan op elke thread komen: het opslaan zelf loopt buiten de UI-thread.</summary>
    private void SessieGewijzigd(object? sender, EventArgs e)
    {
        if (_uiContext is { } ui)
        {
            ui.Post(_ => _ = VernieuwNaWijzigingAsync(sender), null);
        }
        else
        {
            _ = VernieuwNaWijzigingAsync(sender);
        }
    }

    /// <summary>Wacht tot het even stil is, zodat een reeks opslagen (regels toepassen, boeken) één herberekening geeft.</summary>
    private async Task VernieuwNaWijzigingAsync(object? sessie)
    {
        var oproep = Interlocked.Increment(ref _tellerOproep);
        await Task.Delay(TellerWachttijd);
        if (oproep != Volatile.Read(ref _tellerOproep) || !ReferenceEquals(sessie, _sessie))
        {
            return;
        }

        try
        {
            await VernieuwStartkaartenAsync();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Data.Common.DbException)
        {
            ShellLog.Mislukt(_logger, ex, "Tellers bijwerken"); // de tellers lopen dan achter; de pagina werkt gewoon door
        }
    }

    /// <summary>De aantallen bij de regels van de navigatiebalk: één teller per regel, bij het onderdeel waar het werk ligt.</summary>
    private void PasTellersToe()
    {
        var tellers = IsDatabaseOpen ? Navigatietellers.Bepaal(_kaarten) : new Dictionary<string, int>();
        foreach (var regel in Navigatie)
        {
            regel.Teller = tellers.TryGetValue(regel.Sleutel, out var aantal) ? aantal : null;
        }
    }

    /// <summary>Besluit 52: de knop bij een stap; Bankafschrift opent meteen de bestandskeuze, de andere de pagina.</summary>
    [RelayCommand]
    private Task StapOpenenAsync(Stap? stap)
    {
        if (stap is null)
        {
            return Task.CompletedTask;
        }

        if (stap.Soort == Stapsoort.Bankafschrift)
        {
            return ImporteerBankafschriftCommand.ExecuteAsync(null);
        }

        var onderdeel = stap.Soort switch
        {
            Stapsoort.Indelen => BoekhoudingSubtab.Bank,
            Stapsoort.Bonnen => BoekhoudingSubtab.Postvak,
            Stapsoort.Aangifte => BoekhoudingSubtab.Btw,
            _ => BoekhoudingSubtab.Journaal,
        };
        Navigeer(new NavigatieItem($"Boekhouding.{onderdeel}", string.Empty, string.Empty, ModuleSoort.Boekhouding, (int)onderdeel));
        return Task.CompletedTask;
    }

    /// <summary>De knop op een startkaart: naar de pagina waar het werk ligt.</summary>
    [RelayCommand]
    private async Task KaartOpenenAsync(Startkaart? kaart)
    {
        if (kaart is null)
        {
            return;
        }

        switch (kaart.Soort)
        {
            case Startkaartsoort.Inrichting:
                await StartwizardCommand.ExecuteAsync(null);
                await VernieuwStartkaartenAsync();
                return;
        }

        var onderdeel = kaart.Soort switch
        {
            Startkaartsoort.Btw => BoekhoudingSubtab.Btw,
            Startkaartsoort.Bank => BoekhoudingSubtab.Bank,
            Startkaartsoort.Postvak => BoekhoudingSubtab.Postvak,
            _ => BoekhoudingSubtab.Journaal,
        };
        Navigeer(new NavigatieItem($"Boekhouding.{onderdeel}", string.Empty, string.Empty, ModuleSoort.Boekhouding, (int)onderdeel));
        if (kaart.Soort == Startkaartsoort.ZonderBon && GeselecteerdePagina is BoekhoudingViewModel boekhouding)
        {
            boekhouding.AlleenZonderBon = true;
        }
    }
}
