using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Financien.Bank;
using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.Application.Bank;

/// <summary>De banktransactie is waarschijnlijk de betaling van iets wat al is geboekt; ze hoort dan op <paramref name="Tegenrekening"/>.</summary>
public sealed record Betalingvoorstel(string Omschrijving, DateOnly Datum, Grootboekrekening Tegenrekening);

/// <summary>
/// Besluit 52: herkent de betaling van een rekening die al is ingevoerd, aan precies hetzelfde bedrag, en de btw die is aangegeven,
/// aan het bedrag in hele euro's.
/// </summary>
public static class Betalingherkenning
{
    /// <summary>Een rekening wordt soms vooraf en soms maanden later betaald.</summary>
    private const int MaximaalAantalDagen = 120;

    public static Betalingvoorstel? Bepaal(BoekhoudingStand stand, Bankmutatie mutatie)
    {
        ArgumentNullException.ThrowIfNull(stand);
        ArgumentNullException.ThrowIfNull(mutatie);
        return Rekening(stand, mutatie) ?? Btw(stand, mutatie);
    }

    private static bool IsDichtbij(DateOnly datum, Bankmutatie mutatie) => Math.Abs(datum.DayNumber - mutatie.Boekdatum.DayNumber) <= MaximaalAantalDagen;

    private static long Saldo(Journaalpost post, Grootboekrekening rekening) =>
        post.Regels.Where(r => Grootboek.ZelfdeRekening(r.Rekening, rekening)).Sum(r => r.Saldo);

    private static Betalingvoorstel? Rekening(BoekhoudingStand stand, Bankmutatie mutatie)
    {
        var rol = mutatie.IsBij ? RekeningRol.Debiteuren : RekeningRol.Crediteuren;
        if (stand.Rekeningen.FirstOrDefault(r => r.Rol == rol && r.IsActief) is not { } tegen)
        {
            return null;
        }

        // Een openstaande rekening verhoogt de schuld (credit) of de vordering (debet); een betaling doet het omgekeerde.
        var posten = stand.Posten.Where(p => p.Soort == PostSoort.Gewoon).Select(p => (Post: p, Open: Saldo(p, tegen) * (mutatie.IsBij ? 1 : -1)))
            .Where(x => Math.Abs(x.Open) == mutatie.Bedrag.Centen).ToList();
        var betaald = posten.Count(x => x.Open < 0);
        return posten.Where(x => x.Open > 0).OrderBy(x => x.Post.Datum).Skip(betaald).Where(x => IsDichtbij(x.Post.Datum, mutatie))
            .Select(x => new Betalingvoorstel(x.Post.Omschrijving, x.Post.Datum, tegen)).FirstOrDefault();
    }

    /// <summary>De betaling aan (of teruggave van) de Belastingdienst van een aangegeven tijdvak.</summary>
    private static Betalingvoorstel? Btw(BoekhoudingStand stand, Bankmutatie mutatie)
    {
        if (stand.Rekeningen.FirstOrDefault(r => r.Rol == RekeningRol.TeBetalenBtw && r.IsActief) is not { } tegen)
        {
            return null;
        }

        var gezocht = mutatie.IsBij ? -mutatie.Bedrag.Centen : mutatie.Bedrag.Centen;
        var betaald = stand.Posten.Count(p => p.Regels.All(r => !r.Btw.HeeftBtw) && Saldo(p, tegen) == gezocht);
        return stand.AangegevenTijdvakken.Where(a => Btwaangifterekenaar.Bereken(stand, a.Tijdvak).TeBetalenEuro * 100 == gezocht)
            .OrderBy(a => a.Van).Skip(betaald).Where(a => IsDichtbij(a.Tijdvak.Tot, mutatie))
            .Select(a => new Betalingvoorstel($"btw {a.Tijdvak.Naam}", a.Tijdvak.Tot, tegen)).FirstOrDefault();
    }
}
