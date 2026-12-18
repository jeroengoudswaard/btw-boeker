using System.Globalization;
using BtwBoeker.Application.Database;
using BtwBoeker.Domain.Administraties;
using BtwBoeker.Domain.Financien;
using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.Application.Boekhouding;

/// <summary>
/// Boekhouding per administratie: posten (concept, boeken, tegenboeken), rekeningschema, jaarafsluiting en het eenmalig
/// inrichten. Ingrijpende stappen (inrichten, afsluiten) beginnen met een back-up.
/// </summary>
public sealed class BoekhoudingDienst(IDatabaseSessie sessie, TimeProvider tijd)
{
    private IBoekhoudingRepository Repository => sessie.Boekhouding;

    private DateTime NuUtc => tijd.GetUtcNow().UtcDateTime;

    public Task<BoekhoudingStand> LaadAsync(AdministratieSoort administratie, CancellationToken annulering = default) =>
        Repository.LaadAsync(administratie, annulering);

    /// <summary>Maakt Memoriaal en het lopende boekjaar aan voor een lege administratie.</summary>
    public Task RichtInAsync(AdministratieSoort administratie, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            var wijziging = new BoekhoudingWijziging<bool>(true);
            if (!stand.Dagboeken.Any(d => d.Soort == DagboekSoort.Memoriaal))
            {
                wijziging.Toevoegen.Add(new Dagboek(administratie, DagboekSoort.Memoriaal, "MEM", "Memoriaal", null));
            }

            var jaar = tijd.GetLocalNow().Year;
            if (stand.Boekjaar(jaar) is null)
            {
                wijziging.Toevoegen.Add(new Boekjaar(administratie, jaar));
            }

            return wijziging;
        }, annulering);

    /// <summary>
    /// Besluit 56: richt een lege administratie in voor een vakantiehuis (<see cref="Vakantiehuis"/>), zonder vragen. In januari
    /// is ook het vorige jaar open, want dan moet de aangifte over het laatste tijdvak nog.
    /// </summary>
    public async Task RichtVakantiehuisInAsync(AdministratieSoort administratie, CancellationToken annulering = default)
    {
        var nu = tijd.GetLocalNow();
        var beginjaar = nu.Month == 1 ? nu.Year - 1 : nu.Year;
        var voorstel = Rekeningsjablonen.Voorstel(Rekeningsjablonen.Rekeningen(Vakantiehuis.Sjabloon), beginjaar) with { MetVerkoopboek = false };
        await ImporteerAsync(administratie, voorstel, annulering: annulering).ConfigureAwait(false);
        if (beginjaar != nu.Year)
        {
            await OpenBoekjaarAsync(administratie, nu.Year, annulering).ConfigureAwait(false);
        }
    }

    /// <summary>Opent een (nieuw) boekjaar, bijvoorbeeld om alvast in het volgende jaar te boeken.</summary>
    public Task OpenBoekjaarAsync(AdministratieSoort administratie, int jaar, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            if (stand.Boekjaar(jaar) is not null)
            {
                throw new InvalidOperationException($"Boekjaar {Jaartekst(jaar)} bestaat al.");
            }

            var wijziging = new BoekhoudingWijziging<bool>(true);
            wijziging.Toevoegen.Add(new Boekjaar(administratie, jaar));
            return wijziging;
        }, annulering);

    public Task<Guid> BewaarConceptAsync(AdministratieSoort administratie, PostInvoer invoer, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            var (post, nieuw) = MaakOfWijzig(stand, administratie, invoer);
            var wijziging = new BoekhoudingWijziging<Guid>(post.Id);
            if (nieuw)
            {
                wijziging.Toevoegen.Add(post);
            }

            return wijziging;
        }, annulering);

    /// <summary>Slaat de post op en boekt hem. Geeft het nummer, bijvoorbeeld <c>MEM-2026-0001</c>.</summary>
    /// <exception cref="InvalidOperationException">De post klopt niet of het boekjaar is niet open.</exception>
    public Task<string> BoekAsync(AdministratieSoort administratie, PostInvoer invoer, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            var (post, nieuw) = MaakOfWijzig(stand, administratie, invoer);
            post.Boek(VolgendNummer(stand, post), NuUtc);
            var wijziging = new BoekhoudingWijziging<string>(post.Nummer);
            if (nieuw)
            {
                wijziging.Toevoegen.Add(post);
            }

            return wijziging;
        }, annulering);

    public Task VerwijderConceptAsync(AdministratieSoort administratie, Guid postId, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            var post = Post(stand, postId);
            if (post.IsGeboekt)
            {
                throw new InvalidOperationException("Een geboekte post kan niet worden verwijderd; maak een tegenboeking.");
            }

            // De banktransactie gaat terug naar de werkvoorraad.
            stand.MutatieVan(post.Id)?.Ontkoppel();
            var wijziging = new BoekhoudingWijziging<bool>(true);
            wijziging.Verwijderen.Add(post);
            return wijziging;
        }, annulering);

    /// <summary>Boekt het spiegelbeeld van een geboekte post op <paramref name="datum"/>.</summary>
    public Task<string> TegenboekAsync(AdministratieSoort administratie, Guid postId, DateOnly datum, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            ControleerOpenJaar(stand, datum);
            var tegen = Post(stand, postId).MaakTegenboeking(datum);
            stand.MutatieVan(postId)?.Ontkoppel();
            tegen.Boek(VolgendNummer(stand, tegen), NuUtc);
            var wijziging = new BoekhoudingWijziging<string>(tegen.Nummer);
            wijziging.Toevoegen.Add(tegen);
            return wijziging;
        }, annulering);

    /// <exception cref="ArgumentException">Nummer bestaat al of ongeldige invoer.</exception>
    /// <exception cref="InvalidOperationException">Soort wijzigen terwijl er al geboekt is op de rekening.</exception>
    public Task<int> BewaarRekeningAsync(AdministratieSoort administratie, RekeningInvoer invoer, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            ArgumentNullException.ThrowIfNull(invoer);
            if (stand.Rekeningen.Any(r => r.Nummer == invoer.Nummer && r.Id != invoer.Id))
            {
                throw new ArgumentException($"Rekeningnummer {invoer.Nummer} bestaat al.", nameof(invoer));
            }

            var rubriek = invoer.RubriekId is { } rid ? stand.Rubrieken.Single(r => r.Id == rid) : null;
            Grootboekrekening rekening = null!;
            var wijziging = new BoekhoudingWijziging<int>(0) { WaardeNaOpslaan = () => rekening.Id };
            if (invoer.Id is { } id)
            {
                rekening = stand.Rekeningen.Single(r => r.Id == id);
                if (rekening.Nummer != invoer.Nummer)
                {
                    throw new ArgumentException("Het nummer van een bestaande rekening kan niet worden gewijzigd.", nameof(invoer));
                }

                if (rekening.Soort != invoer.Soort && HeeftBoekingen(stand, rekening))
                {
                    throw new InvalidOperationException($"Op rekening {rekening} is al geboekt; de soort kan niet meer worden gewijzigd.");
                }

                rekening.Wijzig(invoer.Naam, rubriek, invoer.Soort);
            }
            else
            {
                rekening = new Grootboekrekening(administratie, invoer.Nummer, invoer.Naam, invoer.Soort, rubriek);
                wijziging.Toevoegen.Add(rekening);
            }

            ControleerBtwrol(stand, rekening, invoer.Rol);
            if (invoer.Rol != RekeningRol.Geen)
            {
                foreach (var ander in stand.Rekeningen.Where(r => r.Rol == invoer.Rol && !ReferenceEquals(r, rekening)))
                {
                    ander.WijzigRol(RekeningRol.Geen);
                }
            }

            rekening.WijzigRol(invoer.Rol);
            if (invoer.Kant is { } kant && rekening.Soort == RekeningSoort.Resultaat)
            {
                rekening.WijzigKant(kant);
            }

            if (invoer.IsActief)
            {
                rekening.Activeer();
            }
            else
            {
                rekening.Deactiveer();
            }

            if (invoer.Rol == RekeningRol.Kas && !stand.Dagboeken.Any(d => d.Soort == DagboekSoort.Kas))
            {
                wijziging.Toevoegen.Add(new Dagboek(administratie, DagboekSoort.Kas, "KAS", "Kas", rekening));
            }

            return wijziging;
        }, annulering);

    /// <summary>
    /// Een btw-rol blijft bij de rekening zodra er btw op is geboekt: de rol bepaalt of een regel het btw-bedrag is, dus
    /// verhuizen zou eerdere aangiften veranderen.
    /// </summary>
    private static void ControleerBtwrol(BoekhoudingStand stand, Grootboekrekening rekening, RekeningRol nieuw)
    {
        static bool IsBtwrol(RekeningRol rol) => rol is RekeningRol.TeBetalenBtw or RekeningRol.Voorbelasting;
        var verliest = stand.Rekeningen.Where(r => IsBtwrol(r.Rol) && (ReferenceEquals(r, rekening) ? nieuw != r.Rol : nieuw == r.Rol));
        if (verliest.FirstOrDefault(r => stand.Posten.Any(p => p.Regels.Any(g => g.Btw.HeeftBtw && (ReferenceEquals(g.Rekening, r) || (r.Id != 0 && g.Rekening.Id == r.Id))))) is { } bezet)
        {
            throw new InvalidOperationException($"Op {bezet} staat al btw; de rol kan daarom niet meer naar een andere rekening. Zo blijven eerdere aangiften kloppen.");
        }
    }

    /// <summary>
    /// Besluit 52: zorgt dat er voor elke rol een rekening is. Alleen op verzoek van de gebruiker (besluit 46): een rekening met
    /// precies die naam krijgt de rol, anders komt er een nieuwe balansrekening op het eerste vrije nummer.
    /// </summary>
    public Task ZorgVoorRekeningenAsync(AdministratieSoort administratie, IReadOnlyCollection<RekeningRol> rollen, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            ArgumentNullException.ThrowIfNull(rollen);
            var wijziging = new BoekhoudingWijziging<bool>(true);
            var bezet = stand.Rekeningen.Select(r => r.Nummer).ToHashSet();
            foreach (var rol in rollen.Where(rol => !stand.Rekeningen.Any(r => r.Rol == rol && r.IsActief)))
            {
                var (nummer, naam) = rol switch
                {
                    RekeningRol.Debiteuren => (1300, "Debiteuren"),
                    RekeningRol.TeBetalenBtw => (1500, "Te betalen btw"),
                    RekeningRol.Voorbelasting => (1510, "Voorbelasting"),
                    RekeningRol.Crediteuren => (1600, "Crediteuren"),
                    RekeningRol.Prive => (650, "Privé"),
                    _ => throw new ArgumentOutOfRangeException(nameof(rollen), rol, "Voor deze rol maakt de app geen rekening."),
                };
                // Een rol hoort bij één rekening, dus een inactieve voorganger geeft hem af. Niet bij btw: daar bepaalt de rol ook
                // voor oude boekingen wat een btw-bedrag is.
                foreach (var inactief in stand.Rekeningen.Where(r => r.Rol == rol && rol is not (RekeningRol.TeBetalenBtw or RekeningRol.Voorbelasting)))
                {
                    inactief.WijzigRol(RekeningRol.Geen);
                }

                if (stand.Rekeningen.FirstOrDefault(r => r.IsActief && r.Soort == RekeningSoort.Balans && r.Rol == RekeningRol.Geen
                        && string.Equals(r.Naam, naam, StringComparison.OrdinalIgnoreCase)) is { } bestaand)
                {
                    bestaand.WijzigRol(rol);
                    continue;
                }

                while (!bezet.Add(nummer))
                {
                    nummer++;
                }

                wijziging.Toevoegen.Add(new Grootboekrekening(administratie, nummer, naam, RekeningSoort.Balans, null, rol));
            }

            return wijziging;
        }, annulering);

    /// <summary>
    /// Besluit 52: bewaart een boeking in gewone woorden als concept en geeft het Id. De rekeningen die ervoor nodig zijn (btw,
    /// debiteuren, crediteuren) komen er vanzelf bij als ze nog ontbreken.
    /// </summary>
    /// <param name="administratie">De administratie.</param>
    /// <param name="boeking">De boeking in gewone woorden.</param>
    /// <param name="bijlageId">De bon bij deze boeking; die wordt in dezelfde opslag gekoppeld. Is hij weg, dan komt er een boeking zonder bon.</param>
    /// <param name="annulering">Annulering.</param>
    public async Task<Guid> BewaarEenvoudigAsync(AdministratieSoort administratie, EenvoudigeBoeking boeking, Guid? bijlageId = null, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(boeking);
        await ZorgVoorRekeningenAsync(administratie, boeking.Rollen, annulering).ConfigureAwait(false);
        return await Repository.PasToeAsync(administratie, stand =>
        {
            var (post, _) = MaakOfWijzig(stand, administratie, boeking.Maak(stand));
            stand.Bijlagen.FirstOrDefault(b => b.Id == bijlageId)?.KoppelAan(post.Id);
            var wijziging = new BoekhoudingWijziging<Guid>(post.Id);
            wijziging.Toevoegen.Add(post);
            return wijziging;
        }, annulering).ConfigureAwait(false);
    }

    /// <summary>Besluit 51: onthoudt dat de gebruiker de btw van dit tijdvak heeft aangegeven, met het bedrag van nu.</summary>
    /// <exception cref="InvalidOperationException">Het tijdvak loopt nog.</exception>
    public Task MarkeerAangegevenAsync(AdministratieSoort administratie, Domain.Financien.Btw.Btwtijdvak tijdvak, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            if (tijdvak.Tot >= DateOnly.FromDateTime(tijd.GetLocalNow().DateTime))
            {
                throw new InvalidOperationException($"Het tijdvak {tijdvak.Naam} is nog niet voorbij.");
            }

            var wijziging = new BoekhoudingWijziging<bool>(true);
            wijziging.Verwijderen.AddRange(stand.AangegevenTijdvakken.Where(a => a.Tijdvak == tijdvak));
            var aangifte = Btwaangifterekenaar.Bereken(stand, tijdvak);
            wijziging.Toevoegen.Add(new Domain.Financien.Btw.AangegevenTijdvak(administratie, tijdvak, aangifte.TeBetalen, aangifte.TeBetalenEuro, NuUtc));
            return wijziging;
        }, annulering);

    /// <summary>Haalt de markering weg: het tijdvak staat weer open.</summary>
    public Task HeropenAangifteAsync(AdministratieSoort administratie, Domain.Financien.Btw.Btwtijdvak tijdvak, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            var wijziging = new BoekhoudingWijziging<bool>(true);
            wijziging.Verwijderen.AddRange(stand.AangegevenTijdvakken.Where(a => a.Tijdvak == tijdvak));
            return wijziging;
        }, annulering);

    public Task BewaarRubriekAsync(AdministratieSoort administratie, RubriekInvoer invoer, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            ArgumentNullException.ThrowIfNull(invoer);
            var wijziging = new BoekhoudingWijziging<bool>(true);
            if (invoer.Id is { } id)
            {
                stand.Rubrieken.Single(r => r.Id == id).Wijzig(invoer.Naam, invoer.Volgorde);
            }
            else
            {
                wijziging.Toevoegen.Add(new Rubriek(administratie, invoer.Naam, invoer.Volgorde));
            }

            return wijziging;
        }, annulering);

    /// <summary>
    /// Sluit het boekjaar af: resultaat naar de reserve (afsluitpost), jaar vergrendelen en de openingsbalans van het
    /// volgende jaar maken. Geeft het resultaat (positief = overschot).
    /// </summary>
    /// <exception cref="InvalidOperationException">Er zijn nog concepten, er is geen reserverekening of het jaar is niet open.</exception>
    public async Task<Bedrag> SluitBoekjaarAsync(AdministratieSoort administratie, int jaar, CancellationToken annulering = default)
    {
        var vooraf = await Repository.LaadAsync(administratie, annulering).ConfigureAwait(false);
        ControleerAfsluiten(vooraf, jaar);
        await sessie.MaakBackupAsync(BackupPad("afsluiting-" + administratie.ToString().ToLowerInvariant() + "-" + Jaartekst(jaar)), annulering)
            .ConfigureAwait(false);

        return await Repository.PasToeAsync(administratie, stand =>
        {
            ControleerAfsluiten(stand, jaar);
            var reserve = stand.Rekeningen.Single(r => r.Rol == RekeningRol.Reserve);
            var memoriaal = Memoriaal(stand);
            var saldi = Grootboek.Saldibalans(stand, jaar).Regels.Where(r => r.Rekening.Soort == RekeningSoort.Resultaat && r.Saldo != 0).ToList();
            var resultaat = -saldi.Sum(r => r.Saldo);
            var wijziging = new BoekhoudingWijziging<Bedrag>(new Bedrag(resultaat));

            var toegevoegdePosten = new List<Journaalpost>();
            if (saldi.Count > 0)
            {
                var afsluiting = new Journaalpost(administratie, memoriaal, new DateOnly(jaar, 12, 31), $"Afsluiting boekjaar {Jaartekst(jaar)}", PostSoort.Afsluiting);
                var regels = saldi.Select(s => new RegelInvoer(s.Rekening, null, s.Saldo < 0 ? new Bedrag(-s.Saldo) : Bedrag.Nul, s.Saldo > 0 ? new Bedrag(s.Saldo) : Bedrag.Nul)).ToList();
                if (resultaat != 0)
                {
                    regels.Add(new RegelInvoer(reserve, "Resultaat " + Jaartekst(jaar), resultaat < 0 ? new Bedrag(-resultaat) : Bedrag.Nul, resultaat > 0 ? new Bedrag(resultaat) : Bedrag.Nul));
                }

                afsluiting.Wijzig(memoriaal, afsluiting.Datum, afsluiting.Omschrijving, regels);
                afsluiting.Boek(VolgendNummer(stand, afsluiting), NuUtc);
                toegevoegdePosten.Add(afsluiting);
                wijziging.Toevoegen.Add(afsluiting);
            }

            stand.Boekjaar(jaar)!.Sluit(NuUtc);
            if (stand.Boekjaar(jaar + 1) is null)
            {
                wijziging.Toevoegen.Add(new Boekjaar(administratie, jaar + 1));
            }

            var naAfsluiting = stand with { Posten = [.. stand.Posten, .. toegevoegdePosten] };
            var balans = Grootboek.Saldibalans(naAfsluiting, jaar).Regels.Where(r => r.Rekening.Soort == RekeningSoort.Balans && r.Saldo != 0).ToList();
            if (balans.Count > 0)
            {
                var opening = new Journaalpost(administratie, memoriaal, new DateOnly(jaar + 1, 1, 1), $"Openingsbalans {Jaartekst(jaar + 1)}", PostSoort.Openingsbalans);
                opening.Wijzig(memoriaal, opening.Datum, opening.Omschrijving,
                    balans.Select(b => new RegelInvoer(b.Rekening, null, b.Saldo > 0 ? new Bedrag(b.Saldo) : Bedrag.Nul, b.Saldo < 0 ? new Bedrag(-b.Saldo) : Bedrag.Nul)));
                opening.Boek(VolgendNummer(naAfsluiting, opening), NuUtc);
                wijziging.Toevoegen.Add(opening);
            }

            return wijziging;
        }, annulering).ConfigureAwait(false);
    }

    /// <summary>Heropent een afgesloten jaar: verwijdert de afsluitpost en de openingsbalans van het volgende jaar.</summary>
    public Task HeropenBoekjaarAsync(AdministratieSoort administratie, int jaar, CancellationToken annulering = default) =>
        Repository.PasToeAsync(administratie, stand =>
        {
            var boekjaar = stand.Boekjaar(jaar) ?? throw new InvalidOperationException($"Boekjaar {Jaartekst(jaar)} bestaat niet.");
            if (boekjaar.IsOpen)
            {
                throw new InvalidOperationException($"Boekjaar {Jaartekst(jaar)} is niet afgesloten.");
            }

            if (stand.Boekjaar(jaar + 1) is { IsOpen: false })
            {
                throw new InvalidOperationException($"Heropen eerst boekjaar {Jaartekst(jaar + 1)}.");
            }

            var wijziging = new BoekhoudingWijziging<bool>(true);
            wijziging.Verwijderen.AddRange(stand.Posten.Where(p =>
                (p.Soort == PostSoort.Afsluiting && p.Datum.Year == jaar) || (p.Soort == PostSoort.Openingsbalans && p.Datum.Year == jaar + 1)));
            boekjaar.Heropen();
            return wijziging;
        }, annulering);

    /// <summary>
    /// Richt een lege administratie in volgens een voorstel (sjabloon of, in stap 2b, een XAF-bestand): rubrieken,
    /// rekeningen, dagboeken, het beginjaar en de openingsbalans. Een verschil in de beginbalans wordt geweigerd, tenzij
    /// de gebruiker bewust <paramref name="verschil"/> kiest.
    /// </summary>
    /// <exception cref="InvalidOperationException">Al ingericht, of niet in evenwicht zonder (geldige) verschilrekening.</exception>
    public async Task ImporteerAsync(
        AdministratieSoort administratie, Inrichtvoorstel voorstel, VerschilKeuze? verschil = null, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(voorstel);
        if (!voorstel.IsInEvenwicht && verschil is null)
        {
            throw new InvalidOperationException("De beginbalans is niet in evenwicht; er is niets geïmporteerd.");
        }

        if (verschil is not null
            && voorstel.Rekeningen.FirstOrDefault(r => r.Nummer == verschil.Nummer && !r.Overslaan) is { Soort: not RekeningSoort.Balans })
        {
            throw new InvalidOperationException("Het verschil kan alleen op een balansrekening (tussenrekening) worden geboekt.");
        }

        var vooraf = await Repository.LaadAsync(administratie, annulering).ConfigureAwait(false);
        if (vooraf.IsIngericht || vooraf.Posten.Count > 0)
        {
            throw new InvalidOperationException("Deze administratie heeft al een rekeningschema; inrichten kan maar één keer.");
        }

        await sessie.MaakBackupAsync(BackupPad("boekhouding-import"), annulering).ConfigureAwait(false);
        await Repository.PasToeAsync(administratie, stand =>
        {
            if (stand.IsIngericht)
            {
                throw new InvalidOperationException("Deze administratie heeft al een rekeningschema.");
            }

            var wijziging = new BoekhoudingWijziging<bool>(true);
            var rubrieken = new Dictionary<string, Rubriek>(StringComparer.Ordinal);
            foreach (var naam in voorstel.Rekeningen.Where(r => !r.Overslaan && r.Rubriek is not null).Select(r => r.Rubriek!).Distinct())
            {
                var rubriek = new Rubriek(administratie, naam, rubrieken.Count + 1);
                rubrieken[naam] = rubriek;
                wijziging.Toevoegen.Add(rubriek);
            }

            var rekeningen = new List<(Inrichtrekening Bron, Grootboekrekening Rekening)>();
            foreach (var bron in voorstel.Rekeningen.Where(r => !r.Overslaan))
            {
                var rekening = new Grootboekrekening(administratie, bron.Nummer, bron.Naam, bron.Soort,
                    bron.Rubriek is null ? null : rubrieken[bron.Rubriek], bron.Rol);
                if (bron.VoorgesteldeKant is { } kant)
                {
                    rekening.WijzigKant(kant);
                }

                rekeningen.Add((bron, rekening));
                wijziging.Toevoegen.Add(rekening);
            }

            var memoriaal = stand.Dagboeken.FirstOrDefault(d => d.Soort == DagboekSoort.Memoriaal)
                ?? new Dagboek(administratie, DagboekSoort.Memoriaal, "MEM", "Memoriaal", null);
            if (!stand.Dagboeken.Contains(memoriaal))
            {
                wijziging.Toevoegen.Add(memoriaal);
            }

            if (rekeningen.Find(r => r.Rekening.Rol == RekeningRol.Kas) is { Rekening: { } kas } && !stand.Dagboeken.Any(d => d.Soort == DagboekSoort.Kas))
            {
                wijziging.Toevoegen.Add(new Dagboek(administratie, DagboekSoort.Kas, "KAS", "Kas", kas));
            }

            if (voorstel.MetVerkoopboek && !stand.Dagboeken.Any(d => d.Soort == DagboekSoort.Verkoop))
            {
                wijziging.Toevoegen.Add(new Dagboek(administratie, DagboekSoort.Verkoop, "VRK", "Verkoop", null));
            }

            if (stand.Boekjaar(voorstel.Beginjaar) is null)
            {
                wijziging.Toevoegen.Add(new Boekjaar(administratie, voorstel.Beginjaar));
            }

            Grootboekrekening? verschilrekening = null;
            if (!voorstel.IsInEvenwicht)
            {
                verschilrekening = rekeningen.Find(r => r.Rekening.Nummer == verschil!.Nummer).Rekening;
                if (verschilrekening is null)
                {
                    verschilrekening = new Grootboekrekening(administratie, verschil!.Nummer, verschil.Naam, RekeningSoort.Balans, null);
                    wijziging.Toevoegen.Add(verschilrekening);
                }
            }

            var saldi = rekeningen.Where(r => r.Bron.Debet != r.Bron.Credit).ToList();
            if (saldi.Count > 0)
            {
                var opening = new Journaalpost(administratie, memoriaal, new DateOnly(voorstel.Beginjaar, 1, 1),
                    $"Openingsbalans {Jaartekst(voorstel.Beginjaar)} ({voorstel.Herkomst})", PostSoort.Openingsbalans);
                var regels = saldi.Select(s =>
                {
                    var saldo = s.Bron.Debet.Centen - s.Bron.Credit.Centen;
                    return new RegelInvoer(s.Rekening, null, saldo > 0 ? new Bedrag(saldo) : Bedrag.Nul, saldo < 0 ? new Bedrag(-saldo) : Bedrag.Nul);
                }).ToList();
                if (verschilrekening is not null)
                {
                    var verschilbedrag = voorstel.TotaalDebet.Centen - voorstel.TotaalCredit.Centen;
                    regels.Add(new RegelInvoer(verschilrekening, $"Onverklaard verschil in de beginbalans, {voorstel.Herkomst} (te onderzoeken)",
                        verschilbedrag < 0 ? new Bedrag(-verschilbedrag) : Bedrag.Nul, verschilbedrag > 0 ? new Bedrag(verschilbedrag) : Bedrag.Nul));
                }

                opening.Wijzig(memoriaal, opening.Datum, opening.Omschrijving, regels);
                opening.Boek(1, NuUtc);
                wijziging.Toevoegen.Add(opening);
            }

            return wijziging;
        }, annulering).ConfigureAwait(false);
    }

    private static string Jaartekst(int jaar) => jaar.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static (Journaalpost Post, bool Nieuw) MaakOfWijzig(BoekhoudingStand stand, AdministratieSoort administratie, PostInvoer invoer)
    {
        ArgumentNullException.ThrowIfNull(invoer);
        ControleerOpenJaar(stand, invoer.Datum);
        var dagboek = stand.Dagboeken.SingleOrDefault(d => d.Id == invoer.DagboekId) ?? throw new InvalidOperationException("Het dagboek bestaat niet.");
        var regels = invoer.Regels.Select(r => new RegelInvoer(
            stand.Rekeningen.SingleOrDefault(g => g.Id == r.RekeningId) ?? throw new InvalidOperationException("Een rekening bestaat niet."),
            r.Omschrijving, r.Debet, r.Credit, r.Btw)).ToList();

        if (invoer.Id is { } id)
        {
            var bestaand = Post(stand, id);
            if (stand.MutatieVan(id) is { } mutatie)
            {
                if (!ReferenceEquals(dagboek, mutatie.Dagboek) && dagboek.Id != mutatie.Dagboek.Id)
                {
                    throw new InvalidOperationException($"Deze post hoort bij een banktransactie en blijft in dagboek {mutatie.Dagboek.Naam}.");
                }

                // De bankregel staat vast; eerst op een proefpost controleren, zodat de post zelf ongewijzigd blijft.
                var proef = new Journaalpost(administratie, dagboek, invoer.Datum, invoer.Omschrijving);
                proef.Wijzig(dagboek, invoer.Datum, invoer.Omschrijving, regels);
                if (mutatie.ControleerBankregel(proef) is { } fout)
                {
                    throw new InvalidOperationException(fout);
                }
            }

            bestaand.Wijzig(dagboek, invoer.Datum, invoer.Omschrijving, regels);
            return (bestaand, false);
        }

        if (dagboek.Soort == DagboekSoort.Bank)
        {
            throw new InvalidOperationException("Posten in een bankdagboek ontstaan uit het bankafschrift; gebruik Boekhouding › Bank.");
        }

        var post = new Journaalpost(administratie, dagboek, invoer.Datum, invoer.Omschrijving);
        post.Wijzig(dagboek, invoer.Datum, invoer.Omschrijving, regels);
        return (post, true);
    }

    private static Journaalpost Post(BoekhoudingStand stand, Guid id) =>
        stand.Posten.SingleOrDefault(p => p.Id == id) ?? throw new InvalidOperationException("De post bestaat niet meer.");

    internal static int VolgendNummer(BoekhoudingStand stand, Journaalpost post) =>
        stand.Posten
            .Where(p => p.IsGeboekt && p.Datum.Year == post.Datum.Year && (ReferenceEquals(p.Dagboek, post.Dagboek) || (p.Dagboek.Id != 0 && p.Dagboek.Id == post.Dagboek.Id)))
            .Select(p => p.Volgnummer ?? 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

    private static void ControleerOpenJaar(BoekhoudingStand stand, DateOnly datum)
    {
        var jaar = stand.Boekjaar(datum.Year);
        if (jaar is null)
        {
            throw new InvalidOperationException($"Boekjaar {Jaartekst(datum.Year)} bestaat niet. Open het eerst bij Boekjaren.");
        }

        if (!jaar.IsOpen)
        {
            throw new InvalidOperationException($"Boekjaar {Jaartekst(datum.Year)} is afgesloten.");
        }
    }

    private static void ControleerAfsluiten(BoekhoudingStand stand, int jaar)
    {
        // Besluit 40: dezelfde voorwaarden als de app toont (Afsluitcontrole).
        var controle = Afsluitcontrole.Voor(stand, jaar);
        if (!controle.KanAfsluiten)
        {
            throw new InvalidOperationException(controle.Reden(jaar));
        }

        _ = Memoriaal(stand);
    }

    private static Dagboek Memoriaal(BoekhoudingStand stand) =>
        stand.Dagboeken.FirstOrDefault(d => d.Soort == DagboekSoort.Memoriaal) ?? throw new InvalidOperationException("Het dagboek Memoriaal ontbreekt.");

    private static bool HeeftBoekingen(BoekhoudingStand stand, Grootboekrekening rekening) =>
        stand.Posten.Any(p => p.IsGeboekt && p.Regels.Any(r => Grootboek.ZelfdeRekening(r.Rekening, rekening)));

    private string BackupPad(string reden) => BackupPad(sessie, tijd, reden);

    internal static string BackupPad(IDatabaseSessie sessie, TimeProvider tijd, string reden) =>
        Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(sessie.Pad))!,
            $"{Path.GetFileNameWithoutExtension(sessie.Pad)}-voor-{reden}-{tijd.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.btwbackup");
}
