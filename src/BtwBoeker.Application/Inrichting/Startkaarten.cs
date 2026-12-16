using System.Globalization;
using BtwBoeker.Application.Bank;
using BtwBoeker.Application.Bijlagen;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Application.Database;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Btw;

namespace BtwBoeker.Application.Inrichting;

/// <summary>De kaarten op de startpagina, in deze volgorde.</summary>
public enum Startkaartsoort
{
    Inrichting,
    Btw,
    Bank,
    Concepten,
    Postvak,
    ZonderBon,
}

public sealed record Startkaart(Startkaartsoort Soort, int Aantal, string Titel, string Tekst, string Knoptekst);

/// <summary>
/// Bepaalt de kaarten op de startpagina: elk met de volgende stap en één knop, alleen als er iets te doen is.
/// </summary>
public static class Startkaarten
{
    /// <param name="drempel">Vanaf dit bedrag telt een boeking zonder bijlage mee; standaard <see cref="ZonderBon.StandaardDrempel"/>.</param>
    public static IReadOnlyList<Startkaart> Bepaal(
        Inrichtingsstatus status, Startwizardvoortgang voortgang, BoekhoudingStand stand, DateOnly vandaag, Bedrag? drempel = null,
        Btwtijdvaksoort tijdvaksoort = Btwtijdvaksoort.Kwartaal)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(voortgang);
        ArgumentNullException.ThrowIfNull(stand);
        var kaarten = new List<Startkaart>();

        if (!voortgang.IsAfgerond && status.EersteOpenStap() is not null)
        {
            var stappen = Enum.GetValues<Startstap>().Length;
            var klaar = Enum.GetValues<Startstap>().Count(status.IsKlaar);
            kaarten.Add(new(Startkaartsoort.Inrichting, stappen - klaar, "Inrichting afmaken",
                Tekst($"{klaar} van {stappen} stappen klaar"), "Startwizard openen"));
        }

        VoegBtwToe(kaarten, stand, vandaag, tijdvaksoort);
        VoegToe(kaarten, Startkaartsoort.Bank, stand.Bankmutaties.Count(m => Bankoverzicht.Status(stand, m) == MutatieStatus.TeVerwerken),
            n => Enkelvoud(n, "banktransactie", "banktransacties") + " te verwerken", "Kies per transactie een rekening of maak een boekingsregel.", "Naar de bank");
        VoegToe(kaarten, Startkaartsoort.Concepten, stand.Posten.Count(p => !p.IsGeboekt),
            n => Enkelvoud(n, "concept", "concepten") + " te boeken", "Controleer de concepten en boek ze.", "Naar het journaal");
        VoegToe(kaarten, Startkaartsoort.Postvak, stand.Bijlagen.Count(b => b.IsInPostvak),
            n => Enkelvoud(n, "bon", "bonnen") + " in het postvak", "Koppel de bonnen aan een boeking.", "Naar het postvak");
        var grens = drempel ?? ZonderBon.StandaardDrempel;
        VoegToe(kaarten, Startkaartsoort.ZonderBon, ZonderBon.Posten(stand, grens).Count,
            n => Enkelvoud(n, "boeking", "boekingen") + " zonder bon", $"Uitgaven of ontvangsten boven {grens} zonder bijlage.", "Bekijken");

        return kaarten;
    }

    /// <summary>Haalt de gegevens op en bepaalt de kaarten; zonder database geen kaarten.</summary>
    public static async Task<IReadOnlyList<Startkaart>> BepaalAsync(IDatabaseSessie? sessie, DateOnly vandaag, CancellationToken annulering = default) =>
        sessie is null ? [] : (await LaadAsync(sessie, vandaag, annulering).ConfigureAwait(false)).Kaarten;

    /// <summary>
    /// Alles voor Start in één keer laden (de boekhouding één keer, niet ook nog eens voor de inrichtingsstatus
    /// en de kerncijfers). De kerncijfers rekenen met <see cref="Startgegevens.Boekhouding"/>.
    /// </summary>
    public static async Task<Startgegevens> LaadAsync(IDatabaseSessie sessie, DateOnly vandaag, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(sessie);
        var administratie = await sessie.Administraties.HaalAsync(annulering).ConfigureAwait(false);
        var voortgang = await sessie.Startwizard.LaadAsync(annulering).ConfigureAwait(false);
        var stand = await sessie.Boekhouding.LaadAsync(administratie.Soort, annulering).ConfigureAwait(false);
        var status = Inrichtingsstatus.Bepaal(stand);
        return new Startgegevens(Bepaal(status, voortgang, stand, vandaag, new Bedrag(administratie.ZonderBonDrempel), administratie.Btwtijdvaksoort), stand)
        {
            Plan = stand.IsIngericht ? Stappenplan.Bepaal(stand, administratie.Btwtijdvaksoort, vandaag) : null,
        };
    }

    /// <summary>Besluit 51: de oudste aangifte die nog moet, met bedrag en uiterste datum; te laat krijgt een ⚠.</summary>
    private static void VoegBtwToe(List<Startkaart> kaarten, BoekhoudingStand stand, DateOnly vandaag, Btwtijdvaksoort soort)
    {
        var open = Btwaangifterekenaar.OpenTijdvakken(stand, soort, vandaag);
        if (open.Count == 0)
        {
            return;
        }

        var tijdvak = open[0];
        var euro = Btwaangifterekenaar.Bereken(stand, tijdvak).TeBetalenEuro;
        var datum = tijdvak.UiterlijkAangeven.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("nl-NL"));
        kaarten.Add(new(Startkaartsoort.Btw, open.Count,
            $"Btw {tijdvak.Naam}: € {Tekst($"{Math.Abs(euro)}")} {(euro < 0 ? "terug te vragen" : "te betalen")}",
            tijdvak.UiterlijkAangeven < vandaag ? $"⚠ De uiterste datum was {datum}. Geef zo snel mogelijk aan." : $"Aangeven en betalen kan tot en met {datum}.",
            "Naar de aangifte"));
    }

    private static void VoegToe(List<Startkaart> kaarten, Startkaartsoort soort, int aantal, Func<int, string> titel, string tekst, string knop)
    {
        if (aantal > 0)
        {
            kaarten.Add(new(soort, aantal, titel(aantal), tekst, knop));
        }
    }

    private static string Enkelvoud(int aantal, string een, string meer) =>
        string.Create(CultureInfo.InvariantCulture, $"{aantal} {(aantal == 1 ? een : meer)}");

    private static string Tekst(FormattableString tekst) => tekst.ToString(CultureInfo.InvariantCulture);
}

/// <summary>De kaarten van Start plus de geladen boekhouding, zodat de kerncijfers niet opnieuw hoeven te laden.</summary>
public sealed record Startgegevens(IReadOnlyList<Startkaart> Kaarten, BoekhoudingStand Boekhouding)
{
    /// <summary>Het stappenplan (besluit 52), of <c>null</c> zolang de boekhouding niet is ingericht.</summary>
    public Stappenplan? Plan { get; init; }
}
