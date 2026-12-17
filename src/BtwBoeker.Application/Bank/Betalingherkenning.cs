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
        // Eerst een gewone nota; daarna een creditnota: geld terug van een leverancier, of terug aan een gast.
        return mutatie.IsBij
            ? Open(stand, mutatie, RekeningRol.Debiteuren, isCreditnota: false) ?? Open(stand, mutatie, RekeningRol.Crediteuren, isCreditnota: true)
            : Open(stand, mutatie, RekeningRol.Crediteuren, isCreditnota: false) ?? Open(stand, mutatie, RekeningRol.Debiteuren, isCreditnota: true);
    }

    private static Betalingvoorstel? Open(BoekhoudingStand stand, Bankmutatie mutatie, RekeningRol rol, bool isCreditnota)
    {
        if (stand.Rekeningen.FirstOrDefault(r => r.Rol == rol && r.IsActief) is not { } tegen)
        {
            return null;
        }

        // Geld dat binnenkomt sluit een debetpost, geld dat weggaat een creditpost; een betaling staat aan de andere kant.
        var posten = Geldig(stand).Select(p => (Post: p, Open: Saldo(p, tegen) * (mutatie.IsBij ? 1 : -1)))
            .Where(x => Math.Abs(x.Open) == mutatie.Bedrag.Centen).ToList();
        var betaald = posten.Count(x => x.Open < 0 && IsBetaling(x.Post));
        return posten.Where(x => x.Open > 0 && !(isCreditnota ? IsBetaling(x.Post) : IsGeldboeking(x.Post))).OrderBy(x => x.Post.Datum).Skip(betaald).Where(x => IsDichtbij(x.Post.Datum, mutatie))
            .Select(x => new Betalingvoorstel(x.Post.Omschrijving, x.Post.Datum, tegen)).FirstOrDefault();
    }

    /// <summary>Gewone posten die niet zijn teruggedraaid.</summary>
    private static IEnumerable<Journaalpost> Geldig(BoekhoudingStand stand)
    {
        var teruggedraaid = stand.Posten.Select(p => p.TegenboekingVan).OfType<Guid>().ToHashSet();
        return stand.Posten.Where(p => p.Soort == PostSoort.Gewoon && !teruggedraaid.Contains(p.Id));
    }

    /// <summary>Een betaling loopt via bank of kas, of verschuift alleen geld; een nota heeft kosten, opbrengsten of btw.</summary>
    private static bool IsBetaling(Journaalpost post) =>
        IsGeldboeking(post) || post.Regels.All(r => r.Rekening.Soort == RekeningSoort.Balans && !r.Btw.HeeftBtw);

    private static bool IsGeldboeking(Journaalpost post) => post.Dagboek.Soort is DagboekSoort.Bank or DagboekSoort.Kas;

    /// <summary>De betaling aan (of teruggave van) de Belastingdienst van een aangegeven tijdvak.</summary>
    private static Betalingvoorstel? Btw(BoekhoudingStand stand, Bankmutatie mutatie)
    {
        if (stand.Rekeningen.FirstOrDefault(r => r.Rol == RekeningRol.TeBetalenBtw && r.IsActief) is not { } tegen)
        {
            return null;
        }

        var gezocht = mutatie.IsBij ? -mutatie.Bedrag.Centen : mutatie.Bedrag.Centen;
        var betaald = Geldig(stand).Count(p => p.Regels.All(r => !r.Btw.HeeftBtw) && Saldo(p, tegen) == gezocht);
        return stand.AangegevenTijdvakken.Where(a => (a.TeBetalenEuro ?? Btwaangifterekenaar.Bereken(stand, a.Tijdvak).TeBetalenEuro) * 100 == gezocht)
            .OrderBy(a => a.Van).Skip(betaald).Where(a => IsDichtbij(a.Tijdvak.Tot, mutatie))
            .Select(a => new Betalingvoorstel($"btw {a.Tijdvak.Naam}", a.Tijdvak.Tot, tegen)).FirstOrDefault();
    }
}
