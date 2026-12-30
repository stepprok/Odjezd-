namespace RailwayShared.Data;

public static class ProjectPaths
{
    public static string Resolve(string relativePath) => Path.Combine(FindRoot(), relativePath);

    // Obě aplikace tak čtou stejná data z kořene projektu.
    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }
}