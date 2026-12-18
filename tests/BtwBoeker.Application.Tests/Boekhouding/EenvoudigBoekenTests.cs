using BtwBoeker.Application.Bank;
using BtwBoeker.Application.Bijlagen;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Application.Inrichting;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Bank;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Application.Tests.Boekhouding;

/// <summary>
/// Besluit 52: boeken zonder debet en credit. De gebruiker zegt uitgave of inkomst, bedrag, btw en waarvoor; de app maakt de post.
/// </summary>
public sealed class EenvoudigBoekenTests
{
    private const AdministratieSoort Adm = BoekhoudingTestdata.Adm;
    private static readonly DateOnly Datum = new(2026, 11, 2);
    private readonly BoekhoudingTestdata _data = new();
    private readonly BoekhoudingDienst _dienst;
    private readonly BankDienst _bank;

    public EenvoudigBoekenTests()
    {
        var sessie = new BoekhoudingDienstTests.FakeSessie(_data);
        var tijd = new BoekhoudingDienstTests.VasteTijd(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));
        _dienst = new BoekhoudingDienst(sessie, tijd);
        _bank = new BankDienst(sessie, tijd);
    }

    private async Task<Journaalpost> BewaarAsync(EenvoudigeBoeking boeking)
    {
        var id = await _dienst.BewaarEenvoudigAsync(Adm, boeking);
        return _data.Posten.Single(p => p.Id == id);
    }

    private static string Toon(Journaalpost post) => string.Join(" | ", post.Regels.Select(r => $"{r.Rekening.Naam} {r.Saldo}"));

    private Bankmutatie Mutatie(long centen, bool bij, DateOnly? datum = null, string sleutel = "a")
    {
        var dagboek = _data.Dagboeken.Find(d => d.Soort == DagboekSoort.Bank) ?? _data.Bankdagboek("RABO", "NL91ABNA0417164300");
        var mutatie = new Bankmutatie(Adm, dagboek, sleutel, datum ?? Datum, new Bedrag(centen), bij, default, null, "Energie BV", null, null, null, null);
        _data.Bankmutaties.Add(mutatie);
        return mutatie;
    }

    [Fact]
    public async Task Een_uitgave_met_btw_die_nog_betaald_moet_worden()
    {
        var post = await BewaarAsync(new(IsUitgave: true, Datum, 1047, _data.Energie.Id, [Btwdeel.Van(1047, 21)], Betaalwijze.Bank, "Energie november"));

        Assert.Equal("Energie 865 | Voorbelasting 182 | Crediteuren -1047", Toon(post));
        Assert.False(post.IsGeboekt); // altijd eerst een concept (besluit 48)
        Assert.Empty(post.Controleer());
        Assert.Equal(new BtwCode(BtwSoort.Voorbelasting, 21), post.Regels[0].Btw);
    }

    [Fact]
    public async Task Een_contante_inkomst_gaat_naar_de_kas()
    {
        var post = await BewaarAsync(new(IsUitgave: false, Datum, 10900, _data.Huur.Id, [Btwdeel.Van(10900, 9)], Betaalwijze.Contant, "Verhuur"));

        Assert.Equal("Kas 10900 | Opbrengsten -10000 | Te betalen btw -900", Toon(post));
        Assert.Same(_data.Kasboek, post.Dagboek);
        Assert.Empty(post.Controleer());
    }

    [Fact]
    public async Task Zonder_btw_en_een_creditnota()
    {
        Assert.Equal("Energie 5000 | Crediteuren -5000", Toon(await BewaarAsync(new(true, Datum, 5000, _data.Energie.Id, [], Betaalwijze.Bank, "Zonder btw"))));
        Assert.Equal("Energie -1000 | Voorbelasting -210 | Crediteuren 1210",
            Toon(await BewaarAsync(new(true, Datum, -1210, _data.Energie.Id, [Btwdeel.Van(-1210, 21)], Betaalwijze.Bank, "Creditnota"))));
    }

    /// <summary>Een kassabon met 9 % en 21 %: elk tarief zijn eigen grondslag en btw, samen het hele bedrag.</summary>
    [Fact]
    public async Task Twee_tarieven_op_een_bon()
    {
        var delen = Btwdeel.Verdeel(2300, [(9, 90), (21, 210)]);

        var post = await BewaarAsync(new(true, Datum, 2300, _data.Energie.Id, delen, Betaalwijze.Bank, "Boodschappen"));

        Assert.Equal("Energie 1000 | Voorbelasting 90 | Energie 1000 | Voorbelasting 210 | Crediteuren -2300", Toon(post));
    }

    [Fact]
    public void Een_deel_zonder_btw_blijft_over_en_onmogelijke_btw_geeft_niets()
    {
        Assert.Equal([new Btwdeel(21, 1210, 210), new Btwdeel(null, 290, 0)], Btwdeel.Verdeel(1500, [(21, 210)]));
        Assert.Empty(Btwdeel.Verdeel(1000, [(21, 210)]));
    }

    /// <summary>Besluit 52: btw kiezen bij het toewijzen van een banktransactie, zonder de post te hoeven splitsen.</summary>
    [Fact]
    public async Task Toewijzen_met_btw_splitst_de_transactie()
    {
        await _dienst.ZorgVoorRekeningenAsync(Adm, [RekeningRol.Voorbelasting]);
        var mutatie = Mutatie(1210, bij: false);

        await _bank.WijsToeAsync(Adm, mutatie.Id, _data.Energie.Id, null, btwPercentage: 21);

        Assert.Equal("Bank -1210 | Energie 1000 | Voorbelasting 210", Toon(_data.Posten.Single()));
    }

    /// <summary>De betaling van een rekening die al is ingevoerd, wordt herkend aan het bedrag.</summary>
    [Fact]
    public async Task De_betaling_van_een_ingevoerde_rekening_wordt_voorgesteld()
    {
        var rekening = await BewaarAsync(new(true, Datum, 1047, _data.Energie.Id, [Btwdeel.Van(1047, 21)], Betaalwijze.Bank, "Energie november"));
        var betaling = Mutatie(1047, bij: false, Datum.AddDays(14));

        var voorstel = Betalingherkenning.Bepaal(_data.Stand, betaling);
        Assert.Equal((rekening.Omschrijving, rekening.Datum), (voorstel!.Omschrijving, voorstel.Datum));
        Assert.Equal(RekeningRol.Crediteuren, voorstel.Tegenrekening.Rol);
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(1048, false, sleutel: "b")));
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(1047, true, sleutel: "c")));

        await _bank.WijsToeAsync(Adm, betaling.Id, voorstel.Tegenrekening.Id, null);
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(1047, false, sleutel: "d"))); // al betaald
    }

    /// <summary>Een afrekening van de verhuurorganisatie: huur en ingehouden commissie in één boeking; het netto bedrag komt op de bank.</summary>
    [Fact]
    public async Task Een_inkomst_met_ingehouden_kosten()
    {
        var post = await BewaarAsync(new(false, Datum, 121000, _data.Huur.Id, [Btwdeel.Van(121000, 21)], Betaalwijze.Bank, "Afrekening oktober")
        {
            Inhoudingen = [new Inhouding(_data.Energie.Id, 24200, [Btwdeel.Van(24200, 21)])],
        });

        Assert.Equal("Debiteuren 96800 | Opbrengsten -100000 | Te betalen btw -21000 | Energie 20000 | Voorbelasting 4200", Toon(post));
        Assert.Empty(post.Controleer());
        Assert.NotNull(Betalingherkenning.Bepaal(_data.Stand, Mutatie(96800, bij: true)));
    }

    [Fact]
    public async Task Uit_eigen_zak_betaald_gaat_via_prive()
    {
        var post = await BewaarAsync(new(true, Datum, 1210, _data.Energie.Id, [Btwdeel.Van(1210, 21)], Betaalwijze.Prive, "Verf"));

        Assert.Equal("Energie 1000 | Voorbelasting 210 | Privé -1210", Toon(post));
    }

    [Fact]
    public async Task Een_prive_transactie_is_een_klik()
    {
        var mutatie = Mutatie(2500, bij: false);

        await _bank.WijsToeAanPriveAsync(Adm, mutatie.Id);

        Assert.Equal("Bank -2500 | Privé 2500", Toon(_data.Posten.Single()));
        Assert.Empty(_data.Posten.Single().Controleer());
    }

    /// <summary>De btw-betaling op het bankafschrift wordt herkend aan het aangegeven bedrag in hele euro's.</summary>
    [Fact]
    public async Task De_btw_betaling_wordt_herkend_na_het_aangeven()
    {
        await BewaarAsync(new(false, Datum, 12150, _data.Huur.Id, [Btwdeel.Van(12150, 21)], Betaalwijze.Bank, "Verhuur"));
        await _bank.BoekAllesAsync(Adm);
        var betaling = Mutatie(2100, bij: false, new DateOnly(2027, 1, 15));
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, betaling));

        await _dienst.MarkeerAangegevenAsync(Adm, Btwtijdvak.Rond(Datum, Btwtijdvaksoort.Kwartaal));

        var voorstel = Betalingherkenning.Bepaal(_data.Stand, betaling)!;
        Assert.Equal("btw 4e kwartaal 2026", voorstel.Omschrijving);
        Assert.Equal(RekeningRol.TeBetalenBtw, voorstel.Tegenrekening.Rol);
        await _bank.WijsToeAsync(Adm, betaling.Id, voorstel.Tegenrekening.Id, voorstel.Omschrijving);
        Assert.Empty(_data.Posten.Last().Controleer());
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(2100, false, new DateOnly(2027, 1, 20), "z"))); // al betaald
    }

    /// <summary>Bij een paar cent is de btw € 0,00; zo'n transactie mag een hele import niet tegenhouden.</summary>
    [Fact]
    public async Task Een_transactie_van_een_paar_cent_krijgt_geen_lege_btwregel()
    {
        await _dienst.ZorgVoorRekeningenAsync(Adm, [RekeningRol.Voorbelasting]);

        await _bank.WijsToeAsync(Adm, Mutatie(2, bij: false).Id, _data.Energie.Id, null, btwPercentage: 21);

        Assert.Equal("Bank -2 | Energie 2", Toon(_data.Posten.Single()));
        Assert.Empty(_data.Posten.Single().Controleer());
    }

    [Fact]
    public async Task Prive_werkt_ook_als_de_oude_priverekening_inactief_is()
    {
        var oud = _data.Rekening(650, "Privé", RekeningSoort.Balans, null, RekeningRol.Prive);
        oud.Deactiveer();

        await _bank.WijsToeAanPriveAsync(Adm, Mutatie(2500, bij: false).Id);
        await _bank.WijsToeAanPriveAsync(Adm, Mutatie(1500, bij: false, sleutel: "b").Id);

        var nieuw = _data.Rekeningen.Single(r => r.Rol == RekeningRol.Prive); // een rol hoort bij één rekening
        Assert.True(nieuw.IsActief);
        Assert.NotSame(oud, nieuw);
        Assert.All(_data.Posten, p => Assert.Contains(p.Regels, r => ReferenceEquals(r.Rekening, nieuw)));
    }

    private async Task<Journaalpost> GeboekteNotaAsync(long centen, string omschrijving, bool uitgave = true)
    {
        var post = await BewaarAsync(new(uitgave, Datum, centen, uitgave ? _data.Energie.Id : _data.Huur.Id, [Btwdeel.Van(centen, 21)], Betaalwijze.Bank, omschrijving));
        await _bank.BoekAllesAsync(Adm);
        return post;
    }

    /// <summary>Een teruggedraaide nota wacht niet meer op een betaling.</summary>
    [Fact]
    public async Task Een_teruggedraaide_nota_wordt_niet_voorgesteld()
    {
        var fout = await GeboekteNotaAsync(12100, "Fout ingevoerd");
        await _dienst.TegenboekAsync(Adm, fout.Id, Datum);
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(12100, bij: false)));

        await GeboekteNotaAsync(12100, "Goed ingevoerd");
        Assert.Equal("Goed ingevoerd", Betalingherkenning.Bepaal(_data.Stand, Mutatie(12100, bij: false, sleutel: "b"))!.Omschrijving);
    }

    /// <summary>Is de betaling teruggedraaid, dan staat de nota weer open.</summary>
    [Fact]
    public async Task Een_teruggedraaide_betaling_telt_niet_als_betaald()
    {
        await GeboekteNotaAsync(12100, "Energie");
        var crediteuren = _data.Rekeningen.Single(r => r.Rol == RekeningRol.Crediteuren);
        var betaling = await _bank.WijsToeAsync(Adm, Mutatie(12100, bij: false).Id, crediteuren.Id, null);
        await _bank.BoekAllesAsync(Adm);
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(12100, bij: false, sleutel: "b")));

        await _dienst.TegenboekAsync(Adm, betaling, Datum);

        Assert.Equal("Energie", Betalingherkenning.Bepaal(_data.Stand, Mutatie(12100, bij: false, sleutel: "c"))!.Omschrijving);
    }

    /// <summary>Geld terug van een leverancier: de creditnota staat debet op Crediteuren.</summary>
    [Fact]
    public async Task Geld_terug_op_een_creditnota_wordt_herkend_en_verbergt_geen_open_nota()
    {
        await GeboekteNotaAsync(1210, "Nota");
        await GeboekteNotaAsync(-1210, "Creditnota");
        var terug = Mutatie(1210, bij: true);

        var voorstel = Betalingherkenning.Bepaal(_data.Stand, terug)!;
        Assert.Equal(("Creditnota", RekeningRol.Crediteuren), (voorstel.Omschrijving, voorstel.Tegenrekening.Rol));
        Assert.Equal("Nota", Betalingherkenning.Bepaal(_data.Stand, Mutatie(1210, bij: false, sleutel: "b"))!.Omschrijving);

        await _bank.WijsToeAsync(Adm, terug.Id, voorstel.Tegenrekening.Id, null);
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(1210, bij: true, sleutel: "c"))); // al ontvangen
        Assert.Equal("Nota", Betalingherkenning.Bepaal(_data.Stand, Mutatie(1210, bij: false, sleutel: "d"))!.Omschrijving);
    }

    [Fact]
    public async Task Een_terugbetaling_aan_een_gast_wordt_herkend()
    {
        await GeboekteNotaAsync(-12100, "Huur terug", uitgave: false);

        var voorstel = Betalingherkenning.Bepaal(_data.Stand, Mutatie(12100, bij: false))!;

        Assert.Equal(("Huur terug", RekeningRol.Debiteuren), (voorstel.Omschrijving, voorstel.Tegenrekening.Rol));
    }

    /// <summary>De bank betaalt wat is aangegeven, ook als er daarna nog btw bij kwam.</summary>
    [Fact]
    public async Task De_btw_betaling_wordt_herkend_aan_het_aangegeven_bedrag()
    {
        await GeboekteNotaAsync(12150, "Verhuur", uitgave: false);
        await _dienst.MarkeerAangegevenAsync(Adm, Btwtijdvak.Rond(Datum, Btwtijdvaksoort.Kwartaal));
        await GeboekteNotaAsync(1210, "Late bon");

        Assert.Equal("btw 4e kwartaal 2026", Betalingherkenning.Bepaal(_data.Stand, Mutatie(2100, bij: false, new DateOnly(2027, 1, 15)))?.Omschrijving);
        Assert.Null(Betalingherkenning.Bepaal(_data.Stand, Mutatie(1800, bij: false, new DateOnly(2027, 1, 15), "b")));
    }

    [Fact]
    public async Task Alles_boeken_boekt_bank_en_gewone_concepten_en_meldt_wat_niet_klopt()
    {
        await BewaarAsync(new(true, Datum, 1047, _data.Energie.Id, [], Betaalwijze.Bank, "Energie"));
        await _bank.WijsToeAsync(Adm, Mutatie(500, false).Id, _data.Energie.Id, null);
        _data.Posten.Add(new Journaalpost(Adm, _data.Memoriaal, Datum, "Leeg"));

        var uitkomst = await _bank.BoekAllesAsync(Adm);

        Assert.Equal(2, uitkomst.Aantal);
        Assert.Contains("Leeg", Assert.Single(uitkomst.Fouten), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Totaal excl. BTW € 8,65\nBTW (21%) € 1,82\nTotaal incl. BTW € 10,47", "21:182")]
    [InlineData("BTW 9% over 10,00 0,90\nBTW 21% over 10,00 2,10\nTotaal 23,00", "9:90 21:210")]
    [InlineData("21,00% 8,65 1,82\nTe betalen 10,47", "21:182")]
    [InlineData("Verf 10,00 21% 2,10 12,10\nKwast 5,00 21% 1,05 6,05\nBTW 21% over 15,00 3,15\nTotaal 18,15", "21:315")]
    [InlineData("Verf 10,00 21% 2,10 12,10\nKwast 5,00 21% 1,05 6,05\nTotaal 18,15", "21:315")]
    [InlineData("Verf 10,00 21% 2,10 12,10\nKwast 5,00 21% 1,05 6,05\n15,00 21% 3,15 18,15", "21:315")]
    [InlineData("BTW 21% over 15,00 3,15\nTotaal BTW 21% 3,15\nTotaal 18,15", "21:315")]
    [InlineData("1.0 € 8,65 - 21% € 8,65\nTotaal 10,47", "")]
    [InlineData("Korting 21% 5,00\nTotaal 30,00", "")]
    [InlineData(null, "")]
    public void De_btw_per_tarief_wordt_van_de_bon_gelezen(string? tekst, string verwacht) =>
        Assert.Equal(verwacht, string.Join(' ', BonHerkenning.Btwbedragen(tekst).Select(b => $"{b.Percentage}:{b.Btw}")));

    // ---- Stappenplan op Start ----------------------------------------------------------------------

    private IReadOnlyList<Stap> Stappen(DateOnly vandaag) => Stappenplan.Bepaal(_data.Stand, Btwtijdvaksoort.Kwartaal, vandaag).Stappen;

    /// <summary>Altijd dezelfde vijf stappen in dezelfde volgorde; de eerste die nog moet is de volgende.</summary>
    [Fact]
    public async Task Het_stappenplan_wijst_steeds_de_volgende_stap_aan()
    {
        await _dienst.ZorgVoorRekeningenAsync(Adm, [RekeningRol.Voorbelasting, RekeningRol.TeBetalenBtw]);
        var vandaag = new DateOnly(2027, 1, 10);
        await BewaarAsync(new(true, Datum, 1210, _data.Energie.Id, [Btwdeel.Van(1210, 21)], Betaalwijze.Bank, "Energie"));

        var plan = Stappenplan.Bepaal(_data.Stand, Btwtijdvaksoort.Kwartaal, vandaag);
        Assert.Equal("4e kwartaal 2026", plan.Tijdvak.Naam);
        Assert.Equal([Stapsoort.Bankafschrift, Stapsoort.Indelen, Stapsoort.Bonnen, Stapsoort.Boeken, Stapsoort.Aangifte], plan.Stappen.Select(s => s.Soort));
        Assert.Equal(Stapsoort.Bankafschrift, plan.Stappen.Single(s => s.IsVolgende).Soort);

        var mutatie = Mutatie(500, false, new DateOnly(2026, 12, 30));
        _data.Bankafschriften.Add(new Bankafschrift(Adm, mutatie.Dagboek, "1", new DateOnly(2026, 12, 30), 0, -500));
        Assert.Equal(Stapsoort.Indelen, Stappen(vandaag).Single(s => s.IsVolgende).Soort);
        Assert.Contains("30 december 2026", Stappen(vandaag)[0].Tekst, StringComparison.Ordinal);

        await _bank.WijsToeAsync(Adm, mutatie.Id, _data.Energie.Id, null);
        Assert.Equal(Stapsoort.Boeken, Stappen(vandaag).Single(s => s.IsVolgende).Soort);

        await _bank.BoekAllesAsync(Adm);
        var aangifte = Stappen(vandaag).Single(s => s.IsVolgende);
        Assert.Equal(Stapsoort.Aangifte, aangifte.Soort);
        Assert.Equal("Btw aangeven: € 3 terug", aangifte.Titel);

        await _dienst.MarkeerAangegevenAsync(Adm, Btwtijdvak.Rond(Datum, Btwtijdvaksoort.Kwartaal));
        Assert.Equal("1e kwartaal 2027", Stappenplan.Bepaal(_data.Stand, Btwtijdvaksoort.Kwartaal, vandaag).Tijdvak.Naam);
    }

    /// <summary>Elke bankrekening moet bij zijn; één rekening die achterloopt maakt de aangifte onvolledig.</summary>
    [Fact]
    public async Task Het_stappenplan_noemt_de_bankrekening_die_achterloopt()
    {
        var vandaag = new DateOnly(2027, 1, 10);
        await BewaarAsync(new(true, Datum, 1210, _data.Energie.Id, [Btwdeel.Van(1210, 21)], Betaalwijze.Bank, "Energie"));
        var betaal = _data.Bankdagboek("RABO", "NL91ABNA0417164300");
        var spaarrekening = _data.Rekening(1110, "Spaarrekening", RekeningSoort.Balans, null);
        var spaar = _data.Bankdagboek("SPAAR", "NL20INGB0001234567", spaarrekening);
        _data.Bankafschriften.Add(new Bankafschrift(Adm, betaal, "1", new DateOnly(2026, 12, 31), 0, 0));
        _data.Bankafschriften.Add(new Bankafschrift(Adm, spaar, "1", new DateOnly(2026, 10, 31), 0, 0));

        var stap = Stappen(vandaag)[0];
        Assert.False(stap.IsKlaar);
        Assert.Equal("Loopt achter: SPAAR (tot en met 31 oktober 2026).", stap.Tekst);

        _data.Bankafschriften.Add(new Bankafschrift(Adm, spaar, "2", new DateOnly(2026, 12, 30), 0, 0));
        Assert.True(Stappen(vandaag)[0].IsKlaar);
        Assert.Equal("Ingelezen tot en met 30 december 2026.", Stappen(vandaag)[0].Tekst);

        _data.Bankafschriften.RemoveAt(2);
        spaarrekening.Deactiveer(); // een opgeheven rekening houdt niets op
        Assert.True(Stappen(vandaag)[0].IsKlaar);
    }

    /// <summary>In een lopend tijdvak hoeft er nog niets: alleen werk dat er ligt is een volgende stap.</summary>
    [Fact]
    public void Een_lopend_tijdvak_zonder_werk_heeft_geen_volgende_stap()
    {
        var stappen = Stappen(new DateOnly(2026, 11, 10));

        Assert.DoesNotContain(stappen, s => s.IsVolgende);
        Assert.Contains("vanaf 1 januari 2027", stappen[^1].Tekst, StringComparison.Ordinal);
    }
}
