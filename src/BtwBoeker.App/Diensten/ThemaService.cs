using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using BtwBoeker.Application.Instellingen;

namespace BtwBoeker.App.Diensten;

public interface IThemaService
{
    void PasToe(Thema thema);
}

/// <summary>Schakelt het WPF Fluent-thema (Systeem volgt de Windows-instelling Licht/Donker).</summary>
internal sealed class WpfThemaService : IThemaService
{
    private const string Toelichtingkleur = "TextFillColorSecondaryBrush";
    private bool _volgtWindows;

    public void PasToe(Thema thema)
    {
        var app = System.Windows.Application.Current;
        app.ThemeMode = thema switch
        {
            Thema.Licht => ThemeMode.Light,
            Thema.Donker => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
        ZetToelichtingkleur(app);
        if (!_volgtWindows)
        {
            _volgtWindows = true;
            SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => ZetToelichtingkleur(app));
        }
    }

    /// <summary>
    /// Besluit 55: WPF tekent doorschijnende tekst veel lichter dan bedoeld (gemeten #A6A6A6, contrast 2,4). Een dekkende kleur
    /// maakt de toelichtingen leesbaar (ten minste 4,5, WCAG AA). Bij hoog contrast blijven de kleuren van Windows staan.
    /// </summary>
    private static void ZetToelichtingkleur(System.Windows.Application app)
    {
        app.Resources.Remove(Toelichtingkleur);
        if (SystemParameters.HighContrast || app.TryFindResource("TextFillColorPrimaryBrush") is not SolidColorBrush tekst)
        {
            return;
        }

        app.Resources[Toelichtingkleur] = Toelichting(isDonker: tekst.Color.R > 127);
    }

    internal static SolidColorBrush Toelichting(bool isDonker)
    {
        var kleur = new SolidColorBrush(isDonker ? Color.FromRgb(0xC8, 0xC8, 0xC8) : Color.FromRgb(0x5C, 0x5C, 0x5C));
        kleur.Freeze();
        return kleur;
    }
}
