using System.Globalization;
using System.Windows;

namespace GlassDeskWidget;

public partial class SettingsWindow : Window
{
    private readonly WidgetSettings settings;
    public bool Saved { get; private set; }

    public SettingsWindow(WidgetSettings current)
    {
        InitializeComponent();
        settings = current;
        CityBox.Text = current.CityName;
        LatitudeBox.Text = current.Latitude.ToString(CultureInfo.InvariantCulture);
        LongitudeBox.Text = current.Longitude.ToString(CultureInfo.InvariantCulture);
        WeatherCheck.IsChecked = current.EnableWeather;
        LyricsCheck.IsChecked = current.EnableLyrics;
        AutoStartCheck.IsChecked = current.AutoStart;
        PreferPlayingCheck.IsChecked = current.PreferPlayingSession;
        RefreshBox.Text = current.WeatherRefreshMinutes.ToString();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(LatitudeBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
            !double.TryParse(LongitudeBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon) ||
            lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            MessageBox.Show("Проверьте координаты: широта от -90 до 90, долгота от -180 до 180.",
                "Некорректные координаты", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(RefreshBox.Text, out var minutes)) minutes = 20;
        settings.CityName = string.IsNullOrWhiteSpace(CityBox.Text) ? "Истра" : CityBox.Text.Trim();
        settings.Latitude = lat; settings.Longitude = lon;
        settings.EnableWeather = WeatherCheck.IsChecked == true;
        settings.EnableLyrics = LyricsCheck.IsChecked == true;
        settings.AutoStart = AutoStartCheck.IsChecked == true;
        settings.PreferPlayingSession = PreferPlayingCheck.IsChecked == true;
        settings.WeatherRefreshMinutes = Math.Clamp(minutes, 5, 180);
        Saved = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
