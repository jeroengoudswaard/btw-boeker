using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BtwBoeker.Application.Weergaven;

namespace BtwBoeker.Application.Hulp;

/// <param name="Aanwijzen">De AutomationId van het element op het scherm dat even oplicht, of <c>null</c>.</param>
public sealed record Hulpstap(string Titel, string Tekst, string? Aanwijzen = null);

public sealed record Hulpvraag(string Vraag, string Antwoord);

/// <param name="Sleutel">Het onderdeel van de app (<c>Start</c>, <c>Boekhouding.Bank</c>), of een eigen naam voor een algemeen onderwerp.</param>
public sealed record Hulponderwerp(string Sleutel, string Titel, string Inleiding, IReadOnlyList<Hulpstap> Stappen, IReadOnlyList<Hulpvraag> Vragen);

/// <summary>
/// Besluiten 36 en 54: alle hulp op één plek, voor het hulppaneel (F1) en de handleiding. Geschreven voor iemand die eens per
/// kwartaal boekt en geen boekhouder is. Namen van onderdelen staan tussen accolades en volgen de gekozen woorden (Expert of
/// Eenvoudig).
/// </summary>
public static partial class Hulpboek
{
    public const string Kwartaal = "Kwartaal";
    public const string Voorbeelden = "Voorbeelden";
    public const string Btwregels = "Btwregels";
    public const string Begrippen = "Begrippen";

    /// <summary>De onderwerpen die niet bij één onderdeel horen; ze staan onderaan elk hulpscherm.</summary>
    public static IReadOnlyList<string> Algemeen { get; } = [Kwartaal, Voorbeelden, Btwregels, Begrippen];

    public static IReadOnlyList<Hulponderwerp> Onderwerpen { get; } =
    [
        new(Kwartaal, "Uw kwartaal in vijf stappen",
            "Dit is alles wat u eens per kwartaal doet. Start laat steeds zien bij welke stap u bent, dus u hoeft dit niet te onthouden. Reken op een half uur tot een uur.",
            [
                new("Bankafschrift inlezen", "Log in bij uw bank en download de transacties van het kwartaal als CAMT.053. Bij de Rabobank staat dat bij Downloaden van transacties. Klik op Start op Inlezen en kies het bestand. Twee keer hetzelfde inlezen kan geen kwaad: de app slaat over wat er al staat."),
                new("Banktransacties indelen", "Kies bij elke transactie waar het voor was en of er btw op zit. Wat niets met het huisje te maken heeft, zet u op Dit is privé. Wat elke maand terugkomt, laat u met Regel maken voortaan vanzelf gaan."),
                new("Bonnen toevoegen", "Sleep alle bonnen en nota's in de app, ook van wat u nog niet heeft betaald. De app zoekt de boeking erbij. Is die er niet, dan maakt u hem met één klik van de bon."),
                new("Nakijken en boeken", "Loop de concepten langs bij {Journaal}. Klopt het, kies dan {Knop.ConceptenBoeken}. Pas daarna telt het mee."),
                new("Btw aangeven", "Open Btw-aangifte, neem de bedragen over in Mijn Belastingdienst Zakelijk en betaal. Markeer het kwartaal daarna als aangegeven. Klaar tot het volgende kwartaal."),
            ],
            [
                new("Moet ik alles in één keer doen?", "Nee. Alles wordt meteen bewaard. Sluit de app gerust halverwege; Start weet waar u was."),
                new("Wat als ik een kwartaal niets heb verdiend of uitgegeven?", "Dan doet u toch aangifte, met nullen. Dat is verplicht zolang de Belastingdienst u een aangifte stuurt."),
                new("Ik ben te laat. Wat nu?", "Geef zo snel mogelijk alsnog aan en betaal. U kunt een boete krijgen; hoe langer u wacht, hoe hoger."),
            ]),

        new(Voorbeelden, "Hoe boek ik…",
            "Zoek het voorbeeld dat het meest lijkt op wat u voor u heeft. Debet en credit staan erbij voor wie het wil weten; de app vult ze zelf in.",
            [
                new("De energierekening, al betaald via de bank", "Ga naar {Bank}, kies de transactie, kies Energie, kies 21 % btw en dan {Knop.Toewijzen}. Van € 121,00 boekt de app € 100,00 energie en € 21,00 btw die u terugkrijgt. (Energie en Voorbelasting debet, bank credit.)"),
                new("Een nota die u nog niet heeft betaald", "Sleep de nota bij Bonnen en kies Boeking maken van deze bon. Datum, bedrag en btw staan er al; kies alleen waar het voor was. Betaalt u later, dan herkent de app de betaling bij {Bank} en vraagt: Ja, klopt. (Kosten en Voorbelasting debet, Crediteuren credit.)"),
                new("De afrekening van de verhuurorganisatie", "Kies Nieuwe boeking en dan Inkomst. Vul de hele huur in, inclusief btw en vóór aftrek van kosten. Kies daarna Er is iets ingehouden en vul de commissie, schoonmaak en andere ingehouden kosten in, elk met hun eigen btw. De app laat zien wat er op de bank komt; dat moet gelijk zijn aan het bedrag onderaan de afrekening. (Debiteuren en kosten debet, huuropbrengst en btw credit.)"),
                new("Een gast betaalt rechtstreeks aan u", "Ga naar {Bank}, kies de ontvangst, kies de huuropbrengst en 21 % btw. Overnachtingen tot en met 31 december 2025 zijn 9 %, vanaf 1 januari 2026 is het 21 %. De datum van het verblijf telt, niet de datum van betalen."),
                new("De parkbijdrage", "Net als een nota: kies bijvoorbeeld Parkkosten en kijk op de nota hoeveel btw erop staat. Staan er bedragen zonder btw op, zoals belastingen die het park doorberekent, maak daar dan een aparte boeking zonder btw van."),
                new("Iets gekocht met uw eigen pinpas of contant geld", "Kies Nieuwe boeking, vul de bon in en kies Uit eigen zak. De btw krijgt u gewoon terug, als de bon er maar is. (Kosten en Voorbelasting debet, Privé credit.)"),
                new("Een privé-uitgave van de rekening van het huisje", "Ga naar {Bank}, kies de transactie en klik op Dit is privé. Het telt nergens mee, maar uw banksaldo klopt dan wel."),
                new("Een kassabon met twee soorten btw", "Sleep de bon bij Bonnen en kies Boeking maken van deze bon. Leest de app 9 % en 21 % allebei, dan boekt ze allebei. Lukt dat niet, bijvoorbeeld bij een foto, maak dan twee boekingen: een voor het deel met 9 % en een voor het deel met 21 %."),
                new("Het saldo van de bankrekening toen u met de app begon", "Dit doet u één keer. Kies Nieuwe boeking, open Zo wordt het geboekt en kies Zelf debet en credit invullen. Neem de datum van de dag voor uw eerste afschrift, vul bij de bankrekening het saldo van die dag in bij debet, en bij Eigen vermogen hetzelfde bedrag bij credit. Valt die dag in een jaar dat niet in de app staat, neem dan de eerste dag van het jaar."),
                new("Een borgsom van een gast", "Borg is geen omzet: u betaalt haar terug. Maak bij {Rekeningschema} één keer een {rekening} Borgsommen met soort Balans. Kies dat bij het ontvangen en bij het terugbetalen, beide met Geen btw. Daarna staat ze weer op nul. Houdt u iets in voor schade, boek dat deel dan als opbrengst."),
                new("Toeristenbelasting", "U int die voor de gemeente. Staat ze apart op de rekening van de gast, dan is het geen omzet en zit er geen btw op. Maak bij {Rekeningschema} één keer een {rekening} Toeristenbelasting met soort Balans, en kies die bij het ontvangen en bij het betalen aan de gemeente. Regelt de verhuurorganisatie dit voor u, dan hoeft u niets te doen."),
                new("Geld terug, of een creditnota", "Vul bij Nieuwe boeking het bedrag in met een minteken ervoor, bijvoorbeeld -12,10. De btw gaat er dan ook weer af."),
                new("Bankkosten, verzekering en gemeentelijke belastingen", "Kies Geen btw. Op deze nota's staat geen btw, dus u kunt ook niets terugvragen."),
                new("De btw betalen aan de Belastingdienst", "Staat de betaling op het bankafschrift, dan herkent de app haar als u het kwartaal als aangegeven heeft gemarkeerd: kies Ja, klopt. Gebeurt dat niet, kies dan zelf Te betalen btw, zonder btw. Omdat u hele euro's betaalt, blijft er soms een paar cent staan; dat geeft niet."),
                new("Het huisje zelf gebruiken", "Gebruikt u het huisje ook privé, dan mag u niet alle btw op de kosten terugvragen. Hoe u dat verdeelt hangt af van uw situatie; vraag het één keer aan de Belastingdienst of uw boekhouder. Boeken doet u met Zelf debet en credit invullen: kies op de opbrengstrekening Privégebruik 21 %."),
                new("Een grote aankoop, zoals een keuken", "De btw vraagt u meteen terug, zoals bij elke nota. Maar iets wat jaren meegaat, telt meestal niet in één keer als kosten. Kies Inventaris en vraag uw boekhouder hoe u het verdeelt over de jaren."),
            ],
            [
                new("Mijn voorbeeld staat er niet bij.", "Kies wat er het meest op lijkt en laat de boeking een concept. Een concept kunt u altijd nog wijzigen of weggooien. Vraag het na, en boek daarna pas."),
                new("Wat als ik me vergis?", "Is het nog een concept, wijzig het dan gewoon. Is het al geboekt, open dan de boeking bij {Journaal} en kies {Knop.Tegenboeken}: de app draait hem terug en u boekt hem opnieuw."),
            ]),

        new(Btwregels, "Btw: hoeveel en wanneer",
            "U rekent btw aan uw gasten en betaalt btw over uw kosten. Het verschil betaalt u aan de Belastingdienst, of krijgt u terug.",
            [
                new("Kijk altijd op de bon", "De bon beslist, niet uw geheugen. Staat er een btw-bedrag op, dan mag u dat terugvragen. Staat er geen btw op, kies dan Geen btw."),
                new("21 %", "Bijna alles: energie, onderhoud, meubels, internet, commissie, schoonmaak, en overnachtingen vanaf 1 januari 2026."),
                new("9 %", "Eten en drinken, water, boeken en planten, en overnachtingen tot en met 31 december 2025."),
                new("0 %", "Komt bij een huisje in Nederland bijna nooit voor. Kies het alleen als er echt 0 % op de nota staat."),
                new("Geen btw", "Bankkosten, rente, verzekeringen, gemeentelijke belastingen, en aankopen van particulieren. Geen btw is iets anders dan 0 %: het komt niet in de aangifte."),
                new("Welk kwartaal telt", "De datum op de nota telt, niet de dag dat u betaalt. Een nota van 30 december die u in januari betaalt, hoort bij het vierde kwartaal. Voer zo'n nota daarom in bij Bonnen en wacht niet op de bank."),
                new("Waar het heen gaat", "De btw die u aan gasten rekent, komt op Te betalen btw. De btw op uw kosten komt op Voorbelasting. De aangifte trekt de tweede van de eerste af."),
            ],
            [
                new("Mag ik btw terugvragen zonder bon?", "Nee. Zonder bon of nota waar de btw op staat, mag het niet."),
                new("Hoe lang moet ik alles bewaren?", "Zeven jaar, en alles wat met het huisje zelf te maken heeft, zoals aankoop en verbouwing, tien jaar. De bonnen zitten in de app en gaan mee in elke back-up."),
                new("Ik heb na mijn aangifte nog een bon gevonden.", "Boek hem gewoon op de datum van de bon. De app laat bij Btw-aangifte zien hoeveel er is bijgekomen. Is het verschil € 1.000 of minder, dan mag u het in uw volgende aangifte verwerken; is het meer, doe dan een suppletie in Mijn Belastingdienst."),
                new("Moet ik btw rekenen als ik maar weinig verhuur?", "Misschien niet: bij weinig omzet bestaat de kleineondernemersregeling. Dan rekent u geen btw en krijgt u ook niets terug. Vraag de Belastingdienst wat voor u voordelig is."),
            ]),

        new(Begrippen, "Wat betekent…",
            "U kunt de app gebruiken zonder deze woorden te kennen. Maar soms wilt u het toch weten.",
            [
                new("Dubbel boekhouden", "Elke boeking heeft twee kanten: waar het geld voor was, en waar het vandaan kwam. Samen zijn ze altijd gelijk. Daardoor valt een fout meteen op."),
                new("Debet en credit", "De namen van die twee kanten. Geen goed of slecht, en ook geen plus of min. Onthoud: wat u krijgt staat debet, waar het vandaan komt staat credit. Koopt u verf van € 10, dan krijgt u verf (debet) en het geld komt van de bank (credit)."),
                new("Waarom het op mijn bankafschrift andersom staat", "Uw bank schrijft vanuit zichzelf. Geld van u is voor de bank een schuld, dus bij de bank is credit juist geld dat u heeft. In uw eigen boekhouding is dat debet."),
                new("Rekening, of potje", "Een bakje waarin de app bij elkaar optelt wat bij elkaar hoort, zoals Energie of Huuropbrengst. Niet te verwarren met uw bankrekening of met een nota."),
                new("Concept en geboekt", "Een concept is potlood: u kunt het nog wijzigen en het telt nog niet mee. Geboekt is pen: het telt mee en kan alleen nog worden teruggedraaid met een nieuwe boeking."),
                new("Debiteuren en crediteuren", "Debiteuren zijn mensen die u nog geld schuldig zijn. Crediteuren zijn bedrijven die u nog moet betalen."),
                new("Voorbelasting", "De btw die u zelf heeft betaald over uw kosten. Die krijgt u terug via de aangifte."),
                new("Privé", "Geld dat heen en weer gaat tussen het huisje en uzelf. Het is geen winst en geen verlies."),
                new("Balans", "Een foto van één dag: wat het huisje heeft (bank, spullen) en wat het schuldig is."),
                new("Baten en lasten", "Alles wat het huisje in een jaar verdiende en kostte. Het verschil is uw resultaat."),
                new("Boekjaar afsluiten", "Het jaar op slot zetten als alles klopt. Het resultaat gaat naar het eigen vermogen en het nieuwe jaar begint met een schone lei."),
                new("Memoriaal", "De plek voor boekingen die niet van de bank of uit de kas komen, zoals een nota die u nog moet betalen."),
            ],
            []),

        new("Start", "Start",
            "Start laat zien wat u nu moet doen. De vijf stappen zijn elk kwartaal hetzelfde; de volgende stap heeft een gekleurde rand en een knop.",
            [
                new("Volg de stap met de knop", "Bent u klaar met een stap, ga dan terug naar Start. De stap heeft dan een ✓ en de volgende is aan de beurt.", "Stappen"),
                new("Vooruit werken mag", "Elke stap is altijd te openen. Bonnen kunt u bijvoorbeeld het hele kwartaal door toevoegen."),
            ],
            [
                new("Een stap krijgt geen ✓.", "Er ligt dan nog werk; de tekst bij de stap zegt hoeveel. Bij Bankafschrift inlezen komt de ✓ als het afschrift tot in de laatste week van het kwartaal loopt. Heeft u meer bankrekeningen, dan geldt dat voor elke rekening; de app noemt welke achterloopt."),
                new("Waar is mijn saldo?", "Onder de stappen: het saldo van de bank volgens het laatste afschrift en het resultaat van dit jaar."),
            ]),

        new("Boekhouding.Btw", "Btw-aangifte",
            "Hier staat wat u aangeeft en betaalt. U neemt de bedragen over in Mijn Belastingdienst Zakelijk; de app verstuurt zelf niets.",
            [
                new("Kies het tijdvak", "De app kiest de oudste aangifte die nog moet. Per maand of per kwartaal stelt u één keer in bij Instellingen.", "BtwTijdvak"),
                new("Controleer of alles meetelt", "Staat er nog werk bij stap 1, klik dan op de link erachter. Alleen wat geboekt is, telt mee.", "BtwControlepunten"),
                new("Neem de bedragen over", "De app toont hele euro's, zoals de Belastingdienst ze vraagt, en rondt af in uw voordeel. Houd de muis op een regel voor de bedragen in centen. Vakken die hier niet staan, laat u leeg.", "BtwRubrieken"),
                new("Betaal", "Na het versturen krijgt u een betalingskenmerk. Neem dat precies over in uw bankapp; zonder kenmerk weet de Belastingdienst niet dat het van u is."),
                new("Markeer als aangegeven", "Dan weet de app dat dit kwartaal klaar is, herkent ze de betaling bij {Bank} en waarschuwt ze als er later nog iets bijkomt.", "BtwMarkeren"),
            ],
            [
                new("Het bedrag lijkt me te hoog.", "Kijk of alle bonnen erin zitten: zonder bon geen btw terug. Kijk daarna bij {Journaal} of bij kosten niet per ongeluk Geen btw is gekozen."),
                new("Ik krijg geld terug. Klopt dat?", "Ja, dat kan. In een kwartaal met weinig verhuur en veel kosten krijgt u meer btw terug dan u moet betalen."),
                new("Er staat: Al aangegeven.", "Van dit kwartaal heeft u al een of meer maanden aangegeven. De app laat dan alleen de rest zien, zodat u niets dubbel aangeeft."),
                new("Wat zijn 1a, 1b en 5b?", "Zo heten de vakken bij de Belastingdienst. 1a is omzet met 21 %, 1b omzet met 9 %, 1d privégebruik, 1e omzet met 0 %, en 5b is de btw die u terugkrijgt."),
            ]),

        new("Boekhouding.Journaal", "{Journaal}",
            "Alle boekingen van het jaar. Hier voert u in wat niet van de bank komt, kijkt u na wat er staat, en boekt u het.",
            [
                new("Een uitgave of inkomst invoeren", "Kies Nieuwe boeking. Vul in wat er op de bon staat: bedrag, waarvoor, btw en datum. Meer hoeft niet; onder Zo wordt het geboekt ziet u wat de app ervan maakt.", "NieuwePost"),
                new("Nakijken", "Klik op een boeking om haar te openen. Een concept kunt u nog wijzigen; een geboekte niet meer."),
                new("Boeken", "Kies {Knop.ConceptenBoeken}. Alles wat klopt wordt definitief en telt dan mee. Wat niet klopt blijft een concept, met de reden erbij. Heeft u een boeking open en gewijzigd, dan bewaart de app die eerst; klopt ze nog niet, dan wordt er niets geboekt en zegt de app wat er ontbreekt.", "JournaalAllesBoeken"),
                new("Bonnen die ontbreken", "Met de knop zonder bon ziet u uitgaven waar geen bon bij zit. Open zo'n boeking en sleep de bon erin.", "FilterZonderBon"),
            ],
            [
                new("Ik heb een fout geboekt.", "Open de boeking en kies {Knop.Tegenboeken}. De app maakt een boeking die precies het omgekeerde doet. Voer haar daarna opnieuw in, maar dan goed."),
                new("Waarom kan ik een geboekte boeking niet gewoon wijzigen?", "De Belastingdienst wil kunnen zien wat er is veranderd. Met een tegenboeking blijft dat zichtbaar."),
                new("Hoe vul ik zelf debet en credit in?", "Kies Nieuwe boeking, open Zo wordt het geboekt en kies Zelf debet en credit invullen. Beide kanten moeten samen gelijk zijn."),
            ]),

        new("Boekhouding.Bank", "{Bank}",
            "Hier geeft u elke regel van uw bankafschrift een plek. Wat u één keer heeft gekozen, stelt de app de volgende keer zelf voor.",
            [
                new("Lees het afschrift in", "Kies Bankafschrift inlezen en kies het gedownloade bestand. De app vraagt de eerste keer bij welke bankrekening het hoort.", "BankInlezen"),
                new("Kies een transactie", "Klik op een regel in de lijst. U ziet van wie het is en wat de omschrijving was."),
                new("Kies waar het bij hoort", "Bijvoorbeeld Energie, of Huuropbrengst. Typ de eerste letters om sneller te zoeken.", "Toewijsrekening"),
                new("Kies de btw", "Kijk op de bon. Het bedrag van de bank is inclusief btw; de app haalt de btw eruit. Volgende keer weet ze het tarief nog.", "Toewijsbtw"),
                new("{Knop.Toewijzen}", "De transactie wordt een concept en de volgende staat klaar.", "Toewijzen"),
                new("Laat het voortaan vanzelf gaan", "Komt iets elke maand terug, kies dan Regel maken. De volgende keer is de transactie al ingedeeld voordat u kijkt.", "RegelMaken"),
            ],
            [
                new("Er staat: dit lijkt de betaling van…", "U heeft de nota al ingevoerd en dit is de betaling. Kies Ja, klopt. Kies dan niet nog eens Energie, anders telt de nota dubbel."),
                new("Er staan ook privé-uitgaven tussen.", "Kies Dit is privé. Het telt nergens mee, maar het saldo klopt dan met uw bank."),
                new("Eén betaling is voor twee dingen.", "Deel de transactie eerst in bij een van de twee. Kies daarna Naar de boeking en verdeel het bedrag daar over twee regels."),
                new("Er staat een ⚠ bij het saldo.", "Alles is ingedeeld, maar het saldo in de app is anders dan bij de bank. Meestal ontbreekt er een afschrift tussenin, of is het beginsaldo nog niet geboekt; zie Hoe boek ik…"),
                new("Ik zie geen bestand met CAMT.053 bij mijn bank.", "Zoek bij de bank naar Downloaden of Exporteren van transacties, en kies het formaat CAMT.053 of XML."),
            ]),

        new("Boekhouding.Postvak", "Bonnen",
            "Sleep hier al uw bonnen en nota's neer: PDF, foto of scan. De app leest datum, bedrag en btw van een PDF en zoekt de boeking erbij.",
            [
                new("Voeg de bonnen toe", "Sleep ze in het venster of kies Bonnen toevoegen. Veel tegelijk mag.", "BonnenToevoegen"),
                new("Kijk of datum en bedrag kloppen", "Klik op een bon. Heeft de app een verkeerd bedrag gelezen, klik dan op een ander bedrag onder Ook op de bon, of typ het zelf. Bij een foto vult u ze zelf in."),
                new("Hoort de bon bij een boeking?", "Een voorstel met een ✓ heeft precies hetzelfde bedrag. Kies Koppelen; de bon hangt er dan aan.", "BonKoppelen"),
                new("Nog geen boeking?", "Kies Boeking maken van deze bon. Wat de app op de bon kon lezen is al ingevuld; u kiest alleen nog waar het voor was. Staat er geen datum, vul die dan zelf in.", "BonBoeken"),
            ],
            [
                new("Ik heb alleen een papieren bon.", "Maak er een foto van met uw telefoon en zet die op de computer. Dat mag: een goed leesbare foto is genoeg."),
                new("Kan ik de papieren bon weggooien?", "Dat mag als de foto volledig en goed leesbaar is en u een back-up heeft. Twijfelt u, bewaar het papier dan."),
                new("De app vraagt of de btw klopt.", "Ze kon maar van een deel van het bedrag de btw lezen. Kijk op de bon: heeft de rest echt geen btw, bevestig dat dan met de knop. Anders kiest u zelf het tarief."),
                new("De app leest niets van mijn bon.", "Dan is het een foto of een scan zonder tekst. Vul datum en bedrag zelf in; de rest werkt hetzelfde."),
            ]),

        new("Boekhouding.Rapporten", "{Rapporten}",
            "Overzichten van het jaar, voor uzelf, uw belastingaangifte of uw boekhouder. U hoeft hier niets in te vullen.",
            [
                new("Kies een overzicht", "De twee die het meest worden gevraagd, zijn {WinstEnVerlies} (wat u verdiende en uitgaf) en {Balans} (wat het huisje heeft en schuldig is).", "Rapportkeuze"),
                new("Afdrukken of bewaren", "Met Afdrukken maakt u ook een PDF. Met Exporteren krijgt u een Excel-bestand.", "Afdrukken"),
            ],
            [
                new("Er ontbreekt iets.", "Alleen wat geboekt is, telt mee. Staat er bovenaan dat er nog concepten zijn, boek die dan eerst."),
                new("Wat stuur ik naar mijn boekhouder?", "Meestal is de auditfile genoeg: Bestand, Exporteren, Auditfile. Daar staat het hele jaar in, in een vorm die elk boekhoudprogramma kan lezen."),
            ]),

        new("Boekhouding.Boekingsregels", "{Boekingsregels}",
            "Een regel zegt: als een banktransactie er zo uitziet, zet haar dan daar. Zo hoeft u vaste lasten maar één keer in te delen.",
            [
                new("Maak een regel vanaf de bank", "Dat gaat het makkelijkst: kies bij {Bank} een transactie en dan Regel maken. De app vult de tegenrekening al in."),
                new("Kies waarheen en de btw", "Met een tarief haalt de app de btw er voortaan zelf uit.", "RegelBtw"),
                new("De volgorde telt", "De bovenste regel die past, wint. Zet een precieze regel dus boven een algemene."),
            ],
            [
                new("Wordt er iets zonder mij geboekt?", "Nee. Een regel maakt altijd een concept; u kijkt het na en boekt zelf."),
                new("De regel past nu ook op iets anders.", "Maak de voorwaarde preciezer, bijvoorbeeld met een stuk van de omschrijving of een bedrag van en tot."),
            ]),

        new("Boekhouding.Relaties", "Relaties",
            "Bedrijven en mensen waar u zaken mee doet. U hoeft dit niet in te vullen om te kunnen boeken of btw aan te geven.",
            [new("Nieuwe relatie", "Vul de naam in en kies klant of leverancier. Een IBAN helpt u later de juiste rekening terug te vinden.")],
            []),

        new("Boekhouding.Rekeningschema", "{Rekeningschema}",
            "De lijst met bakjes waarin de app alles bij elkaar optelt. Een stuk of tien is voor een huisje genoeg.",
            [
                new("Klik op een {rekening} om te bekijken", "U ziet de naam, de soort en het saldo.", "Rekeningschema"),
                new("Een {rekening} toevoegen", "Kies {Knop.NieuweRekening}. Kies een vrij nummer, een duidelijke naam, en bij soort Resultaat voor kosten en opbrengsten. Kies daarna {Baten} of {Lasten}."),
                new("Niet meer nodig", "Zet Actief uit. U ziet hem dan niet meer in de keuzelijsten; oude boekingen blijven kloppen."),
                new("De rol, onder Geavanceerd", "Die vertelt de app wat ze voor iets bijzonders gebruikt, zoals de btw of privé. De app regelt dit zelf; u hoeft hier niets te doen."),
            ],
            [
                new("Welke {rekeningen} heb ik nodig?", "Voor een huisje is dit genoeg: Huuropbrengst, Parkkosten, Energie, Onderhoud, Schoonmaak, Commissie, Verzekering, Belastingen, Bankkosten en Overige kosten. Met Beginnen voor een vakantiehuis staan ze er al. De rest komt vanzelf."),
                new("Ik heb verkeerd gekozen.", "In een concept kiest u gewoon iets anders. Is het al geboekt, kies dan {Knop.Tegenboeken} en voer het opnieuw in."),
            ]),

        new("Boekhouding.Grootboekkaart", "{Grootboekkaart}",
            "Alles wat op één {rekening} is geboekt, op volgorde van datum. Handig als een totaal u verrast.",
            [new("Kies een {rekening}", "U ziet elke boeking en de stand daarna. Het bedrag onderaan is het totaal dat ook in de overzichten staat.", "KaartRekening")],
            []),

        new("Boekhouding.Boekjaren", "{Boekjaren}",
            "Eens per jaar sluit u het oude jaar af. Doe dat pas als de laatste btw-aangifte van dat jaar is gedaan en uw boekhouder niets meer wil wijzigen.",
            [
                new("Kies het jaar", "De app zegt of het jaar kan worden afgesloten en zo niet, wat er eerst moet.", "Boekjaren"),
                new("Afsluiten", "De app maakt eerst een back-up, zet het resultaat op het eigen vermogen en zet het jaar op slot. Het nieuwe jaar begint met de juiste saldi.", "BoekjaarAfsluiten"),
            ],
            [
                new("Moet ik wachten met boeken tot het oude jaar is afgesloten?", "Nee. Beide jaren mogen tegelijk open zijn."),
                new("Ik moet toch nog iets wijzigen.", "Kies het jaar en dan Heropenen. Sluit het daarna opnieuw af."),
            ]),

        new("Instellingen", "Instellingen",
            "Alles wordt meteen bewaard; er is geen knop Opslaan.",
            [
                new("Per kwartaal of per maand", "Kies wat de Belastingdienst u heeft opgegeven. Dit hoeft maar één keer.", "TijdvakKwartaal"),
                new("Woorden", "Eenvoudig gebruikt gewone woorden, zoals potjes. Expert gebruikt de woorden van een boekhouder, zoals rekeningen en journaal. De cijfers blijven gelijk.", "WeergaveEenvoudig"),
            ],
            [
                new("Hoe maak ik een back-up?", "Kies Bestand en dan Back-up maken. Bewaar het bestand ergens anders dan op deze computer, bijvoorbeeld op een USB-stick. Doe dat na elke aangifte."),
                new("Ik ben mijn wachtwoord vergeten.", "Kies bij het openen Wachtwoord vergeten en vul de herstelsleutel in die u kreeg bij het aanmaken. Zonder wachtwoord én zonder herstelsleutel kan niemand erbij, ook de maker van de app niet."),
            ]),
    ];

    public static Hulponderwerp? Zoek(string sleutel) => Onderwerpen.FirstOrDefault(o => o.Sleutel == sleutel);

    /// <summary>Vult de namen tussen accolades in, in de woorden van de gekozen weergave.</summary>
    /// <remarks>Van een knop vallen de toegangstoets (_) en de puntjes erachter weg.</remarks>
    public static string Vul(string tekst, Func<string, string> woord) =>
        Plaats().Replace(tekst, m => woord(m.Groups[1].Value).Replace("_", string.Empty, StringComparison.Ordinal).TrimEnd('…'));

    /// <summary>De handleiding (docs/HANDLEIDING.md), in de woorden van Eenvoudig, de standaard (besluit 57).</summary>
    public static string AlsMarkdown()
    {
        static string V(string tekst) => Vul(tekst, s => Woordenlijst.Zoek(s).Eenvoudig);
        var boek = new StringBuilder();
        boek.Append("# Handleiding BTW-Boeker\n\nVoor wie eens per kwartaal de btw van een vakantiehuisje doet en geen boekhouder is. Dezelfde tekst staat in de app: druk op F1.\n\n");
        boek.Append("*Dit bestand wordt gemaakt uit `Hulpboek.cs`; pas de tekst daar aan. De uitleg over belastingen is algemeen. Twijfelt u, vraag het dan aan de Belastingdienst of uw boekhouder.*\n");
        foreach (var onderwerp in Onderwerpen)
        {
            boek.Append(CultureInfo.InvariantCulture, $"\n## {V(onderwerp.Titel)}\n\n{V(onderwerp.Inleiding)}\n\n");
            var genummerd = onderwerp.Sleutel is not (Voorbeelden or Btwregels or Begrippen);
            for (var i = 0; i < onderwerp.Stappen.Count; i++)
            {
                boek.Append(CultureInfo.InvariantCulture, $"{(genummerd ? $"{i + 1}." : "-")} **{V(onderwerp.Stappen[i].Titel)}.** {V(onderwerp.Stappen[i].Tekst)}\n");
            }

            foreach (var vraag in onderwerp.Vragen)
            {
                boek.Append(CultureInfo.InvariantCulture, $"\n**{V(vraag.Vraag)}** {V(vraag.Antwoord)}\n");
            }
        }

        return boek.ToString();
    }

    [GeneratedRegex(@"\{([A-Za-z.]+)\}")]
    private static partial Regex Plaats();
}
