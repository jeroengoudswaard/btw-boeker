using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BtwBoeker.Application.Hulp;

namespace BtwBoeker.App.ViewModels;

/// <summary>Eén stap in het hulppaneel, in de woorden van de gekozen weergave.</summary>
public sealed record Hulpregel(string Titel, string Tekst, string? Aanwijzen)
{
    public bool KanAanwijzen => Aanwijzen is not null;
}

/// <summary>Een algemeen onderwerp onderaan het paneel.</summary>
public sealed record Hulpkeuze(string Sleutel, string Titel);

/// <summary>
/// Besluiten 36 en 54: het hulppaneel rechts (F1 of ?). Het volgt de pagina; een algemeen onderwerp blijft staan tot de gebruiker een
/// andere pagina of een ander onderwerp kiest.
/// </summary>
public sealed partial class HulpViewModel : ObservableObject
{
    private readonly Woordenboek _woorden;
    private string _pagina = "Start";

    public HulpViewModel(Woordenboek woorden)
    {
        ArgumentNullException.ThrowIfNull(woorden);
        _woorden = woorden;
        Sleutel = _pagina;
        woorden.PropertyChanged += (_, _) => Meld();
    }

    /// <summary>Vraagt het venster om een element even te laten oplichten (AutomationId).</summary>
    public event EventHandler<string>? AanwijzenGevraagd;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string Sleutel { get; private set; }

    /// <summary>"Dit staat nu niet op het scherm": het element verschijnt pas als er iets te doen is.</summary>
    [ObservableProperty]
    public partial string? Melding { get; private set; }

    private Hulponderwerp Onderwerp => Hulpboek.Zoek(Sleutel) ?? Hulpboek.Zoek("Start")!;

    public string Titel => Vul(Onderwerp.Titel);

    public string Inleiding => Vul(Onderwerp.Inleiding);

    public IReadOnlyList<Hulpregel> Stappen => [.. Onderwerp.Stappen.Select(s => new Hulpregel(Vul(s.Titel), Vul(s.Tekst), s.Aanwijzen))];

    public IReadOnlyList<Hulpvraag> Vragen => [.. Onderwerp.Vragen.Select(v => new Hulpvraag(Vul(v.Vraag), Vul(v.Antwoord)))];

    public bool HeeftVragen => Onderwerp.Vragen.Count > 0;

    /// <summary>De algemene onderwerpen, en de weg terug naar de hulp bij de pagina.</summary>
    public IReadOnlyList<Hulpkeuze> Keuzes =>
    [
        .. Sleutel == _pagina ? Array.Empty<Hulpkeuze>() : [new Hulpkeuze(_pagina, "Terug naar de hulp bij deze pagina")],
        .. Hulpboek.Algemeen.Where(s => s != Sleutel).Select(s => new Hulpkeuze(s, Vul(Hulpboek.Zoek(s)!.Titel))),
    ];

    /// <summary>F1: openen bij deze pagina, of sluiten.</summary>
    [RelayCommand]
    private void Wissel()
    {
        Toon(_pagina);
        IsOpen = !IsOpen;
    }

    [RelayCommand]
    private void Sluit() => IsOpen = false;

    /// <summary>Opent een onderwerp, bijvoorbeeld vanuit het menu Help.</summary>
    [RelayCommand]
    private void Open(string? sleutel)
    {
        if (sleutel is not null)
        {
            Toon(sleutel);
            IsOpen = true;
        }
    }

    [RelayCommand]
    private void Aanwijzen(Hulpregel? regel)
    {
        Melding = null;
        if (regel?.Aanwijzen is { } id)
        {
            AanwijzenGevraagd?.Invoke(this, id);
        }
    }

    /// <summary>Het venster kon het element niet vinden: het staat er pas als er iets te doen is (besluit 40).</summary>
    public void MeldNietZichtbaar() => Melding = "Dit staat nu niet op het scherm. Het verschijnt zodra er iets te kiezen of te doen is.";

    internal void VolgPagina(string navigatiesleutel)
    {
        if (_pagina != navigatiesleutel)
        {
            _pagina = navigatiesleutel;
            Toon(navigatiesleutel);
        }
    }

    private void Toon(string sleutel)
    {
        Sleutel = Hulpboek.Zoek(sleutel) is null ? "Start" : sleutel;
        Melding = null;
        Meld();
    }

    private void Meld()
    {
        foreach (var naam in new[] { nameof(Titel), nameof(Inleiding), nameof(Stappen), nameof(Vragen), nameof(HeeftVragen), nameof(Keuzes) })
        {
            OnPropertyChanged(naam);
        }
    }

    private string Vul(string tekst) => Hulpboek.Vul(tekst, s => _woorden[s]);
}
