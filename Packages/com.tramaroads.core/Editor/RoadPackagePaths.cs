using System;
using System.IO;
using UnityEditor.PackageManager;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Confines development outputs to the consumer unless the local workspace is identified.</summary>
    public static class RoadPackagePaths
    {
        public static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        public static bool IsWorkspaceConsumer => TryGetWorkspaceRoot(out _);

        public static string GetOutputPath(params string[] relativeParts)
        {
            string root = TryGetWorkspaceRoot(out string workspace) ? workspace : ProjectRoot;
            string result = root;
            foreach (string part in relativeParts ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(part) || Path.IsPathRooted(part))
                    throw new ArgumentException("Trama Roads output paths must be relative and non-empty.");
                result = Path.Combine(result, part);
            }
            result = Path.GetFullPath(result);
            if (!IsWithin(root, result))
                throw new ArgumentException("Trama Roads output paths cannot leave the consumer or workspace.");
            return result;
        }

        public static void RequireWorkspaceDemo()
        {
            if (!IsWorkspaceConsumer)
                throw new InvalidOperationException("This command belongs to the Trama Roads development projects. " +
                    "For an installed package use Tools > Trama Roads > Create Starter Roads.");
        }

        private static bool TryGetWorkspaceRoot(out string root)
        {
            root = null;
            PackageInfo package = PackageInfo.FindForAssembly(typeof(RoadPackagePaths).Assembly);
            if (package == null || package.source != PackageSource.Local ||
                string.IsNullOrEmpty(package.resolvedPath)) return false;
            string packageRoot = Path.GetFullPath(package.resolvedPath);
            DirectoryInfo packages = Directory.GetParent(packageRoot);
            if (packages == null || packages.Name != "Packages" || packages.Parent == null) return false;
            string candidate = packages.Parent.FullName;
            if (!File.Exists(Path.Combine(candidate, "TRAMA_ROADS_DISENO.md")) ||
                !File.Exists(Path.Combine(candidate, "Tools", "Invoke-Unity.ps1")) ||
                !IsWithin(Path.Combine(candidate, "Unity"), ProjectRoot)) return false;
            root = Path.GetFullPath(candidate);
            return true;
        }

        private static bool IsWithin(string root, string path)
        {
            string normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            StringComparison comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(normalizedRoot, path, comparison) ||
                path.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, comparison);
        }
    }
}
