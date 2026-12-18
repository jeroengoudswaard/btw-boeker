using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Financien.Boekhouding;
using static BtwBoeker.Application.Tests.Boekhouding.BoekhoudingTestdata;

namespace BtwBoeker.Application.Tests.Boekhouding;

/// <summary>Besluit 56: met één klik een administratie voor een vakantiehuis.</summary>
public sealed class VakantiehuisTests
{
    private static async Task<BoekhoudingStand> RichtInAsync(DateTimeOffset nu)
    {
        var dienst = new BoekhoudingDienst(new BoekhoudingDienstTests.FakeSessie(new BoekhoudingTestdata(ingericht: false)), new BoekhoudingDienstTests.VasteTijd(nu));
        await dienst.RichtVakantiehuisInAsync(Adm);
        return await dienst.LaadAsync(Adm);
    }

    [Fact]
    public async Task Een_korte_lijst_rekeningen_die_meteen_te_gebruiken_is()
    {
        var stand = await RichtInAsync(new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero));

        Assert.True(stand.IsIngericht);
        Assert.InRange(stand.Rekeningen.Count, 10, 14);
        Assert.Equal(RekeningRol.Reserve, stand.Rekeningen.Single(r => r.Naam == "Eigen vermogen").Rol);
        Assert.Equal(ResultaatKant.Baten, Assert.Single(stand.Rekeningen, r => r.Kant == ResultaatKant.Baten).Kant);
        Assert.Contains(stand.Rekeningen, r => r.Naam == "Bank" && r.Soort == RekeningSoort.Balans);
        Assert.All(stand.Rekeningen, r => Assert.Null(r.Rubriek));
        Assert.Equal(DagboekSoort.Memoriaal, Assert.Single(stand.Dagboeken).Soort);
        Assert.Empty(stand.Posten);
        Assert.Equal(2026, Assert.Single(stand.Boekjaren).Jaar);
    }

    /// <summary>In januari doet u nog de aangifte over het vierde kwartaal: dat jaar moet dus ook open zijn.</summary>
    [Fact]
    public async Task In_januari_is_het_vorige_jaar_ook_open()
    {
        var stand = await RichtInAsync(new DateTimeOffset(2027, 1, 12, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal([2026, 2027], stand.Boekjaren.Where(j => j.IsOpen).Select(j => j.Jaar).Order());
    }

    /// <summary>De hulp noemt de rekeningen bij naam; die moeten er dan ook zijn.</summary>
    [Fact]
    public void De_lijst_is_die_uit_de_hulp()
    {
        var antwoord = Hulp.Hulpboek.Zoek("Boekhouding.Rekeningschema")!.Vragen[0].Antwoord;

        Assert.All(Vakantiehuis.Sjabloon.Rekeningen.Where(r => r.Soort == RekeningSoort.Resultaat), r => Assert.Contains(r.Naam, antwoord, StringComparison.Ordinal));
        Assert.Equal(Vakantiehuis.Sjabloon.Rekeningen.Count, Rekeningsjablonen.Lees(Rekeningsjablonen.Schrijf(Vakantiehuis.Sjabloon)).Rekeningen.Count);
    }
}
