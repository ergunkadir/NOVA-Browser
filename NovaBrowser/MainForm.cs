using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.Text.Json;

namespace NovaBrowser;

public sealed class MainForm : Form
{
    private const string HomeUrl = "https://www.google.com";
    private readonly bool _isPrivate;
    private readonly string _appRoot;
    private readonly string _userDataDirectory;
    private readonly string _downloadsDirectory;
    private readonly DataStore _store;
    private readonly List<BrowserTab> _tabs = new();
    private readonly List<BookmarkEntry> _bookmarks;
    private readonly List<HistoryEntry> _history;
    private readonly List<DownloadEntry> _downloads;
    private AppSettings _settings;
    private CoreWebView2Environment? _environment;
    private BrowserTab? _activeTab;
    private bool _closing;
    private int _blockedRequestCount;

    private readonly FlowLayoutPanel _tabStrip = new();
    private readonly FlowLayoutPanel _bookmarkStrip = new();
    private readonly Panel _pageHost = new();
    private readonly SplitContainer _splitContainer = new();
    private readonly TextBox _addressBar = new();
    private readonly Label _statusLabel = new();
    private readonly Label _privacyLabel = new();
    private readonly Button _backButton;
    private readonly Button _forwardButton;
    private readonly Button _reloadButton;
    private readonly Button _homeButton;
    private readonly Button _bookmarkButton;
    private readonly Button _translateButton;
    private readonly Button _splitButton;
    private readonly Button _menuButton;

    private BrowserTab? _leftTab;
    private BrowserTab? _rightTab;
    private bool _splitMode;
    private bool _focusRightPane;
    private static readonly HttpClient TranslationHttpClient = new() { Timeout = TimeSpan.FromSeconds(25) };

    private static readonly HashSet<string> BlockedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "doubleclick.net", "googleadservices.com", "googlesyndication.com", "adservice.google.com",
        "pagead2.googlesyndication.com", "securepubads.g.doubleclick.net", "adnxs.com",
        "adsrvr.org", "adform.net", "criteo.com", "criteo.net", "taboola.com",
        "outbrain.com", "scorecardresearch.com", "zedo.com", "adcolony.com", "inmobi.com",
        "unityads.unity3d.com", "applovin.com", "branch.io", "appsflyer.com", "adjust.com",
        "hotjar.com", "mixpanel.com", "segment.io", "segment.com", "amplitude.com",
        "clarity.ms", "bat.bing.com", "analytics.tiktok.com", "ads-twitter.com", "pixel.facebook.com",
        "connect.facebook.net", "facebook.net", "ads.linkedin.com", "snap.licdn.com", "quantserve.com",
        "bluekai.com", "demdex.net", "rlcdn.com", "everesttech.net", "mathtag.com",
        "casalemedia.com", "pubmatic.com", "openx.net", "rubiconproject.com", "lijit.com",
        "sharethrough.com", "smartadserver.com", "adroll.com", "exelator.com", "moatads.com",
        "adsafeprotected.com", "serving-sys.com", "bidswitch.net", "contextweb.com", "yieldmo.com",
        "adsymptotic.com", "ad.gt", "adzerk.net", "media.net", "advertising.com", "teads.tv",
        "33across.com", "undertone.com", "chartbeat.com", "parsely.com", "newrelic.com"
    };

    public MainForm(bool isPrivate = false, AppSettings? inheritedSettings = null)
    {
        _isPrivate = isPrivate;
        var localRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _appRoot = isPrivate
            ? Path.Combine(Path.GetTempPath(), "NOVA-Private-" + Guid.NewGuid().ToString("N"))
            : Path.Combine(localRoot, "NOVA Browser");
        _userDataDirectory = Path.Combine(_appRoot, "WebViewData");
        _downloadsDirectory = Path.Combine(_appRoot, "Downloads");
        _store = new DataStore(_appRoot);
        _store.EnsureCreated();
        LoadCachedBlocklist();

        _settings = inheritedSettings ?? (isPrivate ? new AppSettings() : _store.LoadSettings());
        _bookmarks = isPrivate ? new List<BookmarkEntry>() : _store.LoadBookmarks();
        _history = isPrivate ? new List<HistoryEntry>() : _store.LoadHistory();
        _downloads = isPrivate ? new List<DownloadEntry>() : _store.LoadDownloads();

        Text = isPrivate ? "NOVA Browser — Gizli pencere" : "NOVA Browser";
        MinimumSize = new Size(850, 560);
        Size = new Size(1280, 820);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(17, 22, 32);
        ForeColor = Color.FromArgb(230, 236, 245);
        Font = new Font("Segoe UI", 9.5F);
        KeyPreview = true;

        _backButton = MakeButton("‹", 38, "Geri", (_, _) => _activeTab?.View.CoreWebView2?.GoBack());
        _forwardButton = MakeButton("›", 38, "İleri", (_, _) => _activeTab?.View.CoreWebView2?.GoForward());
        _reloadButton = MakeButton("⟳", 38, "Yenile", (_, _) => _activeTab?.View.CoreWebView2?.Reload());
        _homeButton = MakeButton("⌂", 38, "Ana sayfa", (_, _) => Navigate(HomeUrl));
        _bookmarkButton = MakeButton("☆", 42, "Yer imine ekle / kaldır", (_, _) => ToggleBookmark());
        _translateButton = MakeButton("文", 46, "Yazdığın metni seçtiğin dile çevir", (_, _) => ShowTranslateDialog());
        _splitButton = MakeButton("◫", 46, "Ekranı iki web sayfasına böl", async (_, _) => await ToggleSplitViewAsync());
        _menuButton = MakeButton("⋯", 42, "NOVA menüsü", (_, _) => ShowMainMenu());

        BuildInterface();
        FormClosing += OnFormClosing;
        FormClosed += OnFormClosed;
        Shown += async (_, _) => await InitializeBrowserAsync();
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.FromArgb(17, 22, 32),
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        Controls.Add(root);

        var tabsPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(13, 17, 25), Padding = new Padding(7, 5, 7, 4) };
        _tabStrip.Dock = DockStyle.Fill;
        _tabStrip.WrapContents = false;
        _tabStrip.AutoScroll = true;
        _tabStrip.BackColor = Color.Transparent;
        tabsPanel.Controls.Add(_tabStrip);
        var newTab = MakeButton("+", 34, "Yeni sekme (Ctrl+T)", async (_, _) => await CreateTabAsync(HomeUrl));
        newTab.Dock = DockStyle.Right;
        tabsPanel.Controls.Add(newTab);
        var privateTab = MakeButton("◉", 34, "Gizli pencere (Ctrl+Shift+N)", (_, _) => OpenPrivateWindow());
        privateTab.Dock = DockStyle.Right;
        tabsPanel.Controls.Add(privateTab);
        root.Controls.Add(tabsPanel, 0, 0);

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 10,
            RowCount = 1,
            Padding = new Padding(8, 7, 8, 7),
            BackColor = Color.FromArgb(22, 29, 42)
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        toolbar.Controls.Add(_backButton, 0, 0);
        toolbar.Controls.Add(_forwardButton, 1, 0);
        toolbar.Controls.Add(_reloadButton, 2, 0);
        toolbar.Controls.Add(_homeButton, 3, 0);

        _addressBar.Dock = DockStyle.Fill;
        _addressBar.Font = new Font("Segoe UI", 10.5F);
        _addressBar.BackColor = Color.FromArgb(34, 43, 59);
        _addressBar.ForeColor = Color.FromArgb(240, 244, 250);
        _addressBar.BorderStyle = BorderStyle.FixedSingle;
        _addressBar.Margin = new Padding(5, 1, 5, 1);
        _addressBar.Text = "Google'da ara veya adres yaz";
        _addressBar.Enter += (_, _) => { if (_addressBar.Text == "Google'da ara veya adres yaz") _addressBar.Clear(); };
        _addressBar.KeyDown += AddressBar_KeyDown;
        toolbar.Controls.Add(_addressBar, 4, 0);
        toolbar.Controls.Add(_bookmarkButton, 5, 0);
        toolbar.Controls.Add(_translateButton, 6, 0);
        toolbar.Controls.Add(_splitButton, 7, 0);
        toolbar.Controls.Add(MakeButton("PDF", 46, "Sayfayı PDF olarak kaydet", async (_, _) => await SaveCurrentPageAsPdfAsync()), 8, 0);
        toolbar.Controls.Add(_menuButton, 9, 0);
        root.Controls.Add(toolbar, 0, 1);

        var bookmarkPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(19, 25, 36), Padding = new Padding(8, 3, 8, 3) };
        _bookmarkStrip.Dock = DockStyle.Fill;
        _bookmarkStrip.WrapContents = false;
        _bookmarkStrip.AutoScroll = true;
        _bookmarkStrip.BackColor = Color.Transparent;
        bookmarkPanel.Controls.Add(_bookmarkStrip);
        root.Controls.Add(bookmarkPanel, 0, 2);

        _pageHost.Dock = DockStyle.Fill;
        _pageHost.BackColor = Color.FromArgb(17, 22, 32);
        _splitContainer.Dock = DockStyle.Fill;
        _splitContainer.Orientation = Orientation.Vertical;
        _splitContainer.SplitterWidth = 6;
        _splitContainer.BackColor = Color.FromArgb(17, 22, 32);
        _splitContainer.Panel1.BackColor = Color.FromArgb(17, 22, 32);
        _splitContainer.Panel2.BackColor = Color.FromArgb(17, 22, 32);
        _splitContainer.Panel2Collapsed = true;
        _pageHost.Controls.Add(_splitContainer);
        root.Controls.Add(_pageHost, 0, 3);

        var status = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(13, 17, 25), Padding = new Padding(10, 3, 10, 3) };
        _statusLabel.Dock = DockStyle.Left;
        _statusLabel.AutoSize = true;
        _statusLabel.Text = _isPrivate ? "Gizli mod · Geçmiş kaydedilmiyor" : "Hazır";
        _statusLabel.ForeColor = Color.FromArgb(153, 166, 185);
        _privacyLabel.Dock = DockStyle.Right;
        _privacyLabel.AutoSize = true;
        _privacyLabel.ForeColor = Color.FromArgb(109, 190, 157);
        _privacyLabel.Text = _isPrivate ? "GİZLİ MOD" : (_settings.AdBlockEnabled ? "KORUMA AÇIK" : "KORUMA KAPALI");
        status.Controls.Add(_statusLabel);
        status.Controls.Add(_privacyLabel);
        root.Controls.Add(status, 0, 4);

        RefreshBookmarkBar();
        UpdateNavigationButtons();
    }

    private Button MakeButton(string text, int width, string tooltip, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            Width = width,
            Height = 34,
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 0, 2, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(34, 43, 59),
            ForeColor = Color.FromArgb(225, 233, 244),
            Font = new Font("Segoe UI", text.Length > 2 ? 9F : 15F, FontStyle.Regular),
            Cursor = Cursors.Hand,
            TabStop = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(53, 67, 89);
        button.Click += onClick;
        new ToolTip().SetToolTip(button, tooltip);
        return button;
    }

    private async Task InitializeBrowserAsync()
    {
        try
        {
            Directory.CreateDirectory(_userDataDirectory);
            Directory.CreateDirectory(_downloadsDirectory);

            var environmentOptions = new CoreWebView2EnvironmentOptions();
            if (_settings.UseProxy && IsValidProxy(_settings.ProxyAddress))
            {
                environmentOptions.AdditionalBrowserArguments = $"--proxy-server={_settings.ProxyAddress} --proxy-bypass-list=<-loopback>";
            }

            _environment = await CoreWebView2Environment.CreateAsync(null, _userDataDirectory, environmentOptions);

            var restored = (!_isPrivate && _settings.RestoreSession) ? _store.LoadSession() : new List<string>();
            restored = restored.Where(IsWebUrl).Distinct().Take(8).ToList();
            if (restored.Count > 0)
            {
                foreach (var url in restored)
                    await CreateTabAsync(url, _tabs.Count == 0);
            }
            else
            {
                await CreateTabAsync(HomeUrl, true);
            }

            _statusLabel.Text = _isPrivate ? "Gizli mod etkin · Bu pencerenin geçmişi saklanmaz" : "NOVA hazır";
            _ = RefreshBlocklistIfNeededAsync();
        }
        catch (Exception ex)
        {
            var result = MessageBox.Show(
                "NOVA Browser başlatılamadı. Microsoft Edge WebView2 Runtime kurulu olmayabilir.\n\n" + ex.Message +
                "\n\nWebView2 Runtime indirme sayfası açılsın mı?",
                "NOVA Browser", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
            if (result == DialogResult.Yes)
                OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
        }
    }

    private async Task<BrowserTab?> CreateTabAsync(string? url = null, bool activate = true)
    {
        if (_environment is null) return null;

        var view = new WebView2 { Dock = DockStyle.Fill, Visible = false, BackColor = Color.FromArgb(17, 22, 32) };
        _splitContainer.Panel1.Controls.Add(view);
        var tab = new BrowserTab(view) { Title = "Yeni sekme" };
        view.GotFocus += (_, _) => OnBrowserViewFocused(tab);
        view.MouseDown += (_, _) => OnBrowserViewFocused(tab);

        try
        {
            await view.EnsureCoreWebView2Async(_environment);
            ConfigureWebView(tab);
            BuildTabHeader(tab);
            _tabs.Add(tab);
            if (activate) ActivateTab(tab);
            view.CoreWebView2.Navigate(string.IsNullOrWhiteSpace(url) ? HomeUrl : url);
            return tab;
        }
        catch (Exception ex)
        {
            view.Parent?.Controls.Remove(view);
            view.Dispose();
            MessageBox.Show("Sekme açılamadı: " + ex.Message, "NOVA Browser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }
    }

    private void ConfigureWebView(BrowserTab tab)
    {
        var core = tab.View.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = true;
        core.Settings.IsPasswordAutosaveEnabled = true;
        core.Settings.IsPasswordAutofillEnabled = true;
        core.Settings.IsGeneralAutofillEnabled = true;

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, args) =>
        {
            if (!_settings.AdBlockEnabled || !Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out var uri)) return;
            if (!IsBlockedHost(uri.Host)) return;
            try
            {
                args.Response = _environment!.CreateWebResourceResponse(null, 204, "Blocked by NOVA", "Content-Type: text/plain");
                Interlocked.Increment(ref _blockedRequestCount);
            }
            catch { /* A failed block should never stop normal navigation. */ }
        };

        core.NavigationStarting += (_, args) =>
        {
            if (ReferenceEquals(_activeTab, tab))
            {
                _addressBar.Text = args.Uri;
                _statusLabel.Text = "Bağlanıyor…";
            }
        };

        core.SourceChanged += (_, _) =>
        {
            if (ReferenceEquals(_activeTab, tab))
            {
                var address = core.Source;
                if (!string.IsNullOrWhiteSpace(address)) _addressBar.Text = address;
                UpdateSecurityStatus();
                UpdateNavigationButtons();
            }
        };

        core.NavigationCompleted += (_, args) =>
        {
            tab.Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "Yeni sekme" : core.DocumentTitle;
            UpdateTabHeader(tab);
            if (ReferenceEquals(_activeTab, tab))
            {
                _addressBar.Text = core.Source;
                _statusLabel.Text = args.IsSuccess ? "Sayfa yüklendi" : "Sayfa yüklenemedi veya bağlantı kesildi";
                UpdateSecurityStatus();
                UpdateNavigationButtons();
                UpdateBookmarkButton();
                Text = (_isPrivate ? "NOVA Browser — Gizli pencere" : "NOVA Browser") + " · " + tab.Title;
            }

            if (args.IsSuccess && !_isPrivate && IsWebUrl(core.Source))
            {
                var item = new HistoryEntry { Title = tab.Title, Url = core.Source, VisitedAt = DateTime.Now };
                _history.RemoveAll(x => string.Equals(x.Url, item.Url, StringComparison.OrdinalIgnoreCase));
                _history.Insert(0, item);
                if (_history.Count > 5000) _history.RemoveRange(5000, _history.Count - 5000);
                _store.SaveHistory(_history);
            }
        };

        core.DocumentTitleChanged += (_, _) =>
        {
            tab.Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "Yeni sekme" : core.DocumentTitle;
            UpdateTabHeader(tab);
            if (ReferenceEquals(_activeTab, tab)) Text = "NOVA Browser · " + tab.Title;
        };

        core.DownloadStarting += (_, args) =>
        {
            try
            {
                Directory.CreateDirectory(_downloadsDirectory);
                var fileName = Path.GetFileName(args.ResultFilePath);
                if (string.IsNullOrWhiteSpace(fileName)) fileName = "indirilen-dosya";
                var target = GetUniqueFilePath(Path.Combine(_downloadsDirectory, fileName));
                args.ResultFilePath = target;
                var entry = new DownloadEntry { FileName = Path.GetFileName(target), FilePath = target, StartedAt = DateTime.Now };
                if (!_isPrivate)
                {
                    _downloads.Insert(0, entry);
                    _store.SaveDownloads(_downloads);
                }
                _statusLabel.Text = "İndirme başladı: " + entry.FileName;
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "İndirme konumu ayarlanamadı: " + ex.Message;
            }
        };

        core.NewWindowRequested += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var newTab = await CreateTabAsync("about:blank");
                if (newTab != null) args.NewWindow = newTab.View.CoreWebView2;
                args.Handled = true;
            }
            finally
            {
                deferral.Complete();
            }
        };
    }

    private string BlocklistFile => Path.Combine(_appRoot, "adblock-hosts.txt");

    private void LoadCachedBlocklist()
    {
        try
        {
            if (!File.Exists(BlocklistFile)) return;
            foreach (var line in File.ReadLines(BlocklistFile))
                if (TryReadHostsDomain(line, out var domain)) BlockedHosts.Add(domain);
        }
        catch { /* The built-in list remains available if the cache is damaged. */ }
    }

    private async Task RefreshBlocklistIfNeededAsync()
    {
        try
        {
            if (File.Exists(BlocklistFile) && File.GetLastWriteTimeUtc(BlocklistFile) > DateTime.UtcNow.AddDays(-7)) return;
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            using var response = await client.GetAsync("https://raw.githubusercontent.com/StevenBlack/hosts/master/hosts", HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            var content = await response.Content.ReadAsStringAsync();
            if (content.Length < 1000 || content.Length > 25_000_000) return;

            var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in content.Split('\n'))
                if (TryReadHostsDomain(line, out var domain)) domains.Add(domain);
            if (domains.Count < 1000) return;

            foreach (var domain in domains) BlockedHosts.Add(domain);
            File.WriteAllLines(BlocklistFile, domains);
            if (ReferenceEquals(_activeTab, _tabs.FirstOrDefault()))
                _statusLabel.Text = $"Reklam koruması güncellendi · {domains.Count:N0} alan adı";
        }
        catch
        {
            // Offline startup is expected to work with the built-in and cached lists.
        }
    }

    private static bool TryReadHostsDomain(string line, out string domain)
    {
        domain = "";
        line = line.Trim();
        if (line.Length == 0 || line.StartsWith('#')) return false;
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || (parts[0] != "0.0.0.0" && parts[0] != "127.0.0.1" && parts[0] != "::")) return false;
        var candidate = parts[1].Trim().TrimEnd('.').ToLowerInvariant();
        if (candidate == "localhost" || candidate == "localhost.localdomain" || candidate == "broadcasthost" ||
            candidate == "0.0.0.0" || !candidate.Contains('.') || candidate.Contains('/') || candidate.Contains('*')) return false;
        domain = candidate;
        return true;
    }

    private static bool IsBlockedHost(string host)
    {
        host = host.Trim('.');
        if (BlockedHosts.Contains(host)) return true;
        var parts = host.Split('.');
        for (var i = 1; i < parts.Length - 1; i++)
        {
            var parent = string.Join(".", parts.Skip(i));
            if (BlockedHosts.Contains(parent)) return true;
        }
        return false;
    }

    private static bool IsWebUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private static bool IsValidProxy(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals("socks4", StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals("socks5", StringComparison.OrdinalIgnoreCase)) && uri.Port > 0;
    }

    private static string GetUniqueFilePath(string path)
    {
        if (!File.Exists(path)) return path;
        var directory = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        for (var i = 1; i < 10000; i++)
        {
            var candidate = Path.Combine(directory, $"{name} ({i}){extension}");
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(directory, Guid.NewGuid().ToString("N") + extension);
    }

    private void BuildTabHeader(BrowserTab tab)
    {
        var header = new Panel
        {
            Width = 190,
            Height = 32,
            Margin = new Padding(1, 0, 4, 0),
            BackColor = Color.FromArgb(27, 35, 49)
        };
        var select = new Button
        {
            Text = "Yeni sekme",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Color.FromArgb(203, 214, 229),
            Font = new Font("Segoe UI", 9F),
            Cursor = Cursors.Hand
        };
        select.FlatAppearance.BorderSize = 0;
        select.Click += (_, _) => ActivateTab(tab);
        var close = new Button
        {
            Text = "×",
            Dock = DockStyle.Right,
            Width = 29,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Color.FromArgb(160, 174, 195),
            Font = new Font("Segoe UI", 12F),
            Cursor = Cursors.Hand
        };
        close.FlatAppearance.BorderSize = 0;
        close.Click += (_, _) => CloseTab(tab);
        header.Controls.Add(select);
        header.Controls.Add(close);
        tab.Header = header;
        tab.HeaderButton = select;
        _tabStrip.Controls.Add(header);
    }

    private void UpdateTabHeader(BrowserTab tab)
    {
        if (tab.HeaderButton == null) return;
        var title = string.IsNullOrWhiteSpace(tab.Title) ? "Yeni sekme" : tab.Title;
        tab.HeaderButton.Text = title.Length > 22 ? title[..22] + "…" : title;
        new ToolTip().SetToolTip(tab.HeaderButton, title);
    }

    private void ActivateTab(BrowserTab tab)
    {
        if (!_tabs.Contains(tab)) return;

        if (_splitMode)
        {
            if (_focusRightPane)
            {
                if (ReferenceEquals(tab, _leftTab))
                    (_leftTab, _rightTab) = (_rightTab, _leftTab);
                else
                    _rightTab = tab;
                _activeTab = _rightTab;
            }
            else
            {
                if (ReferenceEquals(tab, _rightTab))
                    (_leftTab, _rightTab) = (_rightTab, _leftTab);
                else
                    _leftTab = tab;
                _activeTab = _leftTab;
            }
        }
        else
        {
            _activeTab = tab;
            _leftTab = tab;
            _rightTab = null;
        }

        ArrangeBrowserViews();
        RefreshActiveTabChrome();
        tab.View.Focus();
    }

    private void OnBrowserViewFocused(BrowserTab tab)
    {
        if (!_tabs.Contains(tab)) return;
        if (_splitMode)
        {
            if (ReferenceEquals(tab, _rightTab)) _focusRightPane = true;
            else if (ReferenceEquals(tab, _leftTab)) _focusRightPane = false;
        }
        _activeTab = tab;
        RefreshActiveTabChrome();
    }

    private void RefreshActiveTabChrome()
    {
        if (_activeTab == null) return;
        _addressBar.Text = _activeTab.View.CoreWebView2?.Source ?? "";
        UpdateNavigationButtons();
        UpdateSecurityStatus();
        UpdateBookmarkButton();
        Text = (_isPrivate ? "NOVA Browser — Gizli pencere" : "NOVA Browser") + " · " + _activeTab.Title;
        foreach (var item in _tabs)
        {
            if (item.Header != null)
            {
                var selected = ReferenceEquals(item, _activeTab) ||
                    (_splitMode && (ReferenceEquals(item, _leftTab) || ReferenceEquals(item, _rightTab)));
                item.Header.BackColor = selected ? Color.FromArgb(48, 62, 83) : Color.FromArgb(27, 35, 49);
            }
        }
    }

    private void ArrangeBrowserViews()
    {
        if (_splitMode)
        {
            if (_leftTab == null || !_tabs.Contains(_leftTab))
                _leftTab = _tabs.FirstOrDefault(x => !ReferenceEquals(x, _rightTab));
            if (_rightTab == null || !_tabs.Contains(_rightTab) || ReferenceEquals(_leftTab, _rightTab))
                _rightTab = _tabs.FirstOrDefault(x => !ReferenceEquals(x, _leftTab));
            if (_leftTab == null || _rightTab == null)
            {
                _splitMode = false;
                _rightTab = null;
                _activeTab = _leftTab ?? _tabs.FirstOrDefault();
            }
        }

        _splitContainer.SuspendLayout();
        try
        {
            if (_splitMode)
            {
                _splitContainer.Panel2Collapsed = false;
                foreach (var tab in _tabs)
                {
                    var targetPanel = ReferenceEquals(tab, _rightTab)
                        ? _splitContainer.Panel2
                        : _splitContainer.Panel1;
                    if (!ReferenceEquals(tab.View.Parent, targetPanel))
                    {
                        tab.View.Visible = false;
                        tab.View.Parent?.Controls.Remove(tab.View);
                        targetPanel.Controls.Add(tab.View);
                    }
                    tab.View.Dock = DockStyle.Fill;
                    tab.View.Visible = ReferenceEquals(tab, _leftTab) || ReferenceEquals(tab, _rightTab);
                }
                _leftTab?.View.BringToFront();
                _rightTab?.View.BringToFront();
                _splitButton.Text = "◧";
                new ToolTip().SetToolTip(_splitButton, "Bölünmüş ekranı kapat");
            }
            else
            {
                _splitContainer.Panel2Collapsed = true;
                foreach (var tab in _tabs)
                {
                    if (!ReferenceEquals(tab.View.Parent, _splitContainer.Panel1))
                    {
                        tab.View.Visible = false;
                        tab.View.Parent?.Controls.Remove(tab.View);
                        _splitContainer.Panel1.Controls.Add(tab.View);
                    }
                    tab.View.Dock = DockStyle.Fill;
                    tab.View.Visible = ReferenceEquals(tab, _activeTab);
                }
                _activeTab?.View.BringToFront();
                _leftTab = _activeTab;
                _rightTab = null;
                _focusRightPane = false;
                _splitButton.Text = "◫";
                new ToolTip().SetToolTip(_splitButton, "Ekranı iki web sayfasına böl");
            }
        }
        finally
        {
            _splitContainer.ResumeLayout(true);
        }
    }

    private async Task ToggleSplitViewAsync()
    {
        if (!_splitMode)
        {
            var primary = _activeTab ?? _tabs.FirstOrDefault();
            if (primary == null) return;
            var secondary = _tabs.FirstOrDefault(x => !ReferenceEquals(x, primary));
            if (secondary == null)
                secondary = await CreateTabAsync(HomeUrl, false);
            if (secondary == null) return;

            _leftTab = primary;
            _rightTab = secondary;
            _activeTab = primary;
            _focusRightPane = false;
            _splitMode = true;
            _splitContainer.Panel2Collapsed = false;
            if (_splitContainer.Width > 500)
                _splitContainer.SplitterDistance = Math.Clamp(_splitContainer.Width / 2, 240, _splitContainer.Width - 246);
            _splitContainer.Panel1MinSize = 240;
            _splitContainer.Panel2MinSize = 240;
            ArrangeBrowserViews();
            _statusLabel.Text = "Bölünmüş ekran açık · Sağ sayfaya tıklayarak o panelde gezinebilirsin";
        }
        else
        {
            _activeTab = _focusRightPane ? _rightTab : _leftTab;
            _activeTab ??= _leftTab ?? _tabs.FirstOrDefault();
            _splitMode = false;
            ArrangeBrowserViews();
            _statusLabel.Text = "Bölünmüş ekran kapatıldı";
        }
        RefreshActiveTabChrome();
    }

    private void CloseTab(BrowserTab tab)
    {
        if (!_tabs.Contains(tab)) return;
        var index = _tabs.IndexOf(tab);
        var wasActive = ReferenceEquals(_activeTab, tab);
        _tabs.Remove(tab);
        if (tab.Header != null) _tabStrip.Controls.Remove(tab.Header);
        tab.View.Parent?.Controls.Remove(tab.View);
        tab.View.Dispose();

        if (_tabs.Count == 0)
        {
            Close();
            return;
        }

        if (ReferenceEquals(_leftTab, tab))
            _leftTab = _tabs.FirstOrDefault(x => !ReferenceEquals(x, _rightTab));
        if (ReferenceEquals(_rightTab, tab))
            _rightTab = _tabs.FirstOrDefault(x => !ReferenceEquals(x, _leftTab));

        if (_splitMode && (_leftTab == null || _rightTab == null))
        {
            _splitMode = false;
            _activeTab = _leftTab ?? _rightTab ?? _tabs[Math.Min(index, _tabs.Count - 1)];
            _focusRightPane = false;
        }
        else if (_splitMode)
        {
            if (wasActive || !_tabs.Contains(_activeTab!))
                _activeTab = _focusRightPane ? _rightTab : _leftTab;
        }
        else if (wasActive || !_tabs.Contains(_activeTab!))
        {
            _activeTab = _tabs[Math.Min(index, _tabs.Count - 1)];
            _leftTab = _activeTab;
        }

        ArrangeBrowserViews();
        RefreshActiveTabChrome();
    }

    private void UpdateNavigationButtons()
    {
        var core = _activeTab?.View.CoreWebView2;
        _backButton.Enabled = core?.CanGoBack ?? false;
        _forwardButton.Enabled = core?.CanGoForward ?? false;
        _backButton.ForeColor = _backButton.Enabled ? Color.White : Color.FromArgb(105, 116, 134);
        _forwardButton.ForeColor = _forwardButton.Enabled ? Color.White : Color.FromArgb(105, 116, 134);
    }

    private void UpdateSecurityStatus()
    {
        var source = _activeTab?.View.CoreWebView2?.Source ?? "";
        var secure = source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        _statusLabel.Text = secure ? "🔒 HTTPS bağlantısı" : (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "Şifrelenmemiş HTTP bağlantısı" : "NOVA");
    }

    private void UpdateBookmarkButton()
    {
        var url = _activeTab?.View.CoreWebView2?.Source ?? "";
        var saved = _bookmarks.Any(x => string.Equals(x.Url, url, StringComparison.OrdinalIgnoreCase));
        _bookmarkButton.Text = saved ? "★" : "☆";
        _bookmarkButton.ForeColor = saved ? Color.FromArgb(246, 196, 91) : Color.FromArgb(225, 233, 244);
    }

    private void Navigate(string url)
    {
        if (_activeTab?.View.CoreWebView2 == null) return;
        try
        {
            _activeTab.View.CoreWebView2.Navigate(url);
            _activeTab.View.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Adres açılamadı: " + ex.Message, "NOVA Browser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private string NormalizeAddress(string input)
    {
        input = input.Trim();
        if (string.IsNullOrWhiteSpace(input)) return HomeUrl;
        if (Uri.TryCreate(input, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == "http" || absolute.Scheme == "https")) return absolute.ToString();
        if (!input.Contains(' ') && (input.Contains('.') || input.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)))
            return "https://" + input;
        var search = string.IsNullOrWhiteSpace(_settings.SearchEngine) ? "https://www.google.com/search?q=" : _settings.SearchEngine;
        return search + Uri.EscapeDataString(input);
    }

    private void AddressBar_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        var target = NormalizeAddress(_addressBar.Text);
        _addressBar.SelectAll();
        Navigate(target);
        e.SuppressKeyPress = true;
    }

    private void ToggleBookmark()
    {
        var core = _activeTab?.View.CoreWebView2;
        if (core == null || !IsWebUrl(core.Source)) return;
        var existing = _bookmarks.FirstOrDefault(x => string.Equals(x.Url, core.Source, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            _bookmarks.Remove(existing);
            _statusLabel.Text = "Yer imi kaldırıldı";
        }
        else
        {
            _bookmarks.Insert(0, new BookmarkEntry { Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? core.Source : core.DocumentTitle, Url = core.Source });
            _statusLabel.Text = "Yer imi kaydedildi";
        }
        if (!_isPrivate) _store.SaveBookmarks(_bookmarks);
        RefreshBookmarkBar();
        UpdateBookmarkButton();
    }

    private void RefreshBookmarkBar()
    {
        _bookmarkStrip.SuspendLayout();
        _bookmarkStrip.Controls.Clear();
        var label = new Label
        {
            Text = "YER İMLERİ",
            ForeColor = Color.FromArgb(113, 130, 153),
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(3, 7, 10, 0)
        };
        _bookmarkStrip.Controls.Add(label);
        foreach (var bookmark in _bookmarks.Take(20))
        {
            var caption = bookmark.Title.Length > 20 ? bookmark.Title[..20] + "…" : bookmark.Title;
            var button = MakeButton("◆  " + caption, Math.Clamp(caption.Length * 7 + 30, 82, 190), bookmark.Url,
                (_, _) => Navigate(bookmark.Url));
            button.Height = 28;
            button.Margin = new Padding(2, 0, 4, 0);
            button.Font = new Font("Segoe UI", 8.5F);
            _bookmarkStrip.Controls.Add(button);
        }
        var all = MakeButton("Tümü", 55, "Tüm yer imleri", (_, _) => ShowBookmarks());
        all.Height = 28;
        all.Margin = new Padding(5, 0, 2, 0);
        _bookmarkStrip.Controls.Add(all);
        _bookmarkStrip.ResumeLayout();
    }

    private async Task SaveCurrentPageAsPdfAsync()
    {
        var core = _activeTab?.View.CoreWebView2;
        if (core == null) return;
        using var dialog = new SaveFileDialog
        {
            Title = "Sayfayı PDF olarak kaydet",
            Filter = "PDF dosyası (*.pdf)|*.pdf",
            FileName = MakeSafeFileName(string.IsNullOrWhiteSpace(core.DocumentTitle) ? "NOVA-Sayfa" : core.DocumentTitle) + ".pdf",
            InitialDirectory = _downloadsDirectory
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var success = await core.PrintToPdfAsync(dialog.FileName);
            _statusLabel.Text = success ? "PDF kaydedildi: " + Path.GetFileName(dialog.FileName) : "PDF kaydedilemedi";
            if (success && !_isPrivate)
            {
                _downloads.Insert(0, new DownloadEntry { FileName = Path.GetFileName(dialog.FileName), FilePath = dialog.FileName, StartedAt = DateTime.Now });
                _store.SaveDownloads(_downloads);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("PDF oluşturulamadı: " + ex.Message, "NOVA Browser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string MakeSafeFileName(string value)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '-');
        value = value.Trim();
        return string.IsNullOrWhiteSpace(value) ? "NOVA-Sayfa" : value;
    }

    private void ShowTranslateDialog()
    {
        using var dialog = new Form
        {
            Text = "NOVA · Metin çevir",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(760, 650),
            MinimumSize = new Size(620, 520),
            BackColor = Color.FromArgb(22, 29, 42),
            ForeColor = Color.FromArgb(230, 236, 245),
            Font = new Font("Segoe UI", 9.5F)
        };

        var translationInProgress = false;
        dialog.FormClosing += (_, e) => { if (translationInProgress) e.Cancel = true; };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(18),
            BackColor = Color.FromArgb(22, 29, 42)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
        dialog.Controls.Add(layout);

        var heading = new Label
        {
            Text = "METİN ÇEVİRİSİ",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Color.FromArgb(112, 190, 164),
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(heading, 0, 0);

        var controls = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 5, 0, 4),
            BackColor = Color.Transparent
        };
        var languageLabel = new Label
        {
            Text = "Hedef dil:", Width = 72, Height = 32,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(190, 202, 219)
        };
        var language = new ComboBox
        {
            Width = 190, Height = 32,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Color.FromArgb(34, 43, 59),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        language.Items.AddRange(new object[]
        {
            new LanguageOption("Türkçe", "tr"), new LanguageOption("İngilizce", "en"),
            new LanguageOption("Almanca", "de"), new LanguageOption("Fransızca", "fr"),
            new LanguageOption("İspanyolca", "es"), new LanguageOption("İtalyanca", "it"),
            new LanguageOption("Arapça", "ar"), new LanguageOption("Rusça", "ru"),
            new LanguageOption("Azerice", "az"), new LanguageOption("Farsça", "fa"),
            new LanguageOption("Japonca", "ja"), new LanguageOption("Korece", "ko"),
            new LanguageOption("Çince (Basitleştirilmiş)", "zh-CN"), new LanguageOption("Çince (Geleneksel)", "zh-TW"),
            new LanguageOption("Portekizce", "pt"), new LanguageOption("Hollandaca", "nl"),
            new LanguageOption("Ukraynaca", "uk"), new LanguageOption("Yunanca", "el"),
            new LanguageOption("Lehçe", "pl"), new LanguageOption("Hintçe", "hi"),
            new LanguageOption("Endonezce", "id"), new LanguageOption("İsveççe", "sv"),
            new LanguageOption("Norveççe", "no"), new LanguageOption("İbranice", "he")
        });
        language.DisplayMember = nameof(LanguageOption.Name);
        language.SelectedIndex = 0;
        var translate = DialogButton("Çevir", 0, 0, true);
        translate.Width = 110;
        translate.Margin = new Padding(12, 0, 0, 0);
        controls.Controls.AddRange(new Control[] { languageLabel, language, translate });
        layout.Controls.Add(controls, 0, 1);

        var sourceLabel = new Label
        {
            Text = "Çevrilecek metin · Kaynak dil otomatik algılanır",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(190, 202, 219),
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(sourceLabel, 0, 2);

        var source = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(15, 20, 30),
            ForeColor = Color.FromArgb(232, 238, 247),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10F),
            MaxLength = 5000,
            PlaceholderText = "Çevirmek istediğin metni buraya yaz veya yapıştır…"
        };
        layout.Controls.Add(source, 0, 3);

        var resultLabel = new Label
        {
            Text = "Çeviri sonucu",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(190, 202, 219),
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(resultLabel, 0, 4);

        var resultPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(15, 20, 30) };
        var translated = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(15, 20, 30),
            ForeColor = Color.FromArgb(214, 231, 224),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10F)
        };
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Color.FromArgb(22, 29, 42), Padding = new Padding(8, 6, 8, 6) };
        var privacyNote = new Label
        {
            Text = "Gizlilik: Çevirmek için yazdığın metin Google Translate hizmetine gönderilir. Şifre veya özel bilgi yazma.",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(225, 184, 124),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8F)
        };
        var copy = DialogButton("Sonucu kopyala", 0, 0, false);
        copy.Dock = DockStyle.Right;
        copy.Width = 135;
        bottom.Controls.Add(privacyNote);
        bottom.Controls.Add(copy);
        resultPanel.Controls.Add(translated);
        resultPanel.Controls.Add(bottom);
        layout.Controls.Add(resultPanel, 0, 5);

        translate.Click += async (_, _) =>
        {
            var text = source.Text.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show(dialog, "Önce çevrilecek metni yaz.", "NOVA Translate", MessageBoxButtons.OK, MessageBoxIcon.Information);
                source.Focus();
                return;
            }
            if (language.SelectedItem is not LanguageOption selectedLanguage) return;

            translationInProgress = true;
            translate.Enabled = false;
            translated.Clear();
            translate.Text = "Çevriliyor…";
            try
            {
                translated.Text = await TranslateTextAsync(text, selectedLanguage.Code);
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog,
                    "Çeviri tamamlanamadı. İnternet bağlantını kontrol edip tekrar dene.\n\n" + ex.Message,
                    "NOVA Translate", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                translationInProgress = false;
                translate.Enabled = true;
                translate.Text = "Çevir";
            }
        };

        copy.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(translated.Text)) return;
            try
            {
                Clipboard.SetText(translated.Text);
                _statusLabel.Text = "Çeviri panoya kopyalandı";
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, "Panoya kopyalanamadı: " + ex.Message, "NOVA Browser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        dialog.ShowDialog(this);
    }

    private static async Task<string> TranslateTextAsync(string text, string targetLanguage)
    {
        var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=" +
            Uri.EscapeDataString(targetLanguage) + "&dt=t&q=" + Uri.EscapeDataString(text);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (compatible; NOVA-Browser/1.1)");
        using var response = await TranslationHttpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
            throw new InvalidDataException("Çeviri sunucusundan beklenmeyen yanıt alındı.");

        var segments = document.RootElement[0];
        var pieces = new List<string>();
        foreach (var segment in segments.EnumerateArray())
        {
            if (segment.ValueKind == JsonValueKind.Array && segment.GetArrayLength() > 0 &&
                segment[0].ValueKind == JsonValueKind.String)
            {
                pieces.Add(segment[0].GetString() ?? "");
            }
        }
        var translated = string.Concat(pieces);
        if (string.IsNullOrWhiteSpace(translated))
            throw new InvalidDataException("Çeviri sonucu boş döndü.");
        return translated;
    }

    private void ShowMainMenu()
    {
        var menu = new ContextMenuStrip
        {
            BackColor = Color.FromArgb(27, 35, 49),
            ForeColor = Color.FromArgb(232, 238, 247),
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5F)
        };
        menu.Items.Add("Yer imleri", null, (_, _) => ShowBookmarks());
        menu.Items.Add("Geçmiş", null, (_, _) => ShowHistory());
        menu.Items.Add("İndirilenler", null, (_, _) => ShowDownloads());
        menu.Items.Add("Metin çevir", null, (_, _) => ShowTranslateDialog());
        menu.Items.Add("Ekranı böl / Bölmeyi kapat", null, async (_, _) => await ToggleSplitViewAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Gizlilik ve proxy ayarları", null, (_, _) => ShowSettings());
        menu.Items.Add("Gizli pencere aç", null, (_, _) => OpenPrivateWindow());
        menu.Items.Add("Reklam engelleme: " + (_settings.AdBlockEnabled ? "Açık" : "Kapalı"), null, (_, _) => ToggleAdBlock());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Yakınlaştır", null, (_, _) => ChangeZoom(0.1));
        menu.Items.Add("Uzaklaştır", null, (_, _) => ChangeZoom(-0.1));
        menu.Items.Add("Yakınlaştırmayı sıfırla", null, (_, _) => { if (_activeTab?.View.CoreWebView2 != null) _activeTab.View.CoreWebView2.ZoomFactor = 1; });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("NOVA hakkında", null, (_, _) => ShowAbout());
        menu.Items.Add("Çıkış", null, (_, _) => Close());
        menu.Show(_menuButton, new Point(0, _menuButton.Height));
    }

    private void ChangeZoom(double delta)
    {
        if (_activeTab?.View.CoreWebView2 == null) return;
        _activeTab.View.CoreWebView2.ZoomFactor = Math.Clamp(_activeTab.View.CoreWebView2.ZoomFactor + delta, 0.5, 2.5);
    }

    private void ToggleAdBlock()
    {
        _settings.AdBlockEnabled = !_settings.AdBlockEnabled;
        if (!_isPrivate) _store.SaveSettings(_settings);
        _privacyLabel.Text = _settings.AdBlockEnabled ? "KORUMA AÇIK" : "KORUMA KAPALI";
        _statusLabel.Text = "Reklam engelleme " + (_settings.AdBlockEnabled ? "açıldı" : "kapatıldı");
    }

    private void ShowSettings()
    {
        using var dialog = new Form
        {
            Text = "NOVA · Ayarlar",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(540, 390),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.FromArgb(22, 29, 42),
            ForeColor = Color.FromArgb(230, 236, 245),
            Font = new Font("Segoe UI", 9.5F)
        };
        var heading = new Label { Text = "GİZLİLİK VE BAĞLANTI", Left = 22, Top = 18, Width = 470, Height = 28, Font = new Font("Segoe UI", 12F, FontStyle.Bold), ForeColor = Color.FromArgb(112, 190, 164) };
        var adBlock = new CheckBox { Text = "Reklam ve bilinen takipçi alan adlarını engelle", Left = 24, Top = 66, Width = 450, Checked = _settings.AdBlockEnabled, ForeColor = Color.White };
        var restore = new CheckBox { Text = "Başlangıçta önceki oturumu ve sekmeleri geri yükle", Left = 24, Top = 99, Width = 460, Checked = _settings.RestoreSession, ForeColor = Color.White, Enabled = !_isPrivate };
        var proxy = new CheckBox { Text = "Özel proxy kullan (uygulama yeniden başlatılmalı)", Left = 24, Top = 151, Width = 460, Checked = _settings.UseProxy, ForeColor = Color.White };
        var proxyLabel = new Label { Text = "Proxy adresi (ör. socks5://127.0.0.1:9050 veya http://127.0.0.1:8080)", Left = 24, Top = 188, Width = 475, Height = 22, ForeColor = Color.FromArgb(178, 191, 209) };
        var proxyText = new TextBox { Left = 24, Top = 214, Width = 470, Height = 30, Text = _settings.ProxyAddress, BackColor = Color.FromArgb(34, 43, 59), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        var note = new Label
        {
            Text = "Önemli: Proxy, tek başına VPN değildir. Trafiği başka bir sunucu üzerinden yönlendirir; şifreleme ve IP koruması kullandığın proxy/VPN sağlayıcısına bağlıdır. NOVA bir VPN sunucusu veya ücretsiz VPN hizmeti sağlamaz. Proxy kimlik doğrulaması bu sürümde desteklenmez.",
            Left = 24, Top = 255, Width = 470, Height = 54, ForeColor = Color.FromArgb(240, 190, 120), Font = new Font("Segoe UI", 8.2F)
        };
        var save = DialogButton("Kaydet", 375, 320, true);
        var cancel = DialogButton("Vazgeç", 270, 320, false);
        save.Click += (_, _) =>
        {
            if (proxy.Checked && !IsValidProxy(proxyText.Text.Trim()))
            {
                MessageBox.Show(dialog, "Proxy adresi geçerli değil. http://, https://, socks4:// veya socks5:// biçimini kullan.", "Proxy adresi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var oldUseProxy = _settings.UseProxy;
            var oldProxy = _settings.ProxyAddress;
            _settings.AdBlockEnabled = adBlock.Checked;
            _settings.RestoreSession = restore.Checked;
            _settings.UseProxy = proxy.Checked;
            _settings.ProxyAddress = proxyText.Text.Trim();
            if (!_isPrivate) _store.SaveSettings(_settings);
            _privacyLabel.Text = _settings.AdBlockEnabled ? "KORUMA AÇIK" : "KORUMA KAPALI";
            var proxyChanged = oldUseProxy != _settings.UseProxy || !string.Equals(oldProxy, _settings.ProxyAddress, StringComparison.Ordinal);
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
            if (proxyChanged)
                MessageBox.Show(this, "Proxy ayarı kaydedildi. Bağlantı ayarının uygulanması için NOVA Browser'ı kapatıp yeniden aç.", "Yeniden başlatma gerekli", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                _statusLabel.Text = "Ayarlar kaydedildi";
        };
        cancel.Click += (_, _) => dialog.Close();
        dialog.Controls.AddRange(new Control[] { heading, adBlock, restore, proxy, proxyLabel, proxyText, note, save, cancel });
        dialog.ShowDialog(this);
    }

    private static Button DialogButton(string text, int x, int y, bool primary)
    {
        var button = new Button
        {
            Text = text, Left = x, Top = y, Width = 115, Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(61, 137, 118) : Color.FromArgb(43, 54, 73),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private void ShowBookmarks()
    {
        ShowEntryManager("Yer imleri", _bookmarks.Select(x => new ListRow(x.Title, x.Url)).ToList(),
            url => Navigate(url), url =>
            {
                _bookmarks.RemoveAll(x => x.Url == url);
                if (!_isPrivate) _store.SaveBookmarks(_bookmarks);
                RefreshBookmarkBar();
            }, () =>
            {
                _bookmarks.Clear();
                if (!_isPrivate) _store.SaveBookmarks(_bookmarks);
                RefreshBookmarkBar();
            });
    }

    private void ShowHistory()
    {
        var rows = _history.OrderByDescending(x => x.VisitedAt)
            .Select(x => new ListRow($"{x.VisitedAt:dd.MM.yyyy HH:mm}   ·   {x.Title}\n{x.Url}", x.Url)).ToList();
        ShowEntryManager("Geçmiş", rows, url => Navigate(url), url =>
        {
            _history.RemoveAll(x => x.Url == url);
            if (!_isPrivate) _store.SaveHistory(_history);
        }, () =>
        {
            _history.Clear();
            if (!_isPrivate) _store.SaveHistory(_history);
        });
    }

    private void ShowEntryManager(string title, List<ListRow> rows, Action<string> open, Action<string> delete, Action clear)
    {
        using var dialog = new Form
        {
            Text = "NOVA · " + title,
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(780, 560),
            MinimumSize = new Size(620, 420),
            BackColor = Color.FromArgb(22, 29, 42),
            ForeColor = Color.FromArgb(230, 236, 245),
            Font = new Font("Segoe UI", 9F)
        };
        var search = new TextBox { Dock = DockStyle.Top, Height = 32, Margin = new Padding(10), BackColor = Color.FromArgb(34, 43, 59), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        search.PlaceholderText = title + " içinde ara…";
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(17, 22, 32), ForeColor = Color.FromArgb(225, 233, 244), BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 9F), IntegralHeight = false };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8), BackColor = Color.FromArgb(22, 29, 42) };
        var close = DialogButton("Kapat", 0, 0, false);
        var remove = DialogButton("Seçileni sil", 0, 0, false);
        var clearAll = DialogButton("Tümünü temizle", 0, 0, false);
        var visit = DialogButton("Aç", 0, 0, true);
        bottom.Controls.AddRange(new Control[] { close, remove, clearAll, visit });

        void FillList()
        {
            var filter = search.Text.Trim();
            list.Items.Clear();
            foreach (var row in rows.Where(x => string.IsNullOrWhiteSpace(filter) || x.Label.Contains(filter, StringComparison.OrdinalIgnoreCase) || x.Url.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                list.Items.Add(row);
        }
        void OpenSelected()
        {
            if (list.SelectedItem is ListRow row) { open(row.Url); dialog.Close(); }
        }
        search.TextChanged += (_, _) => FillList();
        list.DoubleClick += (_, _) => OpenSelected();
        visit.Click += (_, _) => OpenSelected();
        close.Click += (_, _) => dialog.Close();
        remove.Click += (_, _) =>
        {
            if (list.SelectedItem is not ListRow row) return;
            delete(row.Url);
            rows.RemoveAll(x => x.Url == row.Url);
            FillList();
        };
        clearAll.Click += (_, _) =>
        {
            if (MessageBox.Show(dialog, "Listedeki tüm kayıtlar silinsin mi?", "Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            clear(); rows.Clear(); FillList();
        };
        FillList();
        dialog.Controls.Add(list);
        dialog.Controls.Add(bottom);
        dialog.Controls.Add(search);
        dialog.ShowDialog(this);
    }

    private void ShowDownloads()
    {
        try
        {
            Directory.CreateDirectory(_downloadsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", _downloadsDirectory) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("İndirme klasörü açılamadı: " + ex.Message, "NOVA Browser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenPrivateWindow()
    {
        var settingsCopy = new AppSettings
        {
            AdBlockEnabled = _settings.AdBlockEnabled,
            RestoreSession = false,
            UseProxy = _settings.UseProxy,
            ProxyAddress = _settings.ProxyAddress,
            SearchEngine = _settings.SearchEngine
        };
        var window = new MainForm(true, settingsCopy);
        window.Show();
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            "NOVA Browser 1.1\n\nWindows için Chromium tabanlı hafif tarayıcı arayüzü.\nWeb motoru: Microsoft Edge WebView2\n\nOturumlar bu Windows kullanıcı hesabının yerel profilinde saklanır. Gizli pencerede ziyaret geçmişi ve yer imleri kaydedilmez.",
            "NOVA Browser hakkında", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_closing) return;
        _closing = true;
        if (!_isPrivate)
        {
            var session = _tabs.Select(x => x.View.CoreWebView2?.Source)
                .Where(IsWebUrl).Cast<string>().Distinct().Take(12).ToList();
            _store.SaveSession(session);
        }
    }

    private void OnFormClosed(object? sender, FormClosedEventArgs e)
    {
        if (!_isPrivate) return;
        try
        {
            foreach (var tab in _tabs) tab.View.Dispose();
            _tabs.Clear();
            // The temporary profile is only used by this private window.
            _ = Task.Run(async () =>
            {
                for (var attempt = 0; attempt < 12; attempt++)
                {
                    try { if (Directory.Exists(_appRoot)) Directory.Delete(_appRoot, true); break; }
                    catch { await Task.Delay(300); }
                }
            });
        }
        catch { }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.T)) { _ = CreateTabAsync(HomeUrl); return true; }
        if (keyData == (Keys.Control | Keys.W)) { if (_activeTab != null) CloseTab(_activeTab); return true; }
        if (keyData == (Keys.Control | Keys.L)) { _addressBar.Focus(); _addressBar.SelectAll(); return true; }
        if (keyData == (Keys.Control | Keys.D)) { ToggleBookmark(); return true; }
        if (keyData == (Keys.Control | Keys.H)) { ShowHistory(); return true; }
        if (keyData == (Keys.Control | Keys.J)) { ShowDownloads(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.N)) { OpenPrivateWindow(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.S)) { _ = ToggleSplitViewAsync(); return true; }
        if (keyData == (Keys.Control | Keys.Alt | Keys.T)) { ShowTranslateDialog(); return true; }
        if (keyData == (Keys.Control | Keys.R)) { _activeTab?.View.CoreWebView2?.Reload(); return true; }
        if (keyData == (Keys.Alt | Keys.Left)) { if (_activeTab?.View.CoreWebView2?.CanGoBack == true) _activeTab.View.CoreWebView2.GoBack(); return true; }
        if (keyData == (Keys.Alt | Keys.Right)) { if (_activeTab?.View.CoreWebView2?.CanGoForward == true) _activeTab.View.CoreWebView2.GoForward(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private sealed class LanguageOption
    {
        public string Name { get; }
        public string Code { get; }
        public LanguageOption(string name, string code) { Name = name; Code = code; }
        public override string ToString() => Name;
    }

    private sealed class BrowserTab
    {
        public WebView2 View { get; }
        public string Title { get; set; } = "Yeni sekme";
        public Panel? Header { get; set; }
        public Button? HeaderButton { get; set; }
        public BrowserTab(WebView2 view) => View = view;
    }

    private sealed class ListRow
    {
        public string Label { get; }
        public string Url { get; }
        public ListRow(string label, string url) { Label = label; Url = url; }
        public override string ToString() => Label;
    }
}
