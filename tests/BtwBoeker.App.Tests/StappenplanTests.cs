using Microsoft.Extensions.Logging.Abstractions;
using BtwBoeker.App.Diensten;
using BtwBoeker.App.ViewModels;
using BtwBoeker.App.ViewModels.Boekhouding;
using BtwBoeker.Application.Inrichting;
using BtwBoeker.Application.Instellingen;

namespace BtwBoeker.App.Tests;

/// <summary>Besluit 52: Start is een stappenplan; elke stap brengt u naar de plek waar het werk ligt.</summary>
public sealed class StappenplanTests
{
    private const string Pad = @"C:\Data\btw-boeker.btwdb";
    private readonly FakeDatabaseBeheer _beheer = new();
    private readonly FakeDialoogService _dialogen = new();

    private async Task<(ShellViewModel Shell, OverzichtViewModel Start)> OpenAsync(bool ingericht)
    {
        _beheer.Voeg(Pad, "geheim wachtwoord");
        var instellingen = new InMemoryInstellingenOpslag { Instellingen = new GebruikersInstellingen { StartwizardGetoond = true, LaatsteDatabase = Pad } };
        _dialogen.WachtwoordAntwoorden.Enqueue(new WachtwoordInvoer("geheim wachtwoord", HerstelGevraagd: false));
        var tijd = new VasteTijd(new DateTimeOffset(2027, 1, 10, 12, 0, 0, TimeSpan.Zero));
        var shell = new ShellViewModel(_beheer, instellingen, _dialogen, new FakeThemaService(), FakeBoekhouding.Hulpmiddelen(), tijd, NullLogger<ShellViewModel>.Instance);
        await shell.InitialiseerAsync();
        var start = Assert.IsType<OverzichtViewModel>(shell.GeselecteerdePagina);
        if (ingericht)
        {
            await new Application.Boekhouding.BoekhoudingDienst(_beheer.LaatsteSessie!, tijd)
                .ImporteerAsync(Domain.Administraties.AdministratieSoort.Standaard, Application.Tests.Boekhouding.Testvoorstel.Standaard());
            _beheer.LaatsteSessie!.MeldWijziging();
            for (var i = 0; i < 100 && start.Plan is null; i++)
            {
                await Task.Delay(50);
            }
        }

        return (shell, start);
    }

    [Fact]
    public async Task Zonder_ingerichte_boekhouding_staat_er_alleen_het_inrichten()
    {
        var (_, start) = await OpenAsync(ingericht: false);

        Assert.Null(start.Plan);
        Assert.NotNull(start.Inrichtkaart);
    }

    [Theory]
    [InlineData(Stapsoort.Indelen, BoekhoudingSubtab.Bank)]
    [InlineData(Stapsoort.Bonnen, BoekhoudingSubtab.Postvak)]
    [InlineData(Stapsoort.Boeken, BoekhoudingSubtab.Journaal)]
    [InlineData(Stapsoort.Aangifte, BoekhoudingSubtab.Btw)]
    public async Task Elke_stap_opent_de_juiste_plek(Stapsoort soort, BoekhoudingSubtab onderdeel)
    {
        var (shell, start) = await OpenAsync(ingericht: true);
        Assert.Equal("Btw 1e kwartaal 2027", start.Plantitel);
        Assert.StartsWith("Alles is bij.", start.Plantekst, StringComparison.Ordinal);

        await shell.StapOpenenCommand.ExecuteAsync(start.Plan!.Stappen.Single(s => s.Soort == soort));

        Assert.Equal(onderdeel, Assert.IsType<BoekhoudingViewModel>(shell.GeselecteerdePagina).Subtab);
    }
}
