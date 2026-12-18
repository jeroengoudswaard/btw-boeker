using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace BtwBoeker.App.Views.Boekhouding;

/// <summary>Besluit 52: een boeking in gewone woorden; de opdrachten komen van de pagina Boekhouding.</summary>
public partial class EenvoudigeBoekingView : UserControl
{
    public static readonly DependencyProperty BewaarOpdrachtProperty = DependencyProperty.Register(nameof(BewaarOpdracht), typeof(ICommand), typeof(EenvoudigeBoekingView));
    public static readonly DependencyProperty ZelfOpdrachtProperty = DependencyProperty.Register(nameof(ZelfOpdracht), typeof(ICommand), typeof(EenvoudigeBoekingView));

    public EenvoudigeBoekingView()
    {
        InitializeComponent();
        // Meteen kunnen typen: het bedrag is het eerste wat op de bon staat.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => Bedragveld.Focus());
            }
        };
    }

    public ICommand? BewaarOpdracht
    {
        get => (ICommand?)GetValue(BewaarOpdrachtProperty);
        set => SetValue(BewaarOpdrachtProperty, value);
    }

    /// <summary>Naar de journaalpost met debet en credit.</summary>
    public ICommand? ZelfOpdracht
    {
        get => (ICommand?)GetValue(ZelfOpdrachtProperty);
        set => SetValue(ZelfOpdrachtProperty, value);
    }
}
