using BtwBoeker.App.ViewModels;
using BtwBoeker.Application.Hulp;
using BtwBoeker.Application.Instellingen;

namespace BtwBoeker.App.Tests;

/// <summary>Besluiten 36 en 54: het hulppaneel volgt de pagina en spreekt de woorden van de weergave.</summary>
public sealed class HulpViewModelTests
{
    private readonly Woordenboek _woorden = new();

    [Fact]
    public void F1_opent_de_hulp_bij_de_pagina_en_sluit_hem_weer()
    {
        var hulp = new HulpViewModel(_woorden);
        hulp.VolgPagina("Boekhouding.Bank");
        Assert.False(hulp.IsOpen);

        hulp.WisselCommand.Execute(null);
        Assert.True(hulp.IsOpen);
        Assert.Equal("Bank", hulp.Titel);

        hulp.VolgPagina("Boekhouding.Btw");
        Assert.Equal("Btw-aangifte", hulp.Titel);

        hulp.WisselCommand.Execute(null);
        Assert.False(hulp.IsOpen);
    }

    [Fact]
    public void In_eenvoudig_staan_er_gewone_woorden()
    {
        var hulp = new HulpViewModel(_woorden);
        hulp.VolgPagina("Boekhouding.Journaal");

        _woorden.Weergave = Weergavemodus.Eenvoudig;

        Assert.Equal("Alle boekingen", hulp.Titel);
    }

    [Fact]
    public void Een_algemeen_onderwerp_heeft_een_weg_terug()
    {
        var hulp = new HulpViewModel(_woorden);
        hulp.VolgPagina("Boekhouding.Bank");

        hulp.OpenCommand.Execute(Hulpboek.Voorbeelden);

        Assert.True(hulp.IsOpen);
        Assert.Equal("Hoe boek ik…", hulp.Titel);
        Assert.Equal("Boekhouding.Bank", hulp.Keuzes[0].Sleutel);
        hulp.OpenCommand.Execute(hulp.Keuzes[0].Sleutel);
        Assert.Equal("Bank", hulp.Titel);
    }

    [Fact]
    public void Aanwijzen_vraagt_het_venster_en_zegt_het_als_het_er_niet_staat()
    {
        var hulp = new HulpViewModel(_woorden);
        hulp.VolgPagina("Boekhouding.Bank");
        string? gevraagd = null;
        hulp.AanwijzenGevraagd += (_, id) =>
        {
            gevraagd = id;
            hulp.MeldNietZichtbaar();
        };

        hulp.AanwijzenCommand.Execute(hulp.Stappen.First(s => s.KanAanwijzen));

        Assert.Equal("BankInlezen", gevraagd);
        Assert.Contains("niet op het scherm", hulp.Melding, StringComparison.Ordinal);
    }
}
