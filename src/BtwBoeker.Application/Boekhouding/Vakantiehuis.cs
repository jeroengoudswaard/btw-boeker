using BtwBoeker.Domain.Financien.Boekhouding;

namespace BtwBoeker.Application.Boekhouding;

/// <summary>
/// Besluit 56: de rekeningen voor een vakantiehuis, zodat een nieuwe administratie met één klik klaar is. Kort gehouden: de
/// btw-rekeningen, Debiteuren, Crediteuren en Privé maakt de app zelf als een boeking ze nodig heeft (besluit 52).
/// </summary>
public static class Vakantiehuis
{
    public static Rekeningsjabloon Sjabloon { get; } = new("Vakantiehuis", null, [],
    [
        new(100, "Inventaris", null, RekeningSoort.Balans),
        new(600, "Eigen vermogen", null, RekeningSoort.Balans, RekeningRol.Reserve),
        new(1100, "Bank", null, RekeningSoort.Balans),
        new(4000, "Parkkosten", null, RekeningSoort.Resultaat),
        new(4100, "Energie", null, RekeningSoort.Resultaat),
        new(4200, "Onderhoud", null, RekeningSoort.Resultaat),
        new(4300, "Schoonmaak", null, RekeningSoort.Resultaat),
        new(4400, "Commissie", null, RekeningSoort.Resultaat),
        new(4500, "Verzekering", null, RekeningSoort.Resultaat),
        new(4600, "Belastingen", null, RekeningSoort.Resultaat),
        new(4700, "Bankkosten", null, RekeningSoort.Resultaat),
        new(4900, "Overige kosten", null, RekeningSoort.Resultaat),
        new(8000, "Huuropbrengst", null, RekeningSoort.Resultaat),
    ]);
}
