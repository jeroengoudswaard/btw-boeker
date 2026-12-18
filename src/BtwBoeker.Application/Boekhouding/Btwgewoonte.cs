using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.Application.Boekhouding;

/// <summary>
/// Besluit 52: het btw-tarief van de vorige keer op een rekening. Wie eens per kwartaal boekt, hoeft zo niet opnieuw te bedenken of er
/// btw op de energierekening zit.
/// </summary>
public static class Btwgewoonte
{
    /// <returns>Of de app het weet, en dan het tarief (<c>null</c> is geen btw). Een balansrekening heeft geen btw.</returns>
    public static (bool IsBekend, int? Percentage) Voor(BoekhoudingStand stand, Grootboekrekening rekening)
    {
        ArgumentNullException.ThrowIfNull(stand);
        ArgumentNullException.ThrowIfNull(rekening);
        if (rekening.Soort == RekeningSoort.Balans)
        {
            return (true, null);
        }

        var laatste = stand.Posten.Where(p => p.Soort == PostSoort.Gewoon).OrderByDescending(p => p.Datum)
            .SelectMany(p => p.Regels).FirstOrDefault(r => Grootboek.ZelfdeRekening(r.Rekening, rekening));
        return laatste is null ? (false, null) : (true, laatste.Btw.HeeftBtw ? laatste.Btw.Percentage : null);
    }
}
