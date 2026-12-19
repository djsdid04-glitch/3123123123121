using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using Windows.Media.Control;
using Windows.Storage.Streams;
using System.Runtime.InteropServices;
using System.IO;
using System.Diagnostics;

namespace GlassDeskWidget;

public partial class MainWindow : Window
{
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer starTimer = new() { Interval = TimeSpan.FromMilliseconds(420) };
    private readonly DispatcherTimer lyricTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Random starRandom = new();
    private WidgetSettings settings = new();
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? activeSession;
    private string? lastTrackKey;
    private List<(TimeSpan At, string Text)> lyricLines = new();
    private DateTime lastWeather = DateTime.MinValue;
    private bool initializing;
    private bool closing;
    private TimeSpan? seekPositionOverride;
    private DateTimeOffset seekOverrideUntil = DateTimeOffset.MinValue;
    private const int EditHotKeyId = 0x4757;
    private HwndSource? windowSource;
    private bool editMode;
    private readonly DispatcherTimer desktopTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public MainWindow()
    {
        initializing = true;
        InitializeComponent();
        starTimer.Tick += (_, _) => SpawnFallingStar();
        lyricTimer.Tick += (_, _) => UpdateLyricsHighlight();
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
        desktopTimer.Tick += (_, _) => UpdateDesktopVisibility();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        initializing = true;
        settings = SettingsStore.Load();
        Width = Math.Clamp(settings.Width, 300, 900);
        Height = Math.Clamp(settings.Height, 360, 1100);
        RestorePosition();
        initializing = false;
        ApplyAppearance();
        EnableEditMode(false);
        var hwnd = new WindowInteropHelper(this).Handle;
        windowSource = HwndSource.FromHwnd(hwnd);
        windowSource?.AddHook(WindowMessageHook);
        RegisterHotKey(hwnd, EditHotKeyId, 0x0002 | 0x0004, 0x45);
        UpdateClock();
        ApplyWeatherVisibility();
        await AttachMediaAsync();
        if (settings.EnableWeather) await LoadWeatherAsync();
        timer.Start();
        starTimer.Start();
        lyricTimer.Start();
        desktopTimer.Start();
        // Keep the widget as a normal non-topmost window. Parenting it to Progman
        // can put it behind the desktop surface and make it appear to disappear.
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        closing = true;
        var hwnd = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(hwnd, EditHotKeyId);
        windowSource?.RemoveHook(WindowMessageHook);
        desktopTimer.Stop();
        timer.Stop();
        starTimer.Stop();
        lyricTimer.Stop();
        saveTimer.Stop();
        SavePosition();
        try { Autostart.SetEnabled(settings.AutoStart); } catch { }
        SettingsStore.Save(settings);
        http.Dispose();
    }

    private void Window_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (initializing || closing) return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void Window_LocationChanged(object? sender, EventArgs e)
    {
        if (initializing || closing) return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void RestorePosition()
    {
        var left = settings.Left;
        var top = settings.Top;
        if (double.IsFinite(left) && double.IsFinite(top) && IsOnVirtualScreen(left, top))
        {
            Left = left;
            Top = top;
        }
        else PlaceAtRight();
    }

    private void PlaceAtRight()
    {
        var work = SystemParameters.WorkArea;
        Left = Math.Max(work.Left + 8, work.Right - Width - 24);
        Top = Math.Max(work.Top + 18, work.Top + 24);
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
            settings.Width = Width;
            settings.Height = Height;
            SettingsStore.Save(settings);
        }
    }


    private void SpawnFallingStar()
    {
        if (StarCanvas.ActualWidth < 10 || StarCanvas.ActualHeight < 10 ||
            StarCanvas.Children.Count >= 18 || starRandom.NextDouble() > 0.78) return;

        var size = starRandom.Next(2, 5);
        var star = new System.Windows.Shapes.Ellipse
        {
            Width = size,
            Height = size,
            Fill = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(230, 220, 237, 255)),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(130, 190, 255),
                BlurRadius = 9,
                ShadowDepth = 0,
                Opacity = 0.9
            },
            IsHitTestVisible = false
        };

        var startX = starRandom.NextDouble() * Math.Max(1, StarCanvas.ActualWidth);
        var drift = 45 + starRandom.NextDouble() * 95;
        var duration = TimeSpan.FromSeconds(4.5 + starRandom.NextDouble() * 4.5);
        System.Windows.Controls.Canvas.SetLeft(star, startX);
        System.Windows.Controls.Canvas.SetTop(star, -8);
        StarCanvas.Children.Add(star);

        var fall = new System.Windows.Media.Animation.DoubleAnimation
        {
            From = -8,
            To = StarCanvas.ActualHeight + 12,
            Duration = duration
        };
        var slide = new System.Windows.Media.Animation.DoubleAnimation
        {
            From = startX,
            To = startX - drift,
            Duration = duration
        };
        var fade = new System.Windows.Media.Animation.DoubleAnimation
        {
            From = 0,
            To = 0.85,
            Duration = TimeSpan.FromMilliseconds(450),
            AutoReverse = true,
            BeginTime = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.72)
        };
        fall.Completed += (_, _) => StarCanvas.Children.Remove(star);
        star.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, fall);
        star.BeginAnimation(System.Windows.Controls.Canvas.LeftProperty, slide);
        star.BeginAnimation(UIElement.OpacityProperty, fade);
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
            TrackStatus.Text = "";
            UpdateTrackTimeline();
            var key = $"{app}|{title}|{artist}";
            if (key != lastTrackKey)
            {
                lastTrackKey = key;
                lyricLines.Clear();
                LyricsList.ItemsSource = null;
                if (settings.EnableLyrics) await LoadLyricsAsync(title, artist);
                else { LyricsList.ItemsSource = new[] { "Поиск текста отключён в настройках." }; }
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
        GeniusSearchButton.Visibility = Visibility.Collapsed;
        LyricsList.ItemsSource = new[] { "Ищем текст в нескольких источниках…" };
        lyricLines.Clear();
        string? synced = null;
        string? plain = null;

        // 1) LRCLIB: exact match, then catalogue search.
        try
        {
            var exactUrl = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title) +
                           "&artist_name=" + Uri.EscapeDataString(artist);
            using var exact = await http.GetAsync(exactUrl);
            if (exact.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await exact.Content.ReadAsStringAsync());
                synced = doc.RootElement.TryGetProperty("syncedLyrics", out var sl) ? sl.GetString() : null;
                plain = doc.RootElement.TryGetProperty("plainLyrics", out var pl) ? pl.GetString() : null;
            }
        }
        catch { }

        if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain))
        {
            try
            {
                var query = Uri.EscapeDataString((artist + " " + title).Trim());
                using var response = await http.GetAsync("https://lrclib.net/api/search?q=" + query);
                response.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        var candidateSync = item.TryGetProperty("syncedLyrics", out var sl) ? sl.GetString() : null;
                        var candidatePlain = item.TryGetProperty("plainLyrics", out var pl) ? pl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(candidateSync) || !string.IsNullOrWhiteSpace(candidatePlain))
                        {
                            synced = candidateSync;
                            plain = candidatePlain;
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        // 2) GD Studio aggregates several catalogs. Search and lyric retrieval are separate calls.
        if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain))
        {
            var catalogs = new[] { "netease", "tencent", "kugou", "kuwo", "migu", "deezer", "joox" };
            foreach (var catalog in catalogs)
            {
                try
                {
                    var query = Uri.EscapeDataString((artist + " " + title).Trim());
                    var searchUrl = "https://music-api.gdstudio.xyz/api.php?types=search&source=" +
                                    catalog + "&name=" + query + "&count=5&pages=1";
                    using var searchResponse = await http.GetAsync(searchUrl);
                    if (!searchResponse.IsSuccessStatusCode) continue;
                    using var searchDoc = JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
                    var lyricId = FindLyricId(searchDoc.RootElement);
                    if (string.IsNullOrWhiteSpace(lyricId)) continue;

                    var lyricUrl = "https://music-api.gdstudio.xyz/api.php?types=lyric&source=" +
                                   catalog + "&id=" + Uri.EscapeDataString(lyricId);
                    using var lyricResponse = await http.GetAsync(lyricUrl);
                    if (!lyricResponse.IsSuccessStatusCode) continue;
                    using var lyricDoc = JsonDocument.Parse(await lyricResponse.Content.ReadAsStringAsync());
                    synced = ReadJsonString(lyricDoc.RootElement, "lyric", "lrc", "syncedLyrics");
                    plain = ReadJsonString(lyricDoc.RootElement, "plainLyrics", "text");
                    if (!string.IsNullOrWhiteSpace(synced) || !string.IsNullOrWhiteSpace(plain))
                        break;
                }
                catch { }
            }
        }

        // 3) Plain-text fallback.
        if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain))
        {
            try
            {
                var url = "https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(artist) + "/" + Uri.EscapeDataString(title);
                using var response = await http.GetAsync(url);
                response.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                plain = doc.RootElement.TryGetProperty("lyrics", out var lyrics) ? lyrics.GetString() : null;
            }
            catch { }
        }

        if (!string.IsNullOrWhiteSpace(synced))
        {
            foreach (var line in synced.Split('\n'))
            {
                var match = System.Text.RegularExpressions.Regex.Match(line,
                    @"\[(\d{2}):(\d{2})(?:\.(\d{2,3}))?\](.*)");
                if (!match.Success) continue;
                var seconds = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60 +
                              int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                var fractionText = match.Groups[3].Value;
                var fraction = fractionText.Length == 2 ? int.Parse(fractionText, CultureInfo.InvariantCulture) / 100d :
                    fractionText.Length == 3 ? int.Parse(fractionText, CultureInfo.InvariantCulture) / 1000d : 0d;
                lyricLines.Add((TimeSpan.FromSeconds(seconds + fraction), match.Groups[4].Value.Trim()));
            }
            if (lyricLines.Count > 0)
            {
                LyricsList.ItemsSource = lyricLines.Select(x => x.Text).ToList();
                UpdateLyricsHighlight();
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(plain))
        {
            LyricsList.ItemsSource = new[] { "Текст без таймкодов — синхронизация отключена." }
                .Concat(plain.Replace("\\r", "").Split('\n')).ToList();
            LyricsList.SelectedIndex = -1;
            return;
        }

        LyricsList.ItemsSource = new[] { "Текст не найден в доступных источниках." };
        GeniusSearchButton.Visibility = Visibility.Visible;
    }

    private static string? ReadJsonString(JsonElement element, params string[] names)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in names)
            {
                if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                {
                    var text = value.GetString();
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            }
            foreach (var property in element.EnumerateObject())
            {
                var nested = ReadJsonString(property.Value, names);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = ReadJsonString(item, names);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        return null;
    }

    private static string? FindLyricId(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in new[] { "lyric_id", "lyricId", "id" })
            {
                if (element.TryGetProperty(name, out var value))
                {
                    var id = value.ValueKind == JsonValueKind.String ? value.GetString() :
                             value.ValueKind == JsonValueKind.Number ? value.ToString() : null;
                    if (!string.IsNullOrWhiteSpace(id)) return id;
                }
            }
            foreach (var property in element.EnumerateObject())
            {
                var nested = FindLyricId(property.Value);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindLyricId(item);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        return null;
    }

    private void LyricsList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Explicitly route the mouse wheel to the lyrics ListBox's own ScrollViewer.
        var viewer = FindVisualChild<System.Windows.Controls.ScrollViewer>(LyricsList);
        if (viewer is null) return;

        viewer.ScrollToVerticalOffset(viewer.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;

            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }

        return null;
    }

    private void UpdateLyricsHighlight()
    {
        if (activeSession is null || lyricLines.Count == 0) return;
        try
        {
            var timeline = activeSession.GetTimelineProperties();
            var position = timeline.Position;
            var now = DateTimeOffset.UtcNow;

            // Immediately honor a seek while the media session publishes its new timeline snapshot.
            if (now < seekOverrideUntil && seekPositionOverride.HasValue)
            {
                position = seekPositionOverride.Value;
            }
            else
            {
                seekPositionOverride = null;
                // Use the media session's actual playback clock, never a lyric animation timer.
                // Paused/stopped sessions retain their exact reported position.
                var playback = activeSession.GetPlaybackInfo();
                if (playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    var elapsed = now - timeline.LastUpdatedTime;
                    if (elapsed >= TimeSpan.Zero)
                        position += elapsed;
                }
            }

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

    private void UpdateTrackTimeline()
    {
        if (activeSession is null) return;
        try
        {
            var timeline = activeSession.GetTimelineProperties();
            var duration = timeline.EndTime - timeline.StartTime;
            if (duration <= TimeSpan.Zero) return;
            var position = timeline.Position;
            if (activeSession.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                position += TimeSpan.FromSeconds(Math.Clamp(elapsed.TotalSeconds, 0, 3));
            }
            position = TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, duration.Ticks));
            TrackSeek.Maximum = Math.Max(1, duration.TotalSeconds);
            TrackSeek.Value = Math.Clamp(position.TotalSeconds, 0, TrackSeek.Maximum);
            TrackCurrentTime.Text = FormatTime(position);
            TrackDuration.Text = FormatTime(duration);
        }
        catch { }
    }

    private static string FormatTime(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

    private async void TrackSeek_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (activeSession is null) return;
        try
        {
            var timeline = activeSession.GetTimelineProperties();
            var target = timeline.StartTime + TimeSpan.FromSeconds(TrackSeek.Value);
            await activeSession.TryChangePlaybackPositionAsync(target.Ticks);
            seekPositionOverride = TimeSpan.FromSeconds(TrackSeek.Value);
            seekOverrideUntil = DateTimeOffset.UtcNow.AddMilliseconds(900);
            TrackCurrentTime.Text = FormatTime(TimeSpan.FromSeconds(TrackSeek.Value));
            UpdateLyricsHighlight();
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
            lastWeather = DateTime.Now;
        }
        catch
        {
            WeatherText.Text = $"{settings.CityName} · погода недоступна";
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
        ApplyAppearance();
        EnableEditMode(false);
        lastWeather = DateTime.MinValue;
        lastTrackKey = null;
        if (settings.EnableWeather) await LoadWeatherAsync();
        await RefreshMediaAsync();
    }

    private void GeniusSearch_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var query = Uri.EscapeDataString((TrackArtist.Text + " " + TrackTitle.Text).Trim());
            Process.Start(new ProcessStartInfo("https://genius.com/search?q=" + query) { UseShellExecute = true });
        }
        catch { }
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e)
    {
        if (!editMode || e.ChangedButton != MouseButton.Left) return;
        try { DragMove(); } catch { }
    }

    private void EditMode_Click(object sender, RoutedEventArgs e) => EnableEditMode(!editMode);

    private void EnableEditMode(bool enabled)
    {
        editMode = enabled;
        ResizeThumb.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        EditModeButton.Content = enabled ? "ГОТОВО" : "РЕДАКТИРОВАТЬ";
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            long style = GetWindowLongPtr(hwnd, -20).ToInt64();
            const long transparent = 0x20;
            style = enabled || !settings.ClickThrough ? style & ~transparent : style | transparent;
            SetWindowLongPtr(hwnd, -20, new IntPtr(style));
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0020);
        }
    }

    private void ApplyAppearance()
    {
        Opacity = Math.Clamp(settings.WidgetOpacity, 0.75, 1.0);
        LyricsList.FontSize = Math.Clamp(settings.LyricsFontSize, 10, 24);
        var family = string.IsNullOrWhiteSpace(settings.FontFamilyName) ? "Segoe UI" : settings.FontFamilyName;
        try { FontFamily = new System.Windows.Media.FontFamily(family); } catch { FontFamily = new System.Windows.Media.FontFamily("Segoe UI"); }
        var color = settings.ThemeName switch
        {
            "Midnight" => System.Windows.Media.Color.FromArgb(246, 12, 20, 36),
            "Ocean" => System.Windows.Media.Color.FromArgb(246, 18, 48, 65),
            "Plum" => System.Windows.Media.Color.FromArgb(246, 48, 27, 52),
            _ => System.Windows.Media.Color.FromArgb(246, 30, 30, 30)
        };
        GlassRoot.Background = new System.Windows.Media.SolidColorBrush(color);
    }

    private void UpdateDesktopVisibility()
    {
        if (editMode || !settings.HideWhenOtherWindowsActive) return;
        try
        {
            var foreground = GetForegroundWindow();
            var shell = GetShellWindow();
            var root = GetAncestor(foreground, 2);
            var className = new System.Text.StringBuilder(128);
            GetClassName(foreground, className, className.Capacity);
            var cls = className.ToString();
            var widgetHandle = new WindowInteropHelper(this).Handle;
            bool desktopActive = foreground == widgetHandle || foreground == shell || root == shell ||
                cls.Equals("Progman", StringComparison.OrdinalIgnoreCase) ||
                cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase) ||
                cls.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                cls.Equals("SysListView32", StringComparison.OrdinalIgnoreCase);
            if (desktopActive && !IsVisible) ShowWindow(new WindowInteropHelper(this).Handle, 4);
            else if (!desktopActive && IsVisible) Hide();
        }
        catch { }
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0312 && wParam.ToInt32() == EditHotKeyId)
        {
            EnableEditMode(!editMode);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void ResizeThumb_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        if (!editMode) return;
        Width = Math.Clamp(Width + e.HorizontalChange, 300, 900);
        Height = Math.Clamp(Height + e.VerticalChange, 360, 1100);
        SavePosition();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

internal static class DesktopLayer
{
    [DllImport("user32.dll")] private static extern IntPtr FindWindow(string? className, string? windowName);
    [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "SetWindowPos")] private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    public static void PreventShowDesktopMinimize(Window window)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var source = HwndSource.FromHwnd(hwnd);
            source?.AddHook((IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                const int WM_SYSCOMMAND = 0x0112;
                const int SC_MINIMIZE = 0xF020;
                const int WM_SHOWWINDOW = 0x0018;

                // Win+D asks ordinary top-level windows to minimize/hide.
                // Keep this desktop widget visible instead.
                if (message == WM_SYSCOMMAND &&
                    (wParam.ToInt64() & 0xFFF0) == SC_MINIMIZE)
                {
                    handled = true;
                    return IntPtr.Zero;
                }

                // Ignore shell hide requests while the widget is hosted on the desktop layer.
                if (message == WM_SHOWWINDOW && wParam == IntPtr.Zero)
                {
                    handled = true;
                    return IntPtr.Zero;
                }

                return IntPtr.Zero;
            });
        }
        catch { }
    }

    public static void TryAttach(Window window)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            // Keep the widget as a desktop-owned tool window rather than parenting it
            // to WorkerW: Explorer can hide/recreate WorkerW during Win+D.
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
                SetParent(hwnd, progman);

            // Keep the widget at the bottom of the desktop z-order:
            // normal application windows must always appear in front of it.
            const uint SWP_NOSIZE = 0x0001;
            const uint SWP_NOMOVE = 0x0002;
            const uint SWP_NOACTIVATE = 0x0010;
            const uint SWP_FRAMECHANGED = 0x0020;
            var HWND_BOTTOM = new IntPtr(1);
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }
        catch { /* On unsupported Explorer builds the app remains a normal non-topmost window. */ }
    }
}
