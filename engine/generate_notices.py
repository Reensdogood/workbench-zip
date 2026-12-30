"""Generate distribution notices from the exact Cargo.lock dependency graph."""
import json
import pathlib
import subprocess

here = pathlib.Path(__file__).resolve().parent
data = json.loads(subprocess.check_output([
    "cargo", "metadata", "--locked", "--format-version", "1", "--manifest-path", str(here / "Cargo.toml")
]))
out = ["myzip ALZ/EGG engine third-party notices\n"]
for pkg in sorted(data["packages"], key=lambda p: (p["name"], p["version"])):
    if pkg["name"] == "myzip-engine":
        continue
    out.append(f"\n{'=' * 72}\n{pkg['name']} {pkg['version']}\nLicense: {pkg.get('license') or 'see license file'}\nSource: {pkg.get('repository') or pkg.get('source') or 'crates.io'}\n")
    root = pathlib.Path(pkg["manifest_path"]).parent
    candidates = sorted(p for p in root.iterdir() if p.is_file() and p.name.lower().startswith(("license", "licence", "copying", "notice")))
    if pkg.get("license_file"):
        candidate = root / pkg["license_file"]
        if candidate.is_file() and candidate not in candidates:
            candidates.append(candidate)
    for path in candidates:
        out.append(f"\n--- {path.name} ---\n{path.read_text(encoding='utf-8', errors='replace')}\n")
(here / "THIRD-PARTY-NOTICES.txt").write_text("".join(out), encoding="utf-8")
