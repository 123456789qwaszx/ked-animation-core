"""Verify the source packages and stage a relocatable Unity project overlay."""
import json
import re
import shutil
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
CORE = ROOT / "src/Ked.Animation.Core"
ADAPTER = ROOT / "Packages/com.ked.animation.unity"
DEMO = ROOT / "Assets/KedAnimation"
SCENE = ROOT / "Assets/Scenes/KedAnimationDemo.unity"
STAGE = ROOT / "artifacts/unity"


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def check(condition, diagnostic):
    if not condition:
        raise ValueError(diagnostic)


def copy(source, dest):
    dest.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, dest)


def package(source):
    spec = read_json(source / "package.json")
    dest = STAGE / "Packages" / spec["name"]
    for path in source.rglob("*"):
        relative = path.relative_to(source)
        if any(part in ("obj", "bin") or part.startswith(".") for part in relative.parts):
            continue
        if path.is_file() and path.suffix in {".meta", ".cs", ".shader", ".asmdef", ".json"}:
            if path.name.endswith(".csproj.meta"):
                continue
            copy(path, dest / relative)
    return spec


def verify():
    guids = {}
    assemblies = {}
    for path in STAGE.rglob("*"):
        if path.suffix == ".meta":
            match = re.search(r"^guid: ([0-9a-f]{32})$", path.read_text(), re.MULTILINE)
            check(match, f"Missing GUID on {path}")
            guid = match.group(1)
            check(guid not in guids, f"Duplicate GUID {guid} on {path}")
            guids[guid] = path.with_suffix("")
            check(guids[guid].exists(), f"Orphan meta file {path}")
        elif path.is_file():
            if path.suffix == ".md":
                continue
            check(Path(str(path) + ".meta").is_file(), f"No meta file for {path}")
            if path.suffix == ".asmdef":
                spec = read_json(path)
                assemblies[spec["name"]] = spec["references"] if "references" in spec else []
            if path.suffix == ".json":
                read_json(path)

    for name, refs in assemblies.items():
        for ref in refs:
            check(ref in assemblies or ref in {"UnityEngine.UI", "Unity.InputSystem"},
                  f"Missing assembly {ref} required by {name}")
    scene = (STAGE / SCENE.relative_to(ROOT)).read_text()
    for field, expected in (("m_Script", "KedRuntimeDemo.cs"), ("wipeShader", "KedWipe.shader"),
                            ("animationJson", "KedRuntimeExample.json")):
        match = re.search(field + r": .*guid: ([0-9a-f]{32})", scene)
        check(match and match.group(1) in guids and guids[match.group(1)].name == expected,
              f"Broken scene reference {field}")
    print(f"Verified {len(guids)} GUIDs, {len(assemblies)} assemblies and the demo scene references.")


def main():
    if STAGE.exists():
        shutil.rmtree(STAGE)
    core = package(CORE)
    adapter = package(ADAPTER)
    check(adapter["dependencies"][core["name"]] == core["version"], "Core package version mismatch")
    for f in [DEMO, SCENE]:
        dest = STAGE / f.relative_to(ROOT)
        if f.is_dir():
            shutil.copytree(f, dest)
        else:
            copy(f, dest)
        copy(Path(str(f)+".meta"), Path(str(dest)+".meta"))
    copy(ROOT / "docs/UNITY.md", STAGE / "UNITY.md")
    verify()


if __name__ == "__main__":
    main()
