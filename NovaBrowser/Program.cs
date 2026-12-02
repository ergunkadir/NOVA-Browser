namespace NovaBrowser;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        CleanupOldPrivateProfiles();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }

    private static void CleanupOldPrivateProfiles()
    {
        try
        {
            var temp = Path.GetTempPath();
            foreach (var directory in Directory.EnumerateDirectories(temp, "NOVA-Private-*"))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(directory) < DateTime.UtcNow.AddDays(-1))
                        Directory.Delete(directory, true);
                }
                catch { /* Ignore profiles still in use. */ }
            }
        }
        catch { }
    }
}
