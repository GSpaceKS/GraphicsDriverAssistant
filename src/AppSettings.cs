using System.Text.Json;

namespace GraphicsDriverAssistant;

public sealed class AppSettings
{
    public int MaxParallelDownloads { get; set; } = 2;
    public int ThreadsPerDownload { get; set; } = 4;
    public string DownloadDirectory { get; set; } = "";
    public string OnCloseActiveDownloads { get; set; } = "pause";
    public bool OpenFolderWhenDone { get; set; }
    public string Theme { get; set; } = "system";
    public bool UpdateIncludePrerelease { get; set; }
    public string UpdateChannel { get; set; } = "dev";
    public string GitHubToken { get; set; } = "";

    public static string AppDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GraphicsDriverAssistant");

    public static string DefaultDownloadDirectory => "D:\\";

    private static string FilePath => Path.Combine(AppDir, "settings.json");

    public static AppSettings Default()
    {
        var settings = new AppSettings();
        settings.Normalize();
        return settings;
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (loaded != null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
        }
        return Default();
    }

    public void Normalize()
    {
        if (MaxParallelDownloads < 1 || MaxParallelDownloads > 4) MaxParallelDownloads = 2;
        if (ThreadsPerDownload != 1 && ThreadsPerDownload != 2 && ThreadsPerDownload != 4 && ThreadsPerDownload != 8)
            ThreadsPerDownload = 4;
        if (OnCloseActiveDownloads != "cancel") OnCloseActiveDownloads = "pause";
        if (string.IsNullOrWhiteSpace(DownloadDirectory)) DownloadDirectory = DefaultDownloadDirectory;
        Theme = GraphicsDriverAssistant.Theme.Normalize(Theme);
        if (UpdateChannel != "beta") UpdateChannel = "dev";
        GitHubToken = (GitHubToken ?? "").Trim();
    }

    public void Save()
    {
        try
        {
            Normalize();
            Directory.CreateDirectory(AppDir);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, FilePath, true);
        }
        catch
        {
        }
    }
}
