"""Audit the exported UPM tarballs without extracting them or invoking Unity.

Usage: python Tools/Verify-UpmRelease.py --date 2026-10-07
Requires Python 3.8+. Output is a separate, dated report; historical reports remain.
"""
import argparse
import hashlib
import json
import re
import sys
import tarfile
from collections import defaultdict
from pathlib import Path, PurePosixPath


ROOT = Path(__file__).resolve().parent.parent
EXPECTED = {"com.tramaroads.core", "com.tramaroads.urp", "com.tramaroads.hdrp"}
EXTERNAL = {
    "933532a4fcc9baf4fa0491de14d08ed7": ("universal", "Lit.shader.meta"),
    "d0353a89b1f911e48b9e16bdc9f2e058": ("universal", "AssetVersion.cs.meta"),
    "6e4ae4064600d784cac1e41a9e6f2e59": ("high-definition", "Lit.shader.meta"),
    "da692e001514ec24dbc4cca1949ff7e8": ("high-definition", "AssetVersion.cs.meta"),
}
GUID = re.compile(r"\bguid:\s*([0-9a-fA-F]{32})\b")
DEFINITION = re.compile(r"^guid:\s*([0-9a-fA-F]{32})\s*$", re.MULTILINE)
YAML_EXTENSIONS = {
    ".asset", ".mat", ".prefab", ".unity", ".controller", ".overridecontroller",
    ".anim", ".mask", ".rendertexture", ".terrainlayer", ".physicmaterial", ".playable",
}
ROOT_META_EXEMPT = {"package.json", "README.md", "LICENSE.md", "LICENSE"}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def safe_relative(name):
    path = PurePosixPath(name)
    return bool(name) and not path.is_absolute() and ".." not in path.parts and ":" not in name and "\\" not in name


def ignored_by_unity(name):
    return any(part.endswith("~") or part.startswith(".") for part in PurePosixPath(name).parts)


def require(condition, reason, issues):
    if not condition:
        issues.append(reason)


def audit_package(record, definitions, references):
    name = record["name"]
    issues = []
    require(safe_relative(record["tarball"]) and len(PurePosixPath(record["tarball"]).parts) == 1,
            "Unsafe tarball filename", issues)
    if issues:
        return {"name": name, "issues": issues}
    archive = ROOT / "Releases" / record["tarball"]
    archive_bytes = archive.read_bytes()
    require(len(archive_bytes) == record["bytes"], "Archive size differs from release manifest", issues)
    require(sha(archive_bytes) == record["sha256"], "Archive SHA256 differs from release manifest", issues)
    files, directories, seen = {}, set(), set()
    with tarfile.open(archive, "r:gz") as tar:
        for member in tar:
            path = member.name.rstrip("/")
            require(safe_relative(path) and (path == "package" or path.startswith("package/")),
                    "Unsafe archive path: " + path, issues)
            require(path not in seen, "Duplicate tar entry: " + path, issues)
            seen.add(path)
            if not safe_relative(path) or not path.startswith("package/") and path != "package":
                continue
            relative = path[8:] if path != "package" else ""
            if member.isdir():
                directories.add(relative)
            elif member.isfile():
                files[relative] = tar.extractfile(member).read()
            else:
                issues.append("Link or unsupported tar entry: " + path)
    listed = {entry["path"]: entry for entry in record["files"]}
    require(len(listed) == len(record["files"]), "Duplicate manifest inventory paths", issues)
    require(all(safe_relative(path) for path in listed), "Unsafe manifest inventory paths", issues)
    require(set(files) == set(listed), "File inventory does not match exactly", issues)
    require(len(files) == record["entryCount"], "File count differs", issues)
    require(directories == set(record["directories"]) | {""}, "Directory inventory differs", issues)
    require(len(directories) == record["directoryCount"], "Directory count differs", issues)
    for path, data in files.items():
        inventory = listed.get(path, {})
        require(len(data) == inventory.get("bytes") and sha(data) == inventory.get("sha256"),
                "File content differs: " + path, issues)
        source = ROOT / "Packages" / name / path
        require(source.is_file() and sha(source.read_bytes()) == sha(data),
                "Workspace source differs: " + path, issues)
        if path.endswith(".meta"):
            target = path[:-5]
            require(target in files or target in directories, "Orphan meta: " + path, issues)
            # Unity's metadata parser rejects an empty scalar at EOF when the
            # final newline is absent, even when a general YAML parser accepts it.
            require(data.endswith(b"\n"), "Meta missing terminal newline: " + path, issues)
            matches = DEFINITION.findall(data.decode("utf-8-sig"))
            require(len(matches) == 1, "Missing or ambiguous meta GUID: " + path, issues)
            for value in matches:
                definitions[value.lower()].append(name + "/" + path)
        elif not ignored_by_unity(path) and path not in ROOT_META_EXEMPT:
            require(path + ".meta" in files, "Missing asset meta: " + path, issues)
        if PurePosixPath(path).suffix.lower() in YAML_EXTENSIONS:
            for value in GUID.findall(data.decode("utf-8-sig")):
                references.append({"guid": value.lower(), "source": name + "/" + path})
        if path.endswith((".shader", ".hlsl")):
            require(not re.search(r'#\s*include\s+["<]Assets/', data.decode("utf-8-sig")),
                    "Shader include depends on consumer Assets: " + path, issues)
    for directory in directories - {""}:
        if not ignored_by_unity(directory):
            require(directory + ".meta" in files, "Missing folder meta: " + directory, issues)
    for required in ("package.json", "README.md", "LICENSE.md"):
        require(required in files, "Required documentation absent: " + required, issues)
    metadata = json.loads(files["package.json"])
    require(metadata["name"] == name and metadata["version"] == record["version"],
            "Package identity differs from release manifest", issues)
    require(metadata.get("unity") == "6000.6" and metadata.get("unityRelease") == "7f1",
            "Declared Unity minimum differs", issues)
    require(metadata.get("license") == "MIT", "License differs", issues)
    dependencies = metadata.get("dependencies", {})
    if name == "com.tramaroads.core":
        require(all(key.startswith("com.unity.modules.") for key in dependencies),
                "Core depends on a pipeline or another non-module package", issues)
        require("Documentation~/Installation.md" in files, "Installation guide absent", issues)
    else:
        suffix = "universal" if name.endswith(".urp") else "high-definition"
        expected = {"com.tramaroads.core": record["version"],
                    "com.unity.render-pipelines." + suffix: "17.6.0"}
        require(dependencies == expected, "Visual dependencies differ", issues)
    return {"name": name, "version": record["version"], "tarball": record["tarball"],
            "bytes": len(archive_bytes), "sha256": sha(archive_bytes),
            "fileCount": len(files), "directoryCount": len(directories), "issues": issues}


def verify_external_references(used):
    results = []
    # Validation copies are disposable. Keep this audit usable after cleanup by
    # resolving official SRP metadata from the two maintained projects first.
    projects = [ROOT / "Unity" / ("TramaRoads" + pipeline) for pipeline in ("URP", "HDRP")]
    projects.extend(sorted((ROOT / "Unity").glob("TramaRoadsUPM*")))
    for value in sorted(used):
        suffix, filename = EXTERNAL[value]
        found = []
        for project in projects:
            cache = project / "Library" / "PackageCache"
            for package in cache.glob("com.unity.render-pipelines." + suffix + "@*"):
                for meta in package.rglob(filename):
                    if value in DEFINITION.findall(meta.read_text(encoding="utf-8-sig")):
                        found.append(meta.relative_to(ROOT).as_posix())
        results.append({"guid": value, "package": "com.unity.render-pipelines." + suffix,
                        "verifiedLocalMetaPaths": found})
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--date", required=True, help="Client date YYYY-MM-DD, used in the report filename.")
    parser.add_argument("--label", default="", help="Optional report suffix for separate releases on the same date.")
    args = parser.parse_args()
    if not re.fullmatch(r"\d{4}-\d{2}-\d{2}", args.date):
        parser.error("--date must be YYYY-MM-DD")
    if args.label and not re.fullmatch(r"[A-Za-z0-9.-]+", args.label):
        parser.error("--label must contain only letters, numbers, periods or hyphens")
    manifest_bytes = (ROOT / "Releases/release-manifest.json").read_bytes()
    manifest = json.loads(manifest_bytes.decode("utf-8-sig"))
    issues, definitions, references = [], defaultdict(list), []
    names = [package["name"] for package in manifest["packages"]]
    require(manifest["formatVersion"] == 1 and set(names) == EXPECTED and len(names) == 3,
            "Unexpected release manifest schema or package set", issues)
    packages = [audit_package(record, definitions, references) for record in manifest["packages"]]
    for package in packages:
        issues.extend(package["name"] + ": " + reason for reason in package["issues"])
    duplicates = {value: paths for value, paths in definitions.items() if len(paths) > 1}
    require(not duplicates, "Duplicate asset GUIDs across exported packages", issues)
    internal, external, unresolved, builtin = [], [], [], []
    for reference in references:
        value = reference["guid"]
        if value in definitions:
            internal.append(reference)
        elif value in EXTERNAL:
            external.append(reference)
        elif value.startswith("0000000000000000"):
            builtin.append(reference)
        else:
            unresolved.append(reference)
    require(not unresolved, "Unresolved serialized GUID references", issues)
    external_checks = verify_external_references({entry["guid"] for entry in external})
    require(all(entry["verifiedLocalMetaPaths"] for entry in external_checks),
            "Official pipeline GUID could not be verified in local PackageCache", issues)
    report = {"schemaVersion": 1, "date": args.date, "status": "FAIL" if issues else "PASS",
              "scope": "Read-only tarball audit, source byte comparison and installed SRP meta verification; no extraction.",
              "releaseManifestSha256": sha(manifest_bytes), "packages": packages,
              "guidAudit": {"definitionsFound": len(definitions), "duplicateGuids": duplicates,
                            "internalReferenceCount": len(internal), "externalReferenceCount": len(external),
                            "builtinReferenceCount": len(builtin), "externalDependencies": external_checks,
                            "unresolvedReferences": unresolved}, "issues": issues}
    suffix = "-" + args.label if args.label else ""
    output = ROOT / "Reports/Validation" / ("upm-archive-integrity-" + args.date + suffix + ".json")
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({"status": report["status"], "report": str(output), "files": sum(p.get("fileCount", 0) for p in packages),
                      "guidDefinitions": len(definitions), "issues": issues}, ensure_ascii=False))
    return 1 if issues else 0


if __name__ == "__main__":
    sys.exit(main())
