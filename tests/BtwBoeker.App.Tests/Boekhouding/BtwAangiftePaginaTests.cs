using BtwBoeker.App.ViewModels;
using BtwBoeker.App.ViewModels.Boekhouding;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.App.Tests.Boekhouding;

/// <summary>
/// Besluit 51: de pagina Btw-aangifte in drie stappen (controleren, overnemen, klaar), voor iemand die dit eens per kwartaal doet.
/// </summary>
public sealed class BtwAangiftePaginaTests : IDisposable
{
    private const AdministratieSoort Adm = AdministratieSoort.Standaard;
    private readonly BoekhoudingTestomgeving _omgeving = new(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));

    public void Dispose() => _omgeving.Dispose();

    private BoekhoudingDienst Dienst => new(_omgeving.Sessie, _omgeving.Tijd);

    private async Task<BoekhoudingViewModel> OpenAsync(bool metOmzet = true, bool boeken = true)
    {
        await Dienst.ImporteerAsync(Adm, Application.Tests.Boekhouding.Testvoorstel.Standaard());
        if (metOmzet)
        {
            await Dienst.ZorgVoorRekeningenAsync(Adm, [RekeningRol.TeBetalenBtw, RekeningRol.Voorbelasting]);
            await BoekOmzetAsync(new DateOnly(2026, 11, 2), boeken);
        }

        var vm = _omgeving.Maak(new AdministratieViewModel(await _omgeving.Sessie.Administraties.HaalAsync()));
        await vm.VernieuwCommand.ExecuteAsync(null);
        vm.Subtab = BoekhoudingSubtab.Btw;
        return vm;
    }

    private async Task BoekOmzetAsync(DateOnly datum, bool boeken)
    {
        var stand = await Dienst.LaadAsync(Adm);
        int Id(int nummer) => stand.Rekeningen.Single(r => r.Nummer == nummer).Id;
        var code = new BtwCode(BtwSoort.Omzet, 21);
        var invoer = new PostInvoer(null, stand.Dagboeken.Single(d => d.Code == "MEM").Id, datum, "Verhuur",
        [
            new(Id(1100), null, new Bedrag(12150), Bedrag.Nul),
            new(Id(8020), null, Bedrag.Nul, new Bedrag(10041), code),
            new(stand.Rekeningen.Single(r => r.Rol == RekeningRol.TeBetalenBtw).Id, null, Bedrag.Nul, new Bedrag(2109), code),
        ]);
        _ = boeken ? await Dienst.BoekAsync(Adm, invoer) : (await Dienst.BewaarConceptAsync(Adm, invoer)).ToString();
    }

    [Fact]
    public async Task De_pagina_opent_op_de_aangifte_die_nog_moet_met_hele_euros()
    {
        var btw = (await OpenAsync()).Btw;

        Assert.Equal("4e kwartaal 2026", btw.GekozenTijdvak!.Tijdvak.Naam);
        Assert.Equal("Te betalen", btw.Totaaltitel);
        Assert.Equal("€ 21", btw.Totaaltekst);
        Assert.Equal("Aangeven en betalen kan tot en met 31 januari 2027.", btw.Termijntekst);
        Assert.Equal([("1a", "100", "21"), ("5b", "", "0")], btw.Regels.Select(r => (r.Code, r.Omzet, r.Btw)));
        Assert.Contains("€ 100,41", btw.Regels[0].Exact, StringComparison.Ordinal);
        Assert.True(btw.KanMarkeren);
        Assert.Empty(btw.Controlepunten);
    }

    /// <summary>Besluit 59: na het wisselen van maand naar kwartaal zegt de pagina wat al is gedaan.</summary>
    [Fact]
    public async Task Na_het_wisselen_naar_kwartaal_staat_er_wat_al_is_aangegeven()
    {
        var vm = await OpenAsync(); // omzet in november
        await BoekOmzetAsync(new DateOnly(2026, 12, 1), boeken: true);
        Btwtijdvak Maand(int maand) => Btwtijdvak.Rond(new DateOnly(2026, maand, 1), Btwtijdvaksoort.Maand);
        await Dienst.MarkeerAangegevenAsync(Adm, Maand(10));
        await Dienst.MarkeerAangegevenAsync(Adm, Maand(11));
        await vm.VernieuwCommand.ExecuteAsync(null);
        var btw = vm.Btw;

        Assert.Equal("4e kwartaal 2026", btw.GekozenTijdvak!.ToString());
        Assert.Equal("€ 21", btw.Totaaltekst); // alleen december
        Assert.Equal("Al aangegeven: oktober 2026 en november 2026. Hieronder staat alleen de rest.", btw.Eerdertekst);
        Assert.Contains("zonder oktober 2026 en november 2026: al aangegeven", btw.Tabel!.Subtitel, StringComparison.Ordinal);
        Assert.True(btw.KanMarkeren);

        await Dienst.MarkeerAangegevenAsync(Adm, Maand(12));
        await vm.VernieuwCommand.ExecuteAsync(null);
        btw.GekozenTijdvak = btw.Tijdvakken.Single(t => t.Tijdvak.Naam == "4e kwartaal 2026");
        Assert.True(btw.GekozenTijdvak.IsAangegeven);
        Assert.Equal("✓ Aangegeven: oktober 2026, november 2026 en december 2026.", btw.Termijntekst);
        Assert.Null(btw.Eerdertekst);
        Assert.Equal((false, false), (btw.KanMarkeren, btw.KanHeropenen)); // per maand aangegeven, dus daar ook terug te draaien
    }

    [Fact]
    public async Task Wat_nog_niet_meetelt_staat_bij_stap_een_met_een_knop_erheen()
    {
        var vm = await OpenAsync(boeken: false);
        await BoekOmzetAsync(new DateOnly(2026, 12, 1), boeken: true);
        await vm.VernieuwCommand.ExecuteAsync(null);

        var punt = Assert.Single(vm.Btw.Controlepunten);
        Assert.StartsWith("1 ", punt.Tekst, StringComparison.Ordinal);

        var gemeld = 0;
        vm.Btw.PropertyChanged += (_, e) => gemeld += e.PropertyName == nameof(vm.Btw.Controlepunten) ? 1 : 0;
        vm.Woorden.Weergave = Application.Instellingen.Weergavemodus.Expert;
        Assert.Equal("Naar het journaal", Assert.Single(vm.Btw.Controlepunten).Knoptekst);
        gemeld = 0;
        vm.Woorden.Weergave = Application.Instellingen.Weergavemodus.Eenvoudig;
        Assert.Equal("Naar alle boekingen", Assert.Single(vm.Btw.Controlepunten).Knoptekst);
        Assert.True(gemeld > 0, "De knop wisselt niet direct mee met de weergave.");

        vm.Btw.NaarCommand.Execute(punt);
        Assert.Equal(BoekhoudingSubtab.Journaal, vm.Subtab);
    }

    [Fact]
    public async Task Markeren_sluit_af_en_nagekomen_btw_geeft_een_waarschuwing()
    {
        var vm = await OpenAsync();
        await vm.Btw.MarkeerCommand.ExecuteAsync(null);

        Assert.False(vm.Btw.KanMarkeren);
        Assert.True(vm.Btw.IsAangegeven);
        Assert.Equal("✓ Aangegeven op 10 januari 2027.", vm.Btw.Termijntekst);

        await BoekOmzetAsync(new DateOnly(2026, 12, 5), boeken: true);
        await vm.VernieuwCommand.ExecuteAsync(null);
        vm.Btw.GekozenTijdvak = vm.Btw.Tijdvakken.Single(t => t.Tijdvak.Naam == "4e kwartaal 2026");
        Assert.Contains("€ 21,09", vm.Btw.Nagekomentekst, StringComparison.Ordinal);

        await vm.Btw.HeropenCommand.ExecuteAsync(null);
        Assert.True(vm.Btw.KanMarkeren);
        Assert.Null(vm.Btw.Nagekomentekst);
    }

    [Fact]
    public async Task Het_lopende_tijdvak_is_te_bekijken_maar_niet_aan_te_geven()
    {
        var btw = (await OpenAsync()).Btw;

        btw.GekozenTijdvak = btw.Tijdvakken[0];

        Assert.Equal("1e kwartaal 2027", btw.GekozenTijdvak.Tijdvak.Naam);
        Assert.False(btw.KanMarkeren);
        Assert.Contains("loopt nog", btw.Termijntekst, StringComparison.Ordinal);
    }

    /// <summary>Per maand of per kwartaal is één instelling; de pagina volgt direct.</summary>
    [Fact]
    public async Task Per_maand_kiezen_op_instellingen_verandert_de_tijdvakken()
    {
        var vm = await OpenAsync();
        var instellingen = new InstellingenViewModel(_omgeving.Sessie.Administraties, vm.Administratie);

        instellingen.GekozenTijdvaksoort = Btwtijdvaksoort.Maand;

        Assert.Equal("november 2026", vm.Btw.GekozenTijdvak!.Tijdvak.Naam);
        Assert.Equal(Btwtijdvaksoort.Maand, (await _omgeving.Sessie.Administraties.HaalAsync()).Btwtijdvaksoort);
    }

    /// <summary>Wie nog geen btw-rekeningen heeft, hoeft niet te weten wat een rol is: één knop maakt ze.</summary>
    [Fact]
    public async Task Zonder_btw_rekeningen_maakt_een_knop_ze_aan()
    {
        var vm = await OpenAsync(metOmzet: false);
        Assert.True(vm.Btw.IsBtwrekeningNodig);

        await vm.Btw.MaakRekeningenCommand.ExecuteAsync(null);

        Assert.False(vm.Btw.IsBtwrekeningNodig);
        var rekeningen = (await Dienst.LaadAsync(Adm)).Rekeningen;
        Assert.Equal("Te betalen btw", rekeningen.Single(r => r.Rol == RekeningRol.TeBetalenBtw).Naam);
        Assert.Equal("Voorbelasting", rekeningen.Single(r => r.Rol == RekeningRol.Voorbelasting).Naam);
    }

    [Fact]
    public async Task Afdrukken_geeft_de_aangifte_als_tabel()
    {
        var vm = await OpenAsync();

        Assert.True(vm.HeeftUitvoer);
        Assert.Equal("Btw-aangifte 4e kwartaal 2026", vm.Afdruktabel!.Titel);
        Assert.Equal("Te betalen", vm.Afdruktabel.Rijen[^1].Cellen[0]);
    }
}
