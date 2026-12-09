using System;
using System.IO;

namespace TantrumsOverlay.Diag
{
    /// <summary>
    /// One line per event, appended to %APPDATA%\TantrumsOverlay\overlay.log.
    ///
    /// An overlay that misbehaves on someone else's machine is almost undiagnosable by description
    /// ("it's not there"), so the decisions that lead to a hidden window — game not found, foreground
    /// lost, styles applied — are written down while they happen. The file is capped rather than
    /// rotated: a log that grows without bound inside AppData is its own bug report.
    /// </summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private const long Cap = 512 * 1024;

        public static string Path { get; } = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TantrumsOverlay", "overlay.log");

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                    var file = new FileInfo(Path);
                    if (file.Exists && file.Length > Cap) file.Delete();

                    File.AppendAllText(Path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
                }
            }
            catch
            {
                // A log is a convenience; never let it be the reason the overlay fails.
            }
        }
    }
}
