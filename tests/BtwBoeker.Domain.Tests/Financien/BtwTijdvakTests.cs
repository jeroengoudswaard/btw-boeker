using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Domain.Tests.Financien;

/// <summary>Besluit 51: aangifte per maand of per kwartaal.</summary>
public class BtwTijdvakTests
{
    [Theory]
    [InlineData(Btwtijdvaksoort.Maand, 2026, 10, 15, "2026-10-01", "2026-10-31", "2026-11-30", "oktober 2026")]
    [InlineData(Btwtijdvaksoort.Maand, 2026, 12, 31, "2026-12-01", "2026-12-31", "2027-01-31", "december 2026")]
    [InlineData(Btwtijdvaksoort.Maand, 2028, 1, 5, "2028-01-01", "2028-01-31", "2028-02-29", "januari 2028")]
    [InlineData(Btwtijdvaksoort.Kwartaal, 2026, 11, 2, "2026-10-01", "2026-12-31", "2027-01-31", "4e kwartaal 2026")]
    [InlineData(Btwtijdvaksoort.Kwartaal, 2026, 1, 1, "2026-01-01", "2026-03-31", "2026-04-30", "1e kwartaal 2026")]
    public void Een_tijdvak_kent_zijn_grenzen_uiterste_datum_en_naam(
        Btwtijdvaksoort soort, int jaar, int maand, int dag, string van, string tot, string uiterlijk, string naam)
    {
        var tijdvak = Btwtijdvak.Rond(new DateOnly(jaar, maand, dag), soort);

        Assert.Equal(DateOnly.Parse(van, System.Globalization.CultureInfo.InvariantCulture), tijdvak.Van);
        Assert.Equal(DateOnly.Parse(tot, System.Globalization.CultureInfo.InvariantCulture), tijdvak.Tot);
        Assert.Equal(DateOnly.Parse(uiterlijk, System.Globalization.CultureInfo.InvariantCulture), tijdvak.UiterlijkAangeven);
        Assert.Equal(naam, tijdvak.Naam);
    }

    [Fact]
    public void Volgend_en_bevat()
    {
        var q4 = Btwtijdvak.Rond(new DateOnly(2026, 12, 1), Btwtijdvaksoort.Kwartaal);

        Assert.Equal("1e kwartaal 2027", q4.Volgende.Naam);
        Assert.True(q4.Bevat(new DateOnly(2026, 10, 1)));
        Assert.True(q4.Bevat(new DateOnly(2026, 12, 31)));
        Assert.False(q4.Bevat(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void Een_administratie_geeft_standaard_per_kwartaal_aan()
    {
        var administratie = new Administratie(AdministratieSoort.Standaard, "Huisje");
        Assert.Equal(Btwtijdvaksoort.Kwartaal, administratie.Btwtijdvaksoort);

        administratie.WijzigBtwtijdvaksoort(Btwtijdvaksoort.Maand);
        Assert.Equal(Btwtijdvaksoort.Maand, administratie.Btwtijdvaksoort);
        Assert.Throws<ArgumentOutOfRangeException>(() => administratie.WijzigBtwtijdvaksoort((Btwtijdvaksoort)2));
    }
}
