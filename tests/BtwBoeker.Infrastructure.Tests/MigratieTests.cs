using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using BtwBoeker.Infrastructure.Database;

namespace BtwBoeker.Infrastructure.Tests;

/// <summary>
/// Een bestaande database wordt alleen via een geteste migratie bijgewerkt (privacyregel in CLAUDE.md): vervallen
/// onderdelen verdwijnen, de rest van de administratie blijft ongewijzigd.
/// </summary>
public sealed class MigratieTests : IDisposable
{
    private const string Basis = "20261109103812_BtwBoekerBasis";
    private readonly TijdelijkeMap _map = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _map.Dispose();
    }

    private BtwBoekerDbContext Context() => new(new DbContextOptionsBuilder<BtwBoekerDbContext>()
        .UseSqlite($"Data Source={_map.Bestand("oud.btwdb")};Pooling=False").Options);

    private static async Task<bool> TabelBestaatAsync(BtwBoekerDbContext context, string naam)
    {
        var verbinding = context.Database.GetDbConnection();
        await verbinding.OpenAsync();
        try
        {
            await using var opdracht = verbinding.CreateCommand();
            opdracht.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $naam";
            opdracht.Parameters.Add(new SqliteParameter("$naam", naam));
            return Convert.ToInt64(await opdracht.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0;
        }
        finally
        {
            await verbinding.CloseAsync();
        }
    }

    [Fact]
    public async Task Begroting_en_meerjarenplan_verdwijnen_en_het_rekeningschema_blijft()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync(Basis);
            await oud.Database.ExecuteSqlRawAsync(
                "INSERT INTO Rubrieken (Administratie, Naam, Volgorde) VALUES (1, 'Verhuur', 1)");
            Assert.True(await TabelBestaatAsync(oud, "Begrotingen"));
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        foreach (var tabel in new[] { "Begrotingen", "Begrotingsregels", "Meerjarenplannen", "Meerjarenposten", "Meerjarenbedragen" })
        {
            Assert.False(await TabelBestaatAsync(nieuw, tabel), tabel);
        }

        Assert.True(await TabelBestaatAsync(nieuw, "Jaarrekeningindelingen"));
        Assert.Equal("Verhuur", Assert.Single(await nieuw.Rubrieken.ToListAsync()).Naam);
    }

    [Fact]
    public async Task Een_lege_tweede_administratie_verdwijnt_en_de_wizard_gaat_verder_bij_boekhouding()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync(Basis);
            await oud.Database.ExecuteSqlRawAsync("INSERT INTO Startwizard (Id, Stap, IsAfgerond) VALUES (1, 'Administraties', 0)");
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        Assert.Equal([1], await nieuw.Administraties.Select(a => a.Id).ToListAsync());
        Assert.Equal(BtwBoeker.Application.Inrichting.Startstap.Boekhouding, (await new StartwizardOpslag(Context).LaadAsync()).Stap);
    }

    [Fact]
    public async Task Een_tweede_administratie_met_gegevens_blijft_bewaard_maar_wordt_niet_getoond()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync(Basis);
            await oud.Database.ExecuteSqlRawAsync("INSERT INTO Rubrieken (Administratie, Naam, Volgorde) VALUES (2, 'Gebouw', 1)");
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        Assert.Equal([1, 2], await nieuw.Administraties.Select(a => a.Id).OrderBy(i => i).ToListAsync());
        Assert.Equal(1, await nieuw.Rubrieken.CountAsync());
        var getoond = await new AdministratieRepository(Context).HaalAsync();
        Assert.Equal(BtwBoeker.Domain.Administraties.AdministratieSoort.Standaard, getoond.Soort);
    }

    [Theory]
    [InlineData("Veren" + "iging", "Mijn administratie")] // de oude standaardnaam wordt de nieuwe (samengesteld: zie ProductnaamTests)
    [InlineData("Vakantiehuisje", "Vakantiehuisje")] // een zelf gekozen naam blijft
    public async Task Alleen_de_oude_standaardnaam_wordt_mijn_administratie(string voor, string na)
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync(Basis);
            await oud.Database.ExecuteSqlRawAsync("UPDATE Administraties SET Naam = {0} WHERE Id = 1", voor);
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        Assert.Equal(na, (await nieuw.Administraties.SingleAsync(a => a.Id == 1)).Naam);
    }

    [Fact]
    public async Task De_accentkleur_verdwijnt_en_naam_en_drempel_blijven()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync("20261110201147_StandaardnaamAdministratie");
            await oud.Database.ExecuteSqlRawAsync(
                "UPDATE Administraties SET Naam = 'Vakantiehuisje', Accentkleur = '#6A1B9A', ZonderBonDrempel = 2500 WHERE Id = 1");
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        var administratie = await nieuw.Administraties.SingleAsync(a => a.Id == 1);
        Assert.Equal("Vakantiehuisje", administratie.Naam);
        Assert.Equal(2500, administratie.ZonderBonDrempel);
        Assert.False(await KolomBestaatAsync(nieuw, "Administraties", "Accentkleur"));
    }

    /// <summary>Een aangifte die al was gemarkeerd blijft staan; het bedrag in hele euro's is dan nog niet bekend.</summary>
    [Fact]
    public async Task Een_gemarkeerde_aangifte_blijft_bij_het_toevoegen_van_het_bedrag_in_euros()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync("20261215073551_BtwAangifte");
            await oud.Database.ExecuteSqlRawAsync(
                "INSERT INTO AangegevenTijdvakken (Administratie, Van, Soort, TeBetalen, AangegevenUtc) VALUES (1, '2026-10-01', 3, 2109, '2027-01-10 10:00:00')");
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        var aangifte = await nieuw.AangegevenTijdvakken.SingleAsync();
        Assert.Equal((2109, null), (aangifte.TeBetalen, aangifte.TeBetalenEuro));
        Assert.Equal("4e kwartaal 2026", aangifte.Tijdvak.Naam);
    }

    private static async Task<bool> KolomBestaatAsync(BtwBoekerDbContext context, string tabel, string kolom)
    {
        var verbinding = context.Database.GetDbConnection();
        await verbinding.OpenAsync();
        try
        {
            await using var opdracht = verbinding.CreateCommand();
            opdracht.CommandText = "SELECT COUNT(*) FROM pragma_table_info($tabel) WHERE name = $kolom";
            opdracht.Parameters.Add(new SqliteParameter("$tabel", tabel));
            opdracht.Parameters.Add(new SqliteParameter("$kolom", kolom));
            return Convert.ToInt64(await opdracht.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0;
        }
        finally
        {
            await verbinding.CloseAsync();
        }
    }

    [Fact]
    public async Task Historie_uit_excel_verdwijnt_en_gewone_boekjaren_blijven()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync(Basis);
            // Status 1 = open, 2 = afgesloten; 2025 is een historisch boekjaar uit de vervallen Excel-overname, 2026 een gewoon jaar.
            await oud.Database.ExecuteSqlRawAsync(
                "INSERT INTO Boekjaren (Administratie, Jaar, Status, AfgeslotenUtc, IsHistorisch) VALUES (1, 2025, 2, '2026-01-01', 1), (1, 2026, 1, NULL, 0)");
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        Assert.False(await TabelBestaatAsync(nieuw, "HistorischeRegels"));
        Assert.False(await TabelBestaatAsync(nieuw, "HistorischeTotalen"));
        var jaar = Assert.Single(await nieuw.Boekjaren.ToListAsync());
        Assert.Equal(2026, jaar.Jaar);
        Assert.True(jaar.IsOpen);
    }

    /// <summary>Besluit 49 (B1): de migratie <i>BtwPerRegel</i> voegt alleen kolommen toe; bestaande regels krijgen "geen btw".</summary>
    [Fact]
    public async Task Btw_per_regel_voegt_alleen_kolommen_toe()
    {
        await using (var oud = Context())
        {
            await oud.GetService<IMigrator>().MigrateAsync("20261111183122_VerwijderAccentkleur");
            Assert.False(await KolomBestaatAsync(oud, "Journaalregels", "BtwSoort"));
        }

        await using var nieuw = Context();
        await nieuw.Database.MigrateAsync();

        Assert.True(await KolomBestaatAsync(nieuw, "Journaalregels", "BtwSoort"));
        Assert.True(await KolomBestaatAsync(nieuw, "Journaalregels", "BtwPercentage"));
        Assert.True(await KolomBestaatAsync(nieuw, "Boekingsregels", "BtwPercentage")); // besluit 50, migratie BtwOpBoekingsregel

        // Besluit 51, migratie BtwAangifte: een bestaande administratie geeft per kwartaal aan, tot de gebruiker iets anders kiest.
        Assert.True(await TabelBestaatAsync(nieuw, "AangegevenTijdvakken"));
        Assert.Equal(Domain.Financien.Btw.Btwtijdvaksoort.Kwartaal, (await nieuw.Administraties.SingleAsync(a => a.Id == 1)).Btwtijdvaksoort);
    }
}
