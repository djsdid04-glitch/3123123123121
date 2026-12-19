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
        OpacitySlider.Value = Math.Clamp(current.WidgetOpacity, 0.35, 1);
        LyricsSizeSlider.Value = Math.Clamp(current.LyricsFontSize, 10, 24);
        FontBox.SelectedIndex = current.FontFamilyName switch { "Arial" => 1, "Verdana" => 2, "Tahoma" => 3, _ => 0 };
        ThemeBox.SelectedIndex = current.ThemeName switch { "Midnight" => 1, "Ocean" => 2, "Plum" => 3, _ => 0 };
        HideWindowsCheck.IsChecked = current.HideWhenOtherWindowsActive;
        ClickThroughCheck.IsChecked = current.ClickThrough;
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
        settings.WidgetOpacity = Math.Clamp(OpacitySlider.Value, 0.35, 1);
        settings.LyricsFontSize = Math.Clamp(LyricsSizeSlider.Value, 10, 24);
        settings.FontFamilyName = (FontBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "Segoe UI";
        settings.ThemeName = (ThemeBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "Graphite";
        settings.HideWhenOtherWindowsActive = HideWindowsCheck.IsChecked == true;
        settings.ClickThrough = ClickThroughCheck.IsChecked == true;
        Saved = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
