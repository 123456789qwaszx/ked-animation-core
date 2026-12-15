"""Bundle the Unity project with Studio exports. Run from a clean checkout of the Studio build."""
import argparse
import io
import json
from pathlib import Path
import re
import subprocess
import uuid
import zipfile


ROOT = Path(__file__).resolve().parents[1]
EXAMPLES = ("Popup", "Surprise", "CounterStrike", "Diagonal", "Damage")
LEGACY = ("GoldenHour", "GoldenHour-Rig", "Landing-Revised", "Counter", "Composite", "Sequence", "Screen-Wipe24", "Screen-Flash24")
GUID = re.compile(rb"^guid: ([0-9a-f]{32})", re.MULTILINE)


def make_check(studio, destination):
    paths = ["Assets", "Packages", "ProjectSettings", "src/Ked.Animation.Core",
             "docs/STUDIO-M06.md", "docs/STUDIO.md", "docs/UNITY.md"]
    archive = subprocess.check_output(["git", "archive", "--format=zip", "HEAD", "--", *paths], cwd=ROOT)
    with zipfile.ZipFile(io.BytesIO(archive)) as source:
        files = {k: source.read(k) for k in source.namelist() if not k.endswith("/")}
    template = files["Assets/KedAnimation/Demo/Resources/KedRuntimeExample.json.meta"]
    with zipfile.ZipFile(studio) as app:
        for path in [*LEGACY, *(f"Production/{name}{edit}" for name in EXAMPLES for edit in ("", "-Edit"))]:
            key = path + ".motion.json"
            payload = app.read(key)
            document = json.loads(payload)
            if document["format"] not in ["ked-motion/1", "ked-motion/2", "ked-motion/3"]:
                raise ValueError(f"Unsupported Studio bundle {key}")
            json.loads(document["animation"])
            files["Assets/" + key] = payload
            guid = uuid.uuid5(uuid.NAMESPACE_URL, "ked-motion/" + key).hex
            files["Assets/" + key + ".meta"] = GUID.sub(b"guid: " + guid.encode(), template)
        files["Assets/Production.meta"] = GUID.sub(b"guid: 03ec115254095536b7fdc5a68b8d76e2", files["Assets/KedAnimation.meta"])
        for name in EXAMPLES:
            for edit in ("", "-Edit"):
                target = f"Reference/{name}{edit}"
                for key in app.namelist():
                    if re.fullmatch(r"Production/" + name + edit + r"-\d+f\.png", key):
                        files["Reference/" + Path(key).name] = app.read(key)
                files[target + ".kedmotion"] = app.read(f"Production/{name}{edit}.kedmotion")
    guids = set()
    for key, payload in files.items():
        if not key.endswith(".meta"):
            continue
        match = GUID.search(payload)
        if not match or match[1] in guids:
            raise ValueError(f"Invalid or duplicate GUID in {key}")
        guids.add(match[1])
    if sum(k.endswith("f.png") and k.startswith("Reference/") for k in files) != 30:
        raise ValueError("Expected three reference frames per project")
    files["START.md"] = """# M06 · Unity에서 비교하기

압축을 새 폴더에 풀고 Unity Hub에서 이 폴더를 연다. 권장 버전은 6000.3.16f1이다.
src의 코어를 로컬 패키지로 읽으므로 폴더 전체가 필요하다.

1. Assets/Scenes/KedAnimationDemo.unity를 열고 Play를 누른다.
2. 위쪽에서 연출을 고른다. ORIGINAL > EDIT는 상대 진행률을 유지하며 수정본으로 바꾼다.
3. REFERENCE로 기준 시각에 멈춘다. Reference 폴더의 해당 PNG와 대조한다.
4. WIPE는 교체 마커에서 대기한다. PLAY로 이어서 재생한다. 직접 시크 시 교체 횟수는 늘지 않는다.
5. CAPTURE를 누른 뒤 Game 뷰를 유지한다. Console에 출력된 경로에서 Game 뷰 PNG 48장을 확인한다.
6. Test Runner의 PlayMode에서 KedPlayerTests를 실행한다. Explicit 항목은 각각 선택해 별도로 실행한다.

[검증 기준](docs/STUDIO-M06.md) · [Unity 가이드](docs/UNITY.md)
""".encode()
    with zipfile.ZipFile(destination, "x", compression=zipfile.ZIP_DEFLATED) as output:
        for key, payload in files.items():
            output.writestr(key, payload)
    print(f"Prepared {len(files)} files with {len(guids)} distinct Unity GUIDs")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("studio", type=Path, help="Windows Motion Studio ZIP")
    parser.add_argument("destination", type=Path, help="New Unity project ZIP")
    args = parser.parse_args()
    make_check(args.studio, args.destination)
