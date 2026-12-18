using Microsoft.Extensions.Logging.Abstractions;
using BtwBoeker.App.Diensten;
using BtwBoeker.App.ViewModels;
using BtwBoeker.App.ViewModels.Inrichting;
using BtwBoeker.Application.Inrichting;
using BtwBoeker.Application.Instellingen;
using BtwBoeker.Domain.Administraties;

namespace BtwBoeker.App.Tests.Inrichting;

/// <summary>De startwizard: regisseur van de bestaande wizards en instellingen.</summary>
public sealed class StartwizardTests
{
    private const string Pad = @"C:\Data\btw-boeker.btwdb";
    private const string Wachtwoord = "geheim wachtwoord";

    private readonly FakeDatabaseBeheer _beheer = new();
    private readonly FakeDialoogService _dialogen = new();
    private readonly InMemoryInstellingenOpslag _instellingen = new();

    private ShellViewModel MaakShell() =>
        new(_beheer, _instellingen, _dialogen, new FakeThemaService(), FakeBoekhouding.Hulpmiddelen(),
            new VasteTijd(new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero)), NullLogger<ShellViewModel>.Instance);

    /// <summary>Een shell met een open database; de startwizard is al eens getoond.</summary>
    private async Task<ShellViewModel> MaakShellMetOpenDatabase()
    {
        _instellingen.Instellingen = new GebruikersInstellingen { StartwizardGetoond = true };
        _beheer.Voeg(Pad, Wachtwoord);
        _dialogen.BestaandDatabasebestand = Pad;
        _dialogen.WachtwoordAntwoorden.Enqueue(new WachtwoordInvoer(Wachtwoord, HerstelGevraagd: false));
        var shell = MaakShell();
        await shell.InitialiseerAsync();
        await shell.OpenDatabaseCommand.ExecuteAsync(null);
        Assert.True(shell.IsDatabaseOpen);
        return shell;
    }

    [Fact]
    public async Task Eerste_start_zonder_database_opent_de_startwizard_eenmalig()
    {
        Startstap? begin = null;
        _dialogen.Startwizard = w =>
        {
            begin = w.Huidig;
            return Task.CompletedTask;
        };

        await MaakShell().InitialiseerAsync();
        await MaakShell().InitialiseerAsync();

        Assert.Single(_dialogen.GetoondeStartwizards);
        Assert.Equal(Startstap.Welkom, begin);
        Assert.True(_instellingen.Instellingen.StartwizardGetoond);
    }

    [Fact]
    public async Task Database_aanmaken_en_later_verder()
    {
        _dialogen.NieuwDatabasebestand = Pad;
        _dialogen.NieuwWachtwoord = Wachtwoord;
        _dialogen.Startwizard = async w =>
        {
            await w.VolgendeCommand.ExecuteAsync(null);
            Assert.Equal(Startstap.Database, w.Huidig);
            Assert.False(w.VolgendeCommand.CanExecute(null)); // zonder database kan niets anders
            Assert.False(w.OverslaanCommand.CanExecute(null));

            await w.NieuweDatabaseCommand.ExecuteAsync(null);

            Assert.True(w.Status.DatabaseOpen);
            Assert.Equal(Startstap.Boekhouding, w.Huidig); // na het aanmaken direct door
            Assert.NotNull(_dialogen.GetoondeHerstelsleutel);
            Assert.Equal("●", w.Stappen.Single(s => s.Stap == Startstap.Boekhouding).Teken);
            Assert.DoesNotContain(w.Stappen, s => s.Titel == "Administraties");

            await w.LaterVerderCommand.ExecuteAsync(null);
            Assert.True(w.IsGesloten);
        };
        var shell = MaakShell();

        await shell.InitialiseerAsync();

        Assert.True(shell.IsDatabaseOpen);
        Assert.Equal(new Startwizardvoortgang(Startstap.Boekhouding, false), _beheer.Startwizard.Voortgang);
        Assert.Empty(_dialogen.Bevestigingsvragen); // geen vraag om verder te gaan terwijl de wizard openstaat
    }

    [Fact]
    public async Task Openen_van_een_database_met_voortgang_biedt_aan_om_verder_te_gaan()
    {
        _beheer.Startwizard.Voortgang = new Startwizardvoortgang(Startstap.Bank, false);
        Startstap? begin = null;
        _dialogen.Startwizard = w =>
        {
            begin = w.Huidig;
            return Task.CompletedTask;
        };

        await MaakShellMetOpenDatabase();

        Assert.Contains(_dialogen.Bevestigingsvragen, v => v.Contains("Bank", StringComparison.Ordinal));
        Assert.Equal(Startstap.Bank, begin);
    }

    [Fact]
    public async Task Nee_op_verder_gaan_opent_de_wizard_niet()
    {
        _beheer.Startwizard.Voortgang = new Startwizardvoortgang(Startstap.Bank, false);
        _dialogen.BevestigAntwoord = false;

        await MaakShellMetOpenDatabase();

        Assert.Empty(_dialogen.GetoondeStartwizards);
    }

    [Fact]
    public async Task Via_het_menu_toont_de_wizard_wat_al_is_ingericht_en_voltooien_rondt_af()
    {
        var shell = await MaakShellMetOpenDatabase();
        _dialogen.Startwizard = async w =>
        {
            Assert.Equal(Startstap.Welkom, w.Huidig);
            await w.VolgendeCommand.ExecuteAsync(null);
            Assert.True(w.IsHuidigeStapKlaar); // "Al ingericht"

            w.GaNaarCommand.Execute(w.Stappen.Single(s => s.Stap == Startstap.Klaar));

            Assert.Contains(w.Klaarregels, r => r.Tekst.Contains("boekhouding", StringComparison.OrdinalIgnoreCase) && !r.IsKlaar);
            Assert.False(w.VolgendeCommand.CanExecute(null));
            await w.VoltooienCommand.ExecuteAsync(null);
            Assert.True(w.IsGesloten);
        };

        await shell.StartwizardCommand.ExecuteAsync(null);

        Assert.Equal(new Startwizardvoortgang(null, true), _beheer.Startwizard.Voortgang);
    }

    [Fact]
    public async Task Boekhouding_inrichten_voor_een_vakantiehuis()
    {
        var shell = await MaakShellMetOpenDatabase();
        _dialogen.Startwizard = async w =>
        {
            await w.BoekhoudingInrichtenCommand.ExecuteAsync(Boekhoudingkeuze.Vakantiehuis);
            Assert.True(w.Status.BoekhoudingIngericht);
        };

        await shell.StartwizardCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Boekhouding_inrichten_via_de_bestaande_route()
    {
        var shell = await MaakShellMetOpenDatabase();
        _dialogen.Startwizard = async w =>
        {
            w.GaNaarCommand.Execute(w.Stappen.Single(s => s.Stap == Startstap.Boekhouding));
            Assert.False(w.IsHuidigeStapKlaar);

            await w.BoekhoudingInrichtenCommand.ExecuteAsync(Boekhoudingkeuze.Leeg);

            Assert.True(w.IsHuidigeStapKlaar);
            Assert.True(w.Status.BoekhoudingIngericht);
        };

        await shell.StartwizardCommand.ExecuteAsync(null);
    }

    /// <summary>
    /// Besluit 40 (keuze 4A): <i>Vorige</i> en één hoofdknop, <i>Deze stap overslaan</i> als link, en geen uitgeschakelde knop:
    /// een knop die nu niet kan, staat er niet.
    /// </summary>
    [Fact]
    public async Task Alleen_de_knoppen_die_bij_de_stap_kunnen()
    {
        _instellingen.Instellingen = new GebruikersInstellingen { StartwizardGetoond = true };
        var shell = MaakShell();
        await shell.InitialiseerAsync();
        _dialogen.Startwizard = w =>
        {
            Assert.Equal(Startstap.Welkom, w.Huidig);
            Assert.False(w.IsVorigeZichtbaar);
            Assert.True(w.IsVolgendeZichtbaar);
            Assert.False(w.IsOverslaanZichtbaar);
            Assert.False(w.IsVoltooienZichtbaar);

            w.VolgendeCommand.Execute(null);

            Assert.Equal(Startstap.Database, w.Huidig);
            Assert.True(w.IsVorigeZichtbaar);
            Assert.False(w.IsVolgendeZichtbaar); // zonder database niet verder; de stap zelf heeft de knoppen
            Assert.False(w.IsOverslaanZichtbaar);
            return Task.CompletedTask;
        };

        await shell.StartwizardCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Op_de_laatste_stap_staat_alleen_voltooien()
    {
        var shell = await MaakShellMetOpenDatabase();
        _dialogen.Startwizard = w =>
        {
            w.GaNaarCommand.Execute(w.Stappen[^1]);

            Assert.Equal(Startstap.Klaar, w.Huidig);
            Assert.True(w.IsVoltooienZichtbaar);
            Assert.False(w.IsVolgendeZichtbaar);
            Assert.False(w.IsOverslaanZichtbaar);
            return Task.CompletedTask;
        };

        await shell.StartwizardCommand.ExecuteAsync(null);
    }
}
