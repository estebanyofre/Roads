"""Bundle the already exported preview, its documentation and license for a user."""
import argparse
from datetime import date
import hashlib
import io
import json
from pathlib import Path
import posixpath
import re
import tarfile
from urllib.parse import unquote
import zipfile

ROOT = Path(__file__).resolve().parents[1]
EXPECTED = {"com.tramaroads.core", "com.tramaroads.urp", "com.tramaroads.hdrp"}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def build(development_preview, force, report_date):
    if not re.fullmatch(r"\d{4}-\d{2}-\d{2}", report_date):
        raise ValueError("Report date must be YYYY-MM-DD.")
    date.fromisoformat(report_date)
    manifest_bytes = (ROOT / "Releases/release-manifest.json").read_bytes()
    manifest = json.loads(manifest_bytes.decode("utf-8-sig"))
    records = manifest["packages"]
    if {record["name"] for record in records} != EXPECTED or len(records) != 3:
        raise ValueError("The bundle requires exactly Core, URP and HDRP.")
    versions = {record["version"] for record in records}
    if len(versions) != 1:
        raise ValueError("All packages must have the same version.")
    version = versions.pop()
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+-preview\.[0-9]+", version) or not development_preview:
        raise ValueError("This bundler requires a preview version and explicit --development-preview.")
    files = {}
    core_tarball_bytes = None
    for record in records:
        filename = record["tarball"]
        if Path(filename).name != filename or "/" in filename or "\\" in filename:
            raise ValueError("Unsafe package filename.")
        data = (ROOT / "Releases" / filename).read_bytes()
        if len(data) != record["bytes"] or digest(data) != record["sha256"]:
            raise ValueError("Package differs from release inventory: " + filename)
        files["Packages/" + filename] = data
        if record["name"] == "com.tramaroads.core":
            core_tarball_bytes = data
    # Read the manual from the shipped Core archive so the external documentation
    # describes the same frozen contents, even if the source checkout changes.
    with tarfile.open(fileobj=io.BytesIO(core_tarball_bytes), mode="r:gz") as archive:
        for member in archive:
            if not member.isfile() or not member.name.startswith("package/"):
                continue
            name = member.name[len("package/"):]
            parts = name.split("/")
            if any(part in {"", ".", ".."} for part in parts) or "\\" in name or ":" in name:
                raise ValueError("Unsafe documentation archive path.")
            root_document = len(parts) == 1 and name.endswith(".md")
            manual_asset = parts[0] == "Documentation~" and Path(name).suffix.lower() in {".md", ".png", ".jpg", ".svg"}
            if root_document or manual_asset:
                files[name] = archive.extractfile(member).read()
    if "Documentation~/UserManual.md" not in files:
        raise ValueError("The user manual is missing.")
    # Check portable Markdown links against files that are actually bundled.
    broken = []
    for name, data in files.items():
        if not name.endswith(".md"):
            continue
        for target in re.findall(r"\[[^\]]*\]\(([^\n)]+)\)", data.decode("utf-8-sig")):
            target = target.strip()
            if target.startswith("<") and target.endswith(">"):
                target = target[1:-1]
            if re.match(r"[a-zA-Z][a-zA-Z0-9+.-]*:", target) or target.startswith("#"):
                continue
            path = unquote(target.split("#", 1)[0])
            destination = posixpath.normpath(posixpath.join(posixpath.dirname(name), path))
            if destination not in files:
                broken.append(name + " -> " + target)
    if broken:
        raise ValueError("Unbundled documentation links: " + "; ".join(broken))
    files["LEEME.md"] = f"""# Trama Roads {version}

Preview instalable para evaluación. Materiales de desarrollo; arte AAA, normativa y rendimiento final pendientes.

1. Extraer este ZIP completo y conservar la carpeta.
2. Abrir un proyecto Unity 6000.6.9f1 con URP o HDRP 17.6.0, cámara y luz configuradas.
3. En Window > Package Management > Package Manager, usar + > Install package from tarball.
4. Instalar primero Packages/com.tramaroads.core-{version}.tgz.
5. Instalar después SOLO el visual correspondiente: com.tramaroads.urp-{version}.tgz o com.tramaroads.hdrp-{version}.tgz.
6. Abrir Tools > Trama Roads > Create Starter Roads para crear dos tramos; guardar la escena.
7. Opcional: Tools > Trama Roads > Road Builder para crear y dibujar piezas, o Create City Example Scene para ver una ciudad de ejemplo con presets de clima.

[Manual completo de usuario](Documentation~/UserManual.md), [instalación](Documentation~/Installation.md), [notas de versión](CHANGELOG.md) y [licencia MIT](LICENSE.md).

No copiar scripts sueltos a Assets ni instalar los visuales sobre copias previas con los mismos GUID. Para actualizar una escena, guardar respaldo y reconstruir su RoadNetwork; restaurar Terrain antes de quitar estructuras con excavación.

La instalación no configura cámara, luces ni el asset del pipeline. Core solo admite materiales propios; los visuales aportan shaders de superficie/VFX y materiales provisionales. Incluye trazados compuestos y clotoides, rampas, rulos, rotondas, grafo de carriles y bake en sectores con carga asíncrona. La generación completa de redes en runtime sigue pendiente; el arte final y 60 fps requieren evaluación y mediciones reales.
""".encode("utf-8")
    files["release-manifest.json"] = manifest_bytes
    inventory = {"schemaVersion": 1, "version": version, "kind": "development-preview",
                 "files": [{"path": name, "bytes": len(data), "sha256": digest(data)}
                           for name, data in sorted(files.items())]}
    files["bundle-files.json"] = (json.dumps(inventory, indent=2, ensure_ascii=False) + "\n").encode("utf-8")
    prefix = "TramaRoads-" + version + "/"
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for name, data in sorted(files.items()):
            info = zipfile.ZipInfo(prefix + name, date_time=(1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o100644 << 16
            archive.writestr(info, data)
    output = ROOT / "Releases" / ("TramaRoads-" + version + ".zip")
    data = buffer.getvalue()
    if output.exists() and output.read_bytes() != data and not force:
        raise ValueError("Bundle exists with different content; use --force to replace this preview.")
    output.write_bytes(data)
    report = {"version": version, "kind": "development-preview", "zip": output.name,
              "bytes": len(data), "sha256": digest(data), "fileCount": len(files),
              "documentationLinks": "PASS", "files": inventory["files"]}
    evidence = ROOT / "Reports/Validation" / ("UserRelease" + report_date.replace("-", "")) / version
    evidence.mkdir(parents=True, exist_ok=True)
    (evidence / "bundle.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({key: report[key] for key in ("version", "zip", "bytes", "sha256", "fileCount")}, ensure_ascii=False))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--development-preview", action="store_true")
    parser.add_argument("--force", action="store_true")
    parser.add_argument("--date", default=date.today().isoformat(), help="Evidence date YYYY-MM-DD.")
    args = parser.parse_args()
    build(args.development_preview, args.force, args.date)
