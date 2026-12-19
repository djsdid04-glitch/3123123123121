using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;
using System.Runtime.InteropServices;
using System.IO;

namespace GlassDeskWidget;

public partial class MainWindow : Window
{
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private WidgetSettings settings = new();
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? activeSession;
    private string? lastTrackKey;
    private List<(TimeSpan At, string Text)> lyricLines = new();
    private DateTime lastWeather = DateTime.MinValue;
    private bool initializing;
    private bool closing;

    public MainWindow()
    {
        initializing = true;
        InitializeComponent();
        timer.Tick += async (_, _) =>
        {
            UpdateClock();
            await RefreshMediaAsync();
            UpdateLyricsHighlight();
            if (settings.EnableWeather &&
                DateTime.Now - lastWeather > TimeSpan.FromMinutes(Math.Clamp(settings.WeatherRefreshMinutes, 5, 180)))
                await LoadWeatherAsync();
        };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SavePosition(); };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        initializing = true;
        settings = SettingsStore.Load();
        RestorePosition();
        initializing = false;
        UpdateClock();
        ApplyWeatherVisibility();
        await AttachMediaAsync();
        if (settings.EnableWeather) await LoadWeatherAsync();
        timer.Start();
        DesktopLayer.TryAttach(this);
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        closing = true;
        timer.Stop();
        saveTimer.Stop();
        SavePosition();
        try { Autostart.SetEnabled(settings.AutoStart); } catch { }
        SettingsStore.Save(settings);
        http.Dispose();
    }

    private void Window_LocationChanged(object? sender, EventArgs e)
    {
        if (initializing || closing) return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void RestorePosition()
    {
        if (double.IsFinite(settings.Left) && double.IsFinite(settings.Top))
        {
            Left = settings.Left;
            Top = settings.Top;
            if (!IsOnVirtualScreen(Left, Top))
                PlaceAtRight();
        }
        else PlaceAtRight();
    }

    private void PlaceAtRight()
    {
        var work = SystemParameters.WorkArea;
        Left = Math.Max(work.Left + 8, work.Right - Width - 24);
        Top = Math.Max(work.Top + 8, work.Top + (work.Height - Height) / 2);
        settings.PositionPreset = "right";
    }

    private static bool IsOnVirtualScreen(double x, double y)
    {
        return x + 80 >= SystemParameters.VirtualScreenLeft &&
               x <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80 &&
               y + 80 >= SystemParameters.VirtualScreenTop &&
               y <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80;
    }

    private void SavePosition()
    {
        if (double.IsFinite(Left) && double.IsFinite(Top))
        {
            settings.Left = Left;
            settings.Top = Top;
            SettingsStore.Save(settings);
        }
    }

    private void UpdateClock()
    {
        ClockText.Text = DateTime.Now.ToString("HH:mm");
        DateText.Text = DateTime.Now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);
    }

    private async Task AttachMediaAsync()
    {
        try
        {
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            await RefreshMediaAsync();
        }
        catch
        {
            TrackStatus.Text = "Windows Media Session недоступна";
        }
    }

    private GlobalSystemMediaTransportControlsSession? SelectSession()
    {
        if (manager is null) return null;
        try
        {
            var sessions = manager.GetSessions();
            if (settings.PreferPlayingSession)
            {
                foreach (var s in sessions)
                {
                    try
                    {
                        if (s.GetPlaybackInfo().PlaybackStatus ==
                            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                            return s;
                    }
                    catch { }
                }
            }
            return manager.GetCurrentSession() ?? sessions.FirstOrDefault();
        }
        catch { return null; }
    }

    private async Task RefreshMediaAsync()
    {
        if (manager is null) return;
        var session = SelectSession();
        if (session is null)
        {
            activeSession = null;
            TrackTitle.Text = "Ожидание музыки…";
            TrackArtist.Text = "Нет активной медиасессии";
            TrackStatus.Text = "Откройте Spotify, браузер или совместимый плеер";
            return;
        }

        activeSession = session;
        try
        {
            var p = await session.TryGetMediaPropertiesAsync();
            var title = string.IsNullOrWhiteSpace(p.Title) ? "Без названия" : p.Title;
            var artist = string.IsNullOrWhiteSpace(p.Artist) ? "Неизвестный исполнитель" : p.Artist;
            TrackTitle.Text = title;
            TrackArtist.Text = artist;
            var app = session.SourceAppUserModelId;
            var state = session.GetPlaybackInfo().PlaybackStatus;
            TrackStatus.Text = $"{FriendlyAppName(app)} · {PlaybackLabel(state)}";
            var key = $"{app}|{title}|{artist}";
            if (key != lastTrackKey)
            {
                lastTrackKey = key;
                lyricLines.Clear();
                LyricsList.ItemsSource = null;
                if (settings.EnableLyrics) await LoadLyricsAsync(title, artist);
                else { LyricsList.ItemsSource = new[] { "Поиск текста отключён в настройках." }; LyricsMode.Text = "ВЫКЛ."; }
                await LoadArtworkAsync(p.Thumbnail);
            }
        }
        catch
        {
            TrackStatus.Text = "Не удалось прочитать данные медиасессии";
        }
    }

    private static string FriendlyAppName(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return "Медиаплеер";
        var s = appId.ToLowerInvariant();
        if (s.Contains("spotify")) return "Spotify";
        if (s.Contains("chrome")) return "Chrome";
        if (s.Contains("firefox")) return "Firefox";
        if (s.Contains("msedge") || s.Contains("edge")) return "Microsoft Edge";
        if (s.Contains("vlc")) return "VLC";
        if (s.Contains("aimp")) return "AIMP";
        return appId.Split('!').LastOrDefault() ?? "Медиаплеер";
    }

    private static string PlaybackLabel(GlobalSystemMediaTransportControlsSessionPlaybackStatus status) => status switch
    {
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => "Воспроизводится",
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => "Пауза",
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => "Остановлено",
        _ => "Ожидание"
    };

    private async Task LoadArtworkAsync(IRandomAccessStreamReference? thumb)
    {
        try
        {
            if (thumb is null) { AlbumArt.Source = null; return; }
            using var stream = await thumb.OpenReadAsync();
            using var ms = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(ms);
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze();
            AlbumArt.Source = bmp;
        }
        catch { AlbumArt.Source = null; }
    }

    private async Task LoadLyricsAsync(string title, string artist)
    {
        LyricsMode.Text = "ПОИСК…";
        LyricsList.ItemsSource = new[] { "Ищем текст песни…" };
        lyricLines.Clear();
        try
        {
            JsonElement root = default;
            var found = false;

            // First try exact LRCLIB lookup.
            var exactUrl = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title) +
                           "&artist_name=" + Uri.EscapeDataString(artist);
            using (var exactResponse = await http.GetAsync(exactUrl))
            {
                if (exactResponse.IsSuccessStatusCode)
                {
                    using var exactDoc = JsonDocument.Parse(await exactResponse.Content.ReadAsStringAsync());
                    root = exactDoc.RootElement.Clone();
                    found = true;
                }
            }

            // If exact metadata did not match, search the LRCLIB catalogue.
            if (!found)
            {
                var query = Uri.EscapeDataString((artist + " " + title).Trim());
                var searchUrl = "https://lrclib.net/api/search?q=" + query;
                using var searchResponse = await http.GetAsync(searchUrl);
                searchResponse.EnsureSuccessStatusCode();
                using var searchDoc = JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
                if (searchDoc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in searchDoc.RootElement.EnumerateArray())
                    {
                        var syncedCandidate = item.TryGetProperty("syncedLyrics", out var sc) ? sc.GetString() : null;
                        var plainCandidate = item.TryGetProperty("plainLyrics", out var pc) ? pc.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(syncedCandidate) || !string.IsNullOrWhiteSpace(plainCandidate))
                        {
                            root = item.Clone();
                            found = true;
                            break;
                        }
                    }
                }
            }

            if (!found)
            {
                LyricsList.ItemsSource = new[] { "Текст этой песни не найден в LRCLIB." };
                LyricsMode.Text = "НЕТ ТЕКСТА";
                return;
            }

            var synced = root.TryGetProperty("syncedLyrics", out var s) ? s.GetString() : null;
            var plain = root.TryGetProperty("plainLyrics", out var pl) ? pl.GetString() : null;
            if (!string.IsNullOrWhiteSpace(synced))
            {
                foreach (var line in synced.Split('\n'))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(line,
                        @"\[(\d{2}):(\d{2})(?:\.(\d{2,3}))?\](.*)");
                    if (!m.Success) continue;
                    var seconds = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60 +
                                  int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    var fraction = 0d;
                    if (m.Groups[3].Success)
                        double.TryParse("0." + m.Groups[3].Value, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out fraction);
                    lyricLines.Add((TimeSpan.FromSeconds(seconds + fraction), m.Groups[4].Value.Trim()));
                }
                LyricsList.ItemsSource = lyricLines.Select(x => x.Text).ToList();
                LyricsMode.Text = lyricLines.Count > 0 ? "СИНХРОНИЗИРОВАНО" : "ТЕКСТ БЕЗ ТАЙМИНГА";
                UpdateLyricsHighlight();
            }
            else if (!string.IsNullOrWhiteSpace(plain))
            {
                LyricsList.ItemsSource = plain.Split('\n').ToList();
                LyricsMode.Text = "ОБЫЧНЫЙ ТЕКСТ";
            }
            else
            {
                LyricsList.ItemsSource = new[] { "Текст этой песни не найден в LRCLIB." };
                LyricsMode.Text = "НЕТ ТЕКСТА";
            }
        }
        catch
        {
            LyricsList.ItemsSource = new[] { "Не удалось получить текст. Проверьте интернет или попробуйте другую композицию." };
            LyricsMode.Text = "ОШИБКА СЕТИ";
        }
    }

    private void UpdateLyricsHighlight()
    {
        if (activeSession is null || lyricLines.Count == 0) return;
        try
        {
            var timeline = activeSession.GetTimelineProperties();
            var position = timeline.Position;
            var index = -1;
            for (var i = 0; i < lyricLines.Count; i++)
            {
                if (lyricLines[i].At <= position) index = i;
                else break;
            }
            if (index >= 0 && LyricsList.SelectedIndex != index)
            {
                LyricsList.SelectedIndex = index;
                LyricsList.ScrollIntoView(LyricsList.SelectedItem);
            }
        }
        catch { }
    }

    private async Task LoadWeatherAsync()
    {
        try
        {
            WeatherText.Text = $"{settings.CityName} · загрузка…";
            var url = $"https://api.open-meteo.com/v1/forecast?latitude={settings.Latitude.ToString(CultureInfo.InvariantCulture)}" +
                      $"&longitude={settings.Longitude.ToString(CultureInfo.InvariantCulture)}" +
                      "&current=temperature_2m,weather_code&timezone=auto";
            using var response = await http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var current = doc.RootElement.GetProperty("current");
            var temp = current.GetProperty("temperature_2m").GetDouble();
            var code = current.GetProperty("weather_code").GetInt32();
            WeatherText.Text = $"{settings.CityName} · {temp:0} °C";
            WeatherDetail.Text = WeatherDescription(code) + " · Open-Meteo";
            lastWeather = DateTime.Now;
        }
        catch
        {
            WeatherText.Text = $"{settings.CityName} · погода недоступна";
            WeatherDetail.Text = "Проверьте интернет-соединение";
        }
    }

    private static string WeatherDescription(int c) => c switch
    {
        0 => "Ясно", 1 or 2 => "Малооблачно", 3 => "Облачно",
        45 or 48 => "Туман", 51 or 53 or 55 => "Морось",
        61 or 63 or 65 => "Дождь", 71 or 73 or 75 => "Снег",
        80 or 81 or 82 => "Ливень", 95 or 96 or 99 => "Гроза",
        _ => "Переменная погода"
    };

    private void ApplyWeatherVisibility()
    {
        WeatherText.Visibility = settings.EnableWeather ? Visibility.Visible : Visibility.Collapsed;
        WeatherDetail.Visibility = settings.EnableWeather ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(settings) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        try { Autostart.SetEnabled(settings.AutoStart); }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось изменить автозапуск: " + ex.Message,
                "Автозапуск", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        SettingsStore.Save(settings);
        ApplyWeatherVisibility();
        lastWeather = DateTime.MinValue;
        lastTrackKey = null;
        if (settings.EnableWeather) await LoadWeatherAsync();
        await RefreshMediaAsync();
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e)
    {
        // Position is intentionally fixed; dragging is disabled.
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

internal static class DesktopLayer
{
    [DllImport("user32.dll")] private static extern IntPtr FindWindow(string? className, string? windowName);
    [DllImport("user32.dll")] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? windowName);
    [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    public static void TryAttach(Window window)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
                SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);

            var worker = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "WorkerW", null);
            IntPtr target = IntPtr.Zero;
            while (worker != IntPtr.Zero)
            {
                var shellView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    target = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                    break;
                }
                worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
            }
            if (target != IntPtr.Zero) SetParent(hwnd, target);
            // Do not set TOPMOST: ordinary app windows must remain above the widget.
        }
        catch { /* On unsupported Explorer builds the app remains a normal non-topmost window. */ }
    }
}
