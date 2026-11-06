using System;
using System.IO;
using System.Threading;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    internal static class FlintToolkitPaths
    {
        internal const string RootRelative = "var/flint-toolkit";

        internal static string ProjectRoot()
        {
            return Directory.GetParent(Application.dataPath)?.FullName ?? Directory.GetCurrentDirectory();
        }

        internal static string ProjectPath(string relative)
        {
            return Path.GetFullPath(Path.Combine(ProjectRoot(), (relative ?? string.Empty)
                .Replace('/', Path.DirectorySeparatorChar)));
        }

        internal static string ToProjectRelative(string absolute)
        {
            string root = Path.GetFullPath(ProjectRoot()).TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(absolute);
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                ? full.Substring(root.Length).Replace('\\', '/')
                : full.Replace('\\', '/');
        }

        internal static bool IsInsideProject(string path)
        {
            string root = Path.GetFullPath(ProjectRoot()).TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        internal static void WriteAtomic(string path, string text)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temporary, text ?? string.Empty);
            IOException lastFailure = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    if (File.Exists(path))
                        File.Replace(temporary, path, null);
                    else
                        File.Move(temporary, path);
                    return;
                }
                catch (IOException ex)
                {
                    lastFailure = ex;
                    if (attempt < 5)
                        Thread.Sleep(5 * (attempt + 1));
                }
            }

            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (IOException)
            {
                // Preserve the original replacement failure below.
            }
            throw new IOException("Could not atomically replace '" + path
                + "' after six attempts.", lastFailure);
        }

        internal static string TimestampId(string prefix)
        {
            return prefix + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }
    }
}
