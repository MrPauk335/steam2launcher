using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MessageBox = System.Windows.MessageBox;
using Clipboard = System.Windows.Clipboard;

namespace Steam2Launcher;

public partial class MainWindow
{
    private readonly ObservableCollection<WorkshopItem> _workshop = new();
    private ICollectionView? _wsView;
    private string _wsCatFilter = "all";
    private string _wsGameFilter = "Все игры";
    private string _activeSection = "library";

    private WorkshopItem? SelectedMod => WorkshopList?.SelectedItem as WorkshopItem;

    private void InitWorkshop()
    {
        _wsView = CollectionViewSource.GetDefaultView(_workshop);
        _wsView.Filter = FilterWorkshopItem;
        WorkshopList.ItemsSource = _wsView;
        ReloadWorkshop();
        if (TxtSidebarVer != null) TxtSidebarVer.Text = CurrentVersion;
        UpdateMpNetworkStatus();
    }

    private void ReloadWorkshop()
    {
        _workshop.Clear();
        foreach (var item in WorkshopManager.LoadAll(_installRoot))
            _workshop.Add(item);

        _wsView?.Refresh();
        if (_workshop.Count > 0 && WorkshopList.SelectedItem == null)
            WorkshopList.SelectedIndex = 0;

        RefreshWorkshopTargetGames();
        RefreshWorkshopDetails();
        RefreshGameModsSummary();
        UpdateNavBadges();
    }

    private void UpdateNavBadges()
    {
        if (TxtNavLibCount != null) TxtNavLibCount.Text = _games.Count.ToString();
        if (TxtNavMpCount != null) TxtNavMpCount.Text = _games.Count(g => g.IsMultiplayer).ToString();
        if (TxtNavWsCount != null) TxtNavWsCount.Text = _workshop.Count.ToString();
    }

    // ═══════════════════════════ Top Navigation ═══════════════════════════

    private void SwitchSection(string section)
    {
        _activeSection = section;
        NavLibrary.Style = (Style)FindResource(section == "library" ? "SideNavBtnActive" : "SideNavBtn");
        NavWorkshop.Style = (Style)FindResource(section == "workshop" ? "SideNavBtnActive" : "SideNavBtn");
        NavMultiplayer.Style = (Style)FindResource(section == "multiplayer" ? "SideNavBtnActive" : "SideNavBtn");

        if (section == "workshop")
        {
            LibrarySection.Visibility = Visibility.Collapsed;
            WorkshopSection.Visibility = Visibility.Visible;
            SideLibFilters.Visibility = Visibility.Collapsed;
            SideWsFilters.Visibility = Visibility.Visible;
            RefreshWorkshopTargetGames();
            RefreshWorkshopDetails();
        }
        else
        {
            WorkshopSection.Visibility = Visibility.Collapsed;
            LibrarySection.Visibility = Visibility.Visible;
            SideWsFilters.Visibility = Visibility.Collapsed;
            SideLibFilters.Visibility = Visibility.Visible;
            if (section == "multiplayer")
                SetFilter("mp");
            else if (_filter == "mp")
                SetFilter("all");
        }
    }

    private void NavLibrary_Click(object sender, RoutedEventArgs e) => SwitchSection("library");
    private void NavWorkshop_Click(object sender, RoutedEventArgs e) => SwitchSection("workshop");
    private void NavMultiplayer_Click(object sender, RoutedEventArgs e) => SwitchSection("multiplayer");

    // ═══════════════════════════ Multiplayer Quick-Connect ═══════════════════════════

    private void BtnMpConnect_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null || !g.IsInstalled)
        {
            MessageBox.Show("Сначала установите сборку.", "Мультиплеер", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var addr = TxtMpAddress.Text.Trim();
        if (string.IsNullOrWhiteSpace(addr))
        {
            MessageBox.Show("Введите адрес сервера (IP:Port).", "Мультиплеер", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        LaunchGameWithExtraArgs(g, $"+connect {addr}");
    }

    private readonly List<LobbyEntry> _lobbies = new();
    private System.Threading.CancellationTokenSource? _lobbyHeartbeatCts;

    /// <summary>Keeps lobby alive and tracks dynamic public IP changes every 60s.</summary>
    private void StartDynamicIpLobbyHeartbeat(LobbyEntry lobby, int port)
    {
        _lobbyHeartbeatCts?.Cancel();
        _lobbyHeartbeatCts = new System.Threading.CancellationTokenSource();
        var token = _lobbyHeartbeatCts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(60), token);
                    var freshIp = await MultiplayerNet.FetchPublicIpAsync(token);
                    if (!string.IsNullOrWhiteSpace(freshIp))
                    {
                        var freshAddr = $"{freshIp}:{port}";
                        if (freshAddr != lobby.address)
                        {
                            lobby.address = freshAddr;
                            Dispatcher.Invoke(() =>
                            {
                                TxtMpAddress.Text = freshAddr;
                                TxtStatus.Text = $"Динамический IP обновлён: {freshAddr}";
                            });
                        }
                    }
                    await MultiplayerNet.PublishLobbyAsync(lobby, ct: token);
                }
                catch (OperationCanceledException) { break; }
                catch { }
            }
        }, token);
    }

    private void UpdateMpNetworkStatus()
    {
        var net = MultiplayerNet.DetectLocalInterfaces();
        if (net.HasRadmin)
            TxtMpNetStatus.Text = $"LAN: {net.LanIp} · Radmin VPN: {net.RadminIp}";
        else if (!string.IsNullOrWhiteSpace(net.LanIp))
            TxtMpNetStatus.Text = $"LAN: {net.LanIp} · UPnP / Playit готовы (без Radmin)";
        else
            TxtMpNetStatus.Text = "Сеть: локальный интерфейс не найден";
    }

    private void BtnMpHost_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null || !g.IsInstalled)
        {
            MessageBox.Show("Сначала установите сборку.", "Мультиплеер", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var map = TxtMpMap.Text.Trim();
        if (string.IsNullOrWhiteSpace(map)) map = string.IsNullOrWhiteSpace(g.DefaultMap) ? "de_dust2" : g.DefaultMap;
        var net = MultiplayerNet.DetectLocalInterfaces();
        var hostAddr = $"{net.BestDirectIp}:27015";
        try { Clipboard.SetText(hostAddr); } catch { }
        TxtMpAddress.Text = hostAddr;
        TxtStatus.Text = $"Хост LAN/Radmin: {hostAddr} (скопировано в буфер)";
        LaunchGameWithExtraArgs(g, $"-console +sv_lan 1 +maxplayers 16 +map {map}");
    }

    private async void BtnMpHostOnline_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null || !g.IsInstalled)
        {
            MessageBox.Show("Сначала установите сборку.", "Мультиплеер", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var map = TxtMpMap.Text.Trim();
        if (string.IsNullOrWhiteSpace(map)) map = string.IsNullOrWhiteSpace(g.DefaultMap) ? "de_dust2" : g.DefaultMap;

        BtnMpHostOnline.IsEnabled = false;
        TxtStatus.Text = "Открытие порта 27015/UDP через UPnP...";
        try
        {
            var upnp = await MultiplayerNet.TryOpenUpnpUdpPortAsync(27015, $"Steam2: {g.Name}");
            if (!upnp.Success)
            {
                var net = MultiplayerNet.DetectLocalInterfaces();
                var fallbackMsg = upnp.Message + "\n\n"
                    + "Запустить «Туннель Playit» прямо сейчас? (Работает за CGNAT, без Radmin, друзьям ничего ставить не нужно)"
                    + (net.HasRadmin ? $"\n(Либо используйте «Хост LAN / Radmin» с IP {net.RadminIp}:27015)" : "");
                var ans = MessageBox.Show(fallbackMsg, upnp.IsCgnat ? "Обнаружен CGNAT провайдера" : "UPnP недоступен",
                    MessageBoxButton.YesNo, MessageBoxImage.Information);
                TxtStatus.Text = upnp.IsCgnat
                    ? $"CGNAT ({upnp.RouterWanIp} ≠ {upnp.ExternalIp}) — переключение на Playit.gg"
                    : "UPnP недоступен — используйте «Туннель Playit»";
                if (ans == MessageBoxResult.Yes)
                    BtnMpPlayit_Click(sender, e);
                return;
            }

            var addr = string.IsNullOrWhiteSpace(upnp.ExternalIp) ? $"127.0.0.1:{upnp.Port}" : $"{upnp.ExternalIp}:{upnp.Port}";
            TxtMpAddress.Text = addr;
            try { Clipboard.SetText(addr); } catch { }

            var lobby = new LobbyEntry
            {
                id = $"u_{Environment.MachineName}_{g.Name.GetHashCode():X}",
                game = g.Name,
                map = map,
                hostName = Environment.UserName,
                address = addr,
                transport = "UPnP",
                maxPlayers = 16
            };
            var published = await MultiplayerNet.PublishLobbyAsync(lobby);
            StartDynamicIpLobbyHeartbeat(lobby, upnp.Port);
            TxtStatus.Text = published
                ? $"Онлайн-лобби открыто: {addr} (динамический IP обновляется автоматически)"
                : $"Порт открыт через UPnP: {addr} (скопировано в буфер)";

            LaunchGameWithExtraArgs(g, $"-console +sv_lan 0 +maxplayers 16 +map {map}");
        }
        finally
        {
            BtnMpHostOnline.IsEnabled = true;
        }
    }

    private async void BtnMpPlayit_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        BtnMpPlayit.IsEnabled = false;
        TxtStatus.Text = "Подготовка UDP-туннеля Playit.gg...";
        try
        {
            var exe = await MultiplayerNet.EnsurePlayitAgentAsync();
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = true
            });
            TxtStatus.Text = "Playit.gg запущен! Создайте Custom UDP туннель на 127.0.0.1:27015 — друзья подключатся без Radmin.";

            if (g != null && g.IsInstalled)
            {
                var map = TxtMpMap.Text.Trim();
                if (string.IsNullOrWhiteSpace(map)) map = string.IsNullOrWhiteSpace(g.DefaultMap) ? "de_dust2" : g.DefaultMap;
                var ans = MessageBox.Show(
                    "Playit.gg запущен!\n\n"
                    + "1. В окне Playit привяжите агент и создайте Custom UDP туннель → 127.0.0.1:27015.\n"
                    + "2. Скиньте полученный адрес (вида xxx.gl.at.ply.gg:PORT) друзьям — им НИЧЕГО ставить не нужно.\n\n"
                    + $"Запустить сервер «{g.Name}» на карте {map} прямо сейчас?",
                    "Playit.gg UDP-туннель (без Radmin)",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (ans == MessageBoxResult.Yes)
                    LaunchGameWithExtraArgs(g, $"-console +sv_lan 0 +maxplayers 16 +map {map}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось подготовить Playit.gg:\n" + ex.Message, "Playit.gg", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtStatus.Text = "Ошибка запуска Playit.gg";
        }
        finally
        {
            BtnMpPlayit.IsEnabled = true;
        }
    }

    private async void BtnMpRefreshLobbies_Click(object sender, RoutedEventArgs e)
    {
        UpdateMpNetworkStatus();
        BtnMpRefreshLobbies.IsEnabled = false;
        TxtLobbiesHint.Text = "Загрузка онлайн-лобби...";
        try
        {
            var list = await MultiplayerNet.FetchLobbiesAsync();
            _lobbies.Clear();
            _lobbies.AddRange(list);
            LobbiesList.Items.Clear();
            foreach (var l in _lobbies)
                LobbiesList.Items.Add(l.DisplayLine);

            if (_lobbies.Count > 0)
            {
                LobbiesList.Visibility = Visibility.Visible;
                TxtLobbiesHint.Text = $"Активных лобби: {_lobbies.Count} (двойной клик — подключиться)";
            }
            else
            {
                LobbiesList.Visibility = Visibility.Collapsed;
                TxtLobbiesHint.Text = "Активных онлайн-лобби пока нет. Создайте своё через UPnP или Playit!";
            }
        }
        finally
        {
            BtnMpRefreshLobbies.IsEnabled = true;
        }
    }

    private void LobbiesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var idx = LobbiesList.SelectedIndex;
        if (idx >= 0 && idx < _lobbies.Count)
            TxtMpAddress.Text = _lobbies[idx].address;
    }

    private void LobbiesList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var idx = LobbiesList.SelectedIndex;
        if (idx < 0 || idx >= _lobbies.Count) return;
        TxtMpAddress.Text = _lobbies[idx].address;
        BtnMpConnect_Click(sender, e);
    }

    private void LaunchGameWithExtraArgs(GameItem g, string extraArgs)
    {
        var exe = FullExePath(g);
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
        {
            g.AutoFindExe(_installRoot);
            exe = FullExePath(g);
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                ChooseExe(g);
                exe = FullExePath(g);
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
            }
        }

        try
        {
            var baseArgs = GameItem.ResolveLaunchArgs(g.LaunchArgs, FullInstallPath(g), exe);
            var args = string.IsNullOrWhiteSpace(baseArgs)
                ? extraArgs
                : $"{baseArgs} {extraArgs}";
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? FullInstallPath(g),
                UseShellExecute = true
            });
            TxtStatus.Text = $"Запуск МП: {g.Name} ({extraArgs})";
        }
        catch (Exception ex)
        {
            MessageBox.Show("Ошибка запуска МП:\n" + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshGameModsSummary()
    {
        if (TxtGameModsInfo == null) return;
        var g = Selected;
        if (g == null) { TxtGameModsInfo.Text = "Выберите игру"; return; }

        var applied = _workshop.Where(m => m.IsInstalled && m.IsEnabled &&
            string.Equals(m.AppliedToGame, g.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (applied.Count == 0)
            TxtGameModsInfo.Text = "Нет применённых модов. Установите мод в Мастерской и нажмите «Применить».";
        else
            TxtGameModsInfo.Text = "Активно (" + applied.Count + "): " + string.Join(", ", applied.Select(x => x.Name));
    }

    // ═══════════════════════════ Workshop Filters ═══════════════════════════

    private bool FilterWorkshopItem(object obj)
    {
        if (obj is not WorkshopItem m) return false;
        if (_wsCatFilter == "installed" && !m.IsInstalled) return false;
        if (_wsCatFilter == "mp" && !m.IsMultiplayer && !string.Equals(m.Category, "Multiplayer", StringComparison.OrdinalIgnoreCase)) return false;
        if (_wsCatFilter == "mod" && !string.Equals(m.Category, "Mod", StringComparison.OrdinalIgnoreCase)) return false;
        if (_wsCatFilter == "recon" && !string.Equals(m.Category, "Reconstruction", StringComparison.OrdinalIgnoreCase)) return false;
        if (_wsCatFilter == "fix" && !string.Equals(m.Category, "Fix", StringComparison.OrdinalIgnoreCase)) return false;

        if (!string.IsNullOrWhiteSpace(_wsGameFilter) && _wsGameFilter != "Все игры")
        {
            if (!string.Equals(m.TargetGame, _wsGameFilter, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(m.TargetGame, "Universal", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var q = WsSearchBox?.Text?.Trim() ?? "";
        if (q.Length > 0)
        {
            var hay = $"{m.Name} {m.Description} {m.Author} {m.TargetGame} {string.Join(" ", m.Tags)}";
            if (hay.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) return false;
        }
        return true;
    }

    private void SetWsCat(string cat)
    {
        _wsCatFilter = cat;
        WsCatAll.Style = (Style)FindResource(cat == "all" ? "SideFilterBtnActive" : "SideFilterBtn");
        WsCatMp.Style = (Style)FindResource(cat == "mp" ? "SideFilterBtnActive" : "SideFilterBtn");
        WsCatMod.Style = (Style)FindResource(cat == "mod" ? "SideFilterBtnActive" : "SideFilterBtn");
        WsCatRecon.Style = (Style)FindResource(cat == "recon" ? "SideFilterBtnActive" : "SideFilterBtn");
        WsCatFix.Style = (Style)FindResource(cat == "fix" ? "SideFilterBtnActive" : "SideFilterBtn");
        WsCatInstalled.Style = (Style)FindResource(cat == "installed" ? "SideFilterBtnActive" : "SideFilterBtn");
        _wsView?.Refresh();
    }

    private void WsCatAll_Click(object sender, RoutedEventArgs e) => SetWsCat("all");
    private void WsCatMp_Click(object sender, RoutedEventArgs e) => SetWsCat("mp");
    private void WsCatMod_Click(object sender, RoutedEventArgs e) => SetWsCat("mod");
    private void WsCatRecon_Click(object sender, RoutedEventArgs e) => SetWsCat("recon");
    private void WsCatFix_Click(object sender, RoutedEventArgs e) => SetWsCat("fix");
    private void WsCatInstalled_Click(object sender, RoutedEventArgs e) => SetWsCat("installed");

    private void WsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (WsSearchPlaceholder != null)
            WsSearchPlaceholder.Visibility = string.IsNullOrEmpty(WsSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        _wsView?.Refresh();
    }

    private void WsGameFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WsGameFilter?.SelectedItem is ComboBoxItem item)
            _wsGameFilter = item.Content?.ToString() ?? "Все игры";
        _wsView?.Refresh();
    }

    // ═══════════════════════════ Workshop Inspector ═══════════════════════════

    private void WorkshopList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshWorkshopDetails();

    private void RefreshWorkshopTargetGames()
    {
        if (CmbWsTargetGame == null) return;
        var prev = CmbWsTargetGame.SelectedItem as string;
        CmbWsTargetGame.Items.Clear();
        foreach (var g in _games.Where(x => x.IsInstalled))
            CmbWsTargetGame.Items.Add(g.Name);
        if (CmbWsTargetGame.Items.Count == 0)
            CmbWsTargetGame.Items.Add("(Нет установленных игр)");

        if (prev != null && CmbWsTargetGame.Items.Contains(prev))
            CmbWsTargetGame.SelectedItem = prev;
        else
            CmbWsTargetGame.SelectedIndex = 0;
    }

    private void RefreshWorkshopDetails()
    {
        if (WsTitle == null) return;
        var m = SelectedMod;
        if (m == null)
        {
            WsTitle.Text = "Выберите мод";
            WsMetaTop.Text = "Мастерская Steam2";
            WsDesc.Text = "";
            WsMetaBottom.Text = "";
            WsHintBox.Visibility = Visibility.Collapsed;
            BtnWsPrimary.IsEnabled = false;
            BtnWsToggle.IsEnabled = false;
            BtnWsFolder.IsEnabled = false;
            BtnWsDelete.IsEnabled = false;
            BtnWsApply.IsEnabled = false;
            BtnWsDetach.IsEnabled = false;
            return;
        }

        WsMetaTop.Text = $"{m.CategoryLabel} · {m.TargetGame.ToUpperInvariant()} · v{m.Version} · {m.Author}";
        WsTitle.Text = m.Name;
        WsDesc.Text = m.Description;

        if (!string.IsNullOrWhiteSpace(m.InstallHint))
        {
            WsHintText.Text = m.InstallHint;
            WsHintBox.Visibility = Visibility.Visible;
        }
        else WsHintBox.Visibility = Visibility.Collapsed;

        var lines = new List<string> { $"Статус: {m.StatusText}" };
        if (!string.IsNullOrWhiteSpace(m.Url)) lines.Add($"Источник: {m.HostLabel}");
        if (m.IsInstalled && !string.IsNullOrWhiteSpace(m.InstallDir)) lines.Add($"Папка: {m.InstallDir}");
        WsMetaBottom.Text = string.Join(Environment.NewLine, lines);

        var busy = m.IsBusy;
        BtnWsPrimary.IsEnabled = !busy;
        if (busy)
        {
            BtnWsPrimary.Content = "Загрузка…";
            BtnWsPrimary.Style = (Style)FindResource("PrimaryBtn");
        }
        else if (!m.IsInstalled)
        {
            BtnWsPrimary.Content = "Установить из Мастерской";
            BtnWsPrimary.Style = (Style)FindResource("PrimaryBtn");
        }
        else if (m.IsStandalone || !string.IsNullOrWhiteSpace(m.Exe))
        {
            BtnWsPrimary.Content = m.IsMultiplayer ? "Запустить МП" : "Запустить";
            BtnWsPrimary.Style = (Style)FindResource("PlayBtn");
        }
        else
        {
            BtnWsPrimary.Content = "Открыть папку мода";
            BtnWsPrimary.Style = (Style)FindResource("SecondaryBtn");
        }

        BtnWsToggle.IsEnabled = m.IsInstalled && !busy;
        BtnWsToggle.Content = m.IsEnabled ? "Выключить мод" : "Включить мод";
        BtnWsFolder.IsEnabled = m.IsInstalled && !busy;
        BtnWsDelete.IsEnabled = m.IsInstalled && !busy;
        BtnWsApply.IsEnabled = m.IsInstalled && !busy && _games.Any(x => x.IsInstalled);
        BtnWsDetach.IsEnabled = m.IsInstalled && !busy && !string.IsNullOrWhiteSpace(m.AppliedToGame);
    }

    // ═══════════════════════════ Workshop Actions ═══════════════════════════

    private void BtnWsPrimary_Click(object sender, RoutedEventArgs e)
    {
        var m = SelectedMod;
        if (m == null || m.IsBusy) return;
        if (!m.IsInstalled)
        {
            _ = DownloadWorkshopModAsync(m);
            return;
        }
        if (m.IsStandalone || !string.IsNullOrWhiteSpace(m.Exe))
            LaunchWorkshopItem(m);
        else
            BtnWsFolder_Click(sender, e);
    }

    private async Task DownloadWorkshopModAsync(WorkshopItem m)
    {
        // Support local .zip archive in LocalDir when Url is empty
        if (string.IsNullOrWhiteSpace(m.Url) && string.IsNullOrWhiteSpace(m.DirectUrl))
        {
            if (!string.IsNullOrWhiteSpace(m.LocalDir))
            {
                var cand = Path.IsPathRooted(m.LocalDir)
                    ? m.LocalDir
                    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, m.LocalDir));
                if (File.Exists(cand))
                {
                    var dest = WorkshopManager.GetModInstallDir(_installRoot, m);
                    Directory.CreateDirectory(dest);
                    var prog = new Progress<string>(s => TxtProgress.Text = s);
                    await ArchiveExtractor.ExtractAsync(cand, dest, prog, CancellationToken.None);
                    m.InstallDir = dest;
                    m.IsInstalled = true;
                    m.IsEnabled = true;
                    WorkshopManager.SaveItemState(m);
                    RefreshWorkshopDetails();
                    TxtStatus.Text = $"Установлен локальный мод: {m.Name}";
                    return;
                }
                if (Directory.Exists(cand))
                {
                    m.InstallDir = cand;
                    m.IsInstalled = true;
                    m.IsEnabled = true;
                    WorkshopManager.SaveItemState(m);
                    RefreshWorkshopDetails();
                    TxtStatus.Text = $"Подключён локальный мод: {m.Name}";
                    return;
                }
            }
            MessageBox.Show("У мода не указана ссылка для скачивания.", "Мастерская", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        m.IsBusy = true;
        RefreshWorkshopDetails();
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _pause = new PauseTokenSource();
        BtnPause.IsEnabled = true;
        BtnCancel.IsEnabled = true;

        var destDir = WorkshopManager.GetModInstallDir(_installRoot, m);
        Directory.CreateDirectory(destDir);

        try
        {
            var srcUrl = !string.IsNullOrWhiteSpace(m.DirectUrl) ? m.DirectUrl : m.Url;
            TxtProgress.Text = $"Мастерская: резолв {m.Name}…";
            var (directUrl, fileName) = await _downloader.ResolveAsync(srcUrl, _cts.Token);

            var tmpDir = Path.Combine(_installRoot, "_tmp");
            Directory.CreateDirectory(tmpDir);
            var tmpFile = Path.Combine(tmpDir, GameEntry.Sanitize(fileName));

            var dlProg = new Progress<DownloadProgress>(p =>
            {
                TxtProgress.Text = p.TotalBytes > 0
                    ? $"Мастерская: {p.Percent:0.0}%{p.SpeedText}{p.EtaText}"
                    : $"Мастерская: {p.DownloadedBytes / 1048576.0:0.0} МБ{p.SpeedText}";
            });

            var res = await _downloader.DownloadAsync(directUrl, tmpFile, dlProg, _cts.Token, PromptCredentials, _pause);
            if (!res.Success) throw new Exception(res.Error);

            if (ArchiveExtractor.IsArchive(tmpFile, res.ContentType))
            {
                var exProg = new Progress<string>(s => TxtProgress.Text = s);
                await ArchiveExtractor.ExtractAsync(tmpFile, destDir, exProg, _cts.Token, _pause);
                try { File.Delete(tmpFile); } catch { }
            }
            else
            {
                File.Move(tmpFile, Path.Combine(destDir, Path.GetFileName(tmpFile)), overwrite: true);
            }

            m.InstallDir = destDir;
            m.IsInstalled = true;
            m.IsEnabled = true;
            WorkshopManager.SaveItemState(m);
            TxtStatus.Text = $"Мод установлен: {m.Name}";
            TxtProgress.Text = "";
        }
        catch (ManualDownloadNeededException mex)
        {
            TxtProgress.Text = "";
            var r = MessageBox.Show(mex.Message + "\n\nОткрыть ссылку в браузере?", "Мастерская",
                MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (r == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo { FileName = mex.PageUrl, UseShellExecute = true });
        }
        catch (OperationCanceledException)
        {
            TxtProgress.Text = "Загрузка отменена";
        }
        catch (Exception ex)
        {
            TxtProgress.Text = "";
            MessageBox.Show("Ошибка установки мода:\n" + ex.Message, "Мастерская", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            m.IsBusy = false;
            BtnPause.IsEnabled = false;
            BtnCancel.IsEnabled = false;
            RefreshWorkshopDetails();
            RefreshGameModsSummary();
        }
    }

    private void LaunchWorkshopItem(WorkshopItem m)
    {
        if (string.IsNullOrWhiteSpace(m.InstallDir) || !Directory.Exists(m.InstallDir)) return;
        string? exe = null;
        if (!string.IsNullOrWhiteSpace(m.Exe))
        {
            var cand = Path.Combine(m.InstallDir, m.Exe);
            if (File.Exists(cand)) exe = cand;
        }
        if (exe == null)
        {
            var g = new GameItem(m.Name, m.Url, m.InstallDir, "", true) { SuggestedExe = m.Exe };
            g.AutoFindExe(_installRoot);
            exe = string.IsNullOrWhiteSpace(g.ExePath) ? null : (Path.IsPathRooted(g.ExePath) ? g.ExePath : Path.Combine(_installRoot, g.ExePath));
        }
        if (exe == null || !File.Exists(exe))
        {
            MessageBox.Show("Не найден исполняемый файл мода. Откройте папку мода вручную.", "Мастерская",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = GameItem.ResolveLaunchArgs(m.LaunchArgs, m.InstallDir, exe),
                WorkingDirectory = Path.GetDirectoryName(exe) ?? m.InstallDir,
                UseShellExecute = true
            });
            TxtStatus.Text = $"Запущено: {m.Name}";
        }
        catch (Exception ex)
        {
            MessageBox.Show("Ошибка запуска:\n" + ex.Message, "Мастерская", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnWsToggle_Click(object sender, RoutedEventArgs e)
    {
        var m = SelectedMod;
        if (m == null || !m.IsInstalled) return;
        m.IsEnabled = !m.IsEnabled;
        if (!m.IsEnabled && !string.IsNullOrWhiteSpace(m.AppliedToGame))
            WorkshopManager.RemoveFromGame(m);
        WorkshopManager.SaveItemState(m);
        RefreshWorkshopDetails();
        RefreshGameModsSummary();
        TxtStatus.Text = m.IsEnabled ? $"Мод включён: {m.Name}" : $"Мод выключен: {m.Name}";
    }

    private void BtnWsApply_Click(object sender, RoutedEventArgs e)
    {
        var m = SelectedMod;
        if (m == null || !m.IsInstalled) return;
        var targetName = CmbWsTargetGame.SelectedItem as string;
        var game = _games.FirstOrDefault(x => x.IsInstalled && string.Equals(x.Name, targetName, StringComparison.OrdinalIgnoreCase));
        if (game == null)
        {
            MessageBox.Show("Выберите установленную игру в списке.", "Мастерская", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var (ok, msg) = WorkshopManager.ApplyToGame(m, game, _installRoot);
        MessageBox.Show(msg, "Мастерская", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        RefreshWorkshopDetails();
        RefreshGameModsSummary();
    }

    private void BtnWsDetach_Click(object sender, RoutedEventArgs e)
    {
        var m = SelectedMod;
        if (m == null) return;
        WorkshopManager.RemoveFromGame(m);
        RefreshWorkshopDetails();
        RefreshGameModsSummary();
        TxtStatus.Text = $"Мод снят с игры: {m.Name}";
    }

    private void BtnWsFolder_Click(object sender, RoutedEventArgs e)
    {
        var m = SelectedMod;
        if (m == null || string.IsNullOrWhiteSpace(m.InstallDir) || !Directory.Exists(m.InstallDir)) return;
        Process.Start(new ProcessStartInfo { FileName = m.InstallDir, UseShellExecute = true });
    }

    private void BtnWsDelete_Click(object sender, RoutedEventArgs e)
    {
        var m = SelectedMod;
        if (m == null || !m.IsInstalled) return;
        if (MessageBox.Show($"Удалить установленный мод «{m.Name}»?", "Мастерская",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        WorkshopManager.RemoveFromGame(m);
        // Never delete pre-existing user builds outside _Workshop!
        if (!string.IsNullOrWhiteSpace(m.InstallDir) &&
            m.InstallDir.Contains("_Workshop", StringComparison.OrdinalIgnoreCase) &&
            Directory.Exists(m.InstallDir))
        {
            try { Directory.Delete(m.InstallDir, true); } catch { }
        }
        m.IsInstalled = false;
        m.InstallDir = "";
        WorkshopManager.SaveItemState(m);
        RefreshWorkshopDetails();
        RefreshGameModsSummary();
        TxtStatus.Text = $"Мод удалён: {m.Name}";
    }

    private async void BtnAddMod_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AddModDialog { Owner = this };
        if (dlg.ShowDialog() != true || dlg.CreatedEntry == null) return;

        WorkshopManager.AddCustomEntry(dlg.CreatedEntry);
        var item = WorkshopItem.FromEntry(dlg.CreatedEntry);
        _workshop.Add(item);
        WorkshopList.SelectedItem = item;
        UpdateNavBadges();

        if (!string.IsNullOrWhiteSpace(dlg.LocalArchivePath) && File.Exists(dlg.LocalArchivePath))
        {
            var destDir = WorkshopManager.GetModInstallDir(_installRoot, item);
            item.IsBusy = true;
            RefreshWorkshopDetails();
            try
            {
                var prog = new Progress<string>(s => TxtProgress.Text = s);
                await ArchiveExtractor.ExtractAsync(dlg.LocalArchivePath, destDir, prog, CancellationToken.None);
                item.InstallDir = destDir;
                item.IsInstalled = true;
                item.IsEnabled = true;
                WorkshopManager.SaveItemState(item);
                TxtStatus.Text = $"Локальный мод добавлен: {item.Name}";
                TxtProgress.Text = "";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка распаковки локального мода:\n" + ex.Message, "Мастерская", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                item.IsBusy = false;
                RefreshWorkshopDetails();
            }
        }
        else
        {
            SwitchSection("workshop");
            RefreshWorkshopDetails();
        }
    }

    private void BtnSelfUpdate_Click(object sender, RoutedEventArgs e) => _ = SelfUpdateAsync();
}
