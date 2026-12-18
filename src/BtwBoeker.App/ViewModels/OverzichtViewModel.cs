using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using BtwBoeker.Application.Inrichting;
using BtwBoeker.Application.Modules;

namespace BtwBoeker.App.ViewModels;

/// <summary>Een kerncijfer op Start: titel, bedrag en een korte toelichting.</summary>
public sealed record Kerncijferregel(string Titel, string Waarde, string Toelichting);

/// <summary>
/// Startpagina: zonder database de keuzes om te beginnen, met database de kerncijfers en de kaarten met werk.
/// </summary>
public sealed partial class OverzichtViewModel(ShellViewModel shell)
    : PaginaViewModel(ModuleCatalogus.Geef(ModuleSoort.Overzicht))
{
    public ShellViewModel Shell { get; } = shell;

    /// <summary>In de navigatie en de paginakop heet het overzicht "Start".</summary>
    public override string Titel => "Start";

    /// <summary>Al het werk dat er ligt; de navigatiebalk telt hiermee. Op Start zelf staat het stappenplan.</summary>
    public Verzameling<Startkaart> Kaarten { get; } = [];

    /// <summary>Besluit 52: de vijf stappen naar de aangifte, of <c>null</c> zolang de boekhouding niet is ingericht.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Plantitel), nameof(Plantekst))]
    public partial Stappenplan? Plan { get; set; }

    /// <summary>Onder de titel: het tijdvak en hoe het ervoor staat, zodat de stappen zelf meteen in beeld zijn.</summary>
    public override string Omschrijving => Plan is null ? Module.Omschrijving : $"{Plantitel}. {Plantekst}";

    partial void OnPlanChanged(Stappenplan? value) => MeldKopGewijzigd();

    public string Plantitel => Plan is { } plan ? $"Btw {plan.Tijdvak.Naam}" : string.Empty;

    /// <summary>Eén zin die zegt hoe het ervoor staat.</summary>
    public string Plantekst => Plan switch
    {
        null => string.Empty,
        { } plan when plan.Stappen.FirstOrDefault(s => s.IsVolgende) is { } stap => $"Nu te doen: stap {stap.Nummer}, {stap.Titel.Split(':')[0].ToLowerInvariant()}.",
        _ => "Alles is bij. U hoeft nu niets te doen; nieuwe bonnen kunt u er alvast in slepen.",
    };

    /// <summary>De startwizard is nog niet af.</summary>
    [ObservableProperty]
    public partial Startkaart? Inrichtkaart { get; set; }

    /// <summary>Leeg zolang de boekhouding van de gekozen administratie niet is ingericht.</summary>
    public ObservableCollection<Kerncijferregel> Kerncijfers { get; } = [];

    public static IReadOnlyList<Kerncijferregel> Kerncijferregels(Kerncijfers cijfers, int jaar)
    {
        ArgumentNullException.ThrowIfNull(cijfers);
        if (!cijfers.HeeftBoekhouding)
        {
            return [];
        }

        var regels = cijfers.Bankrekeningen
            .Select(b => new Kerncijferregel(b.Naam, b.Saldo.ToString(),
                b.Datum is { } datum ? $"afschrift van {datum.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}" : "volgens het grootboek"))
            .ToList();
        regels.Add(new Kerncijferregel(string.Create(CultureInfo.InvariantCulture, $"Resultaat {jaar} t/m vandaag"), cijfers.Resultaat.ToString(),
            "alleen wat geboekt is"));
        return regels;
    }
}
