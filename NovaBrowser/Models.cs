using System.Text.Json;

namespace NovaBrowser;

public sealed class AppSettings
{
    public bool AdBlockEnabled { get; set; } = true;
    public bool RestoreSession { get; set; } = true;
    public bool UseProxy { get; set; }
    public string ProxyAddress { get; set; } = "socks5://127.0.0.1:9050";
    public string SearchEngine { get; set; } = "https://www.google.com/search?q=";
}

public sealed class BookmarkEntry
{
    public string Title { get; set; } = "Yeni yer imi";
    public string Url { get; set; } = "https://www.google.com";
    public DateTime AddedAt { get; set; } = DateTime.Now;
}

public sealed class HistoryEntry
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime VisitedAt { get; set; } = DateTime.Now;
}

public sealed class DownloadEntry
{
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public DateTime StartedAt { get; set; } = DateTime.Now;
}

public sealed class DataStore
{
    private readonly string _root;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public DataStore(string root) => _root = root;

    private string FilePath(string name) => Path.Combine(_root, name);

    public void EnsureCreated() => Directory.CreateDirectory(_root);

    public AppSettings LoadSettings() => Read("settings.json", new AppSettings());
    public void SaveSettings(AppSettings value) => Write("settings.json", value);

    public List<BookmarkEntry> LoadBookmarks() => Read("bookmarks.json", new List<BookmarkEntry>());
    public void SaveBookmarks(List<BookmarkEntry> value) => Write("bookmarks.json", value);

    public List<HistoryEntry> LoadHistory() => Read("history.json", new List<HistoryEntry>());
    public void SaveHistory(List<HistoryEntry> value) => Write("history.json", value);

    public List<DownloadEntry> LoadDownloads() => Read("downloads.json", new List<DownloadEntry>());
    public void SaveDownloads(List<DownloadEntry> value) => Write("downloads.json", value);

    public List<string> LoadSession() => Read("last-session.json", new List<string>());
    public void SaveSession(List<string> urls) => Write("last-session.json", urls);

    private T Read<T>(string name, T fallback)
    {
        try
        {
            var path = FilePath(name);
            if (!File.Exists(path)) return fallback;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private void Write<T>(string name, T value)
    {
        try
        {
            EnsureCreated();
            var path = FilePath(name);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonOptions));
            File.Move(temp, path, true);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Veriler kaydedilemedi.\n{ex.Message}", "NOVA Browser", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
