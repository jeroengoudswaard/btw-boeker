using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using BtwBoeker.App.Converters;
using BtwBoeker.App.Diensten;
using BtwBoeker.App.ViewModels;
using BtwBoeker.Application.Boekhouding;
using BtwBoeker.Domain.Financien;

#pragma warning disable WPF0001 // ThemeMode is nog gemarkeerd als experimenteel; de app gebruikt hem ook.

namespace BtwBoeker.App.Tests.UI;

/// <summary>
/// Losse tekst volgt het thema (v0.23.1). In het donkere thema was tekst zonder eigen kleur in de onderdelen van de boekhouding
/// zwart, omdat het tabpaneel en de verborgen tabbladen de tekstkleur van het klassieke Windows-thema hielden. Alleen op Windows (WPF).
/// </summary>
public sealed class ThemakleurTests
{
    private const double MinimaalContrast = 4.5; // WCAG AA, besluit 55

    /// <summary>De paginakleur van het Fluent-thema, gemeten op de schermafbeeldingen.</summary>
    private static Kleur Achtergrond(bool isDonker) => Kleur.Parse(isDonker ? "#272727" : "#F9F9F9");

    private static double Contrast(Brush kwast, bool isDonker)
    {
        var kleur = Assert.IsType<SolidColorBrush>(kwast).Color;
        var achtergrond = Achtergrond(isDonker);
        byte Meng(byte voor, byte achter) => (byte)Math.Round(((voor * kleur.A) + (achter * (255 - kleur.A))) / 255.0);
        var zichtbaar = Kleur.Parse($"#{Meng(kleur.R, achtergrond.R):X2}{Meng(kleur.G, achtergrond.G):X2}{Meng(kleur.B, achtergrond.B):X2}");
        return zichtbaar.Contrastverhouding(achtergrond);
    }

    private static void MetThema(bool isDonker, Action<Window> controleer)
    {
        Exception? fout = null;
        var draad = new Thread(() =>
        {
            var venster = new Window
            {
                WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -10000, Top = -10000, Width = 600, Height = 400,
                ThemeMode = isDonker ? ThemeMode.Dark : ThemeMode.Light,
            };
            try
            {
                venster.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/BTW-Boeker;component/Views/Thema/FluentMica.xaml", UriKind.Absolute),
                });
                venster.Resources["TextFillColorSecondaryBrush"] = WpfThemaService.Toelichting(isDonker);
                controleer(venster);
            }
            catch (Exception ex)
            {
                fout = ex;
            }
            finally
            {
                venster.Close();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        draad.SetApartmentState(ApartmentState.STA);
        draad.Start();
        draad.Join();
        if (fout is not null)
        {
            throw new InvalidOperationException("Fout op de STA-thread.", fout);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Losse_tekst_in_een_onderdeel_van_de_boekhouding_is_leesbaar(bool isDonker) =>
        MetThema(isDonker, venster =>
        {
            // Ook een tabblad dat (nog) niet als gekozen is gemarkeerd: dat erft de kleur van het paneel.
            var gekozen = new TextBlock { Text = "Alles is verwerkt." };
            var nietGekozen = new TextBlock { Text = "⚠ 1 concept telt hier nog niet mee." };
            var paneel = new TabControl
            {
                Style = (Style)venster.FindResource("Onderdeelpaneel"),
                Items = { new TabItem { Content = new StackPanel { Children = { gekozen } } }, new TabItem { Content = new StackPanel { Children = { nietGekozen } } } },
            };
            venster.Content = paneel;
            foreach (TabItem tab in paneel.Items)
            {
                // WPF past deze stijl pas toe als de (verborgen) tabbladen worden aangemaakt, bijvoorbeeld door een schermlezer.
                tab.Style = paneel.ItemContainerStyle;
            }

            paneel.SelectedIndex = 0;
            venster.Show();
            venster.UpdateLayout();

            Assert.All([gekozen, nietGekozen], tekst =>
            {
                var contrast = Contrast(tekst.Foreground, isDonker);
                Assert.True(contrast >= MinimaalContrast, $"Contrast {contrast:0.0} met {tekst.Foreground}: {tekst.Text}");
            });
        });

    private static RapportTabel Tabel() => new("Balans 2026", "Vakantiehuis Voorbeeld", [new("Omschrijving", false), new("Bedrag", true)],
        [new RapportRij(["Bank", Bedrag.Nul], false, false)]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ondertitel_van_een_rapport_op_het_scherm_is_leesbaar(bool isDonker) =>
        MetThema(isDonker, venster =>
        {
            var document = (FlowDocument)new RapportNaarDocumentConverter().Convert(Tabel(), typeof(FlowDocument), null, System.Globalization.CultureInfo.InvariantCulture)!;
            venster.Content = new FlowDocumentScrollViewer { Document = document, IsToolBarVisible = false };
            venster.Show();
            venster.UpdateLayout();

            var ondertitel = document.Blocks.OfType<Paragraph>().ElementAt(1);
            var contrast = Contrast(ondertitel.Foreground, isDonker);
            Assert.True(contrast >= MinimaalContrast, $"Contrast {contrast:0.0} met {ondertitel.Foreground}.");
        });

    [Fact]
    public void Ondertitel_op_de_afdruk_blijft_grijs_op_wit() =>
        MetThema(isDonker: true, _ =>
            Assert.Equal(Brushes.DimGray, WpfAfdrukDienst.MaakDocument(Tabel()).Blocks.OfType<Paragraph>().ElementAt(1).Foreground));
}
