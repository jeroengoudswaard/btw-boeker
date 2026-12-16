namespace BtwBoeker.Application.Weergaven;

/// <summary>
/// Eén begrip in twee weergaven. <see cref="Uitleg"/> verschijnt alleen in Eenvoudig, als tooltip. Een
/// underscore geeft de toegangstoets aan (Alt+letter).
/// </summary>
public sealed record Term(string Sleutel, string Expert, string Eenvoudig, string? Uitleg = null);

/// <summary>
/// De woordenlijst voor Boekhouding (in de weergave Eenvoudig: Financiën). Alleen visueel: de database, afdrukken en
/// export blijven formeel. De XAML gebruikt de sleutels als <c>{DynamicResource T.Sleutel}</c> en
/// <c>{DynamicResource U.Sleutel}</c>; een architectuurtest bewaakt dat elke sleutel hier staat.
/// </summary>
public static class Woordenlijst
{
    private const string UitlegDebetCredit =
        "Debet en credit zijn de twee kanten van een boeking. Bij een bezit (zoals bank of kas) is debet erbij; bij een schuld of de reserve is credit erbij.";

    public static IReadOnlyList<Term> Termen { get; } =
    [
        // Begrippen (in zinnen, zonder toegangstoets)
        new("Boekhouding", "Boekhouding", "Financiën"),
        new("Journaal", "Journaal", "Alle boekingen", "Alle boekingen van het jaar, ook de nog niet definitieve."),
        new("Bank", "Bank", "Banktransacties", "De regels van je bankafschriften; deel ze in een potje in."),
        new("Boekingsregels", "Boekingsregels", "Automatisch indelen", "Regels die banktransacties automatisch in het juiste potje zetten."),
        new("Rekeningschema", "Rekeningschema", "Potjes", "Potjes zijn categorieën waarin je inkomsten, uitgaven, bezittingen en schulden bijhoudt."),
        new("Grootboekkaart", "Grootboekkaart", "Inhoud van een potje", "Alle boekingen in één potje, met de stand na elke boeking."),
        new("Rapporten", "Rapporten", "Overzichten"),
        new("Boekjaren", "Boekjaren", "Jaren"),
        new("Saldibalans", "Saldibalans", "Stand van alle potjes", "Per potje het totaal dat erbij en eraf ging, en de stand."),
        new("Balans", "Balans", "Bezittingen en schulden", "Wat u bezit (bank, kas) en wat u verschuldigd bent, op 31 december."),
        new("WinstEnVerlies", "Staat van baten en lasten", "Inkomsten en uitgaven", "Alle inkomsten en uitgaven van het jaar en wat er overblijft."),
        new("Concept", "Concept", "Nog niet definitief", "Een voorlopige boeking: nog te wijzigen of te verwijderen, en telt nog niet mee."),
        new("Geboekt", "Geboekt", "Definitief", "Een definitieve boeking telt mee en kan alleen nog worden teruggedraaid."),
        new("Post", "boeking", "boeking"),
        new("Posten", "boekingen", "boekingen"),
        new("Rekening", "Rekening", "Potje"),
        new("Rubriek", "Rubriek", "Groep", "Een groep potjes, zoals Huisvesting of Onderhoud."),
        new("Debet", "Debet", "Debet", UitlegDebetCredit),
        new("Credit", "Credit", "Credit", UitlegDebetCredit),
        new("Uitgave", "Debet", "Uitgave"),
        new("Inkomst", "Credit", "Inkomst"),
        new("Erbij", "Debet", "Erbij"),
        new("Eraf", "Credit", "Eraf"),
        new("Baten", "Baten", "Inkomsten"),
        new("Lasten", "Lasten", "Uitgaven"),
        new("Kant", "Baten/lasten", "Inkomst/uitgave", "Of een potje inkomsten of uitgaven bevat."),
        new("Rapport.JaarrekeningBalans", "Jaarrekening: balans", "Jaarstuk: bezittingen en schulden"),
        new("Rapport.JaarrekeningBatenLasten", "Jaarrekening: baten en lasten", "Jaarstuk: inkomsten en uitgaven"),
        new("Bijlage", "Bijlage", "Bon"),
        new("Bijlagen", "Bijlagen", "Bonnen", "Bonnen bij een boeking; ze worden versleuteld bewaard en gaan mee in de back-up."),

        // Subtabbladen en knoppen (met toegangstoets)
        new("Tab.Btw", "Bt_w-aangifte", "Bt_w-aangifte", "Wat u moet aangeven en betalen, stap voor stap."),
        new("Tab.Journaal", "_Journaal", "_Alle boekingen"),
        new("Tab.Bank", "B_ank", "Ban_ktransacties"),
        new("Tab.Boekingsregels", "Boekingsregel_s", "Automati_sch indelen"),
        new("Tab.Rekeningschema", "_Rekeningschema", "P_otjes"),
        new("Tab.Grootboekkaart", "_Grootboekkaart", "_Inhoud van een potje"),
        new("Tab.Rapporten", "Ra_pporten", "Overzi_chten"),
        new("Tab.Boekjaren", "Boek_jaren", "_Jaren"),
        new("Knop.NieuwePost", "_Nieuwe boeking", "_Nieuwe boeking"),
        new("Knop.Boeken", "_Boeken", "_Definitief maken"),
        new("Knop.ConceptVerwijderen", "Concept _verwijderen", "Voorlopige boeking _verwijderen"),
        new("Knop.Tegenboeken", "_Tegenboeken…", "_Terugdraaien…"),
        new("Knop.ConceptenBoeken", "Concepten b_oeken", "Alles definitief m_aken"),
        new("Knop.Toewijzen", "_Toewijzen", "I_ndelen in potje"),
        new("Knop.NieuweRekening", "Nieuwe _rekening", "Nie_uw potje"),
        new("Knop.RubriekToevoegen", "R_ubriek toevoegen", "_Groep toevoegen"),
        new("Label.Dagboek", "Dag_boek", "Soort boekin_g"),
        new("Label.Rekening", "Re_kening", "Pot_je"),
        new("Tab.Postvak", "B_onnen", "B_onnen", "Zet hier bonnen neer; de app stelt voor bij welke boeking ze horen."),
        new("Tab.Relaties", "Re_laties", "Re_laties"),

        // Uitleg onder de paginatitel, per onderdeel (UX-review stap 1)
        new("Kop.Btw", "Wat u aangeeft en betaalt, uit alles wat geboekt is. In drie stappen klaar.", "Wat u aangeeft en betaalt, uit uw definitieve boekingen. In drie stappen klaar."),
        new("Kop.Journaal", "Alle boekingen van het jaar, concept en geboekt.", "Alle boekingen van het jaar, ook de nog niet definitieve."),
        new("Kop.Bank", "Lees uw bankafschrift in en geef elke transactie een plek.", "Je bankafschriften: zet elke transactie in een potje."),
        new("Kop.Postvak", "Bonnen die nog bij een boeking moeten.", "Bonnen die nog bij een boeking moeten."),
        new("Kop.Rapporten", "Overzichten van het jaar, voor uzelf of uw boekhouder.", "Overzichten: de potjes, bezittingen en schulden, inkomsten en uitgaven."),
        new("Kop.Boekingsregels", "Regels die banktransacties automatisch aan een rekening toewijzen.", "Regels die banktransacties automatisch in het juiste potje zetten."),
        new("Kop.Relaties", "Klanten en leveranciers, zoals de verhuurorganisatie en de energieleverancier.", "Klanten en leveranciers, zoals de verhuurorganisatie en de energieleverancier."),
        new("Kop.Rekeningschema", "De rekeningen en rubrieken van de administratie.", "De potjes van de administratie, per soort."),
        new("Kop.Grootboekkaart", "Alle boekingen op één rekening, met het saldo na elke regel.", "Alle boekingen in één potje, met de stand na elke boeking."),
        new("Kop.Boekjaren", "Boekjaren openen, afsluiten en als auditfile exporteren.", "Jaren openen en afsluiten."),
        new("Knop.ZonderBon", "_Zonder bon", "_Zonder bon", "Uitgaven en ontvangsten van bank of kas boven de drempel (Instellingen) zonder bon."),
        new("Knop.BijlageToevoegen", "Bijlag_e toevoegen…", "Bon toevo_egen…"),
        new("Tip.Toewijzen", "Maakt een conceptpost (Enter)", "Maakt een voorlopige boeking (Enter)"),
        new("Tip.Tegenboeken", "De boeking terugdraaien met een boeking met omgekeerde bedragen", "Een definitieve boeking terugdraaien met een correctieboeking"),

        // Zinnen
        new("Tekst.TeVerwerken", " te verwerken · ", " nog in te delen · "),
        new("Tekst.ConceptAantal", " concept", " nog niet definitief"),
        new("Tekst.ConceptBank",
            "Een concept kunt u in het Journaal controleren, splitsen of verwijderen; de bankregel staat vast.",
            "Een voorlopige boeking kun je bij Alle boekingen controleren, splitsen of verwijderen; de bankregel staat vast."),

        // Meldingen ({0} = nummer of aantal)
        new("Melding.PostGeboekt", "{0} is geboekt.", "Boeking {0} is definitief gemaakt."),
        new("Melding.Tegenboeking", "Tegenboeking {0} is geboekt.", "Correctieboeking {0} is gemaakt; de oorspronkelijke boeking is teruggedraaid."),
        new("Melding.Geboekt", "geboekt", "definitief gemaakt"),
        new("Melding.GeenBankconcepten", "Er zijn geen concepten om te boeken.", "Er zijn geen voorlopige boekingen om definitief te maken."),
        new("Boekingsregel.Enkelvoud", "boekingsregel", "regel voor automatisch indelen"),
        new("Boekingsregel.Meervoud", "boekingsregels", "regels voor automatisch indelen"),
        new("Melding.RegelsNietOpgeslagen", "Opgeslagen; {0} nog niet: zie Let op bij Boekingsregels.", "Opgeslagen; {0} nog niet: zie Let op bij Automatisch indelen."),
        new("Melding.RekeningNietOpgeslagen", "⚠ Er zijn niet-opgeslagen rekeningen. Sla eerst op om ze hier te kunnen kiezen.", "⚠ Er zijn niet-opgeslagen potjes. Sla eerst op om ze hier te kunnen kiezen."),
    ];

    private static readonly Dictionary<string, Term> PerSleutel = Termen.ToDictionary(t => t.Sleutel, StringComparer.Ordinal);

    /// <exception cref="KeyNotFoundException">De sleutel staat niet in de woordenlijst.</exception>
    public static Term Zoek(string sleutel) =>
        PerSleutel.TryGetValue(sleutel, out var term) ? term : throw new KeyNotFoundException($"De term '{sleutel}' staat niet in de woordenlijst.");
}
