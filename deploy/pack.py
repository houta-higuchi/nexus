"""Build and verify a single-platform OCI layout from a pinned runtime and published application."""
import json
import os
import re
import shutil
import subprocess
import tarfile
import tempfile
from pathlib import Path
from typing import Any, IO

from artifacts import archive_site, digest
from inventory.projects import IMAGES, SITES
from projects import InventoryError
from topology import unique_fields

MEDIA = "application/vnd.oci.image."
ROOT = Path(__file__).resolve().parent.parent


def read_json(path: Path) -> Any:
    return json.loads(path.read_bytes(), object_pairs_hook=unique_fields)


def blob(layout: Path, data: IO[bytes], kind: str) -> dict[str, Any]:
    folder = layout / "blobs/sha256"
    with tempfile.NamedTemporaryFile(dir=folder, delete=False) as tmp:
        shutil.copyfileobj(data, tmp)
    path = Path(tmp.name)
    sha = digest(path)
    size = path.stat().st_size
    path.rename(folder / sha[7:])
    return dict(mediaType=MEDIA + kind, digest=sha, size=size)


def resolve(layout: Path, descriptor: dict[str, Any], kind: str) -> Path:
    sha = descriptor["digest"]
    if not re.fullmatch("sha256:[a-f0-9]{64}", sha) or descriptor["mediaType"] != MEDIA + kind:
        raise InventoryError("OCI 描述符类型或摘要无效")
    path = layout / "blobs/sha256" / sha[7:]
    if (path.resolve() != layout.resolve() / "blobs/sha256" / sha[7:] or not path.is_file()
            or path.stat().st_size != descriptor["size"] or digest(path) != sha):
        raise InventoryError("OCI 内容与描述符不一致")
    return path


def inspect_layout(layout: Path, platform: str) -> str:
    if any((layout / p).is_symlink() for p in ("index.json", "oci-layout")):
        raise InventoryError("OCI 入口不能是链接")
    index = read_json(layout / "index.json")
    if (read_json(layout / "oci-layout") != {"imageLayoutVersion": "1.0.0"}
            or index["schemaVersion"] != 2 or len(index["manifests"]) != 1):
        raise InventoryError("需要单平台 OCI 布局")
    entry = index["manifests"][0]
    image = read_json(resolve(layout, entry, "manifest.v1+json"))
    cfg = read_json(resolve(layout, image["config"], "config.v1+json"))
    if (image["schemaVersion"] != 2 or cfg["os"] + "/" + cfg["architecture"] != platform
            or cfg["rootfs"]["diff_ids"] != [item["digest"] for item in image["layers"]]):
        raise InventoryError("OCI 平台或层摘要不一致")
    for item in image["layers"]:
        resolve(layout, item, "layer.v1.tar")
    return entry["digest"]


def oci_layout(export: Path, layout: Path) -> str:
    from io import BytesIO
    (layout / "blobs/sha256").mkdir(parents=True)
    with tarfile.open(export, "r:") as archive:
        def stream(name: str) -> IO[bytes]:
            entry = archive.getmember(name)
            if not entry.isfile():
                raise InventoryError("镜像归档包含非法条目")
            body = archive.extractfile(entry)
            if body is None:
                raise InventoryError("镜像归档缺少数据")
            return body

        [entry] = json.load(stream("manifest.json"))
        manifest = {"schemaVersion": 2, "mediaType": MEDIA + "manifest.v1+json",
                    "config": blob(layout, stream(entry["Config"]), "config.v1+json"),
                    "layers": [blob(layout, stream(name), "layer.v1.tar") for name in entry["Layers"]]}
    descriptor = blob(layout, BytesIO(json.dumps(manifest, sort_keys=True).encode()), "manifest.v1+json")
    (layout / "index.json").write_text(json.dumps({"schemaVersion": 2, "manifests": [descriptor]}))
    (layout / "oci-layout").write_text('{"imageLayoutVersion":"1.0.0"}')
    return descriptor["digest"]


def base_layout(cache: Path, work: Path) -> Path:
    """Materialize a pinned Microsoft amd64 runtime without using Docker disk."""
    import gzip
    pinned = "482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb"
    cache.mkdir(parents=True, exist_ok=True)

    def get(kind: str, sha: str, dest: Path) -> Path:
        if dest.is_symlink() or not re.fullmatch("sha256:[0-9a-f]{64}", sha):
            raise InventoryError("基础镜像路径无效")
        if not dest.exists():
            with tempfile.TemporaryDirectory(dir=cache) as temp:
                staged = Path(temp) / "blob"
                url = f"https://mcr.microsoft.com/v2/dotnet/aspnet/{kind}/{sha}"
                subprocess.run(["curl", "--proto", "=https", "--proto-redir", "=https",
                                "-fsSL", "--retry", "2", "--max-time", "900", url, "-o", staged], check=True)
                if digest(staged) != sha:
                    raise InventoryError("基础镜像下载摘要错误")
                staged.rename(dest)
        if digest(dest) != sha:
            raise InventoryError("基础镜像缓存摘要错误")
        return dest

    index = read_json(get("manifests", "sha256:" + pinned, cache / "index.json"))
    [sha] = [m["digest"] for m in index["manifests"]
             if m["platform"]["os"] == "linux" and m["platform"]["architecture"] == "amd64"]
    image = read_json(get("manifests", sha, cache / sha[7:]))
    sha = image["config"]["digest"]
    config = read_json(get("blobs", sha, cache / sha[7:]))
    if config["os"] != "linux" or config["architecture"] != "amd64":
        raise InventoryError("基础镜像平台无效")
    if len(image["layers"]) != len(config["rootfs"]["diff_ids"]):
        raise InventoryError("基础镜像层数不一致")
    work.mkdir(parents=True)
    for layer, expected in zip(image["layers"], config["rootfs"]["diff_ids"]):
        sha = layer["digest"]
        raw = get("blobs", sha, cache / sha[7:])
        output = work / expected[7:]
        with gzip.open(raw, "rb") as compressed, output.open("xb") as out:
            shutil.copyfileobj(compressed, out)
        if digest(output) != expected:
            raise InventoryError("基础镜像解压摘要错误")
    (work / "config.json").write_text(json.dumps(config))
    return work


def assemble(base: Path, publish: Path, name: str, layout: Path) -> str:
    from io import BytesIO
    if not (publish / (name + ".dll")).is_file():
        raise InventoryError("发布目录缺少入口程序集")
    config = read_json(base / "config.json")
    config["config"].update(User="1654", WorkingDir="/app", Entrypoint=["dotnet", name + ".dll"], Cmd=[])
    folder = layout / "blobs/sha256"
    folder.mkdir(parents=True)
    layers = []
    for sha in config["rootfs"]["diff_ids"]:
        dest = folder / sha[7:]
        os.link(base / sha[7:], dest)
        layers.append({"mediaType": MEDIA + "layer.v1.tar", "size": dest.stat().st_size, "digest": sha})
    with tempfile.TemporaryFile(dir=layout) as stream:
        with tarfile.open(fileobj=stream, mode="w") as layer:
            for path in sorted(publish.rglob("*")):
                if not path.is_file():
                    continue
                info = tarfile.TarInfo("app/" + path.relative_to(publish).as_posix())
                info.uid = info.gid = 1654
                info.mode = 0o644
                info.size = path.stat().st_size
                with path.open("rb") as data:
                    layer.addfile(info, data)
        stream.seek(0)
        layers.append(blob(layout, stream, "layer.v1.tar"))
    config["rootfs"]["diff_ids"].append(layers[-1]["digest"])
    config["history"].append({"created_by": "dotnet publish " + name})
    manifest = {"schemaVersion": 2, "mediaType": MEDIA + "manifest.v1+json", "layers": layers,
                "config": blob(layout, BytesIO(json.dumps(config).encode()), "config.v1+json")}
    descriptor = blob(layout, BytesIO(json.dumps(manifest, sort_keys=True).encode()), "manifest.v1+json")
    (layout / "index.json").write_text(json.dumps({"schemaVersion": 2, "manifests": [descriptor]}))
    (layout / "oci-layout").write_text('{"imageLayoutVersion":"1.0.0"}')
    return inspect_layout(layout, "linux/amd64")


def publish_project(root: Path, project: Path, name: str, publish: Path) -> None:
    subprocess.run(["dotnet", "publish", str(root / project), "-c", "Release", "--no-build",
                    "-p:UseAppHost=false", "-o", str(publish)], cwd=root / "aspnet-core",
                   stdout=subprocess.DEVNULL, check=True)
    if name == "Nexus.File.Worker" and not (publish / "runtimes/linux-x64/native/libSkiaSharp.so").is_file():
        raise InventoryError("Worker 缺少 Linux SkiaSharp")
    if any(p.is_symlink() or p.suffix.lower() in (".pem", ".key", ".pfx") or p.name.startswith(".env")
           for p in publish.rglob("*")):
        raise InventoryError("发布目录包含链接或凭据")


def package(output: Path, projects: dict[str, Any]) -> dict[str, str]:
    output.mkdir(mode=0o700, parents=True, exist_ok=False)
    built = {}
    for site in SITES:
        path = output / (site + ".tar")
        archive_site(ROOT / "apps" / site / "dist", path)
        built[site] = digest(path)
        target = output / built[site][7:]
        if target.exists():
            path.unlink()
        else:
            path.rename(target)
    cache = Path(os.environ.get("NEXUS_BASE_CACHE", str(output / "downloads")))
    base = base_layout(cache, output / "base")
    for name in IMAGES:
        project = next(p for p in projects if Path(p).stem == name and p.endswith(".csproj"))
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            publish = directory / "app"
            publish_project(ROOT, Path(project), name, publish)
            built[name] = assemble(base, publish, name, output / name)
            (output / name).rename(output / built[name][7:])
    return built
