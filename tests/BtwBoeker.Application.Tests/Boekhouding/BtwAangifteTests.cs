using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Application.Inrichting;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Application.Tests.Boekhouding;

/// <summary>Besluit 51 (fase B3): de btw-aangifte uit de geboekte btw-regels.</summary>
public sealed class BtwAangifteTests
{
    private const AdministratieSoort Adm = BoekhoudingTestdata.Adm;
    private static readonly Btwtijdvak Q4 = Btwtijdvak.Rond(new DateOnly(2026, 10, 1), Btwtijdvaksoort.Kwartaal);
    private readonly BoekhoudingTestdata _data = new();
    private readonly Grootboekrekening _voorbelasting;
    private readonly Grootboekrekening _teBetalen;
    private readonly BoekhoudingDienst _dienst;

    public BtwAangifteTests()
    {
        _voorbelasting = _data.Rekening(1520, "Voorbelasting", RekeningSoort.Balans, null, RekeningRol.Voorbelasting);
        _teBetalen = _data.Rekening(1530, "Te betalen btw", RekeningSoort.Balans, null, RekeningRol.TeBetalenBtw);
        _dienst = new BoekhoudingDienst(new BoekhoudingDienstTests.FakeSessie(_data),
            new BoekhoudingDienstTests.VasteTijd(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero)));
    }

    private Journaalpost Post(DateOnly datum, bool boeken, params RegelInvoer[] regels)
    {
        var post = new Journaalpost(Adm, _data.Memoriaal, datum, "Post");
        post.Wijzig(_data.Memoriaal, datum, "Post", regels);
        if (boeken)
        {
            post.Boek(_data.Posten.Count + 1, new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc));
        }

        _data.Posten.Add(post);
        return post;
    }

    private Journaalpost Omzet(DateOnly datum, long grondslag, long btw, int percentage, BtwSoort soort = BtwSoort.Omzet, bool boeken = true)
    {
        var code = new BtwCode(soort, percentage);
        var regels = new List<RegelInvoer>
        {
            new(_data.Bank, null, new Bedrag(grondslag + btw), Bedrag.Nul),
            new(_data.Huur, null, Bedrag.Nul, new Bedrag(grondslag), code),
        };
        if (btw != 0)
        {
            regels.Add(new(_teBetalen, null, Bedrag.Nul, new Bedrag(btw), code));
        }

        return Post(datum, boeken, [.. regels]);
    }

    private Journaalpost Kosten(DateOnly datum, long grondslag, long btw, bool terug = false)
    {
        var code = new BtwCode(BtwSoort.Voorbelasting, 21);
        RegelInvoer Regel(Grootboekrekening r, long c, bool debet, BtwCode? b) =>
            debet != terug ? new(r, null, new Bedrag(c), Bedrag.Nul, b) : new(r, null, Bedrag.Nul, new Bedrag(c), b);
        return Post(datum, true, Regel(_data.Energie, grondslag, true, code), Regel(_voorbelasting, btw, true, code), Regel(_data.Bank, grondslag + btw, false, null));
    }

    private Btwaangifte Bereken(Btwtijdvak? tijdvak = null) => Btwaangifterekenaar.Bereken(_data.Stand, tijdvak ?? Q4);

    [Fact]
    public void Elke_rubriek_telt_zijn_eigen_geboekte_regels()
    {
        Omzet(new DateOnly(2026, 10, 5), 124050, 26051, 21);
        Omzet(new DateOnly(2026, 11, 5), 10000, 900, 9);
        Omzet(new DateOnly(2026, 12, 31), 8000, 1680, 21, BtwSoort.Privegebruik);
        Omzet(new DateOnly(2026, 12, 1), 5000, 0, 0);
        Kosten(new DateOnly(2026, 11, 2), 20081, 4217);

        var aangifte = Bereken();

        Assert.Equal(["1a", "1b", "1d", "1e"], aangifte.Rubrieken.Select(r => r.Code));
        Assert.Equal([124050L, 10000L, 8000L, 5000L], aangifte.Rubrieken.Select(r => r.Omzet));
        Assert.Equal([26051L, 900L, 1680L, 0L], aangifte.Rubrieken.Select(r => r.Btw));
        Assert.Equal(28631, aangifte.Verschuldigd);
        Assert.Equal(4217, aangifte.Voorbelasting);
        Assert.Equal(24414, aangifte.TeBetalen);
    }

    /// <summary>Hele euro's in het voordeel van de gebruiker: omzet en btw naar beneden, voorbelasting naar boven.</summary>
    [Fact]
    public void De_hele_euros_zijn_in_uw_voordeel_afgerond()
    {
        Omzet(new DateOnly(2026, 10, 5), 124050, 26051, 21);
        Kosten(new DateOnly(2026, 11, 2), 20081, 4217);

        var aangifte = Bereken();

        Assert.Equal(1240, aangifte.Rubrieken[0].OmzetEuro);
        Assert.Equal(260, aangifte.Rubrieken[0].BtwEuro);
        Assert.Equal(43, aangifte.VoorbelastingEuro);
        Assert.Equal(217, aangifte.TeBetalenEuro);
    }

    [Fact]
    public void Een_creditnota_telt_negatief_en_alleen_kosten_geeft_geld_terug()
    {
        Kosten(new DateOnly(2026, 11, 2), 10000, 2100);
        Kosten(new DateOnly(2026, 11, 9), 1000, 210, terug: true);

        var aangifte = Bereken();

        Assert.Equal(1890, aangifte.Voorbelasting);
        Assert.Equal(-1890, aangifte.TeBetalen);
        Assert.Equal(-19, aangifte.TeBetalenEuro);
    }

    [Fact]
    public void Concepten_en_andere_tijdvakken_tellen_niet_mee()
    {
        Omzet(new DateOnly(2026, 9, 30), 10000, 2100, 21);
        Omzet(new DateOnly(2027, 1, 1), 10000, 2100, 21);
        Omzet(new DateOnly(2026, 10, 1), 10000, 2100, 21, boeken: false);

        var aangifte = Bereken();

        Assert.Equal(0, aangifte.TeBetalen);
        Assert.Equal(1, aangifte.Concepten);
    }

    /// <summary>De btw betalen is geen nieuwe btw: de post zonder codes verandert geen enkele aangifte.</summary>
    [Fact]
    public void De_betaling_aan_de_belastingdienst_telt_niet_mee()
    {
        Omzet(new DateOnly(2026, 10, 5), 10000, 2100, 21);
        Post(new DateOnly(2026, 11, 20), true, new(_teBetalen, null, new Bedrag(2100), Bedrag.Nul), new(_data.Bank, null, Bedrag.Nul, new Bedrag(2100)));

        Assert.Equal(2100, Bereken().TeBetalen);
    }

    [Fact]
    public async Task Markeren_bewaart_het_bedrag_en_meldt_btw_die_later_bijkomt()
    {
        Omzet(new DateOnly(2026, 10, 5), 10000, 2100, 21);

        await _dienst.MarkeerAangegevenAsync(Adm, Q4);

        Assert.True(Bereken().IsAangegeven);
        Assert.Equal(0, Bereken().Nagekomen);

        Kosten(new DateOnly(2026, 12, 2), 1000, 210);
        Assert.Equal(-210, Bereken().Nagekomen);

        await _dienst.HeropenAangifteAsync(Adm, Q4);
        Assert.False(Bereken().IsAangegeven);
    }

    private static Btwtijdvak Maand(int maand) => Btwtijdvak.Rond(new DateOnly(2026, maand, 1), Btwtijdvaksoort.Maand);

    /// <summary>Besluit 59: van maand naar kwartaal; wat per maand al is aangegeven telt in het kwartaal niet nog eens mee.</summary>
    [Fact]
    public async Task Een_deels_aangegeven_kwartaal_toont_alleen_het_restant()
    {
        Omzet(new DateOnly(2026, 10, 5), 10000, 2100, 21);
        Omzet(new DateOnly(2026, 11, 5), 20000, 4200, 21);
        Omzet(new DateOnly(2026, 12, 5), 30000, 6300, 21);
        await _dienst.MarkeerAangegevenAsync(Adm, Maand(10));
        await _dienst.MarkeerAangegevenAsync(Adm, Maand(11));

        var aangifte = Bereken();
        Assert.Equal(6300, aangifte.TeBetalen);
        Assert.Equal(30000, aangifte.Rubrieken[0].Omzet);
        Assert.Equal([Maand(10), Maand(11)], aangifte.Eerder);
        Assert.False(aangifte.IsAangegeven);
        Assert.Equal(0, aangifte.Nagekomen);

        Kosten(new DateOnly(2026, 10, 20), 1000, 210); // in een maand die al is aangegeven
        Assert.Equal((6300, -210), (Bereken().TeBetalen, Bereken().Nagekomen));

        await _dienst.MarkeerAangegevenAsync(Adm, Q4);
        Assert.True(Bereken().IsAangegeven);
        Assert.Equal((6300, -210), (Bereken().TeBetalen, Bereken().Nagekomen));
    }

    [Fact]
    public async Task Een_kwartaal_waarvan_elke_maand_is_aangegeven_is_klaar()
    {
        Omzet(new DateOnly(2026, 10, 5), 10000, 2100, 21);
        foreach (var maand in new[] { 10, 11, 12 })
        {
            await _dienst.MarkeerAangegevenAsync(Adm, Maand(maand));
        }

        Assert.True(Bereken().IsAangegeven);
        Assert.Equal((2100, 0), (Bereken().TeBetalen, Bereken().Nagekomen));

        Kosten(new DateOnly(2026, 12, 2), 1000, 210);
        Assert.Equal(-210, Bereken().Nagekomen);
    }

    [Fact]
    public async Task Een_maand_in_een_aangegeven_kwartaal_is_ook_aangegeven()
    {
        Omzet(new DateOnly(2026, 10, 5), 10000, 2100, 21);
        await _dienst.MarkeerAangegevenAsync(Adm, Q4);

        Assert.True(Bereken(Maand(10)).IsAangegeven);
        Assert.Equal([Q4], Bereken(Maand(10)).Eerder);
        Assert.Equal((2100, 0), (Bereken(Maand(10)).TeBetalen, Bereken(Maand(10)).Nagekomen));
    }

    [Fact]
    public async Task Een_tijdvak_dat_nog_loopt_kan_niet_worden_aangegeven() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.MarkeerAangegevenAsync(Adm, Btwtijdvak.Rond(new DateOnly(2027, 1, 10), Btwtijdvaksoort.Kwartaal)));

    [Fact]
    public async Task Open_aangiften_beginnen_bij_de_eerste_btw_en_eindigen_bij_het_laatste_voorbije_tijdvak()
    {
        Assert.Empty(Btwaangifterekenaar.OpenTijdvakken(_data.Stand, Btwtijdvaksoort.Kwartaal, new DateOnly(2027, 1, 10)));

        Omzet(new DateOnly(2026, 5, 5), 10000, 2100, 21);
        Assert.Equal(["2e kwartaal 2026", "3e kwartaal 2026", "4e kwartaal 2026"],
            Btwaangifterekenaar.OpenTijdvakken(_data.Stand, Btwtijdvaksoort.Kwartaal, new DateOnly(2027, 1, 10)).Select(t => t.Naam));

        await _dienst.MarkeerAangegevenAsync(Adm, Btwtijdvak.Rond(new DateOnly(2026, 5, 5), Btwtijdvaksoort.Kwartaal));
        Assert.Equal(["3e kwartaal 2026", "4e kwartaal 2026"],
            Btwaangifterekenaar.OpenTijdvakken(_data.Stand, Btwtijdvaksoort.Kwartaal, new DateOnly(2027, 1, 10)).Select(t => t.Naam));
    }

    [Fact]
    public void Start_toont_de_oudste_open_aangifte_met_bedrag_en_uiterste_datum()
    {
        Omzet(new DateOnly(2026, 10, 5), 10000, 2100, 21);
        IReadOnlyList<Startkaart> Kaarten(DateOnly vandaag) =>
            Startkaarten.Bepaal(Inrichtingsstatus.Bepaal(_data.Stand), new Startwizardvoortgang(null, true), _data.Stand, vandaag);

        Assert.DoesNotContain(Kaarten(new DateOnly(2026, 12, 31)), k => k.Soort == Startkaartsoort.Btw);
        var kaart = Kaarten(new DateOnly(2027, 1, 10)).Single(k => k.Soort == Startkaartsoort.Btw);
        Assert.Equal("Btw 4e kwartaal 2026: € 21 te betalen", kaart.Titel);
        Assert.Contains("31 januari 2027", kaart.Tekst, StringComparison.Ordinal);
        Assert.StartsWith("⚠", Kaarten(new DateOnly(2027, 2, 1)).Single(k => k.Soort == Startkaartsoort.Btw).Tekst, StringComparison.Ordinal);
    }
}
