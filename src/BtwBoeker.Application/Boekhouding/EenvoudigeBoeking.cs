using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Application.Boekhouding;

/// <summary>Een deel van een bedrag met één btw-tarief; bedragen in centen, het totaal is inclusief btw.</summary>
/// <param name="Percentage">21, 9 of 0; <c>null</c> is geen btw.</param>
public sealed record Btwdeel(int? Percentage, long Totaal, long Btw)
{
    public long Grondslag => Totaal - Btw;

    /// <summary>Het hele bedrag met één tarief; ook voor een creditnota (negatief).</summary>
    public static Btwdeel Van(long totaal, int percentage)
    {
        var btw = BtwBerekening.Bereken(new Bedrag(Math.Abs(totaal)), percentage, bedragInclusiefBtw: true).Btw.Centen;
        return new(percentage, totaal, totaal < 0 ? -btw : btw);
    }

    /// <summary>
    /// Verdeelt het bedrag over de tarieven van een bon, met de btw zoals die op de bon staat. Wat overblijft heeft geen btw.
    /// Past de btw niet bij het bedrag, dan is het resultaat leeg.
    /// </summary>
    public static IReadOnlyList<Btwdeel> Verdeel(long totaal, IReadOnlyList<(int Percentage, long Btw)> btw)
    {
        ArgumentNullException.ThrowIfNull(btw);
        var delen = btw.Select(b => new Btwdeel(b.Percentage, (long)Math.Round(b.Btw * (100m + b.Percentage) / b.Percentage, MidpointRounding.AwayFromZero), b.Btw)).ToList();
        if (delen.Count == 0)
        {
            return [];
        }

        // Een bon rondt zelf af: per tarief kan de teruggerekende grondslag enkele centen schelen.
        var speling = delen.Sum(d => 50 / d.Percentage!.Value + 2);
        var rest = totaal - delen.Sum(d => d.Totaal);
        if (Math.Abs(rest) <= speling)
        {
            delen[^1] = delen[^1] with { Totaal = delen[^1].Totaal + rest };
            return delen;
        }

        return rest > 0 ? [.. delen, new Btwdeel(null, rest, 0)] : [];
    }
}

/// <summary>Hoe een uitgave is betaald of een inkomst binnenkomt.</summary>
public enum Betaalwijze
{
    /// <summary>Via de bank; tot de transactie is ingelezen staat het bedrag open.</summary>
    Bank,

    /// <summary>Uit of in de kas.</summary>
    Contant,

    /// <summary>Uit eigen zak, of op de eigen rekening.</summary>
    Prive,
}

/// <summary>Kosten die van een inkomst zijn ingehouden, zoals de commissie van de verhuurorganisatie; in centen, inclusief btw.</summary>
public sealed record Inhouding(int RekeningId, long Totaal, IReadOnlyList<Btwdeel> Btw);

/// <summary>
/// Besluit 52: een boeking in gewone woorden. Uitgave of inkomst, hoeveel, waarvoor en hoe betaald; de app maakt er debet en
/// credit van.
/// </summary>
/// <param name="Totaal">In centen, inclusief btw; negatief is een creditnota.</param>
/// <param name="Btw">Leeg is geen btw.</param>
public sealed record EenvoudigeBoeking(bool IsUitgave, DateOnly Datum, long Totaal, int RekeningId, IReadOnlyList<Btwdeel> Btw, Betaalwijze Betaald, string Omschrijving)
{
    /// <summary>Alleen bij een inkomst: wat er al af is voordat het geld op de bank komt.</summary>
    public IReadOnlyList<Inhouding> Inhoudingen { get; init; } = [];

    private RekeningRol? Tegenrol => Betaald switch
    {
        Betaalwijze.Contant => null,
        Betaalwijze.Prive => RekeningRol.Prive,
        _ => IsUitgave ? RekeningRol.Crediteuren : RekeningRol.Debiteuren,
    };

    /// <summary>De rollen waarvoor een rekening nodig is.</summary>
    public IReadOnlyList<RekeningRol> Rollen
    {
        get
        {
            var rollen = new HashSet<RekeningRol>();
            if (Btw.Any(b => b.Btw != 0))
            {
                rollen.Add(IsUitgave ? RekeningRol.Voorbelasting : RekeningRol.TeBetalenBtw);
            }

            if (Inhoudingen.Any(i => i.Btw.Any(b => b.Btw != 0)))
            {
                rollen.Add(RekeningRol.Voorbelasting);
            }

            if (Tegenrol is { } tegen)
            {
                rollen.Add(tegen);
            }

            return [.. rollen];
        }
    }

    /// <exception cref="InvalidOperationException">Een rekening of het kasboek ontbreekt, of het bedrag is nul.</exception>
    public PostInvoer Maak(BoekhoudingStand stand)
    {
        ArgumentNullException.ThrowIfNull(stand);
        if (Totaal == 0)
        {
            throw new InvalidOperationException("Vul een bedrag in.");
        }

        var dagboek = stand.Dagboeken.FirstOrDefault(d => d.Soort == (Betaald == Betaalwijze.Contant ? DagboekSoort.Kas : DagboekSoort.Memoriaal))
            ?? throw new InvalidOperationException(Betaald == Betaalwijze.Contant ? "Er is nog geen kas. Kies een andere manier van betalen." : "Het dagboek Memoriaal ontbreekt.");
        Grootboekrekening Rol(RekeningRol rol) => stand.Rekeningen.FirstOrDefault(r => r.Rol == rol && r.IsActief)
            ?? throw new InvalidOperationException($"De rekening voor {rol} ontbreekt.");
        var netto = Totaal - Inhoudingen.Sum(i => i.Totaal);
        if (Inhoudingen.Count > 0 && (IsUitgave || netto <= 0))
        {
            throw new InvalidOperationException("Er kan niet meer zijn ingehouden dan het bedrag zelf.");
        }

        var regels = new List<RegelInvoerId>();
        void Voeg(int rekening, long totaal, IReadOnlyList<Btwdeel> btw, bool uitgave)
        {
            var soort = uitgave ? BtwSoort.Voorbelasting : BtwSoort.Omzet;
            foreach (var deel in btw.Count > 0 ? btw : [new Btwdeel(null, totaal, 0)])
            {
                var code = deel.Percentage is { } percentage ? new BtwCode(soort, percentage) : (BtwCode?)null;
                regels.Add(Regel(rekening, deel.Grondslag, uitgave, code));
                if (deel.Btw != 0)
                {
                    regels.Add(Regel(Rol(BtwRegels.RolVoor(soort)).Id, deel.Btw, uitgave, code));
                }
            }
        }

        Voeg(RekeningId, Totaal, Btw, IsUitgave);
        foreach (var inhouding in Inhoudingen)
        {
            Voeg(inhouding.RekeningId, inhouding.Totaal, inhouding.Btw, uitgave: true);
        }

        var tegen = Tegenrol is { } rol ? Rol(rol) : dagboek.Rekening!;
        var tegenregel = Regel(tegen.Id, netto, !IsUitgave, null);
        return new PostInvoer(null, dagboek.Id, Datum, Omschrijving, IsUitgave ? [.. regels, tegenregel] : [tegenregel, .. regels]);
    }

    /// <summary>Een negatief bedrag komt aan de andere kant: in een boeking staan alleen positieve bedragen.</summary>
    private static RegelInvoerId Regel(int rekening, long centen, bool debet, BtwCode? btw) =>
        debet == centen > 0
            ? new(rekening, null, new Bedrag(Math.Abs(centen)), Bedrag.Nul, btw)
            : new(rekening, null, Bedrag.Nul, new Bedrag(Math.Abs(centen)), btw);
}
