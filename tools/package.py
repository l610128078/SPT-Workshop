"""Create a portable application from explicit release inputs."""
import hashlib
import io
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parents[2]
folder = "SPT-Workshop-5.0.0-48982-Win64"
output = root / "SPT-Workshop-v3.0.0-5.0.0-48982-Win64.zip"
release = ["7z.dll", "7-Zip-License.txt", "7z2606-src.tar.xz", "SPT-ModManager.exe", "应急停用.exe", "使用和还原说明.txt", "Tuner/src/studio.py", "LICENSE"]
release.extend("Optional/user/mods/SPTWorkshop.Rules/"+n for n in ("SPTWorkshop.Rules.dll","settings.json"))
release.extend("Tuner/runtime/" + name for name in (
    "LICENSE.txt", "python.exe", "python314.dll", "python314._pth", "python314.zip",
    "vcruntime140.dll", "vcruntime140_1.dll"
))
with zipfile.ZipFile(output, "x", zipfile.ZIP_DEFLATED, compresslevel=8) as archive:
    for name in release:
        source = root / name
        if not source.is_file() or source.resolve() != source:
            raise ValueError(f"Invalid release file: {name}")
        archive.write(source, f"{folder}/{name}")

with zipfile.ZipFile(output) as archive:
    assert archive.testzip() is None
    assert archive.namelist() == [f"{folder}/{name}" for name in release]
    for name in archive.namelist():
        data = archive.read(name)
        for marker in (str(root), str(Path.home())):
            for encoding in ("utf-8", "utf-16le"):
                assert marker.encode(encoding).lower() not in data.lower(), name
        if name.endswith(".zip"):
            with zipfile.ZipFile(io.BytesIO(data)) as library:
                assert library.testzip() is None
                assert all(module.endswith(".py") and "site-packages" not in module
                           and not module.startswith("/") for module in library.namelist())
print(output.name, hashlib.sha256(output.read_bytes()).hexdigest())
