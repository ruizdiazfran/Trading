namespace SecFilings.Core;

public static class SecFilingsPaths
{
    public static string GetAppFolder()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SecFilings");
    }

    public static string GetDatabasePath()
    {
        return Path.Combine(GetAppFolder(), "secfilings.db");
    }

    public static string EnsureAppFolder()
    {
        var folder = GetAppFolder();
        Directory.CreateDirectory(folder);
        return folder;
    }
}
