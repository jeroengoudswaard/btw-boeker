using System.Text;
using BtwBoeker.App.ViewModels.Boekhouding;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Application.Tests.Bank;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.App.Tests.Boekhouding;

/// <summary>
/// Besluiten 52 en 53: boeken zonder kennis van debet en credit, vanuit het journaal, de bank of een bon.
/// </summary>
public sealed class EenvoudigeFlowTests : IDisposable
{
    private readonly BoekhoudingTestomgeving _omgeving = new();
    private readonly List<string> _mappen = [];

    public void Dispose()
    {
        _omgeving.Dispose();
        _mappen.ForEach(m => Directory.Delete(m, recursive: true));
    }

    private async Task<BoekhoudingStand> StandAsync() => await new BoekhoudingDienst(_omgeving.Sessie, _omgeving.Tijd).LaadAsync(AdministratieSoort.Standaard);

    private static string Toon(Journaalpost post) => string.Join(" | ", post.Regels.Select(r => $"{r.Rekening.Naam} {r.Saldo}"));

    private static Btwtarief Tarief(string tekst) => BoekingsregelRegel.Btwtarieven.Single(t => t.Tekst == tekst);

    private static async Task<EenvoudigeBoekingViewModel> NieuwAsync(BoekhoudingViewModel vm)
    {
        await vm.NieuweBoekingCommand.ExecuteAsync(null);
        return vm.EenvoudigeBoeking!;
    }

    [Fact]
    public async Task Een_nieuwe_boeking_vraagt_gewone_dingen_en_maakt_de_post()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var boeking = await NieuwAsync(vm);
        Assert.True(vm.IsDetailOpen);
        Assert.Null(vm.Editor);
        Assert.True(boeking.IsUitgave);
        Assert.Equal([4115], boeking.Rekeningen.Select(r => r.Nummer)); // alleen kosten bij een uitgave

        boeking.Bedragtekst = "10,47";
        boeking.GekozenRekening = boeking.Rekeningen[0];
        boeking.Omschrijving = "Energie november";
        Assert.Equal("Kies of er btw op de bon staat.", boeking.Fout);
        boeking.GekozenBtwtarief = Tarief("21 %");
        Assert.Null(boeking.Fout);
        Assert.Equal("Waarvan € 1,82 btw; die krijgt u terug.", boeking.Btwuitleg);
        Assert.Equal(["4115 Energie: erbij € 8,65 (debet)", "Voorbelasting: erbij € 1,82 (debet)", "Crediteuren, nog te betalen: € 10,47 (credit)"], boeking.Voorbeeld);

        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        Assert.Null(vm.EenvoudigeBoeking);
        var post = (await StandAsync()).Posten.Single(p => p.Omschrijving == "Energie november");
        Assert.Equal("Energie 865 | Voorbelasting 182 | Crediteuren -1047", Toon(post));
        Assert.False(post.IsGeboekt);
    }

    [Fact]
    public async Task Een_inkomst_van_de_verhuur_krijgt_het_tarief_van_dat_jaar_voorgesteld()
    {
        var boeking = await NieuwAsync(await _omgeving.OpenIngerichtAsync());

        boeking.IsInkomst = true;

        Assert.False(boeking.IsUitgave);
        Assert.Equal([8020], boeking.Rekeningen.Select(r => r.Nummer));
        Assert.Equal("21 %", boeking.GekozenBtwtarief!.Tekst); // besluit 12: logies vanaf 2026
        boeking.Datum = new DateTime(2025, 12, 1);
        Assert.Equal("9 %", boeking.GekozenBtwtarief.Tekst);
    }

    /// <summary>De app onthoudt het laatste tarief per rekening, zodat u na een kwartaal niet opnieuw hoeft te bedenken hoe het zat.</summary>
    [Fact]
    public async Task De_tweede_keer_staat_het_tarief_er_al()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var eerste = await NieuwAsync(vm);
        (eerste.Bedragtekst, eerste.Omschrijving, eerste.GekozenRekening, eerste.GekozenBtwtarief) = ("12,10", "Eerste", eerste.Rekeningen[0], Tarief("21 %"));
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        var tweede = await NieuwAsync(vm);
        tweede.GekozenRekening = tweede.Rekeningen[0];

        Assert.Equal("21 %", tweede.GekozenBtwtarief!.Tekst);
    }

    /// <summary>De afrekening van de verhuurorganisatie: huur min commissie is wat er op de bank komt.</summary>
    [Fact]
    public async Task Ingehouden_commissie_hoort_bij_de_inkomst()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var boeking = await NieuwAsync(vm);
        (boeking.IsInkomst, boeking.Bedragtekst, boeking.Omschrijving) = (true, "1.210,00", "Afrekening juni");
        Assert.Null(boeking.Nettotekst);

        boeking.InhoudingToevoegenCommand.Execute(null);
        var inhouding = Assert.Single(boeking.Inhoudingen);
        Assert.Equal("Vul bij de ingehouden kosten een bedrag in.", boeking.Fout);
        (inhouding.Bedragtekst, inhouding.GekozenRekening, inhouding.GekozenBtwtarief) = ("242,00", inhouding.Rekeningen[0], Tarief("21 %"));
        Assert.Null(boeking.Fout);
        Assert.Equal("Op de bank komt € 968,00.", boeking.Nettotekst);
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        Assert.Equal("Debiteuren 96800 | Verhuur huisje -100000 | Te betalen btw -21000 | Energie 20000 | Voorbelasting 4200",
            Toon((await StandAsync()).Posten.Single(p => p.Omschrijving == "Afrekening juni")));
    }

    [Fact]
    public async Task Een_prive_uitgave_op_de_bank_is_een_klik()
    {
        var vm = await OpenMetTransactieAsync(2500);

        await vm.PriveCommand.ExecuteAsync(null);

        Assert.Equal("Bank -2500 | Privé 2500", Toon((await StandAsync()).Posten.Single(p => p.Dagboek.Soort == DagboekSoort.Bank)));
    }

    [Fact]
    public async Task Een_half_ingevulde_boeking_verdwijnt_pas_na_bevestiging()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var boeking = await NieuwAsync(vm);
        boeking.Bedragtekst = "10,00";
        _omgeving.Dialogen.BevestigAntwoord = false;

        await vm.SluitDetailCommand.ExecuteAsync(null);
        Assert.Same(boeking, vm.EenvoudigeBoeking);
        Assert.True(vm.HeeftOnopgeslagenWijzigingen);

        _omgeving.Dialogen.BevestigAntwoord = true;
        await vm.SluitDetailCommand.ExecuteAsync(null);
        Assert.Null(vm.EenvoudigeBoeking);
    }

    [Fact]
    public async Task Wie_wil_vult_zelf_debet_en_credit_in()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        await NieuwAsync(vm);

        vm.NieuwePostCommand.Execute(null);

        Assert.Null(vm.EenvoudigeBoeking);
        Assert.NotNull(vm.Editor);
    }

    /// <summary>Besluit 12: de gebruiker kan het voorstel overschrijven, en dan blijft zijn keuze staan.</summary>
    [Fact]
    public async Task Een_zelf_gekozen_tarief_blijft_staan()
    {
        var boeking = await NieuwAsync(await _omgeving.OpenIngerichtAsync());
        boeking.IsInkomst = true;
        boeking.GekozenBtwtarief = Tarief("9 %"); // een verblijf in 2025, afgerekend in 2026

        boeking.Datum = new DateTime(2026, 1, 8);
        Assert.Equal("9 %", boeking.GekozenBtwtarief!.Tekst);
        boeking.GekozenRekening = null;
        boeking.GekozenRekening = boeking.Rekeningen[0];
        Assert.Equal("9 %", boeking.GekozenBtwtarief!.Tekst);

        boeking.GekozenBtwtarief = Tarief("Geen btw");
        boeking.Datum = new DateTime(2026, 2, 8);
        Assert.Equal("Geen btw", boeking.GekozenBtwtarief!.Tekst);
    }

    /// <summary>Besluit 52: het tarief is leeg zolang de app het niet weet, ook na een eerder voorstel.</summary>
    [Fact]
    public async Task Een_voorstel_verdwijnt_als_het_niet_meer_past()
    {
        await _omgeving.OpenIngerichtAsync();
        var dienst = new BoekhoudingDienst(_omgeving.Sessie, _omgeving.Tijd);
        await dienst.BewaarRekeningAsync(AdministratieSoort.Standaard, new RekeningInvoer(null, 4300, "Verzekering", null, RekeningSoort.Resultaat, RekeningRol.Geen, true));
        var vm = _omgeving.Maak();
        await vm.VernieuwCommand.ExecuteAsync(null);
        var eerste = await NieuwAsync(vm);
        (eerste.Bedragtekst, eerste.Omschrijving, eerste.GekozenRekening, eerste.GekozenBtwtarief) = ("12,10", "Eerste", eerste.Rekeningen.Single(r => r.Nummer == 4115), Tarief("21 %"));
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        var boeking = await NieuwAsync(vm);
        boeking.GekozenRekening = boeking.Rekeningen.Single(r => r.Nummer == 4115);
        Assert.Equal("21 %", boeking.GekozenBtwtarief!.Tekst);
        boeking.GekozenRekening = boeking.Rekeningen.Single(r => r.Nummer == 4300);
        Assert.Null(boeking.GekozenBtwtarief);

        boeking.IsInkomst = true;
        Assert.NotNull(boeking.GekozenBtwtarief);
        boeking.InhoudingToevoegenCommand.Execute(null);
        var inhouding = boeking.Inhoudingen.Single();
        inhouding.GekozenRekening = inhouding.Rekeningen.Single(r => r.Nummer == 4115);
        Assert.Equal("21 %", inhouding.GekozenBtwtarief!.Tekst);
        inhouding.GekozenRekening = inhouding.Rekeningen.Single(r => r.Nummer == 4300);
        Assert.Null(inhouding.GekozenBtwtarief);
        inhouding.GekozenBtwtarief = Tarief("Geen btw");
        inhouding.GekozenRekening = inhouding.Rekeningen.Single(r => r.Nummer == 4115);
        Assert.Equal("Geen btw", inhouding.GekozenBtwtarief!.Tekst);

        boeking.IsUitgave = true;
        Assert.Null(boeking.GekozenBtwtarief);
    }

    // ---- Bank ----------------------------------------------------------------------------------------

    private async Task<BoekhoudingViewModel> OpenMetTransactieAsync(int centen)
    {
        var vm = await _omgeving.OpenMetBankrekeningenAsync();
        _omgeving.Dialogen.CamtBestanden =
        [
            _omgeving.CamtBestand(CamtVoorbeeld.Betaal, new VbAfschrift(new DateOnly(2026, 2, 2), 79950, new VbTransactie(-centen, "ICDT", "ESCT", "520", Ref: "E1", Naam: "Energie BV"))),
        ];
        _omgeving.Dialogen.BankImport = async wizard =>
        {
            await wizard.VolgendeCommand.ExecuteAsync(null);
            wizard.Rekeningen.Single(r => r.Iban == CamtVoorbeeld.Betaal).GekozenRekening = wizard.Balansrekeningen.Single(r => r.Nummer == 1100);
            await wizard.VolgendeCommand.ExecuteAsync(null);
            return wizard.IsKlaar;
        };
        await vm.BankInlezenCommand.ExecuteAsync(null);
        vm.GeselecteerdeMutatie = vm.Mutaties.Single();
        return vm;
    }

    /// <summary>Een regel zonder de btw zou elke volgende transactie zonder voorbelasting indelen.</summary>
    [Fact]
    public async Task Regel_maken_neemt_de_btw_over()
    {
        var vm = await OpenMetTransactieAsync(1210);
        vm.ToewijsRekening = vm.Toewijsrekeningen.Single(r => r.Nummer == 4115);
        vm.ToewijsBtw = Tarief("21 %");

        vm.RegelMakenCommand.Execute(null);
        var regel = Assert.Single(vm.Boekingsregels);
        Assert.Equal("21 %", regel.GekozenBtwtarief.Tekst);
        await vm.SluitDetailCommand.ExecuteAsync(null);
        Assert.Empty(vm.Boekingsregels);

        // Ook achteraf, van een transactie die al is ingedeeld.
        vm.Subtab = BoekhoudingSubtab.Bank;
        await vm.ToewijzenCommand.ExecuteAsync(null);
        vm.Bankfilter = MutatieFilter.Alle;
        vm.GeselecteerdeMutatie = vm.Mutaties.Single();
        vm.RegelMakenCommand.Execute(null);

        regel = Assert.Single(vm.Boekingsregels);
        Assert.Equal((4115, "21 %"), (regel.GekozenRekening!.Nummer, regel.GekozenBtwtarief.Tekst));
    }

    [Fact]
    public async Task Bij_de_bank_kiest_u_meteen_de_btw()
    {
        var vm = await OpenMetTransactieAsync(1210);
        vm.ToewijsRekening = vm.Toewijsrekeningen.Single(r => r.Nummer == 4115);
        Assert.Null(vm.ToewijsBtw);
        Assert.False(vm.IsToewijzenZichtbaar); // eerst zeggen of er btw op zit

        vm.ToewijsBtw = Tarief("21 %");
        await vm.ToewijzenCommand.ExecuteAsync(null);

        Assert.Equal("Bank -1210 | Energie 1000 | Voorbelasting 210", Toon((await StandAsync()).Posten.Single(p => p.Dagboek.Soort == DagboekSoort.Bank)));
    }

    [Fact]
    public async Task Een_balansrekening_heeft_geen_btw()
    {
        var vm = await OpenMetTransactieAsync(1210);

        vm.ToewijsRekening = vm.Toewijsrekeningen.Single(r => r.Nummer == 600);

        Assert.Equal("Geen btw", vm.ToewijsBtw!.Tekst);
        Assert.True(vm.IsToewijzenZichtbaar);
    }

    [Fact]
    public async Task De_betaling_van_een_ingevoerde_rekening_is_een_klik()
    {
        var vm = await OpenMetTransactieAsync(1047);
        Assert.Null(vm.Betalingtekst);
        var boeking = await NieuwAsync(vm);
        (boeking.Datum, boeking.Bedragtekst, boeking.Omschrijving, boeking.GekozenRekening, boeking.GekozenBtwtarief) =
            (new DateTime(2026, 1, 20), "10,47", "Energie januari", boeking.Rekeningen[0], Tarief("21 %"));
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        vm.Subtab = BoekhoudingSubtab.Bank;
        vm.GeselecteerdeMutatie = vm.Mutaties.Single();
        Assert.Contains("Energie januari", vm.Betalingtekst, StringComparison.Ordinal);
        await vm.BetalingKoppelenCommand.ExecuteAsync(null);

        Assert.Equal("Bank -1047 | Crediteuren 1047", Toon((await StandAsync()).Posten.Single(p => p.Dagboek.Soort == DagboekSoort.Bank)));
    }

    /// <summary>Nakijken en boeken is één stap voor alles, ook wat niet van de bank komt.</summary>
    [Fact]
    public async Task Alles_boeken_neemt_ook_gewone_concepten_mee()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var boeking = await NieuwAsync(vm);
        (boeking.Bedragtekst, boeking.Omschrijving, boeking.GekozenRekening, boeking.GekozenBtwtarief) = ("10,00", "Energie", boeking.Rekeningen[0], Tarief("Geen btw"));
        await vm.BewaarBoekingCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.AantalConceptAlleRekeningen);

        await vm.ConceptenBoekenCommand.ExecuteAsync(null);

        Assert.True((await StandAsync()).Posten.Single(p => p.Omschrijving == "Energie").IsGeboekt);
        Assert.Equal(0, vm.AantalConceptAlleRekeningen);
    }

    // ---- Opslaan terwijl er iets open staat --------------------------------------------------------

    private async Task<BoekhoudingViewModel> OpenMetConceptAsync()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var boeking = await NieuwAsync(vm);
        (boeking.Bedragtekst, boeking.Omschrijving, boeking.GekozenRekening, boeking.GekozenBtwtarief, boeking.Betaald) =
            ("10,00", "Energie", boeking.Rekeningen[0], Tarief("Geen btw"), Betaalwijze.Prive);
        await vm.BewaarBoekingCommand.ExecuteAsync(null);
        vm.GeselecteerdePost = vm.Posten.Single(p => p.Omschrijving == "Energie");
        return vm;
    }

    /// <summary>Een geboekte boeking is onveranderlijk: boek dus nooit een oudere versie dan wat er op het scherm staat.</summary>
    [Fact]
    public async Task Concepten_boeken_bewaart_eerst_de_open_wijziging()
    {
        var vm = await OpenMetConceptAsync();
        vm.Editor!.Regels[0].Debettekst = "25,00";
        vm.Editor.Regels[1].Credittekst = "25,00";
        Assert.True(vm.Editor.IsGewijzigd);

        await vm.ConceptenBoekenCommand.ExecuteAsync(null);

        Assert.Contains("eerst bewaard", _omgeving.Dialogen.Bevestigingsvragen[^1], StringComparison.Ordinal);
        var post = (await StandAsync()).Posten.Single(p => p.Omschrijving == "Energie");
        Assert.True(post.IsGeboekt);
        Assert.Equal(2500, post.TotaalDebet.Centen);
    }

    [Fact]
    public async Task Concepten_boeken_boekt_niets_als_de_open_boeking_niet_klopt()
    {
        var vm = await OpenMetConceptAsync();
        var editor = vm.Editor!;
        editor.Regels[0].Debettekst = "25,00";

        await vm.ConceptenBoekenCommand.ExecuteAsync(null);

        Assert.False((await StandAsync()).Posten.Single(p => p.Omschrijving == "Energie").IsGeboekt);
        Assert.Same(editor, vm.Editor);
        Assert.Contains("Debet en credit verschillen", vm.Foutmelding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Concepten_boeken_neemt_de_boeking_die_u_invult_mee()
    {
        var vm = await OpenMetConceptAsync();
        var boeking = await NieuwAsync(vm);
        (boeking.Bedragtekst, boeking.Omschrijving) = ("12,00", "Tweede");
        await vm.ConceptenBoekenCommand.ExecuteAsync(null);
        Assert.Same(boeking, vm.EenvoudigeBoeking);
        Assert.Contains("Kies waar het voor was.", vm.Foutmelding, StringComparison.Ordinal);
        Assert.DoesNotContain((await StandAsync()).Posten, p => p.Omschrijving == "Energie" && p.IsGeboekt);

        (boeking.GekozenRekening, boeking.GekozenBtwtarief) = (boeking.Rekeningen[0], Tarief("Geen btw"));
        await vm.ConceptenBoekenCommand.ExecuteAsync(null);

        Assert.All((await StandAsync()).Posten.Where(p => p.Omschrijving is "Energie" or "Tweede"), p => Assert.True(p.IsGeboekt));
        Assert.Single((await StandAsync()).Posten, p => p.Omschrijving == "Tweede");
    }

    [Fact]
    public async Task Een_halve_boekingsregel_overleeft_het_bewaren_van_een_boeking()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        vm.NieuweRegelCommand.Execute(null);
        vm.Boekingsregels.Single().NaamBevat = "energie"; // nog zonder rekening
        vm.Subtab = BoekhoudingSubtab.Journaal;
        var boeking = await NieuwAsync(vm);
        (boeking.Bedragtekst, boeking.Omschrijving, boeking.GekozenRekening, boeking.GekozenBtwtarief) = ("10,00", "Energie", boeking.Rekeningen[0], Tarief("Geen btw"));

        Assert.False(await vm.BewaarAsync());

        Assert.Equal("energie", Assert.Single(vm.Boekingsregels).NaamBevat);
        Assert.NotNull(vm.Waarschuwing);
        Assert.Single((await StandAsync()).Posten, p => p.Omschrijving == "Energie");
    }

    private static void VulRekening(BoekhoudingViewModel vm, int nummer, string naam, RekeningSoort soort, RekeningRol rol)
    {
        vm.NieuweRekeningCommand.Execute(null);
        var rekening = vm.Rekeningen.Single(r => r.IsNieuw);
        (rekening.Nummertekst, rekening.Naam, rekening.Soort, rekening.Rol) = (nummer.ToString(System.Globalization.CultureInfo.InvariantCulture), naam, soort, rol);
    }

    /// <summary>Wie merkt dat er een rekening ontbreekt, kan die maken zonder de boeking kwijt te raken.</summary>
    [Fact]
    public async Task Een_nieuwe_rekening_bewaren_met_een_onvolledige_boeking_open()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        var boeking = await NieuwAsync(vm);
        boeking.Bedragtekst = "10,00";
        Assert.False(vm.KanOpslaan); // alleen een halve boeking: niets te bewaren
        VulRekening(vm, 4300, "Verzekering", RekeningSoort.Resultaat, RekeningRol.Geen);

        Assert.True(vm.KanOpslaan);
        Assert.False(await vm.BewaarAsync()); // de boeking is nog niet bewaard

        Assert.Contains("Kies waar het voor was.", vm.Waarschuwing, StringComparison.Ordinal);
        Assert.Same(boeking, vm.EenvoudigeBoeking);
        Assert.Equal("10,00", boeking.Bedragtekst);
        Assert.Equal([4115, 4300], boeking.Rekeningen.Select(r => r.Nummer));
        (boeking.GekozenRekening, boeking.GekozenBtwtarief, boeking.Omschrijving) = (boeking.Rekeningen[1], Tarief("Geen btw"), "Polis");
        await vm.BewaarBoekingCommand.ExecuteAsync(null);
        Assert.Contains((await StandAsync()).Posten, p => p.Omschrijving == "Polis");
    }

    [Fact]
    public async Task Een_ontbrekende_btwrekening_is_te_maken_vanuit_de_posteditor()
    {
        var vm = await _omgeving.OpenIngerichtAsync();
        vm.NieuwePostCommand.Execute(null);
        var regel = vm.Editor!.Regels[0];
        vm.Editor.Omschrijving = "Energie";
        regel.GekozenRekening = vm.Editor.Rekeningen.Single(r => r.Nummer == 4115);
        (regel.Debettekst, regel.GekozenBtw) = ("12,10", regel.Btwkeuzes.Single(k => k.Tekst == "21 % incl."));
        Assert.Equal("Voorbelasting", regel.OntbrekendeRol);
        VulRekening(vm, 1520, "Voorbelasting", RekeningSoort.Balans, RekeningRol.Voorbelasting);

        Assert.True(vm.KanOpslaan);
        Assert.False(await vm.BewaarAsync());

        var editor = vm.Editor!;
        Assert.True(editor.IsGewijzigd);
        Assert.Equal(("Energie", "12,10", "21 % incl."), (editor.Omschrijving, editor.Regels[0].Debettekst, editor.Regels[0].GekozenBtw.Tekst));
        Assert.Null(editor.Regels[0].Fout);
        Assert.Contains(editor.Regels[0].GekozenRekening!, editor.Regels[0].Rekeningen);
        Assert.Equal(210, editor.Regels[0].BtwBedrag.Centen);
    }

    // ---- Bonnen (besluit 53) -------------------------------------------------------------------------

    private async Task<BoekhoudingViewModel> OpenMetBonAsync(string tekst)
    {
        var map = Directory.CreateTempSubdirectory("bon-").FullName;
        _mappen.Add(map);
        var pad = Path.Combine(map, "Energie november.pdf");
        await File.WriteAllBytesAsync(pad, Encoding.ASCII.GetBytes("%PDF-1.7\nx"));
        _omgeving.Tekstlezer.Tekst = tekst;
        var vm = await _omgeving.OpenIngerichtAsync();
        vm.Subtab = BoekhoudingSubtab.Postvak;
        await vm.BonnenSlepenCommand.ExecuteAsync([pad]);
        vm.GeselecteerdeBon = vm.Postvak.Single();
        return vm;
    }

    [Fact]
    public async Task Van_een_bon_maakt_de_app_een_ingevulde_boeking()
    {
        var vm = await OpenMetBonAsync("Factuur 02-06-2026\nBTW (21%) 1,82\nTotaal incl. BTW 10,47");

        await vm.BonBoekenCommand.ExecuteAsync(null);

        var boeking = vm.EenvoudigeBoeking!;
        Assert.Equal(BoekhoudingSubtab.Journaal, vm.Subtab);
        Assert.Equal(new DateTime(2026, 6, 2), boeking.Datum);
        Assert.Equal("10,47", boeking.Bedragtekst);
        Assert.Equal("Energie november", boeking.Omschrijving);
        Assert.Equal("21 %", boeking.GekozenBtwtarief!.Tekst);

        boeking.GekozenRekening = boeking.Rekeningen[0];
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        var stand = await StandAsync();
        var post = stand.Posten.Single(p => p.Omschrijving == "Energie november");
        Assert.Equal(post.Id, stand.Bijlagen.Single().PostId); // de bon hangt er meteen aan
        Assert.Equal(BoekhoudingSubtab.Postvak, vm.Subtab); // terug naar de volgende bon
    }

    [Fact]
    public async Task Twee_tarieven_op_de_bon_worden_allebei_geboekt()
    {
        var vm = await OpenMetBonAsync("Datum 02-06-2026\nBTW 9% over 10,00 0,90\nBTW 21% over 10,00 2,10\nTotaal 23,00");
        await vm.BonBoekenCommand.ExecuteAsync(null);
        var boeking = vm.EenvoudigeBoeking!;

        Assert.Equal("Waarvan € 3,00 btw (9 % € 0,90 en 21 % € 2,10, van de bon); die krijgt u terug.", boeking.Btwuitleg);
        boeking.GekozenRekening = boeking.Rekeningen[0];
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        Assert.Equal("Energie 1000 | Voorbelasting 90 | Energie 1000 | Voorbelasting 210 | Crediteuren -2300",
            Toon((await StandAsync()).Posten.Single(p => p.Omschrijving == "Energie november")));
    }

    /// <summary>Is maar over een deel van het bedrag btw gelezen, dan beslist de gebruiker.</summary>
    [Fact]
    public async Task Een_deel_zonder_btw_moet_eerst_worden_bevestigd()
    {
        var vm = await OpenMetBonAsync("Datum 02-06-2026\nBTW 21% over 10,00 2,10\nTotaal 18,15");
        await vm.BonBoekenCommand.ExecuteAsync(null);
        var boeking = vm.EenvoudigeBoeking!;
        boeking.GekozenRekening = boeking.Rekeningen[0];

        Assert.True(boeking.IsBtwTeBevestigen);
        Assert.False(boeking.KanBewaren);
        Assert.Equal("Op de bon is alleen btw gelezen over € 12,10 van de € 18,15. Klopt dat? Kies anders zelf de btw.", boeking.Fout);

        boeking.GekozenBtwtarief = Tarief("21 %"); // zelf kiezen geldt voor het hele bedrag
        Assert.True(boeking.KanBewaren);
        Assert.Equal("Waarvan € 3,15 btw; die krijgt u terug.", boeking.Btwuitleg);

        await vm.SluitDetailCommand.ExecuteAsync(null);
        vm.Subtab = BoekhoudingSubtab.Postvak;
        vm.GeselecteerdeBon = vm.Postvak.Single();
        await vm.BonBoekenCommand.ExecuteAsync(null);
        boeking = vm.EenvoudigeBoeking!;
        boeking.GekozenRekening = boeking.Rekeningen[0];
        boeking.BtwBevestigenCommand.Execute(null);
        Assert.False(boeking.IsBtwTeBevestigen);
        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        Assert.Equal("Energie 1000 | Voorbelasting 210 | Energie 605 | Crediteuren -1815",
            Toon((await StandAsync()).Posten.Single(p => p.Omschrijving == "Energie november")));
    }

    /// <summary>De datum bepaalt het tijdvak; de app verzint die niet.</summary>
    [Fact]
    public async Task Een_bon_zonder_datum_vraagt_om_de_datum()
    {
        var vm = await OpenMetBonAsync("BTW (21%) 1,82\nTotaal incl. BTW 10,47");
        await vm.BonBoekenCommand.ExecuteAsync(null);
        var boeking = vm.EenvoudigeBoeking!;
        boeking.GekozenRekening = boeking.Rekeningen[0];

        Assert.Null(boeking.Datum);
        Assert.Equal("Vul de datum in.", boeking.Fout);
        Assert.False(boeking.KanBewaren);
    }

    /// <summary>Is de bon intussen weg, dan is er precies één boeking, zonder bon, en dat staat er ook.</summary>
    [Fact]
    public async Task Een_verwijderde_bon_geeft_geen_dubbele_boeking()
    {
        var vm = await OpenMetBonAsync("Datum 02-06-2026\nBTW (21%) 1,82\nTotaal incl. BTW 10,47");
        await vm.BonBoekenCommand.ExecuteAsync(null);
        var boeking = vm.EenvoudigeBoeking!;
        boeking.GekozenRekening = boeking.Rekeningen[0];
        await new Application.Bijlagen.BijlageDienst(_omgeving.Sessie, _omgeving.Tekstlezer, _omgeving.Tijd).VerwijderAsync(AdministratieSoort.Standaard, boeking.Bon!.Id);

        await vm.BewaarBoekingCommand.ExecuteAsync(null);

        Assert.Null(vm.EenvoudigeBoeking);
        Assert.Single((await StandAsync()).Posten, p => p.Omschrijving == "Energie november");
        Assert.Contains("zonder bon", vm.Waarschuwing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_ander_bedrag_dan_op_de_bon_rekent_weer_met_het_gekozen_tarief()
    {
        var vm = await OpenMetBonAsync("Datum 02-06-2026\nBTW 9% over 10,00 0,90\nBTW 21% over 10,00 2,10\nTotaal 23,00");
        await vm.BonBoekenCommand.ExecuteAsync(null);
        var boeking = vm.EenvoudigeBoeking!;

        boeking.Bedragtekst = "12,10";

        Assert.Null(boeking.GekozenBtwtarief);
        Assert.Equal("Kies of er btw op de bon staat.", boeking.Btwfout);
    }

    /// <summary>Besluit 56: van een lege administratie naar het eerste bankafschrift, zonder iets te hoeven weten.</summary>
    [Fact]
    public async Task Beginnen_voor_een_vakantiehuis_is_een_klik_en_het_bankafschrift_vindt_de_rekening()
    {
        using var omgeving = new BoekhoudingTestomgeving();
        var vm = omgeving.Maak();
        await vm.VernieuwCommand.ExecuteAsync(null);
        Assert.True(vm.IsLeeg);

        await vm.VakantiehuisInrichtenCommand.ExecuteAsync(null);

        Assert.False(vm.IsLeeg);
        Assert.Contains("eerste bankafschrift", vm.Melding, StringComparison.Ordinal);
        Assert.Contains(vm.Rekeningkeuzes, r => r.Naam == "Huuropbrengst");

        var stand = await omgeving.Opslag.LaadAsync(Domain.Administraties.AdministratieSoort.Standaard);
        var wizard = new BankImportViewModel(new Application.Bank.BankDienst(omgeving.Sessie, omgeving.Tijd), stand, Domain.Administraties.AdministratieSoort.Standaard,
            [omgeving.CamtBestand(Application.Tests.Bank.CamtVoorbeeld.Betaal, new Application.Tests.Bank.VbAfschrift(new DateOnly(2026, 1, 1), 0))]);
        await wizard.VolgendeCommand.ExecuteAsync(null);

        Assert.Equal("Bank", Assert.Single(wizard.Rekeningen).GekozenRekening?.Naam);
        Assert.True(wizard.VolgendeCommand.CanExecute(null));
    }
}
