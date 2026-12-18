using System.Globalization;
using BtwBoeker.Application.Bank;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Financien.Boekhouding;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Application.Inrichting;

public enum Stapsoort
{
    Bankafschrift,
    Indelen,
    Bonnen,
    Boeken,
    Aangifte,
}

/// <param name="IsVolgende">De eerste stap die nu moet; hooguit één.</param>
public sealed record Stap(Stapsoort Soort, int Nummer, string Titel, string Tekst, bool IsKlaar, string Knoptekst, bool IsVolgende = false);

/// <summary>
/// Besluit 52: Start als stappenplan. Altijd dezelfde vijf stappen in dezelfde volgorde, van bankafschrift tot aangifte, voor het
/// oudste tijdvak dat nog moet worden aangegeven. Wie de app eens per kwartaal opent, ziet zo meteen waar het verder gaat.
/// </summary>
public sealed record Stappenplan(Btwtijdvak Tijdvak, bool IsLopend, IReadOnlyList<Stap> Stappen)
{
    /// <summary>Een bank boekt niet elke dag iets: een afschrift van de laatste week van het tijdvak is genoeg.</summary>
    private const int SpelingInDagen = 7;

    private static readonly CultureInfo Nederlands = CultureInfo.GetCultureInfo("nl-NL");

    public static Stappenplan Bepaal(BoekhoudingStand stand, Btwtijdvaksoort soort, DateOnly vandaag)
    {
        ArgumentNullException.ThrowIfNull(stand);
        var open = Btwaangifterekenaar.OpenTijdvakken(stand, soort, vandaag);
        var tijdvak = open.Count > 0 ? open[0] : Btwtijdvak.Rond(vandaag, soort);
        var loopt = tijdvak.Tot >= vandaag;

        // Elke bankrekening die nog in gebruik is moet bij zijn: de laatste bepaalt hoe ver u bent.
        var banken = stand.Dagboeken.Where(d => d.Soort == DagboekSoort.Bank && d.Rekening?.IsActief != false)
            .Select(d => (d.Naam, Datum: stand.Bankafschriften.Where(a => ReferenceEquals(a.Dagboek, d) || (d.Id != 0 && a.Dagboek.Id == d.Id)).Max(a => (DateOnly?)a.Datum))).ToList();
        var nodig = tijdvak.Tot.AddDays(-SpelingInDagen);
        var achter = banken.Where(b => b.Datum is null || b.Datum < nodig).ToList();
        var ingelezen = banken.Min(b => b.Datum);
        var indelen = stand.Bankmutaties.Count(m => m.Boekdatum <= tijdvak.Tot && Bankoverzicht.Status(stand, m) == MutatieStatus.TeVerwerken);
        var bonnen = stand.Bijlagen.Count(b => b.IsInPostvak);
        var concepten = stand.Posten.Count(p => !p.IsGeboekt && p.Datum <= tijdvak.Tot);
        // Zonder bon mag u de btw niet terugvragen; dat is wat hier telt, niet elke uitgave zonder bon.
        var zonderBon = stand.Posten.Count(p => tijdvak.Bevat(p.Datum) && p.Regels.Any(r => r.Btw.Soort == BtwSoort.Voorbelasting && r.Saldo > 0) && !stand.HeeftBijlage(p.Id));
        var euro = Btwaangifterekenaar.Bereken(stand, tijdvak).TeBetalenEuro;

        List<Stap> stappen =
        [
            new(Stapsoort.Bankafschrift, 1, "Bankafschrift inlezen",
                ingelezen is not { } datum
                    ? "Download uw afschrift bij de bank en lees het hier in. Dat scheelt het meeste typwerk."
                    : banken.Count > 1 && achter.Count > 0 && !loopt
                        ? $"Loopt achter: {string.Join(", ", achter.Select(b => b.Datum is { } tot ? $"{b.Naam} (tot en met {Datum(tot)})" : $"{b.Naam} (nog niets ingelezen)"))}."
                        : $"Ingelezen tot en met {Datum(datum)}.",
                banken.Count > 0 && achter.Count == 0, "Inlezen…"),
            new(Stapsoort.Indelen, 2, "Banktransacties indelen",
                indelen == 0 ? "Elke transactie heeft een plek." : Aantal(indelen, "transactie wacht.", "transacties wachten.") + " Kies waar het voor was en of er btw op zit.",
                indelen == 0, "Indelen"),
            new(Stapsoort.Bonnen, 3, "Bonnen toevoegen",
                bonnen > 0 ? Aantal(bonnen, "bon hoort", "bonnen horen") + " nog nergens bij."
                    : zonderBon > 0 ? "Bij " + Aantal(zonderBon, "uitgave", "uitgaven") + " vraagt u btw terug zonder bon. Dat mag alleen mét bon."
                    : "Sleep uw bonnen in de app, ook van wat u nog niet heeft betaald.",
                bonnen == 0 && zonderBon == 0, "Naar de bonnen"),
            new(Stapsoort.Boeken, 4, "Nakijken en boeken",
                concepten == 0 ? "Alles is geboekt." : Aantal(concepten, "boeking is", "boekingen zijn") + " nog een concept. Klopt het? Dan telt het na het boeken mee.",
                concepten == 0, "Nakijken"),
            new(Stapsoort.Aangifte, 5,
                loopt ? "Btw aangeven" : $"Btw aangeven: € {Math.Abs(euro).ToString("N0", Nederlands)} {(euro < 0 ? "terug" : "te betalen")}",
                loopt ? $"Dat kan vanaf {Datum(tijdvak.Tot.AddDays(1))}."
                    : tijdvak.UiterlijkAangeven < vandaag ? $"⚠ De uiterste datum was {Datum(tijdvak.UiterlijkAangeven)}. Geef zo snel mogelijk aan."
                    : $"Aangeven en betalen kan tot en met {Datum(tijdvak.UiterlijkAangeven)}.",
                false, "Naar de aangifte"),
        ];

        // Een ontbrekende bon houdt de rest niet op: die stap blijft open, maar de volgende is gewoon aan de beurt.
        // Loopt het tijdvak nog, dan is alleen werk dat er al ligt een volgende stap; een nieuw afschrift en de aangifte kunnen wachten.
        var volgende = stappen.FindIndex(s => !s.IsKlaar && (s.Soort != Stapsoort.Bonnen || bonnen > 0) && (!loopt || s.Soort is not (Stapsoort.Bankafschrift or Stapsoort.Aangifte)));
        if (volgende >= 0)
        {
            stappen[volgende] = stappen[volgende] with { IsVolgende = true };
        }

        return new Stappenplan(tijdvak, loopt, stappen);
    }

    private static string Aantal(int aantal, string een, string meer) => string.Create(Nederlands, $"{aantal} {(aantal == 1 ? een : meer)}");

    private static string Datum(DateOnly datum) => datum.ToString("d MMMM yyyy", Nederlands);
}
