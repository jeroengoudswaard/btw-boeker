using System.Text.RegularExpressions;
using BtwBoeker.Application.Hulp;
using BtwBoeker.Application.Weergaven;

namespace BtwBoeker.Architectuur.Tests;

/// <summary>Besluiten 36 en 54: elk onderdeel heeft hulp, elk aangewezen element bestaat, en de handleiding loopt gelijk met de app.</summary>
public partial class HulpTests
{
    private static string Repositorymap()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "BtwBoeker.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De hoofdmap van de repository is niet gevonden.");
    }

    private static string AlleXaml() => string.Concat(
        Directory.EnumerateFiles(Path.Combine(Repositorymap(), "src", "BtwBoeker.App", "Views"), "*.xaml", SearchOption.AllDirectories).Select(File.ReadAllText));

    private static IEnumerable<string> Teksten() => Hulpboek.Onderwerpen.SelectMany(o =>
        new[] { o.Titel, o.Inleiding }.Concat(o.Stappen.SelectMany(s => new[] { s.Titel, s.Tekst })).Concat(o.Vragen.SelectMany(v => new[] { v.Vraag, v.Antwoord })));

    [Fact]
    public void Elk_onderdeel_van_de_app_heeft_hulp()
    {
        var onderdelen = SubtabId().Matches(AlleXaml()).Select(m => "Boekhouding." + m.Groups[1].Value).Concat(["Start", "Instellingen"]).ToList();

        Assert.Equal(12, onderdelen.Count);
        Assert.All(onderdelen, o => Assert.NotNull(Hulpboek.Zoek(o)));
        Assert.All(Hulpboek.Algemeen, s => Assert.NotNull(Hulpboek.Zoek(s)));
        Assert.Equal(Hulpboek.Onderwerpen.Count, Hulpboek.Onderwerpen.Select(o => o.Sleutel).Distinct().Count());
    }

    [Fact]
    public void Elk_aangewezen_element_bestaat()
    {
        var xaml = AlleXaml();

        Assert.All(Hulpboek.Onderwerpen.SelectMany(o => o.Stappen).Select(s => s.Aanwijzen).OfType<string>(),
            id => Assert.True(xaml.Contains($"AutomationProperties.AutomationId=\"{id}\"", StringComparison.Ordinal), id));
    }

    [Fact]
    public void De_namen_tussen_accolades_staan_in_de_woordenlijst() =>
        Assert.All(Teksten(), t => Assert.DoesNotContain('{', Hulpboek.Vul(t, s => Woordenlijst.Zoek(s).Eenvoudig)));

    /// <summary>Wat de hulp tussen hoofdletters noemt, moet zo op het scherm staan; anders zoekt de gebruiker iets wat er niet is.</summary>
    [Theory]
    [InlineData("Dit is privé")]
    [InlineData("Regel maken")]
    [InlineData("Boeking maken van deze bon")]
    [InlineData("Er is iets ingehouden")]
    [InlineData("Zelf debet en credit invullen")]
    [InlineData("Zo wordt het geboekt")]
    [InlineData("Uit eigen zak")]
    [InlineData("Ja, klopt")]
    [InlineData("Ook op de bon")]
    [InlineData("Bankafschrift inlezen")]
    [InlineData("Markeer als aangegeven")]
    public void Knoppen_in_de_hulp_bestaan_op_het_scherm(string naam)
    {
        Assert.Contains(Teksten(), t => t.Contains(naam, StringComparison.Ordinal));
        var app = AlleXaml() + string.Concat(Directory.EnumerateFiles(Path.Combine(Repositorymap(), "src", "BtwBoeker.App", "ViewModels"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains(naam, app.Replace("_", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    /// <summary>Zet <c>BTWBOEKER_HANDLEIDING</c> op 1 om docs/HANDLEIDING.md opnieuw te maken.</summary>
    [Fact]
    public void De_handleiding_loopt_gelijk_met_de_hulp_in_de_app()
    {
        var pad = Path.Combine(Repositorymap(), "docs", "HANDLEIDING.md");
        if (Environment.GetEnvironmentVariable("BTWBOEKER_HANDLEIDING") == "1")
        {
            File.WriteAllText(pad, Hulpboek.AlsMarkdown());
        }

        Assert.Equal(Hulpboek.AlsMarkdown(), File.ReadAllText(pad).ReplaceLineEndings("\n"));
    }

    [GeneratedRegex("<TabItem [^>]*AutomationProperties\\.AutomationId=\"Subtab(\\w+)\"")]
    private static partial Regex SubtabId();
}
