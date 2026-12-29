"""Build a standalone file comparison page without changing the friends ZIP."""
import json
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

if __package__:
    from . import package, release_preflight as checks
else:
    import package
    import release_preflight as checks

SOURCE = Path(__file__).with_name("install-card")


def reference(dist):
    # Hash only verified bytes. A later change on disk cannot mix two builds.
    archive = checks.read_file(dist / package.BUNDLE, "friends ZIP")
    expected = checks.expected_digest(dist / package.MANIFEST)
    version = package.PROPS.findtext(".//BepInExVersion")
    loader = checks.loader_entries(package.ROOT / ".deps" / f"BepInEx_win_x64_{version}.zip")
    digest, _ = checks.inspect_bytes(archive, expected, loader)
    plugins = []
    with ZipFile(BytesIO(archive)) as bundle:
        for module in package.PLUGINS:
            name = f"RatLab.{module}.dll"
            data = bundle.read("BepInEx/plugins/" + name)
            plugins.append({"name": name, "size": len(data), "sha256": sha256(data).hexdigest()})
    return {"version": package.VERSION, "dlls": plugins,
            "zip": {"name": package.BUNDLE, "size": len(archive), "sha256": digest}}


def render(record):
    html = (SOURCE / "check-files.html").read_text(encoding="utf-8")
    script = (SOURCE / "match.js").read_text(encoding="utf-8")
    if html.count("/* MANIFEST */") != 1 or html.count("/* MATCH */") != 1 or "</script" in script.lower():
        raise ValueError("Invalid file check page template")
    return html.replace("/* MANIFEST */", json.dumps(record, separators=(",", ":"))).replace("/* MATCH */", script)


if __name__ == "__main__":
    manifest = reference(package.DIST)
    target = package.ARTIFACTS / "guide" / f"RatLab-{package.RELEASE}-Check.html"
    target.parent.mkdir(exist_ok=True)
    with TemporaryDirectory(dir=target.parent) as stage:
        page = Path(stage) / target.name
        page.write_text(render(manifest), encoding="utf-8", newline="\n")
        page.replace(target)
    print(f"{target.name}  ZIP SHA-256 {manifest['zip']['sha256']}")
