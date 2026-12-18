using System.Globalization;
using BtwBoeker.Domain.Administraties;

namespace BtwBoeker.Domain.Financien.Btw;

/// <summary>Besluit 51: aangifte per maand of per kwartaal; de waarde is het aantal maanden.</summary>
public enum Btwtijdvaksoort
{
    Maand = 1,
    Kwartaal = 3,
}

/// <summary>Eén aangiftetijdvak: een hele maand of een heel kwartaal.</summary>
public readonly record struct Btwtijdvak(DateOnly Van, Btwtijdvaksoort Soort)
{
    private static readonly CultureInfo Nederlands = CultureInfo.GetCultureInfo("nl-NL");

    public DateOnly Tot => Van.AddMonths((int)Soort).AddDays(-1);

    /// <summary>Aangeven én betalen kan tot en met de laatste dag van de maand na het tijdvak.</summary>
    public DateOnly UiterlijkAangeven => Van.AddMonths((int)Soort + 1).AddDays(-1);

    public Btwtijdvak Volgende => new(Van.AddMonths((int)Soort), Soort);

    /// <summary>"oktober 2026" of "4e kwartaal 2026".</summary>
    public string Naam => Soort == Btwtijdvaksoort.Maand
        ? Van.ToString("MMMM yyyy", Nederlands)
        : string.Create(CultureInfo.InvariantCulture, $"{((Van.Month - 1) / 3) + 1}e kwartaal {Van.Year}");

    /// <summary>Het tijdvak waar <paramref name="datum"/> in valt.</summary>
    public static Btwtijdvak Rond(DateOnly datum, Btwtijdvaksoort soort)
    {
        if (!Enum.IsDefined(soort))
        {
            throw new ArgumentOutOfRangeException(nameof(soort), soort, "Kies een maand of een kwartaal.");
        }

        var maanden = (int)soort;
        return new(new DateOnly(datum.Year, (((datum.Month - 1) / maanden) * maanden) + 1, 1), soort);
    }

    public bool Bevat(DateOnly datum) => datum >= Van && datum <= Tot;
}

/// <summary>
/// Een aangifte die de gebruiker zelf heeft ingediend (besluit 51): welk tijdvak, wanneer gemarkeerd en het bedrag van toen,
/// zodat btw die later nog wordt geboekt opvalt.
/// </summary>
public sealed class AangegevenTijdvak
{
    private AangegevenTijdvak()
    {
    }

    public AangegevenTijdvak(AdministratieSoort administratie, Btwtijdvak tijdvak, long teBetalen, long teBetalenEuro, DateTime aangegevenUtc)
    {
        Administratie = administratie;
        Van = tijdvak.Van;
        Soort = tijdvak.Soort;
        TeBetalen = teBetalen;
        TeBetalenEuro = teBetalenEuro;
        AangegevenUtc = aangegevenUtc;
    }

    public int Id { get; private set; }
    public AdministratieSoort Administratie { get; private set; }
    public DateOnly Van { get; private set; }
    public Btwtijdvaksoort Soort { get; private set; }

    /// <summary>Te betalen in centen op het moment van markeren; negatief is terug te vragen.</summary>
    public long TeBetalen { get; private set; }

    /// <summary>Het aangegeven bedrag in hele euro's, zoals de bank het betaalt; leeg bij een markering van vóór dit veld.</summary>
    public long? TeBetalenEuro { get; private set; }

    public DateTime AangegevenUtc { get; private set; }

    public Btwtijdvak Tijdvak => new(Van, Soort);
}
