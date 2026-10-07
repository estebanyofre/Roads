using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TramaRoads.UpmAcceptance
{
    /// <summary>Checks the actual imported package sources against the exported release inventory.</summary>
    public static class InstalledPackageIntegrity
    {
        [Serializable] private sealed class Inventory
        {
            public int formatVersion;
            public Package[] packages;
        }
        [Serializable] private sealed class Package
        {
            public string name;
            public FileRecord[] files;
        }
        [Serializable] private sealed class FileRecord
        {
            public string path;
            public long bytes;
            public string sha256;
        }

        public static int VerifyInventory(string packageName, string resolvedPackagePath, string projectRoot)
        {
            string manifestPath = Path.GetFullPath(Path.Combine(projectRoot, "Packages", "../../../Releases/release-manifest.json"));
            Inventory inventory = JsonUtility.FromJson<Inventory>(File.ReadAllText(manifestPath));
            if (inventory == null || inventory.formatVersion != 1 || inventory.packages == null)
                throw new InvalidOperationException("Invalid release inventory.");
            Package package = inventory.packages.SingleOrDefault(item => item.name == packageName);
            if (package == null || package.files == null || package.files.Length == 0)
                throw new InvalidOperationException("Missing release inventory: " + packageName);
            string root = Path.GetFullPath(resolvedPackagePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string prefix = root + Path.DirectorySeparatorChar;
            StringComparison comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (package.files.Select(item => item.path).Distinct(StringComparer.Ordinal).Count() != package.files.Length)
                throw new InvalidOperationException("Duplicate release inventory paths: " + packageName);
            foreach (FileRecord file in package.files)
            {
                if (string.IsNullOrWhiteSpace(file.path) || Path.IsPathRooted(file.path) ||
                    file.path.Replace('\\', '/').Split('/').Any(part => part == ".." || part == "."))
                    throw new InvalidOperationException("Invalid inventory path: " + file.path);
                string path = Path.GetFullPath(Path.Combine(root, file.path));
                if (!path.StartsWith(prefix, comparison) || !File.Exists(path))
                    throw new InvalidOperationException("Imported package file missing: " + packageName + "/" + file.path);
                if (file.path == "package.json")
                {
                    // Unity reformats the manifest and appends its computed _fingerprint.
                    // Compare every original key/value, allowing only that trailing metadata field.
                    string source = Path.GetFullPath(Path.Combine(projectRoot, "Packages", "../../../Packages",
                        packageName, "package.json"));
                    if (!string.Equals(HashFile(source), file.sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Workspace manifest differs from exported release: " + packageName);
                    string imported = Regex.Replace(File.ReadAllText(path),
                        @",\s*""_fingerprint""\s*:\s*""[a-fA-F0-9]{32}""\s*(?=}\s*$)", "");
                    if (CompactJson(imported) != CompactJson(File.ReadAllText(source)))
                        throw new InvalidOperationException("Imported manifest differs from release: " + packageName);
                    continue;
                }
                if (new FileInfo(path).Length != file.bytes ||
                    !string.Equals(HashFile(path), file.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Imported package differs from release: " + packageName + "/" + file.path);
            }
            return package.files.Length;
        }

        private static string CompactJson(string value)
        {
            var result = new StringBuilder(value.Length);
            bool inString = false, escaped = false;
            foreach (char character in value)
            {
                if (inString)
                {
                    result.Append(character);
                    if (escaped) escaped = false;
                    else if (character == '\\') escaped = true;
                    else if (character == '"') inString = false;
                }
                else if (!char.IsWhiteSpace(character))
                {
                    result.Append(character);
                    if (character == '"') inString = true;
                }
            }
            return result.ToString();
        }

        internal static string HashFile(string path)
        {
            using (SHA256 algorithm = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
