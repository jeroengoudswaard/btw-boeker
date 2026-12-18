using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using BtwBoeker.App.ViewModels;

namespace BtwBoeker.App.Views;

/// <summary>Het hulppaneel; <i>Waar?</i> laat een element in het venster twee seconden oplichten.</summary>
public partial class HulpView : UserControl
{
    private static readonly TimeSpan Oplichttijd = TimeSpan.FromSeconds(2.5);

    public HulpView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is HulpViewModel oud)
            {
                oud.AanwijzenGevraagd -= Aanwijzen;
            }

            if (e.NewValue is HulpViewModel nieuw)
            {
                nieuw.AanwijzenGevraagd += Aanwijzen;
            }
        };
    }

    private void Aanwijzen(object? sender, string automationId)
    {
        if (Window.GetWindow(this) is not { } venster || Zoek(venster, automationId) is not { } element)
        {
            (DataContext as HulpViewModel)?.MeldNietZichtbaar();
            return;
        }

        element.BringIntoView();
        // Na het scrollen pas tekenen, anders staat de rand op de oude plek.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (AdornerLayer.GetAdornerLayer(element) is not { } laag)
            {
                return;
            }

            var rand = new Oplichtrand(element);
            laag.Add(rand);
            var klok = new DispatcherTimer(DispatcherPriority.Background) { Interval = Oplichttijd };
            klok.Tick += (_, _) =>
            {
                klok.Stop();
                laag.Remove(rand);
            };
            klok.Start();
        });
    }

    private static FrameworkElement? Zoek(DependencyObject bron, string automationId)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(bron); i++)
        {
            var kind = VisualTreeHelper.GetChild(bron, i);
            if (kind is FrameworkElement { IsVisible: true, ActualWidth: > 0 } element && AutomationProperties.GetAutomationId(element) == automationId)
            {
                return element;
            }

            if (Zoek(kind, automationId) is { } gevonden)
            {
                return gevonden;
            }
        }

        return null;
    }

    private sealed class Oplichtrand : Adorner
    {
        private readonly Pen _pen;

        public Oplichtrand(UIElement element)
            : base(element)
        {
            IsHitTestVisible = false;
            _pen = new Pen(TryFindResource("AccentFillColorDefaultBrush") as Brush ?? SystemColors.HighlightBrush, 3);
            _pen.Freeze();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            ArgumentNullException.ThrowIfNull(drawingContext);
            var vlak = new Rect(AdornedElement.RenderSize);
            vlak.Inflate(4, 4);
            drawingContext.DrawRoundedRectangle(null, _pen, vlak, 4, 4);
        }
    }
}
