using System;
using System.IO;

namespace TLDVR.Core;

// Pure path policy shared by every launch class. Installation depth and CWD
// cannot identify the source/evidence workspace of an updated Steam game.
internal static class P5CapturePaths
{
    internal static string DirectoryForRun(string runArchive,string localAppData,string captureId)
    {
        if (!string.IsNullOrWhiteSpace(runArchive))
        {
            if (!Path.IsPathFullyQualified(runArchive))
                throw new ArgumentException("Absolute run archive required");
            var directory = Path.Combine(Path.GetFullPath(runArchive), "Captures");
            if (!IsOnDesktop(directory)) return directory;
        }

        if (string.IsNullOrWhiteSpace(localAppData) || !Path.IsPathFullyQualified(localAppData)
            || string.IsNullOrWhiteSpace(captureId) || captureId == "." || captureId == ".."
            || captureId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Separate local capture directory unavailable");
        var fallback = Path.GetFullPath(Path.Combine(localAppData, "TLDVR", "runs", captureId, "Captures"));
        if (IsOnDesktop(fallback)) throw new InvalidOperationException("Capture storage is on the Desktop");
        return fallback;
    }

    private static bool IsOnDesktop(string fullPath)
    {
        return Under(fullPath, Environment.SpecialFolder.DesktopDirectory)
            || Under(fullPath, Environment.SpecialFolder.CommonDesktopDirectory);

        static bool Under(string fullPath, Environment.SpecialFolder knownFolder)
        {
            var desktop = Environment.GetFolderPath(knownFolder, Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(desktop)) return false;
            var relative = Path.GetRelativePath(desktop, fullPath);
            return !Path.IsPathRooted(relative) && relative != ".."
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }
    }

    internal static string SafePath(string captureDirectory,string requested,string fileId)
    {
        if(string.IsNullOrWhiteSpace(captureDirectory)||!Path.IsPathFullyQualified(captureDirectory))
            throw new InvalidOperationException("Capture destination unavailable");
        var directory=Path.GetFullPath(captureDirectory);
        if (IsOnDesktop(directory)) throw new InvalidOperationException("Capture storage is on the Desktop");
        var allowed=Directory.GetParent(directory)?.FullName
            ??throw new InvalidOperationException("Capture run root unavailable");
        if(!string.IsNullOrWhiteSpace(requested)&&Path.IsPathFullyQualified(requested)){
            var full=Path.GetFullPath(requested);
            if (full.StartsWith(allowed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !IsOnDesktop(full)) return full;
        }
        if(string.IsNullOrWhiteSpace(fileId)||fileId.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new ArgumentException("Capture file identity unavailable");
        return Path.Combine(directory,"tld-native-"+fileId+".png");
    }
}
