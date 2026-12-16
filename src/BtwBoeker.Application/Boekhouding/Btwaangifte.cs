using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Application.Boekhouding;

/// <summary>Eén rubriek zoals in Mijn Belastingdienst; bedragen in centen, met de hele euro's om in te vullen.</summary>
public sealed record Btwrubriek(string Code, string Naam, long Omzet, long Btw)
{
    /// <summary>Naar beneden afgerond: in het voordeel van de gebruiker.</summary>
    public long OmzetEuro => Btwaangifte.Naarbeneden(Omzet);

    public long BtwEuro => Btwaangifte.Naarbeneden(Btw);
}

/// <summary>
/// Besluit 51: de btw-aangifte van één tijdvak, alleen uit geboekte posten. De btw komt uit de btw-regels zelf, dus uit wat
/// echt geboekt is. Bedragen in centen; <c>…Euro</c> is wat de gebruiker invult.
/// </summary>
/// <param name="Concepten">Conceptposten in het tijdvak: die tellen niet mee.</param>
/// <param name="TeVerwerken">Banktransacties in het tijdvak zonder boeking.</param>
/// <param name="Bonnen">Bonnen die nog nergens bij horen.</param>
/// <param name="Aangegeven">De markering, of <c>null</c> als het tijdvak nog niet is aangegeven.</param>
public sealed record Btwaangifte(
    Btwtijdvak Tijdvak, IReadOnlyList<Btwrubriek> Rubrieken, long Voorbelasting, int Concepten, int TeVerwerken, int Bonnen, AangegevenTijdvak? Aangegeven)
{
    public long Verschuldigd => Rubrieken.Sum(r => r.Btw);

    /// <summary>Positief is betalen, negatief is terugkrijgen.</summary>
    public long TeBetalen => Verschuldigd - Voorbelasting;

    public long VerschuldigdEuro => Rubrieken.Sum(r => r.BtwEuro);

    /// <summary>Naar boven afgerond: in het voordeel van de gebruiker.</summary>
    public long VoorbelastingEuro => -Naarbeneden(-Voorbelasting);

    public long TeBetalenEuro => VerschuldigdEuro - VoorbelastingEuro;

    public bool IsAangegeven => Aangegeven is not null;

    /// <summary>Btw die na het markeren in dit tijdvak is geboekt; positief is nog bij te betalen.</summary>
    public long Nagekomen => Aangegeven is { } a ? TeBetalen - a.TeBetalen : 0;

    internal static long Naarbeneden(long centen) => (long)Math.Floor(centen / 100m);
}

public static class Btwaangifterekenaar
{
    public static Btwaangifte Bereken(BoekhoudingStand stand, Btwtijdvak tijdvak)
    {
        ArgumentNullException.ThrowIfNull(stand);
        var regels = stand.Posten.Where(p => p.IsGeboekt && tijdvak.Bevat(p.Datum)).SelectMany(p => p.Regels).Where(r => r.Btw.HeeftBtw).ToList();

        // Omzet en verschuldigde btw staan credit, voorbelasting debet; een creditnota staat andersom en telt dus negatief.
        Btwrubriek Rubriek(string code, string naam, BtwSoort soort, int percentage)
        {
            var eigen = regels.Where(r => r.Btw == new BtwCode(soort, percentage)).ToList();
            return new(code, naam, -eigen.Where(r => !r.IsBtwBedrag).Sum(r => r.Saldo), -eigen.Where(r => r.IsBtwBedrag).Sum(r => r.Saldo));
        }

        return new Btwaangifte(
            tijdvak,
            [
                Rubriek("1a", "Leveringen en diensten belast met hoog tarief", BtwSoort.Omzet, 21),
                Rubriek("1b", "Leveringen en diensten belast met laag tarief", BtwSoort.Omzet, 9),
                Rubriek("1d", "Privégebruik", BtwSoort.Privegebruik, 21),
                Rubriek("1e", "Belast met 0 % of niet bij u belast", BtwSoort.Omzet, 0),
            ],
            regels.Where(r => r.IsBtwBedrag && r.Btw.Soort == BtwSoort.Voorbelasting).Sum(r => r.Saldo),
            stand.Posten.Count(p => !p.IsGeboekt && tijdvak.Bevat(p.Datum)),
            stand.Bankmutaties.Count(m => tijdvak.Bevat(m.Boekdatum) && Bank.Bankoverzicht.Status(stand, m) == Bank.MutatieStatus.TeVerwerken),
            stand.Bijlagen.Count(b => b.IsInPostvak),
            stand.AangegevenTijdvakken.FirstOrDefault(a => a.Tijdvak == tijdvak));
    }

    /// <summary>
    /// De voorbije tijdvakken die nog niet zijn aangegeven, oudste eerst, vanaf de eerste btw (ook in een concept, want
    /// dat moet dan nog worden geboekt). Ook een tijdvak zonder
    /// btw staat erbij: een nihilaangifte is verplicht.
    /// </summary>
    public static IReadOnlyList<Btwtijdvak> OpenTijdvakken(BoekhoudingStand stand, Btwtijdvaksoort soort, DateOnly vandaag)
    {
        ArgumentNullException.ThrowIfNull(stand);
        var datums = stand.Posten.Where(p => p.Regels.Any(r => r.Btw.HeeftBtw)).Select(p => p.Datum).ToList();
        if (datums.Count == 0)
        {
            return [];
        }

        var open = new List<Btwtijdvak>();
        for (var tijdvak = Btwtijdvak.Rond(datums.Min(), soort); tijdvak.Tot < vandaag; tijdvak = tijdvak.Volgende)
        {
            if (!IsGedekt(stand, tijdvak))
            {
                open.Add(tijdvak);
            }
        }

        return open;
    }

    /// <summary>Elke maand van het tijdvak is aangegeven, ook als dat toen per maand (of per kwartaal) ging.</summary>
    private static bool IsGedekt(BoekhoudingStand stand, Btwtijdvak tijdvak) =>
        Enumerable.Range(0, (int)tijdvak.Soort).All(m => stand.AangegevenTijdvakken.Any(a => a.Tijdvak.Bevat(tijdvak.Van.AddMonths(m))));
}
