using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Capturing;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using BtwBoeker.Application.Bank;
using BtwBoeker.Application.Tests.Bank;
using BtwBoeker.Application.Bijlagen;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Application.Instellingen;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien.Bank;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Infrastructure.Database;
using BtwBoeker.Infrastructure.Instellingen;
using BtwBoeker.Infrastructure.Pdf;
using BtwBoeker.Infrastructure.Tests.Demo;
using BtwBoeker.Tests.Gedeeld;
using FlauiApplicatie = FlaUI.Core.Application;

namespace BtwBoeker.App.Tests.UI;

/// <summary>
/// End-to-end tests die de echte applicatie starten en via UI Automation bedienen.
/// Vereist een interactieve Windows-sessie. Filter: <c>dotnet test --filter Categorie=UI</c>.
/// Typ of klik niet tijdens deze tests: FlaUI gebruikt het echte toetsenbord en de echte muis.
/// Elke test heeft een harde time-out, zodat een vastgelopen venster de run niet blokkeert; het eigen app-proces wordt altijd afgesloten.
/// Stel <c>BTWBOEKER_SCREENSHOTS</c> in op een map om schermafbeeldingen te bewaren.
/// </summary>
[Trait("Categorie", "UI")]
[Collection("UI")] // Nooit parallel: toetsenbord en muis zijn gedeeld.
public sealed class AppUiTests : IDisposable
{
    private const string Wachtwoord = "zonnig vakantiehuis 2026";
    private const int Timeout = 180_000;
    private static readonly TimeSpan Wachttijd = TimeSpan.FromSeconds(20);
    private readonly string _datamap = Path.Combine(Path.GetTempPath(), "btw-boeker-ui", Guid.NewGuid().ToString("N"));
    private readonly UIA3Automation _automation = new();
    private FlauiApplicatie? _app;

    public AppUiTests() => Directory.CreateDirectory(_datamap);

    public void Dispose()
    {
        LaatToetsenLos();
        try
        {
            if (_app is { HasExited: false })
            {
                _app.Kill();
                Retry.WhileFalse(() => _app.HasExited, TimeSpan.FromSeconds(5));
            }
        }
        catch (InvalidOperationException)
        {
            // Het proces was al afgesloten.
        }

        _app?.Dispose();
        _automation.Dispose();
        try
        {
            Directory.Delete(_datamap, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact(Timeout = Timeout)]
    public async Task Start_zonder_database_toont_startpagina_en_menubalk()
    {
        await Task.Yield();
        BewaarInstellingen(new GebruikersInstellingen { StartwizardGetoond = true }); // geen automatische startwizard
        var venster = Start();

        Assert.Equal("BTW-Boeker", venster.Title);
        foreach (var menu in new[] { "Bestand", "Bewerken", "Beeld", "Help" })
        {
            Zoek(venster, $"Menu_{menu}");
        }

        // UX-review stap 1: Modules herhaalde de navigatie en Extra had alleen Instellingen (nu in Bestand); geen statusbalk.
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("Menu_Modules")));
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("Menu_Extra")));
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("Statusbalk")));

        Zoek(venster, "StartNieuw");
        Zoek(venster, "StartOpenen");
        Zoek(venster, "StartBackup");
        Bewaar(venster, "01-startpagina");

        var bestand = Zoek(venster, "Menu_Bestand").AsMenuItem();
        bestand.Expand();
        var importeren = Zoek(venster, "Menu_Importeren").AsMenuItem();
        importeren.Expand();
        Zoek(venster, "Menu_ImporteerSjabloon");
        importeren.Collapse();
        Zoek(venster, "Menu_Instellingen");
        bestand.Collapse();

        Sluit(venster);
    }

    [Fact(Timeout = Timeout)]
    public async Task Laatste_database_openen_met_wachtwoord_en_modules_via_sneltoetsen()
    {
        var db = Path.Combine(_datamap, "btw-boeker.btwdb");
        await new DatabaseBeheer().MaakAanAsync(db, Wachtwoord);
        new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json"))
            .Bewaar(new GebruikersInstellingen { LaatsteDatabase = db });

        var venster = Start();

        VoerWachtwoordIn(venster); // het wachtwoordvenster verschijnt automatisch voor de laatst gebruikte database

        Assert.True(Retry.WhileFalse(() => venster.Title == "btw-boeker.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);
        Bewaar(venster, "02-overzicht");

        Sneltoets(venster, VirtualKeyShort.KEY_1); // Boekhouding
        Zoek(venster, "BoekhoudingTabblad");
        Assert.True(Retry.WhileFalse(() => Zoek(venster, "Paginatitel").Name == "Boekhouding", Wachttijd).Result, Diagnose(venster)); // nog niet ingericht
        Bewaar(venster, "03-boekhouding");

        // Besluit 42: Instellingen bewaart direct, zonder knop Opslaan; het thema kiezen werkt ook via UI Automation.
        Sneltoets(venster, VirtualKeyShort.OEM_COMMA); // Instellingen
        Zoek(venster, "AdministratieNaam");
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("InstellingenOpslaan")));
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("DrempelZonderBon"))); // die staat bij het filter
        Zoek(venster, "ThemaDonker").AsRadioButton().IsChecked = true;
        Assert.True(Retry.WhileFalse(() => new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json")).Laad().Thema == Thema.Donker, Wachttijd).Result,
            "Het thema Donker is niet bewaard.");
        Bewaar(venster, "04-instellingen");

        Sluit(venster);

        var bewaard = new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json")).Laad();
        Assert.Equal(Application.Modules.ModuleSoort.Instellingen, bewaard.LaatstePagina?.Module);
        Assert.Equal(Thema.Donker, bewaard.Thema);
    }

    [Fact(Timeout = Timeout)]
    public async Task Eigen_titelbalk_maximaliseert_herstelt_en_toont_de_titel()
    {
        await Task.Yield(); // xUnit voert een test met Timeout alleen asynchroon uit
        BewaarInstellingen(new GebruikersInstellingen { StartwizardGetoond = true });
        var venster = Start();

        var maximaliseer = Zoek(venster, "VensterMaximaliseren").AsButton(); // eigen titelbalk
        Zoek(venster, "VensterMinimaliseren");
        Zoek(venster, "VensterSluiten");
        // Keuze A: het app-icoon op 16 px (in schermpixels afhankelijk van de schaal); een ontbrekende resource laat het venster niet laden.
        var icoon = Zoek(venster, "TitelbalkIcoon").BoundingRectangle;
        Assert.True(icoon.Width > 0 && icoon.Width == icoon.Height, $"Titelbalkicoon {icoon.Width}×{icoon.Height}");
        maximaliseer.Invoke();
        Assert.True(Retry.WhileFalse(() => venster.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Maximized, Wachttijd).Result);
        Assert.Equal("Herstellen", Zoek(venster, "VensterMaximaliseren").Name);
        Bewaar(venster, "17-gemaximaliseerd");

        Zoek(venster, "VensterMaximaliseren").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => venster.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Normal, Wachttijd).Result);
        Assert.Equal("BTW-Boeker", venster.Title);

        Sluit(venster);
    }

    /// <summary>
    /// Op een echte database: de teller volgt het regels toepassen zonder eerst naar Start te gaan, en de keuzelijst
    /// verklaart het verschil met het aantal van de gekozen rekening.
    /// </summary>
    [Fact(Timeout = Timeout)]
    public async Task Tellers_en_bankkeuze_volgen_het_regels_toepassen()
    {
        var db = Path.Combine(_datamap, "btw-boeker.btwdb");
        var beheer = new DatabaseBeheer();
        await beheer.MaakAanAsync(db, Wachtwoord);
        await using (var sessie = await beheer.OpenAsync(db, Wachtwoord))
        {
            const AdministratieSoort Adm = AdministratieSoort.Standaard;
            var boekhouding = new BoekhoudingDienst(sessie, TimeProvider.System);
            var bank = new BankDienst(sessie, TimeProvider.System);
            await boekhouding.RichtInAsync(Adm);
            if ((await boekhouding.LaadAsync(Adm)).Boekjaar(2026) is null)
            {
                await boekhouding.OpenBoekjaarAsync(Adm, 2026);
            }

            foreach (var (nummer, naam, soort) in new[] { (1100, "Betaal", RekeningSoort.Balans), (1110, "Spaar", RekeningSoort.Balans), (4115, "Energie", RekeningSoort.Resultaat) })
            {
                await boekhouding.BewaarRekeningAsync(Adm, new RekeningInvoer(null, nummer, naam, null, soort, RekeningRol.Geen, true));
            }

            static CamtBestand Bestand(string iban, params VbTransactie[] t) =>
                Camt053Lezer.Lees(CamtVoorbeeld.Stroom(CamtVoorbeeld.Xml(iban, "08", new VbAfschrift(new DateOnly(2026, 3, 2), 0, t))));

            var stand = await boekhouding.LaadAsync(Adm);
            CamtBestand[] bestanden =
            [
                Bestand(CamtVoorbeeld.Betaal,
                    new VbTransactie(-4500, "ICDT", "ESCT", "520", Ref: "E1", Naam: "Energie BV"),
                    new VbTransactie(-1000, "ICDT", "ESCT", "520", Ref: "W1", Naam: "Waterbedrijf", NtryRef: "2")),
                Bestand(CamtVoorbeeld.Spaar, new VbTransactie(500, Ref: "R1", Naam: "Rente")),
            ];
            await bank.ImporteerAsync(Adm, BankimportPlanner.Plan(stand, bestanden), new Dictionary<string, NieuweBankrekening>
            {
                [CamtVoorbeeld.Betaal] = new(stand.Rekeningen.Single(r => r.Nummer == 1100).Id, "RABO", "Betaalrekening"),
                [CamtVoorbeeld.Spaar] = new(stand.Rekeningen.Single(r => r.Nummer == 1110).Id, "RSPA", "Spaarrekening"),
            });
            await bank.BewaarRegelAsync(Adm, new BoekingsregelInvoer(
                null, "Energie", stand.Rekeningen.Single(r => r.Nummer == 4115).Id, new BoekingsregelVoorwaarden(NaamBevat: "energie"), null, true));
        }

        new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json"))
            .Bewaar(new GebruikersInstellingen { LaatsteDatabase = db, StartwizardGetoond = true });
        var venster = Start();
        VoerWachtwoordIn(venster);
        Assert.True(Retry.WhileFalse(() => venster.Title == "btw-boeker.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);

        Sneltoets(venster, VirtualKeyShort.KEY_1); // Boekhouding
        Zoek(venster, "BoekhoudingTabblad");
        Kies(venster, "Nav_Boekhouding.Bank");

        bool TellerIs(string sleutel, string tekst) =>
            venster.FindFirstDescendant(c => c.ByAutomationId(sleutel))?.Properties.HelpText.ValueOrDefault == tekst;
        bool KeuzeToont(string tekst)
        {
            // UI Automation toont de regels pas als de lijst open is.
            var keuze = Zoek(venster, "Bankrekeningkeuze").AsComboBox();
            keuze.Expand();
            try
            {
                return keuze.FindAllDescendants().Any(e => e.Properties.Name.ValueOrDefault == tekst);
            }
            finally
            {
                keuze.Collapse();
            }
        }

        Assert.True(Retry.WhileFalse(() => TellerIs("Nav_Boekhouding.Bank", "3 te doen"), Wachttijd).Result, "De teller begint niet op 3.");
        Assert.True(Retry.WhileFalse(() => KeuzeToont("Betaalrekening (2)"), Wachttijd).Result, "De keuzelijst toont niet 'Betaalrekening (2)'.");
        Assert.True(KeuzeToont("Spaarrekening (1)"), "De keuzelijst toont niet 'Spaarrekening (1)'.");

        // Besluit 38: geen knop Regels toepassen meer; een transactie toewijzen maakt net zo een concept.
        var transacties = Zoek(venster, "Banktransacties").AsGrid();
        transacties.Rows[0].Select();
        var rekening = Zoek(venster, "Toewijsrekening").AsComboBox();
        rekening.Select(rekening.Items.ToList().FindIndex(i => i.Name.StartsWith("4115", StringComparison.Ordinal)));
        // Besluit 52: bij een rekening zonder eerdere btw kiest de gebruiker het tarief zelf; pas dan staat de knop er.
        Zoek(venster, "Toewijsbtw").AsComboBox().Select("Geen btw");
        Zoek(venster, "Toewijzen").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => TellerIs("Nav_Boekhouding.Bank", "2 te doen"), Wachttijd).Result, "De teller van Bank liep niet mee.");
        Assert.True(Retry.WhileFalse(() => TellerIs("Nav_Boekhouding.Journaal", "1 te doen"), Wachttijd).Result, "Journaal kreeg geen teller voor het concept.");
        Assert.True(Retry.WhileFalse(() => KeuzeToont("Betaalrekening (1)"), Wachttijd).Result, "De keuzelijst liep niet mee.");
        Zoek(venster, "BoekhoudingTabblad"); // de pagina blijft staan

        Sluit(venster);
    }

    [Fact(Timeout = Timeout)]
    public async Task Meer_boekhouding_blijft_dicht_met_de_pijltjes_en_klapt_om_met_enter_en_spatie()
    {
        var db = Path.Combine(_datamap, "btw-boeker.btwdb");
        await new DatabaseBeheer().MaakAanAsync(db, Wachtwoord);
        new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json"))
            .Bewaar(new GebruikersInstellingen { LaatsteDatabase = db });

        var venster = Start();
        VoerWachtwoordIn(venster);
        Assert.True(Retry.WhileFalse(() => venster.Title == "btw-boeker.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);

        Sneltoets(venster, VirtualKeyShort.KEY_1); // Boekhouding
        Zoek(venster, "BoekhoudingTabblad");
        var rapporten = Zoek(venster, "Nav_Boekhouding.Rapporten");
        Assert.True(Retry.WhileFalse(
            () =>
            {
                venster.SetForeground();
                rapporten.Focus();
                return HeeftEigenFocus("Nav_Boekhouding.Rapporten");
            },
            Wachttijd,
            TimeSpan.FromMilliseconds(500)).Result, "Geen focus op de navigatieregel. " + Diagnose(venster));

        TypOpRegel("Nav_Boekhouding.Rapporten", VirtualKeyShort.DOWN);
        Assert.True(Retry.WhileFalse(() => HeeftEigenFocus("Nav_Boekhouding.Meer"), Wachttijd).Result, Diagnose(venster));
        Thread.Sleep(400);
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("Nav_Boekhouding.Boekingsregels")));
        Zoek(venster, "BoekhoudingTabblad");

        TypOpRegel("Nav_Boekhouding.Meer", VirtualKeyShort.ENTER);
        Zoek(venster, "Nav_Boekhouding.Boekingsregels");
        TypOpRegel("Nav_Boekhouding.Meer", VirtualKeyShort.SPACE);
        Assert.True(WachtTotWeg(venster, "Nav_Boekhouding.Boekingsregels"), "Spatie klapte Meer… niet in.");

        TypOpRegel("Nav_Boekhouding.Meer", VirtualKeyShort.SPACE);
        Zoek(venster, "Nav_Boekhouding.Boekingsregels");
        TypOpRegel("Nav_Boekhouding.Meer", VirtualKeyShort.DOWN);
        Assert.True(Retry.WhileFalse(() => Zoek(venster, "Nav_Boekhouding.Boekingsregels").AsListBoxItem().IsSelected, Wachttijd).Result, Diagnose(venster));

        Sluit(venster);
    }

    [Fact(Timeout = Timeout)]
    public async Task Boekhouding_leeg_beginnen_toont_subtabbladen_en_nieuwe_post()
    {
        var db = Path.Combine(_datamap, "btw-boeker.btwdb");
        await new DatabaseBeheer().MaakAanAsync(db, Wachtwoord);
        new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json"))
            .Bewaar(new GebruikersInstellingen { LaatsteDatabase = db });

        var venster = Start();
        VoerWachtwoordIn(venster);
        Assert.True(Retry.WhileFalse(() => venster.Title == "btw-boeker.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);

        Sneltoets(venster, VirtualKeyShort.KEY_1); // Boekhouding
        Zoek(venster, "BoekhoudingTabblad");
        Zoek(venster, "SjabloonInlezen");
        Bewaar(venster, "10-boekhouding-leeg");
        Zoek(venster, "LeegBeginnen").AsButton().Invoke();

        foreach (var onderdeel in new[] { "Journaal", "Bank", "Postvak", "Rapporten" })
        {
            Zoek(venster, $"Nav_Boekhouding.{onderdeel}");
        }

        KlikOp(venster, "Nav_Boekhouding.Meer"); // Inrichten onder Meer…
        foreach (var onderdeel in new[] { "Boekingsregels", "Relaties", "Rekeningschema", "Grootboekkaart", "Boekjaren" })
        {
            Zoek(venster, $"Nav_Boekhouding.{onderdeel}");
        }

        // Besluit 52: een nieuwe boeking begint met het eenvoudige formulier; zelf debet en credit invullen blijft mogelijk.
        Zoek(venster, "NieuwePost").AsButton().Invoke();
        Zoek(venster, "BoekingBedrag");
        Zoek(venster, "BoekingVoorbeeld").Patterns.ExpandCollapse.Pattern.Expand();
        Zoek(venster, "BoekingZelf").AsButton().Invoke();
        Zoek(venster, "PostEditor");
        Zoek(venster, "PostOmschrijving");
        Bewaar(venster, "11-boekhouding-nieuwe-post");

        // Besluit 50: een tarief kiezen geeft de onderregel; zonder btw-rekening een knop naar het rekeningschema.
        var regels = Zoek(venster, "PostRegels");
        Retry.WhileNull(() => regels.FindFirstDescendant(c => c.ByName("Btw").And(c.ByControlType(FlaUI.Core.Definitions.ControlType.ComboBox))), Wachttijd)
            .Result!.AsComboBox().Select("21 % incl.");
        regels.FindFirstDescendant(c => c.ByName("Debet").And(c.ByControlType(FlaUI.Core.Definitions.ControlType.Edit)))!.AsTextBox().Text = "10,47";
        Assert.True(Retry.WhileNull(() => regels.FindFirstDescendant(c => c.ByName("grondslag € 8,65 · btw € 1,82 → (nog geen btw-rekening)")), Wachttijd).Result is not null,
            "De onderregel met grondslag en btw verscheen niet. " + Diagnose(venster));
        Zoek(venster, "PostNaarRekeningschema");
        // Weer leeg, zodat afsluiten niet vraagt om de proefpost op te slaan.
        regels.FindFirstDescendant(c => c.ByName("Debet").And(c.ByControlType(FlaUI.Core.Definitions.ControlType.Edit)))!.AsTextBox().Text = string.Empty;
        regels.FindFirstDescendant(c => c.ByName("Btw").And(c.ByControlType(FlaUI.Core.Definitions.ControlType.ComboBox)))!.AsComboBox().Select("Geen btw");
        Kies(venster, "Nav_Boekhouding.Bank");
        Zoek(venster, "BankInlezen");
        Bewaar(venster, "13-boekhouding-bank");
        // Besluit 38: een lege lijst toont alleen het lege-schermblok met één knop, geen lege tabel.
        Kies(venster, "Nav_Boekhouding.Boekingsregels");
        Zoek(venster, "Leeg_Boekingsregels");
        Kies(venster, "Nav_Boekhouding.Relaties");
        Zoek(venster, "Leeg_Relaties").AsButton().Invoke();
        Zoek(venster, "RelatieNaam");
        Kies(venster, "Nav_Boekhouding.Rapporten");
        Zoek(venster, "Rapport");
        Bewaar(venster, "12-boekhouding-rapport");

        Sluit(venster);
    }

    [Fact(Timeout = Timeout)]
    public async Task Bijlage_bekijken_toont_de_pdf_in_het_voorbeeldvenster()
    {
        var db = Path.Combine(_datamap, "btw-boeker.btwdb");
        await new DatabaseBeheer().MaakAanAsync(db, Wachtwoord);
        await using (var sessie = await new DatabaseBeheer().OpenAsync(db, Wachtwoord))
        {
            var dienst = new BoekhoudingDienst(sessie, TimeProvider.System);
            var ver = Domain.Administraties.AdministratieSoort.Standaard;
            await dienst.RichtInAsync(ver);
            var energie = await dienst.BewaarRekeningAsync(ver, new RekeningInvoer(null, 4115, "Energie", null, Domain.Financien.Boekhouding.RekeningSoort.Resultaat, Domain.Financien.Boekhouding.RekeningRol.Geen, true));
            var bank = await dienst.BewaarRekeningAsync(ver, new RekeningInvoer(null, 1100, "Bank", null, Domain.Financien.Boekhouding.RekeningSoort.Balans, Domain.Financien.Boekhouding.RekeningRol.Geen, true));
            var stand = await dienst.LaadAsync(ver);
            var post = await dienst.BewaarConceptAsync(ver, new PostInvoer(null, stand.Dagboeken.Single().Id, DateOnly.FromDateTime(DateTime.Today), "Bouwmarkt",
            [
                new RegelInvoerId(energie, null, new Domain.Financien.Bedrag(2345), Domain.Financien.Bedrag.Nul),
                new RegelInvoerId(bank, null, Domain.Financien.Bedrag.Nul, new Domain.Financien.Bedrag(2345)),
            ]));
            await new BijlageDienst(sessie, new PdfPigTekstLezer(), TimeProvider.System)
                .VoegToeAsync(ver, [new BijlageBestand("bon.pdf", Testpdf.Maak("Bouwmarkt Voorbeeld", "Te betalen 23,45"))], post);
        }

        new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json"))
            .Bewaar(new GebruikersInstellingen { LaatsteDatabase = db });

        var venster = Start();
        VoerWachtwoordIn(venster);
        Assert.True(Retry.WhileFalse(() => venster.Title == "btw-boeker.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);

        Sneltoets(venster, VirtualKeyShort.KEY_1); // Boekhouding
        var posten = Zoek(venster, "Journaalposten").AsGrid();
        Assert.True(Retry.WhileFalse(() => posten.RowCount == 1, Wachttijd).Result, "De post staat niet in het Journaal.");
        posten.Rows[0].Select();
        var bekijken = Retry.WhileNull(() => venster.FindFirstDescendant(c => c.ByName("Bekijk bon.pdf")), Wachttijd).Result
            ?? throw new Xunit.Sdk.XunitException("Knop 'Bekijk bon.pdf' niet gevonden.");
        Bewaar(venster, "16-bijlagen");
        bekijken.AsButton().Invoke();

        var voorbeeld = Retry.WhileNull(() => venster.ModalWindows.FirstOrDefault(), Wachttijd).Result!;
        Assert.Equal("bon.pdf – Bijlage", voorbeeld.Title);
        var paginas = Zoek(voorbeeld, "BijlagePaginas");
        Assert.True(Retry.WhileFalse(() => paginas.Name == "1 pagina", Wachttijd).Result, $"Paginatekst: '{paginas.Name}'.");
        Bewaar(voorbeeld, "17-bijlage-voorbeeld");
        Zoek(voorbeeld, "BijlageSluiten").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => venster.ModalWindows.Length == 0, Wachttijd).Result);

        Sluit(venster);
    }

    [Fact(Timeout = Timeout)]
    public async Task Donker_thema_wordt_toegepast_zonder_fouten()
    {
        await Task.Yield();
        BewaarInstellingen(new GebruikersInstellingen { Thema = Thema.Donker, StartwizardGetoond = true });

        var venster = Start();

        Zoek(venster, "StartNieuw");
        Bewaar(venster, "05-startpagina-donker");
        Sluit(venster);
    }

    /// <summary>De eerste start opent de startwizard; ✕ werkt als "Later verder" en de wizard komt niet terug.</summary>
    [Fact(Timeout = Timeout)]
    public async Task Eerste_start_opent_de_startwizard_en_sluiten_werkt_als_later_verder()
    {
        await Task.Yield();
        var venster = Start();

        var wizard = Retry.WhileNull(() => venster.ModalWindows.FirstOrDefault(), Wachttijd).Result
            ?? throw new Xunit.Sdk.XunitException("De startwizard verscheen niet. " + Diagnose(venster));
        Assert.Equal("BTW-Boeker instellen", wizard.Title);
        Zoek(wizard, "StapWelkom");
        Bewaar(wizard, "06-startwizard-welkom");

        Zoek(wizard, "StartwizardVolgende").AsButton().Invoke();
        Zoek(wizard, "StartwizardNieuweDatabase");
        // Besluit 40: zonder database niet verder, en dan staat de knop er niet (geen uitgeschakelde knop).
        Assert.Null(wizard.FindFirstDescendant(cf => cf.ByAutomationId("StartwizardVolgende")));
        Assert.Null(wizard.FindFirstDescendant(cf => cf.ByAutomationId("StartwizardLaterVerder")));
        Bewaar(wizard, "07-startwizard-database");

        wizard.Close();
        Assert.True(Retry.WhileFalse(() => venster.ModalWindows.Length == 0, Wachttijd).Result, "De startwizard sloot niet. " + Diagnose(venster));
        Zoek(venster, "StartNieuw");
        Sluit(venster);

        var bewaard = new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json")).Laad();
        Assert.True(bewaard.StartwizardGetoond);
    }

    private void BewaarInstellingen(GebruikersInstellingen instellingen) =>
        new JsonInstellingenOpslag(Path.Combine(_datamap, "instellingen.json")).Bewaar(instellingen);

    /// <summary>In Eenvoudig is de menubalk weg; Alt toont hem tijdelijk. De wisselaar en de navigatiebalk staan links.</summary>
    [Fact(Timeout = Timeout)]
    public async Task Eenvoudig_verbergt_de_menubalk_en_alt_toont_hem_tijdelijk()
    {
        var db = Path.Combine(_datamap, "btw-boeker.btwdb");
        await new DatabaseBeheer().MaakAanAsync(db, Wachtwoord);
        BewaarInstellingen(new GebruikersInstellingen { LaatsteDatabase = db, Weergave = Weergavemodus.Eenvoudig, StartwizardGetoond = true });

        var venster = Start();
        VoerWachtwoordIn(venster);
        Assert.True(Retry.WhileFalse(() => venster.Title == "btw-boeker.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);

        Zoek(venster, "Navigatiebalk");
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("Administratiewisselaar"))); // besluit 26: geen wisselaar
        Zoek(venster, "Startkaarten");
        // Een ingeklapt element staat niet in de UI Automation-boom.
        Assert.Null(venster.FindFirstDescendant(c => c.ByAutomationId("Menubalk")));
        Bewaar(venster, "16-eenvoudig-zonder-menubalk");

        // Zoals Sneltoets: Alt pas sturen als de toetsenbordfocus aantoonbaar in dit app-proces ligt (in 1 van 6 runs kwam hij
        // anders niet aan); bij falen een schermafbeelding en Diagnose().
        if (!Retry.WhileFalse(() => { venster.SetForeground(); return HeeftEigenFocus(); }, Wachttijd, TimeSpan.FromMilliseconds(500)).Result)
        {
            throw new Xunit.Sdk.XunitException("De app kreeg de voorgrond niet; Alt is niet verstuurd. " + Diagnose(venster));
        }

        Keyboard.Type(VirtualKeyShort.ALT);
        ZoekMetDiagnose(venster, "Menubalk");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => venster.FindFirstDescendant(c => c.ByAutomationId("Menubalk")) is null, Wachttijd).Result,
            "De tijdelijke menubalk verdween niet na Escape.");

        Kies(venster, "Nav_Boekhouding.Bank"); // besluit 33: de onderdelen staan direct in de navigatie
        Zoek(venster, "BoekhoudingTabblad");
        Sluit(venster);
    }

    /// <summary>
    /// Schermafbeeldingen voor de website, uit een demodatabase met verzonnen gegevens, in licht en donker.
    /// Draait alleen als <c>BTWBOEKER_WEBSITE_SCHERMAFBEELDINGEN</c> naar een map wijst (de release-workflow zet dat).
    /// </summary>
    [Fact(Timeout = Timeout * 2)]
    [Trait("Categorie", "Schermafbeeldingen")]
    public async Task Schermafbeeldingen_voor_de_website_uit_de_demodatabase()
    {
        var uitvoer = Environment.GetEnvironmentVariable("BTWBOEKER_WEBSITE_SCHERMAFBEELDINGEN");
        if (string.IsNullOrWhiteSpace(uitvoer))
        {
            return;
        }

        Directory.CreateDirectory(uitvoer);
        var db = Path.Combine(_datamap, "vakantiehuis.btwdb");
        await Demodatabase.MaakAsync(db, DateTimeOffset.Now);

        foreach (var (thema, naam) in new[] { (Thema.Licht, "licht"), (Thema.Donker, "donker") })
        {
            BewaarInstellingen(new GebruikersInstellingen { LaatsteDatabase = db, Thema = thema, StartwizardGetoond = true });
            var venster = Start();
            VoerWachtwoordIn(venster, Demodatabase.Wachtwoord);
            Assert.True(
                Retry.WhileFalse(() => venster.Title == "vakantiehuis.btwdb – BTW-Boeker", Wachttijd).Result,
                venster.Title);
            ZetVenstergrootte(venster);

            Zoek(venster, "Startkaarten");
            Schermafbeelding(venster, uitvoer, $"start-{naam}");
            Kies(venster, "Nav_Boekhouding.Journaal");
            Zoek(venster, "Journaalposten");
            Schermafbeelding(venster, uitvoer, $"boekhouding-{naam}");
            Kies(venster, "Nav_Boekhouding.Rapporten");
            Zoek(venster, "Rapport");
            Schermafbeelding(venster, uitvoer, $"rapport-{naam}");
            Sluit(venster);
            _app!.Dispose();
            _app = null;
        }
    }

    /// <summary>
    /// Alle schermen met verzonnen gegevens, om de eenvoud en samenhang te beoordelen (besluit 54). Draait alleen als
    /// <c>BTWBOEKER_REVIEW</c> naar een map wijst.
    /// </summary>
    [Fact(Timeout = Timeout * 2)]
    [Trait("Categorie", "Schermafbeeldingen")]
    public async Task Alle_schermen_voor_de_review()
    {
        var uitvoer = Environment.GetEnvironmentVariable("BTWBOEKER_REVIEW");
        if (string.IsNullOrWhiteSpace(uitvoer))
        {
            return;
        }

        Directory.CreateDirectory(uitvoer);
        var db = Path.Combine(_datamap, "vakantiehuis.btwdb");
        await Demodatabase.MaakAsync(db, DateTimeOffset.Now);
        await using (var sessie = await Demodatabase.OpenAsync(db))
        {
            var dienst = new Application.Boekhouding.BoekhoudingDienst(sessie, TimeProvider.System);
            var stand = await dienst.LaadAsync(Domain.Administraties.AdministratieSoort.Standaard);
            var datum = DateOnly.FromDateTime(DateTime.Today).AddDays(-5);
            var afschrift = Application.Bank.Camt053Lezer.Lees(Application.Tests.Bank.CamtVoorbeeld.Stroom(Application.Tests.Bank.CamtVoorbeeld.Xml(
                Application.Tests.Bank.CamtVoorbeeld.Betaal, "08", new Application.Tests.Bank.VbAfschrift(datum, 0,
                [
                    new(-12100, "ICDT", "ESCT", "520", Ref: "E1", Naam: "Energie Voorbeeld BV"),
                    new(-3495, "ICDT", "ESCT", "520", Ref: "E2", Naam: "Bouwmarkt Voorbeeld", NtryRef: "2"),
                    new(96800, "RCDT", "ESCT", "544", Ref: "E3", Naam: "Verhuurorganisatie Voorbeeld", NtryRef: "3"),
                ]))));
            var voorstel = Application.Bank.BankimportPlanner.Plan(stand, [afschrift]);
            await new Application.Bank.BankDienst(sessie, TimeProvider.System).ImporteerAsync(Domain.Administraties.AdministratieSoort.Standaard, voorstel,
                voorstel.Rekeningen.ToDictionary(r => r.Iban.Waarde, _ => new Application.Bank.NieuweBankrekening(stand.Rekeningen.Single(r => r.Nummer == 1100).Id, "BANK", "Betaalrekening")));
        }

        BewaarInstellingen(new GebruikersInstellingen { LaatsteDatabase = db, Thema = Thema.Licht, StartwizardGetoond = true });
        var venster = Start();
        VoerWachtwoordIn(venster, Demodatabase.Wachtwoord);
        Assert.True(Retry.WhileFalse(() => venster.Title == "vakantiehuis.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);
        ZetVenstergrootte(venster);
        void Foto(string naam)
        {
            venster.SetForeground();
            Schermafbeelding(venster, uitvoer, naam);
        }

        Zoek(venster, "Stappen");
        Foto("01-start");
        Kies(venster, "Nav_Boekhouding.Btw");
        Zoek(venster, "BtwTotaal");
        Foto("02-btw");
        Zoek(venster, "Hulpknop").AsButton().Invoke();
        Zoek(venster, "HulpTitel");
        Foto("03-btw-hulp");
        Kies(venster, "Nav_Boekhouding.Bank");
        Zoek(venster, "Banktransacties").AsGrid().Rows[0].Select();
        Zoek(venster, "Toewijsrekening");
        Foto("04-bank-hulp");
        Zoek(venster, "HulpSluiten").AsButton().Invoke();
        Foto("05-bank");
        Kies(venster, "Nav_Boekhouding.Journaal");
        Zoek(venster, "Journaalposten");
        Foto("06-journaal");
        Zoek(venster, "NieuwePost").AsButton().Invoke();
        Zoek(venster, "BoekingBedrag").AsTextBox().Text = "121,00";
        Zoek(venster, "BoekingVoorbeeld").Patterns.ExpandCollapse.Pattern.Expand();
        Foto("07-nieuwe-boeking");
        Zoek(venster, "BoekingZelf").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => venster.ModalWindows.Length > 0, Wachttijd).Result, "Geen vraag om de half ingevulde boeking te verwerpen.");
        venster.ModalWindows[0].FindFirstDescendant(c => c.ByAutomationId("6").Or(c.ByName("Ja")).Or(c.ByName("Yes")))!.AsButton().Invoke();
        Zoek(venster, "PostEditor");
        Foto("08-zelf-debet-credit");
        Kies(venster, "Nav_Boekhouding.Postvak");
        Foto("09-bonnen");
        Kies(venster, "Nav_Boekhouding.Rapporten");
        Zoek(venster, "Rapport");
        Foto("10-rapporten");
        KlikOp(venster, "Nav_Boekhouding.Meer");
        foreach (var (onderdeel, nummer) in new[] { ("Boekingsregels", 11), ("Relaties", 12), ("Rekeningschema", 13), ("Grootboekkaart", 14), ("Boekjaren", 15) })
        {
            Kies(venster, $"Nav_Boekhouding.{onderdeel}");
            Foto($"{nummer}-{onderdeel.ToLowerInvariant()}");
        }

        Kies(venster, "Nav_Instellingen");
        Zoek(venster, "AdministratieNaam");
        Foto("16-instellingen");
        Sluit(venster);
    }

    /// <summary>
    /// Snelheidsmeting in de echte app op een demodatabase met vijf jaar verzonnen verhuur (<see cref="Meerjarendemo"/>).
    /// Doorloopt twee keer alle pagina's en onderdelen, sluit de app en zet de tijden uit het logbestand ("Duur …") in
    /// een tabel: de eerste keer en het gemiddelde daarna. Draait alleen als <c>BTWBOEKER_SNELHEID</c> naar een map wijst.
    /// </summary>
    [Fact(Timeout = Timeout * 3)]
    [Trait("Categorie", "Snelheid")]
    public async Task Snelheidsmeting_met_een_meerjarige_demodatabase()
    {
        var uitvoer = Environment.GetEnvironmentVariable("BTWBOEKER_SNELHEID");
        if (string.IsNullOrWhiteSpace(uitvoer))
        {
            return;
        }

        Directory.CreateDirectory(uitvoer);
        var db = Path.Combine(_datamap, "meerjarig.btwdb");
        var opbouw = Stopwatch.StartNew();
        var (posten, transacties) = await Meerjarendemo.MaakAsync(db, DateTimeOffset.Now);
        opbouw.Stop();

        BewaarInstellingen(new GebruikersInstellingen { LaatsteDatabase = db, StartwizardGetoond = true });
        var venster = Start();
        VoerWachtwoordIn(venster, Meerjarendemo.Wachtwoord);
        Assert.True(Retry.WhileFalse(() => venster.Title == "meerjarig.btwdb – BTW-Boeker", Wachttijd).Result, venster.Title);
        Zoek(venster, "Startkaarten");
        var gewijzigdNa = new List<string>(); // alleen bekijken mag Boekhouding niet als gewijzigd markeren

        for (var ronde = 0; ronde < 2; ronde++)
        {
            Stap(venster, "Nav_Boekhouding.Journaal", "Journaalposten");
            ControleerOngewijzigd(venster, "Journaal", gewijzigdNa);
            Stap(venster, "Nav_Boekhouding.Bank");
            ControleerOngewijzigd(venster, "Bank", gewijzigdNa);
            Stap(venster, "Nav_Boekhouding.Postvak");
            ControleerOngewijzigd(venster, "Postvak", gewijzigdNa);
            Stap(venster, "Nav_Boekhouding.Rapporten", "Rapportkeuze");
            var rapporten = Zoek(venster, "Rapportkeuze").AsComboBox();
            for (var i = 0; i < rapporten.Items.Length; i++)
            {
                rapporten.Select(i);
                Thread.Sleep(800); // het overzicht wordt op de achtergrond gemaakt
                ControleerOngewijzigd(venster, $"rapport {i}", gewijzigdNa);
            }

            rapporten.Collapse();
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            if (venster.FindFirstDescendant(c => c.ByAutomationId("Nav_Boekhouding.Rekeningschema")) is null)
            {
                KlikOp(venster, "Nav_Boekhouding.Meer");
            }

            ZoekMetDiagnose(venster, "Nav_Boekhouding.Boekingsregels");

            foreach (var onderdeel in new[] { "Boekingsregels", "Relaties", "Rekeningschema", "Grootboekkaart", "Boekjaren" })
            {
                Stap(venster, "Nav_Boekhouding." + onderdeel);
                ControleerOngewijzigd(venster, onderdeel, gewijzigdNa);
            }

            Stap(venster, "Nav_Instellingen", "Instellingen");
            Stap(venster, "Nav_Start", "Startkaarten");
        }

        // Het sluiten zelf ook meten (pagina's opruimen, sessie sluiten); hooguit 90 s wachten.
        EindigMenumodus(venster);
        var sluiten = Stopwatch.StartNew();
        venster.Close();
        var gesloten = Retry.WhileFalse(() => _app!.HasExited, TimeSpan.FromSeconds(90)).Result;
        sluiten.Stop();
        var openDialogen = string.Empty;
        if (!gesloten)
        {
            openDialogen = string.Join(", ", venster.ModalWindows.Select(d => $"'{d.Title}': {d.FindFirstDescendant(c => c.ByControlType(ControlType.Text))?.Name}"));
            Capture.Element(venster).ToFile(Path.Combine(uitvoer, "snelheid-niet-gesloten.png"));
            _app!.Kill();
        }

        var logs = Directory.GetFiles(Path.Combine(_datamap, "logs"), "*.log");
        var stempel = $"{DateTime.Now:yyyy-MM-dd-HHmm}";
        var rapport = Snelheidsrapport.Maak(logs, posten, transacties, opbouw.Elapsed)
            + Environment.NewLine + (gesloten
                ? $"Afsluiten van de app (venster sluiten tot proces weg): {sluiten.ElapsedMilliseconds} ms.{Environment.NewLine}"
                : $"Afsluiten: de app was na 90 s nog niet afgesloten.{Environment.NewLine}");
        await File.WriteAllTextAsync(Path.Combine(uitvoer, $"snelheid-{stempel}.md"), rapport);
        foreach (var log in logs)
        {
            File.Copy(log, Path.Combine(uitvoer, $"snelheid-{stempel}-{Path.GetFileName(log)}"), overwrite: true); // alleen verzonnen gegevens
        }

        Assert.True(gewijzigdNa.Count == 0, "Alleen bekijken markeerde Boekhouding als gewijzigd na: " + string.Join(", ", gewijzigdNa));
        Assert.True(gesloten, $"De app sloot niet binnen 90 s af. Open dialogen: {openDialogen}");
        Assert.Contains("Openen database", rapport, StringComparison.Ordinal);
    }

    /// <summary>De knop Opslaan van Boekhouding staat er alleen bij een echte wijziging.</summary>
    private static void ControleerOngewijzigd(Window venster, string stap, List<string> gewijzigdNa)
    {
        if (gewijzigdNa.Count == 0 && venster.FindFirstDescendant(c => c.ByAutomationId("BoekhoudingOpslaan")) is not null)
        {
            gewijzigdNa.Add(stap);
        }
    }

    /// <summary>Kiest een regel in de navigatiebalk en wacht tot de pagina er is en het laden is uitgelopen.</summary>
    private static void Stap(Window venster, string navigatie, string? wachtOp = null)
    {
        Kies(venster, navigatie);
        if (wachtOp is not null)
        {
            Zoek(venster, wachtOp);
        }

        Thread.Sleep(1000); // laden gebeurt op de achtergrond; de meting zelf komt uit het logbestand
    }

    /// <summary>
    /// Een vaste grootte van 1440×900 linksboven in het werkgebied, als het scherm groot genoeg is; gemaximaliseerd viel de
    /// rechterkant op een breed scherm buiten de opname. Op een klein scherm (de GitHub-runner heeft 1024×768) gemaximaliseerd,
    /// zodat het venster altijd binnen het scherm valt.
    /// </summary>
    private static void ZetVenstergrootte(Window venster)
    {
        var werkgebied = System.Windows.SystemParameters.WorkArea;
        if (werkgebied.Width >= 1440 && werkgebied.Height >= 900 && venster.Patterns.Window.IsSupported && venster.Patterns.Transform.IsSupported)
        {
            venster.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
            Retry.WhileFalse(() => venster.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Normal, Wachttijd);
            venster.Patterns.Transform.Pattern.Move(werkgebied.Left, werkgebied.Top);
            venster.Patterns.Transform.Pattern.Resize(1440, 900);
            return;
        }

        if (venster.Patterns.Window.IsSupported)
        {
            venster.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
            Retry.WhileFalse(() => venster.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Maximized, Wachttijd);
        }
    }

    private static void Schermafbeelding(Window venster, string map, string naam)
    {
        Thread.Sleep(600); // Animaties van het Fluent-thema en het laden van de pagina laten uitlopen.
        Capture.Element(venster).ToFile(Path.Combine(map, $"btw-boeker-{naam}.png"));
    }

    private static void Kies(AutomationElement venster, string automationId) => Zoek(venster, automationId).AsListBoxItem().Select();

    /// <summary>Een echte muisklik. <i>Meer…</i> klapt alleen om op een bewuste actie, niet op een selectie.</summary>
    private static void KlikOp(Window venster, string automationId)
    {
        venster.SetForeground();
        Zoek(venster, automationId).Click();
    }

    /// <summary>Typt alleen als de focus op deze regel van dit app-proces ligt; zo komen de toetsen nooit in een ander venster.</summary>
    private void TypOpRegel(string automationId, VirtualKeyShort toets)
    {
        Assert.True(Retry.WhileFalse(() => HeeftEigenFocus(automationId), Wachttijd).Result, $"Geen focus op {automationId}.");
        Keyboard.Type(toets);
    }

    private static bool WachtTotWeg(AutomationElement venster, string automationId) =>
        Retry.WhileFalse(() => venster.FindFirstDescendant(c => c.ByAutomationId(automationId)) is null, Wachttijd).Result;

    /// <summary>
    /// Typt het wachtwoord alleen als het wachtwoordveld van déze app de toetsenbordfocus heeft. Zonder voorgrond (Windows
    /// foreground lock) kwamen de toetsen elders terecht; nu stopt de test dan zonder te typen, zodat het testwachtwoord
    /// nooit in een ander venster belandt.
    /// </summary>
    private void VoerWachtwoordIn(Window venster, string wachtwoord = Wachtwoord)
    {
        var dialoog = Retry.WhileNull(() => venster.ModalWindows.FirstOrDefault(), Wachttijd).Result
            ?? throw new Xunit.Sdk.XunitException("Het wachtwoordvenster verscheen niet. " + Diagnose(venster));
        Assert.Equal("Administratie openen", dialoog.Title);
        var veld = Zoek(dialoog, "Wachtwoord");
        var gefocust = Retry.WhileFalse(
            () =>
            {
                venster.SetForeground();
                dialoog.SetForeground();
                veld.Focus();
                return HeeftEigenFocus("Wachtwoord");
            },
            Wachttijd,
            TimeSpan.FromMilliseconds(500)).Result;
        if (!gefocust)
        {
            throw new Xunit.Sdk.XunitException("Het wachtwoordveld kreeg geen toetsenbordfocus; er is niets getypt. " + Diagnose(venster));
        }

        Keyboard.Type(wachtwoord);
        Keyboard.Type(VirtualKeyShort.ENTER);
    }

    /// <summary>
    /// Vangnet: een toets die nog ingedrukt staat (bijvoorbeeld Alt) maakt van elke volgende toets een sneltoets, ook in
    /// volgende tests. <c>Keyboard.Press</c> drukt alleen in; deze tests gebruiken daarom <c>Keyboard.Type</c> (in en uit).
    /// </summary>
    private static void LaatToetsenLos()
    {
        foreach (var toets in new[] { VirtualKeyShort.ALT, VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.ESCAPE, VirtualKeyShort.ENTER })
        {
            Keyboard.Release(toets);
        }
    }

    /// <summary>De systeembrede focus ligt in dit app-proces (en, als opgegeven, op het element met deze AutomationId).</summary>
    private bool HeeftEigenFocus(string? automationId = null)
    {
        var focus = _automation.FocusedElement();
        return focus is not null && focus.Properties.ProcessId.ValueOrDefault == _app!.ProcessId
            && (automationId is null || focus.Properties.AutomationId.ValueOrDefault == automationId);
    }

    private Window Start()
    {
        var info = new ProcessStartInfo(ExePad()) { UseShellExecute = false };
        info.Environment["BTW_BOEKER_DATAMAP"] = _datamap;
        _app = FlauiApplicatie.Launch(info);
        var venster = _app.GetMainWindow(_automation, Wachttijd);
        Assert.NotNull(venster);
        venster.SetForeground();
        return venster;
    }

    private static AutomationElement Zoek(AutomationElement bron, string automationId) =>
        Retry.WhileNull(() => bron.FindFirstDescendant(c => c.ByAutomationId(automationId)), Wachttijd).Result
        ?? throw new Xunit.Sdk.XunitException($"Element '{automationId}' niet gevonden.");

    /// <summary>
    /// Zoals <see cref="Zoek"/>, maar bij falen altijd een schermafbeelding (in %TEMP%\btw-boeker-ui-fouten, of in
    /// BTWBOEKER_SCREENSHOTS) en de diagnose plus een eventuele foutmelding van de pagina in de melding.
    /// </summary>
    private AutomationElement ZoekMetDiagnose(Window venster, string automationId, string? foutmeldingId = null)
    {
        var element = Retry.WhileNull(() => venster.FindFirstDescendant(c => c.ByAutomationId(automationId)), Wachttijd).Result;
        if (element is not null)
        {
            return element;
        }

        var map = Environment.GetEnvironmentVariable("BTWBOEKER_SCREENSHOTS") ?? Path.Combine(Path.GetTempPath(), "btw-boeker-ui-fouten"); // blijft na de test bestaan
        var bestand = Path.Combine(map, $"fout-{automationId}-{DateTime.Now:HHmmss}.png");
        try
        {
            Directory.CreateDirectory(map);
            Capture.Element(venster).ToFile(bestand);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            bestand = "(geen schermafbeelding: " + ex.Message + ")";
        }

        var fout = foutmeldingId is null ? null : venster.FindFirstDescendant(c => c.ByAutomationId(foutmeldingId))?.Name;
        throw new Xunit.Sdk.XunitException(
            $"Element '{automationId}' niet gevonden. {Diagnose(venster)}; foutmelding pagina: '{fout ?? "(geen)"}'; schermafbeelding: {bestand}");
    }

    private string Diagnose(Window venster)
    {
        var focus = _automation.FocusedElement();
        return $"Titel: '{venster.Title}'; focus: {focus?.ControlType} '{focus?.Name}' (proces {focus?.Properties.ProcessId.ValueOrDefault}, app {_app?.ProcessId})";
    }

    /// <summary>Toetsenbordinvoer gaat alleen naar de app als die de voorgrond heeft en niet in de menumodus staat.</summary>
    private void Sneltoets(Window venster, VirtualKeyShort toets)
    {
        EindigMenumodus(venster);
        if (!Retry.WhileFalse(() => { venster.SetForeground(); return HeeftEigenFocus(); }, Wachttijd, TimeSpan.FromMilliseconds(500)).Result)
        {
            throw new Xunit.Sdk.XunitException("De app kreeg de voorgrond niet; de sneltoets is niet verstuurd. " + Diagnose(venster));
        }

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, toets);
    }

    /// <summary>
    /// Na het openklappen van een menu via UI Automation kan het venster in de menumodus blijven (focus op een MenuItem);
    /// dan komen sneltoetsen en <c>Close()</c> niet aan. Escape beëindigt de menumodus.
    /// </summary>
    private void EindigMenumodus(Window venster)
    {
        venster.SetForeground();
        for (var poging = 0; poging < 4 && _automation.FocusedElement()?.ControlType == ControlType.MenuItem; poging++)
        {
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            Thread.Sleep(200);
        }

        Assert.True(_automation.FocusedElement()?.ControlType != ControlType.MenuItem, "De menumodus eindigt niet. " + Diagnose(venster));
    }

    private void Sluit(Window venster)
    {
        EindigMenumodus(venster);
        Assert.True(
            Retry.WhileFalse(() => { venster.SetForeground(); return HeeftEigenFocus(); }, Wachttijd, TimeSpan.FromMilliseconds(500)).Result,
            "De app kreeg de voorgrond niet; sluiten is afgebroken. " + Diagnose(venster));
        var voorSluiten = Diagnose(venster);
        venster.Close();
        if (!Retry.WhileFalse(() => _app!.HasExited, Wachttijd).Result)
        {
            var vensters = _app!.GetAllTopLevelWindows(_automation).Select(v => $"{v.ControlType} '{v.Title}'").ToList();
            // Altijd opruimen, zodat een achtergebleven venster de volgende tests niet beïnvloedt.
            _app.Kill();
            throw new Xunit.Sdk.XunitException(
                $"De applicatie sloot niet af. Vóór het sluiten: {voorSluiten}. Nog open: {string.Join(", ", vensters)}.");
        }
    }

    private static void Bewaar(AutomationElement element, string naam)
    {
        var map = Environment.GetEnvironmentVariable("BTWBOEKER_SCREENSHOTS");
        if (map is null)
        {
            return;
        }

        Directory.CreateDirectory(map);
        Thread.Sleep(300); // Animaties van het Fluent-thema laten uitlopen.
        Capture.Element(element).ToFile(Path.Combine(map, naam + ".png"));
    }

    private static string ExePad()
    {
        // tests/BtwBoeker.App.Tests/bin/<Configuratie>/<tfm>/ -> src/BtwBoeker.App/bin/<Configuratie>/<tfm>/ (nu net10.0-windows10.0.19041.0)
        var testmap = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var configuratie = testmap.Parent!.Name;
        var root = testmap.Parent.Parent!.Parent!.Parent!.Parent!.FullName;
        var pad = Path.Combine(root, "src", "BtwBoeker.App", "bin", configuratie, testmap.Name, "BTW-Boeker.exe");
        Assert.True(File.Exists(pad), $"BTW-Boeker.exe niet gevonden op {pad}. Bouw eerst de oplossing.");
        return pad;
    }
}
