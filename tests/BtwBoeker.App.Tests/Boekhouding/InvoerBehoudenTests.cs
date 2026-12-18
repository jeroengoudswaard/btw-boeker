using BtwBoeker.App.ViewModels;
using BtwBoeker.App.ViewModels.Boekhouding;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Application.Instellingen;
using BtwBoeker.Application.Tests.Bank;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.App.Tests.Boekhouding;

/// <summary>
/// Besluit 62: wat de gebruiker in een boeking heeft ingevuld, blijft staan tot opslaan, boeken, verwijderen of een bevestigde
/// vraag. Filteren, van weergave wisselen of opnieuw laden mag het niet wissen.
/// </summary>
public sealed class InvoerBehoudenTests : IDisposable
{
    public enum Handeling
    {
        Weergave,
        Zoeken,
        ZoekenBuitenLijst,
        Jaar,
        FilterZonderBon,
        Drempel,
        Bijlage,
        BijlageVerwijderen,
        BonInPostvak,
        BankInlezen,
        Toewijzen,
        Prive,
        RegelsToepassen,
        Rubriek,
        Boekjaar,
    }

    private const AdministratieSoort Adm = AdministratieSoort.Standaard;

    private readonly BoekhoudingTestomgeving _omgeving = new();
    private readonly List<string> _mappen = [];

    public void Dispose()
    {
        _omgeving.Dispose();
        _mappen.ForEach(m => Directory.Delete(m, recursive: true));
    }

    private BoekhoudingDienst Dienst => new(_omgeving.Sessie, _omgeving.Tijd);

    /// <summary>Twee concepten (Energie en Anders) en één banktransactie die nog moet worden verwerkt.</summary>
    private async Task<BoekhoudingViewModel> OpenAsync()
    {
        await _omgeving.OpenMetBankrekeningenAsync();
        await Dienst.BewaarRekeningAsync(Adm, new RekeningInvoer(null, 1520, "Voorbelasting", null, RekeningSoort.Balans, RekeningRol.Voorbelasting, true));
        await ConceptAsync("Energie", 2345);
        await ConceptAsync("Anders", 3456);
        // Een eigen administratie: de drempel mag niet in andere tests doorwerken.
        var vm = _omgeving.Maak(new AdministratieViewModel(await _omgeving.Sessie.Administraties.HaalAsync()));
        await vm.VernieuwCommand.ExecuteAsync(null);
        ZetAfschrift();
        await vm.BankInlezenCommand.ExecuteAsync(null);
        vm.Subtab = BoekhoudingSubtab.Journaal;
        return vm;
    }

    private void ZetAfschrift(string iban = CamtVoorbeeld.Betaal, int rekeningnummer = 1100)
    {
        _omgeving.Dialogen.CamtBestanden =
        [
            _omgeving.CamtBestand(iban, new VbAfschrift(new DateOnly(2026, 2, 2), 79950, new VbTransactie(-1210, "ICDT", "ESCT", "520", Ref: "E1", Naam: "Energie BV"))),
        ];
        _omgeving.Dialogen.BankImport = async wizard =>
        {
            await wizard.VolgendeCommand.ExecuteAsync(null);
            wizard.Rekeningen.Single(r => r.Iban == iban).GekozenRekening = wizard.Balansrekeningen.Single(r => r.Nummer == rekeningnummer);
            await wizard.VolgendeCommand.ExecuteAsync(null);
            return wizard.IsKlaar;
        };
    }

    private async Task ConceptAsync(string omschrijving, long centen)
    {
        var stand = await Dienst.LaadAsync(Adm);
        await Dienst.BewaarConceptAsync(Adm, new PostInvoer(null, stand.Dagboeken.Single(d => d.Code == "KAS").Id, new DateOnly(2026, 6, 10), omschrijving,
        [
            new RegelInvoerId(stand.Rekeningen.Single(r => r.Nummer == 4115).Id, null, new Bedrag(centen), Bedrag.Nul),
            new RegelInvoerId(stand.Rekeningen.Single(r => r.Nummer == 1000).Id, null, Bedrag.Nul, new Bedrag(centen)),
        ]));
    }

    private static PostRegel Post(BoekhoudingViewModel vm, string omschrijving) => vm.Posten.Single(p => p.Omschrijving == omschrijving);

    private string Bon()
    {
        var map = Path.Combine(Path.GetTempPath(), $"invoer-{Guid.NewGuid():N}");
        Directory.CreateDirectory(map);
        _mappen.Add(map);
        var pad = Path.Combine(map, "bon.pdf");
        File.WriteAllBytes(pad, "%PDF-1.7\nbon"u8.ToArray());
        return pad;
    }

    /// <summary>Half af: debet en credit kloppen nog niet.</summary>
    private static void VulIn(PostEditor editor)
    {
        editor.Omschrijving = "Niet opgeslagen";
        editor.Datum = new DateTime(2026, 5, 4);
        var regel = editor.Regels[0];
        regel.GekozenRekening = editor.Rekeningen.Single(r => r.Nummer == 4115);
        (regel.Debettekst, regel.Omschrijving) = ("121,00", "Toelichting");
        regel.GekozenBtw = regel.Btwkeuzes.Single(k => k.Tekst == "21 % incl.");
    }

    private static void ControleerInvoer(BoekhoudingViewModel vm, Guid? id)
    {
        var editor = vm.Editor;
        Assert.NotNull(editor);
        Assert.Equal(id, editor.Id);
        Assert.Equal(("Niet opgeslagen", new DateTime(2026, 5, 4)), (editor.Omschrijving, editor.Datum));
        var regel = editor.Regels[0];
        Assert.Equal((4115, "121,00", "Toelichting", "21 % incl."), (regel.GekozenRekening!.Nummer, regel.Debettekst, regel.Omschrijving, regel.GekozenBtw.Tekst));
        Assert.Equal(2100, regel.BtwBedrag.Centen);
        Assert.True(editor.IsGewijzigd);
        Assert.True(vm.HeeftOnopgeslagenWijzigingen);
    }

    private async Task VoerUitAsync(BoekhoudingViewModel vm, Handeling handeling)
    {
        var posten = vm.Posten.Count;
        switch (handeling)
        {
            case Handeling.Weergave:
                vm.Woorden.Weergave = Weergavemodus.Eenvoudig;
                vm.Woorden.Weergave = Weergavemodus.Expert;
                break;
            case Handeling.Zoeken:
                vm.Zoektekst = "Ener";
                Assert.Single(vm.Posten);
                break;
            case Handeling.ZoekenBuitenLijst:
                vm.Zoektekst = "Anders";
                Assert.Single(vm.Posten);
                vm.Zoektekst = string.Empty;
                break;
            case Handeling.Jaar:
                vm.Jaar = 2027;
                Assert.Empty(vm.Posten);
                vm.Jaar = 2026;
                break;
            case Handeling.FilterZonderBon:
                vm.AlleenZonderBon = true;
                vm.AlleenZonderBon = false;
                break;
            case Handeling.Drempel:
                vm.Drempeltekst = "12,00";
                await vm.BevestigDrempelCommand.ExecuteAsync(null);
                break;
            case Handeling.Bijlage:
                await vm.BijlagenSlepenCommand.ExecuteAsync([Bon()]);
                Assert.Single(vm.Postbijlagen); // de bon staat er meteen bij
                break;
            case Handeling.BijlageVerwijderen:
                await vm.BijlagenSlepenCommand.ExecuteAsync([Bon()]);
                await vm.BijlageVerwijderenCommand.ExecuteAsync(vm.Postbijlagen.Single());
                Assert.Empty(vm.Postbijlagen);
                break;
            case Handeling.BonInPostvak:
                await vm.BonnenSlepenCommand.ExecuteAsync([Bon()]);
                Assert.Single(vm.Postvak);
                break;
            case Handeling.BankInlezen:
                ZetAfschrift(CamtVoorbeeld.Spaar, 1150);
                await vm.BankInlezenCommand.ExecuteAsync(null);
                break;
            case Handeling.Toewijzen:
                vm.GeselecteerdeMutatie = vm.Mutaties.Single();
                vm.ToewijsRekening = vm.Toewijsrekeningen.Single(r => r.Nummer == 600);
                await vm.ToewijzenCommand.ExecuteAsync(null);
                Assert.Equal(posten + 1, vm.Posten.Count);
                break;
            case Handeling.Prive:
                vm.GeselecteerdeMutatie = vm.Mutaties.Single();
                await vm.PriveCommand.ExecuteAsync(null);
                Assert.Equal(posten + 1, vm.Posten.Count);
                break;
            case Handeling.RegelsToepassen:
                await vm.PasRegelsToeCommand.ExecuteAsync(null);
                break;
            case Handeling.Rubriek:
                vm.NieuweRubriekNaam = "Nieuw";
                await vm.NieuweRubriekCommand.ExecuteAsync(null);
                Assert.Contains(vm.Rubrieken, r => r.Naam == "Nieuw");
                break;
            case Handeling.Boekjaar:
                var aantal = vm.Boekjaren.Count;
                await vm.OpenVolgendBoekjaarCommand.ExecuteAsync(null);
                Assert.Equal(aantal + 1, vm.Boekjaren.Count);
                break;
        }

        Assert.Null(vm.Foutmelding);
    }

    public static TheoryData<Handeling> Alles => [.. Enum.GetValues<Handeling>()];

    /// <summary>Een boeking die nog niet is bewaard, kan nog geen bijlage krijgen.</summary>
    public static TheoryData<Handeling> ZonderBijlage => [.. Enum.GetValues<Handeling>().Where(h => h is not (Handeling.Bijlage or Handeling.BijlageVerwijderen))];

    [Theory]
    [MemberData(nameof(Alles))]
    public async Task Een_gewijzigd_concept_blijft_staan(Handeling handeling)
    {
        var vm = await OpenAsync();
        vm.GeselecteerdePost = Post(vm, "Energie");
        var id = vm.GeselecteerdePost.Id;
        VulIn(vm.Editor!);

        await VoerUitAsync(vm, handeling);

        ControleerInvoer(vm, id);
        Assert.Equal(id, vm.GeselecteerdePost?.Id); // de lijst wijst aan wat er openstaat
        Assert.All(_omgeving.Dialogen.Bevestigingsvragen, v => Assert.Contains("bon.pdf", v, StringComparison.Ordinal)); // geen extra vraag
    }

    [Theory]
    [MemberData(nameof(ZonderBijlage))]
    public async Task Een_nieuwe_boeking_met_debet_en_credit_blijft_staan(Handeling handeling)
    {
        var vm = await OpenAsync();
        vm.NieuwePostCommand.Execute(null);
        VulIn(vm.Editor!);

        await VoerUitAsync(vm, handeling);

        ControleerInvoer(vm, null);
        Assert.Null(vm.GeselecteerdePost);
    }

    [Theory]
    [MemberData(nameof(ZonderBijlage))]
    public async Task Een_boeking_in_gewone_woorden_blijft_staan(Handeling handeling)
    {
        var vm = await OpenAsync();
        await vm.NieuweBoekingCommand.ExecuteAsync(null);
        var boeking = vm.EenvoudigeBoeking!;
        (boeking.Bedragtekst, boeking.Omschrijving, boeking.GekozenRekening) = ("12,10", "Half af", boeking.Rekeningen[0]);

        await VoerUitAsync(vm, handeling);

        Assert.Same(boeking, vm.EenvoudigeBoeking);
        Assert.Equal(("12,10", "Half af", 4115), (boeking.Bedragtekst, boeking.Omschrijving, boeking.GekozenRekening!.Nummer));
    }

    // ---- Een andere boeking aanklikken en dan Nee antwoorden ---------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Na_nee_op_verwerpen_blijft_de_invoer_ook_bij_zoeken(bool inGewoneWoorden)
    {
        var vm = await OpenAsync();
        var id = Post(vm, "Energie").Id;
        if (inGewoneWoorden)
        {
            await vm.NieuweBoekingCommand.ExecuteAsync(null);
            vm.EenvoudigeBoeking!.Bedragtekst = "12,10";
        }
        else
        {
            vm.GeselecteerdePost = Post(vm, "Energie");
            VulIn(vm.Editor!);
        }

        _omgeving.Dialogen.BevestigAntwoord = false;
        vm.GeselecteerdePost = Post(vm, "Anders");
        vm.Zoektekst = "n"; // beide blijven in de lijst

        Assert.Equal(inGewoneWoorden ? null : id, vm.GeselecteerdePost?.Id);
        if (inGewoneWoorden)
        {
            Assert.Equal("12,10", vm.EenvoudigeBoeking?.Bedragtekst);
            Assert.Null(vm.Editor);
        }
        else
        {
            ControleerInvoer(vm, id);
        }
    }

    [Fact]
    public async Task Een_ander_concept_verwijderen_laat_de_open_invoer_staan()
    {
        var vm = await OpenAsync();
        vm.GeselecteerdePost = Post(vm, "Energie");
        var id = vm.GeselecteerdePost.Id;
        VulIn(vm.Editor!);
        _omgeving.Dialogen.BevestigAntwoord = false;
        vm.GeselecteerdePost = Post(vm, "Anders");
        _omgeving.Dialogen.BevestigAntwoord = true;

        await vm.VerwijderConceptCommand.ExecuteAsync(null);

        Assert.DoesNotContain(vm.Posten, p => p.Omschrijving == "Anders");
        ControleerInvoer(vm, id);
    }

    // ---- Wanneer de invoer wél weg moet -------------------------------------------------------------

    [Fact]
    public async Task Na_opslaan_is_er_niets_meer_gewijzigd()
    {
        var vm = await OpenAsync();
        vm.GeselecteerdePost = Post(vm, "Energie");
        vm.Editor!.Omschrijving = "Energie juni";

        Assert.True(await vm.BewaarAsync());

        Assert.Equal("Energie juni", vm.Editor!.Omschrijving);
        Assert.False(vm.Editor.IsGewijzigd);
        Assert.False(vm.HeeftOnopgeslagenWijzigingen);
    }

    [Fact]
    public async Task Na_boeken_staat_de_geboekte_boeking_open()
    {
        var vm = await OpenAsync();
        vm.GeselecteerdePost = Post(vm, "Energie");
        vm.Editor!.Omschrijving = "Energie juni";

        await vm.BoekenCommand.ExecuteAsync(null);

        Assert.True(vm.Editor!.IsAlleenLezen);
        Assert.Equal("Energie juni", vm.Editor.Omschrijving);
        Assert.False(vm.HeeftOnopgeslagenWijzigingen);
    }

    [Fact]
    public async Task Na_verwijderen_is_het_detail_dicht()
    {
        var vm = await OpenAsync();
        vm.GeselecteerdePost = Post(vm, "Energie");
        VulIn(vm.Editor!);

        await vm.VerwijderConceptCommand.ExecuteAsync(null);

        Assert.Null(vm.Editor);
        Assert.False(vm.HeeftOnopgeslagenWijzigingen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Vernieuwen_verwerpt_alleen_na_bevestiging(bool inGewoneWoorden)
    {
        var vm = await OpenAsync();
        if (inGewoneWoorden)
        {
            await vm.NieuweBoekingCommand.ExecuteAsync(null);
            vm.EenvoudigeBoeking!.Bedragtekst = "12,10";
        }
        else
        {
            vm.GeselecteerdePost = Post(vm, "Energie");
            VulIn(vm.Editor!);
        }

        _omgeving.Dialogen.BevestigAntwoord = false;
        await vm.VernieuwCommand.ExecuteAsync(null);
        Assert.True(vm.HeeftOnopgeslagenWijzigingen);

        _omgeving.Dialogen.BevestigAntwoord = true;
        await vm.VernieuwCommand.ExecuteAsync(null);
        Assert.False(vm.HeeftOnopgeslagenWijzigingen);
        Assert.Equal(inGewoneWoorden ? null : "Energie", vm.Editor?.Omschrijving);
    }

    /// <summary>Van de bank naar een boeking: één vraag, ook als het filter daarvoor moet wijken.</summary>
    [Fact]
    public async Task Naar_een_andere_boeking_vraagt_een_keer()
    {
        var vm = await OpenAsync();
        vm.GeselecteerdeMutatie = vm.Mutaties.Single();
        await vm.PriveCommand.ExecuteAsync(null);
        vm.GeselecteerdePost = Post(vm, "Energie");
        VulIn(vm.Editor!);
        vm.Zoektekst = "Anders";
        vm.Bankfilter = MutatieFilter.Alle;
        vm.GeselecteerdeMutatie = vm.Mutaties.Single();
        var doel = vm.GeselecteerdeMutatie.Mutatie.PostId;
        _omgeving.Dialogen.Bevestigingsvragen.Clear();

        vm.NaarPostCommand.Execute(null);

        Assert.Single(_omgeving.Dialogen.Bevestigingsvragen);
        Assert.Equal(doel, vm.Editor?.Id);
        Assert.Equal(doel, vm.GeselecteerdePost?.Id);
    }

    [Fact]
    public async Task Een_ongewijzigd_concept_volgt_de_bewaarde_gegevens()
    {
        var vm = await OpenAsync();
        vm.GeselecteerdePost = Post(vm, "Energie");
        var id = vm.GeselecteerdePost.Id;

        await VoerUitAsync(vm, Handeling.Rubriek);

        Assert.Equal(id, vm.Editor?.Id);
        Assert.False(vm.Editor!.IsGewijzigd);
        Assert.Contains(vm.Editor.Regels[0].GekozenRekening!, vm.Rekeningkeuzes);
    }
}
