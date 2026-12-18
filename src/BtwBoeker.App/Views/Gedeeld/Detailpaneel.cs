using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace BtwBoeker.App.Views.Gedeeld;

/// <summary>
/// UX-review stap 3 (besluit 38): het detail naast een lijst. Een kop met de titel en ✕ (<see cref="SluitOpdracht"/>), daaronder
/// de inhoud. Verschijnt alleen bij een selectie of <i>Nieuw</i>; voor schermlezers een groep met de naam van de kop.
/// </summary>
public sealed class Detailpaneel : HeaderedContentControl
{
    public static readonly DependencyProperty SluitOpdrachtProperty =
        DependencyProperty.Register(nameof(SluitOpdracht), typeof(ICommand), typeof(Detailpaneel));

    private const double GewoneBreedte = 440;

    /// <summary>Zoveel heeft de lijst nodig om leesbaar te blijven.</summary>
    private const double MinimaleLijst = 400;

    /// <summary>
    /// Besluit 55: past de lijst niet meer leesbaar naast het detail, dan neemt het detail de hele breedte; ✕ brengt de lijst terug.
    /// </summary>
    public Detailpaneel()
    {
        Loaded += (_, _) =>
        {
            if (Parent is FrameworkElement ouder)
            {
                ouder.SizeChanged -= PasBreedteAan;
                ouder.SizeChanged += PasBreedteAan;
                Meet(ouder);
            }
        };
    }

    private void PasBreedteAan(object sender, SizeChangedEventArgs e) => Meet((FrameworkElement)sender);

    private void Meet(FrameworkElement ouder)
    {
        var isSmal = ouder.ActualWidth > 0 && ouder.ActualWidth < GewoneBreedte + MinimaleLijst;
        Margin = new Thickness(isSmal ? 0 : 16, 0, 0, 0);
        Width = isSmal ? ouder.ActualWidth : GewoneBreedte;
    }

    public ICommand? SluitOpdracht
    {
        get => (ICommand?)GetValue(SluitOpdrachtProperty);
        set => SetValue(SluitOpdrachtProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DetailpaneelPeer(this);

    private sealed class DetailpaneelPeer(Detailpaneel eigenaar) : FrameworkElementAutomationPeer(eigenaar)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(Detailpaneel);
    }
}
