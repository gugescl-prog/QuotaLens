"""Build the per-user installer and a matching standalone plugin on Windows."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

ROOT = Path(__file__).resolve().parent
BUILD = ROOT / "build"
DIST = ROOT / "dist"
PLUGIN = Path("plugins/quota-lens")
USAGE = Path("skills/quota-lens/scripts/usage.py")
FILES = [
    "plugin.json", ".codex-plugin/plugin.json", "mcp.json", ".mcp.json",
    "assets/icon.png", "skills/quota-lens/SKILL.md", USAGE.as_posix(),
    "skills/quota-lens/scripts/panel.html",
]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compile_app(name, entry):
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    target = BUILD / name
    sources = ["src/Meter.cs", "src/Lifetime.cs"]
    if entry == "Desktop":
        sources.append("src/TitleBar.cs")
    subprocess.run([
        str(csc), "/nologo", "/target:winexe", "/optimize+", "/codepage:65001",
        "/r:System.Web.Extensions.dll", "/main:QuotaLens." + entry, "/out:" + str(target),
        *[str(Path(src)) for src in sources],
    ], check=True)
    return digest(target)


def make_plugin(bar, meter):
    marketplace = BUILD / "marketplace"
    if marketplace.exists():
        if marketplace.resolve().parent != BUILD.resolve() or marketplace.is_symlink():
            raise ValueError("Unexpected build path")
        shutil.rmtree(marketplace)
    index = Path(".agents/plugins/marketplace.json")
    (marketplace / index.parent).mkdir(parents=True)
    shutil.copyfile(index, marketplace / index)
    target = marketplace / PLUGIN
    archive = DIST / "quota-lens.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as output:
        for name in FILES:
            data = (PLUGIN / name).read_bytes()
            if name == USAGE.as_posix():
                source = data.decode("utf-8")
                for symbol, value in [("EXPECTED", meter), ("TITLE_BAR_HASH", bar)]:
                    marker = f'{symbol} = ""'
                    if source.count(marker) != 1:
                        raise ValueError(f"Missing build marker for {symbol}")
                    source = source.replace(marker, f'{symbol} = "{value}"')
                data = source.encode("utf-8")
            if name.endswith(".json"):
                json.loads(data)
            path = target / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            output.writestr(name, data)
    return archive


def main():
    os.chdir(ROOT)
    if os.name != "nt":
        sys.exit("Build on Windows x64 with .NET Framework and Inno Setup 6.")
    iscc = os.getenv("ISCC") or shutil.which("ISCC.exe")
    if not iscc:
        for folder in [Path(os.environ["ProgramFiles(x86)"]), Path(os.environ["LOCALAPPDATA"]) / "Programs"]:
            path = folder / "Inno Setup 6/ISCC.exe"
            if path.is_file():
                iscc = str(path)
                break
    if not iscc:
        sys.exit("Set ISCC to the full path to Inno Setup 6's ISCC.exe.")
    BUILD.mkdir(exist_ok=True)
    DIST.mkdir(exist_ok=True)
    version = json.loads((PLUGIN / "plugin.json").read_bytes())["version"]
    bar = compile_app("QuotaLens.TitleBar.exe", "Desktop")
    meter = compile_app("QuotaLens.exe", "MonitorForm")
    plugin = make_plugin(bar, meter)
    subprocess.run([iscc, "/Qp", "/DVersion=" + version, "setup.iss"], check=True)
    assets = [DIST / "QuotaLens-Setup.exe", plugin]
    sums = "".join(f"{digest(path)}  {path.name}\n" for path in assets)
    (DIST / "SHA256SUMS.txt").write_bytes(sums.encode("ascii"))
    print(sums)


if __name__ == "__main__":
    main()
