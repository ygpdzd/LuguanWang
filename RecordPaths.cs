using System;
using System.IO;

namespace LuguanWang;

internal static class RecordPaths
{
    private static readonly string Legacy = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuguanWang");
    private static readonly string Config = Path.Combine(Legacy, "records-root.txt");
    // Keep a single destination throughout a match, including asynchronous saves.
    private static readonly string Root = ReadRoot();
    internal static string Games => Path.Combine(Root ?? Legacy, "games");
    internal static string Spectated => Path.Combine(Root ?? Legacy, "spectated");
    internal static string Battles => Path.Combine(Root ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LuguanWang"), "Battles");

    private static string ReadRoot()
    {
        try
        {
            var path = File.ReadAllText(Config).Trim();
            return Path.IsPathFullyQualified(path) ? path : null;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Log.Write("Cannot read record directory: " + ex.Message);
            return null;
        }
    }

    internal static void SetRootForNextLaunch(string folder)
    {
        Directory.CreateDirectory(Legacy);
        File.WriteAllText(Config + ".tmp", Path.GetFullPath(folder));
        File.Move(Config + ".tmp", Config, true);
    }
}
