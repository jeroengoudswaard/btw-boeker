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
        new("Journaal", "Journaal", "Alle boekingen", "Alle boekingen van het jaar, concept en geboekt."),
        new("Bank", "Bank", "Banktransacties", "De regels van uw bankafschriften; deel ze in een potje in."),
        new("Boekingsregels", "Boekingsregels", "Automatisch indelen", "Regels die banktransacties automatisch in het juiste potje zetten."),
        new("Rekeningschema", "Rekeningschema", "Potjes", "Potjes zijn categorieën waarin u inkomsten, uitgaven, bezittingen en schulden bijhoudt."),
        new("Grootboekkaart", "Grootboekkaart", "Inhoud van een potje", "Alle boekingen in één potje, met de stand na elke boeking."),
        new("Rapporten", "Rapporten", "Overzichten"),
        new("Boekjaren", "Boekjaren", "Jaren"),
        new("Saldibalans", "Saldibalans", "Stand van alle potjes", "Per potje het totaal dat erbij en eraf ging, en de stand."),
        new("Balans", "Balans", "Bezittingen en schulden", "Wat u bezit (bank, kas) en wat u verschuldigd bent, op 31 december."),
        new("WinstEnVerlies", "Staat van baten en lasten", "Inkomsten en uitgaven", "Alle inkomsten en uitgaven van het jaar en wat er overblijft."),
        new("Concept", "Concept", "Concept", "Een voorlopige boeking: nog te wijzigen of te verwijderen, en telt nog niet mee."),
        new("Geboekt", "Geboekt", "Geboekt", "Een geboekte boeking telt mee en kan alleen nog worden teruggedraaid."),
        new("Post", "boeking", "boeking"),
        new("Posten", "boekingen", "boekingen"),
        new("Rekening", "Rekening", "Potje"),
        new("rekening", "rekening", "potje"),
        new("rekeningen", "rekeningen", "potjes"),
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
        new("Knop.Boeken", "_Boeken", "_Boeken"),
        new("Knop.ConceptVerwijderen", "Concept _verwijderen", "Concept _verwijderen"),
        new("Knop.Tegenboeken", "_Tegenboeken…", "_Terugdraaien…"),
        new("Knop.ConceptenBoeken", "Concepten b_oeken", "Concepten b_oeken"),
        new("Knop.NaarJournaal", "Naar het _journaal", "Naar alle boekin_gen"),
        new("Knop.NaarRekeningschema", "Naar het rekeningschema", "Naar de potjes"),
        new("Knop.Toewijzen", "_Toewijzen", "I_ndelen in potje"),
        new("Knop.NieuweRekening", "Nieuwe _rekening", "Nie_uw potje"),
        new("Knop.RubriekToevoegen", "R_ubriek toevoegen", "_Groep toevoegen"),
        new("Label.Dagboek", "Dag_boek", "Soort boekin_g"),
        new("Label.Rekening", "Re_kening", "Pot_je"),
        new("Tab.Postvak", "B_onnen", "B_onnen", "Zet hier bonnen neer; de app stelt voor bij welke boeking ze horen."),
        new("Tab.Relaties", "Re_laties", "Re_laties"),

        // Uitleg onder de paginatitel, per onderdeel (UX-review stap 1)
        new("Kop.Btw", "Wat u aangeeft en betaalt, uit alles wat geboekt is. In drie stappen klaar.", "Wat u aangeeft en betaalt, uit alles wat geboekt is. In drie stappen klaar."),
        new("Kop.Journaal", "Alle boekingen van het jaar, concept en geboekt.", "Alle boekingen van het jaar, concept en geboekt."),
        new("Kop.Bank", "Lees uw bankafschrift in en geef elke transactie een plek.", "Lees uw bankafschrift in en zet elke transactie in een potje."),
        new("Kop.Postvak", "Bonnen die nog bij een boeking moeten.", "Bonnen die nog bij een boeking moeten."),
        new("Kop.Rapporten", "Overzichten van het jaar, voor uzelf of uw boekhouder.", "Overzichten: de potjes, bezittingen en schulden, inkomsten en uitgaven."),
        new("Kop.Boekingsregels", "Regels die banktransacties automatisch aan een rekening toewijzen.", "Regels die banktransacties automatisch in het juiste potje zetten."),
        new("Kop.Relaties", "Klanten en leveranciers, zoals de verhuurorganisatie en de energieleverancier.", "Klanten en leveranciers, zoals de verhuurorganisatie en de energieleverancier."),
        new("Kop.Rekeningschema", "De rekeningen en rubrieken van de administratie.", "De potjes van de administratie, per soort."),
        new("Kop.Grootboekkaart", "Alle boekingen op één rekening, met het saldo na elke regel.", "Alle boekingen in één potje, met de stand na elke boeking."),
        new("Kop.Boekjaren", "Boekjaren openen, afsluiten en als auditfile exporteren.", "Jaren openen en afsluiten."),
        new("Knop.ZonderBon", "_Zonder bon", "_Zonder bon", "Uitgaven en ontvangsten van bank of kas boven de drempel (Instellingen) zonder bon."),
        new("Knop.BijlageToevoegen", "Bijlag_e toevoegen…", "Bon toevo_egen…"),
        new("Tip.Toewijzen", "Maakt een concept (Enter)", "Maakt een concept (Enter)"),
        new("Tip.Tegenboeken", "De boeking terugdraaien met een boeking met omgekeerde bedragen", "Een geboekte boeking terugdraaien met een correctieboeking"),

        // Zinnen
        new("Tekst.TeVerwerken", " te verwerken · ", " nog in te delen · "),
        new("Tekst.ConceptAantal", " concept", " concept"),
        new("Tekst.ConceptBank",
            "Een concept kunt u in het Journaal controleren, splitsen of verwijderen; de bankregel staat vast.",
            "Een concept kunt u bij Alle boekingen controleren, splitsen of verwijderen; de bankregel staat vast."),
        new("Tekst.WijsReserveAan", "Wijs eerst een reserverekening aan in het rekeningschema; daarheen gaat het resultaat.",
            "Wijs eerst bij Potjes een potje voor de reserve aan; daarheen gaat het resultaat."),
        new("Tekst.WijsBtwAan", "Wijs eerst een rekening {0} aan in het rekeningschema.", "Wijs eerst bij Potjes een potje {0} aan."),
        new("Tekst.Indeling", "Kies per deel kopjes, regels en subtotalen. Een regel telt de rekeningen van de gekozen rubrieken op. Het rekeningschema en de boekingen veranderen niet.",
            "Kies per deel kopjes, regels en subtotalen. Een regel telt de potjes van elke gekozen groep op. De potjes en de boekingen veranderen niet."),
        new("Tekst.SjabloonRekeningen",
            "Zet rekeningen die u niet nodig hebt uit en pas namen aan. Later toevoegen kan altijd in het Rekeningschema. De reserverekening is nodig voor de jaarafsluiting.",
            "Zet rekeningen die u niet nodig hebt uit en pas namen aan. Later toevoegen kan altijd bij Potjes. De reserverekening is nodig voor de jaarafsluiting."),
        new("Tip.LeegBeginnen", "Begint zonder rekeningen; u maakt ze zelf bij Rekeningschema", "Begint zonder potjes; u maakt ze zelf bij Potjes"),
        new("Tip.NaarPost", "De boeking van deze transactie in het journaal", "De boeking van deze transactie bij Alle boekingen"),
        new("Tip.Indeling", "Kopjes, regels en subtotalen kiezen; het rekeningschema en de boekingen veranderen niet.",
            "Kopjes, regels en subtotalen kiezen; de potjes en de boekingen veranderen niet."),
        new("Tip.IndelingOpnieuw", "Begin opnieuw met de indeling van het rekeningschema; pas na Opslaan definitief.",
            "Begin opnieuw met de indeling van de potjes; pas na Opslaan definitief."),
        new("Tip.Boekingrekening", "Kies wat het beste past. Staat het er niet bij, maak dan een rekening bij Meer… › Rekeningschema.",
            "Kies wat het beste past. Staat het er niet bij, maak dan een potje bij Meer… › Potjes."),

        // Meldingen ({0} = nummer of aantal)
        new("Melding.PostGeboekt", "{0} is geboekt.", "Boeking {0} is geboekt."),
        new("Melding.Tegenboeking", "Tegenboeking {0} is geboekt.", "Correctieboeking {0} is gemaakt; de oorspronkelijke boeking is teruggedraaid."),
        new("Melding.Geboekt", "geboekt", "geboekt"),
        new("Melding.GeenBankconcepten", "Er zijn geen concepten om te boeken.", "Er zijn geen concepten om te boeken."),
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
