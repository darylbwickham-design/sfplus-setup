"""Build ModFiles.tsv using verified Windows ZIPs from the local mod cache."""

import argparse
import hashlib
import re
from pathlib import Path
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parent.parent
PIN = re.compile(
    r'new Pin\("(\w+)", "([^"]+)", "\w+", "([0-9a-f]{64})", (?:true|false)\)'
)


def sha256(stream):
    digest = hashlib.sha256()
    for block in iter(lambda: stream.read(1024 * 1024), b""):
        digest.update(block)
    return digest.hexdigest()


def inventory(cache, name, version, expected):
    source = cache / f"{name}_{version}_Windows.zip"
    with source.open("rb") as stream:
        if sha256(stream) != expected:
            raise ValueError(f"{source.name} does not match the SHA-256 in ModPack.cs")
        length = stream.tell()
        with ZipFile(stream) as archive:
            seen = set()
            for entry in sorted(archive.infolist(), key=lambda e: e.filename.replace("\\", "/")):
                path = entry.filename.replace("\\", "/")
                if path.endswith("/"):
                    continue
                if (any(part in ("", ".", "..") for part in path.split("/"))
                        or any(c in path for c in ":\t\r\n") or path.casefold() in seen):
                    raise ValueError(f"Invalid or duplicate path in {source.name}: {path!r}")
                seen.add(path.casefold())
                with archive.open(entry) as data:
                    yield f"{name}\t{expected}\t{length}\t{path}\t{entry.file_size}\t{sha256(data)}\n"
            if f"{name}.uplugin".casefold() not in seen:
                raise ValueError(f"Missing {name}.uplugin in {source.name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cache", type=Path, help="Folder with Name_Version_Windows.zip files")
    parser.add_argument("--check", action="store_true", help="Check the existing inventory without writing")
    args = parser.parse_args()
    source = (ROOT / "ModPack.cs").read_text(encoding="utf-8")
    pins = PIN.findall(source)
    if not pins or len(pins) != source.count("new Pin(") or len({p[0].casefold() for p in pins}) != len(pins):
        parser.error("Check ModPack.cs for malformed or duplicate pins")

    # Complete all archive checks before replacing the previous inventory.
    rows = [row for pin in pins for row in inventory(args.cache, *pin)]
    content = "".join(rows).encode("utf-8")
    target = ROOT / "ModFiles.tsv"
    if args.check:
        if not target.is_file() or target.read_bytes() != content:
            parser.error("ModFiles.tsv needs to be regenerated")
    else:
        target.write_bytes(content)
    print(f"{target.name}: {len(rows)} files from {len(pins)} verified ZIPs")


if __name__ == "__main__":
    main()
