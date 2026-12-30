"""Fails when the identity of the project ORVEX was derived from comes back (docs/custom/IDENTITY.md).

Allowed: the licence and attribution, the archived history, and the few lines that must name the previous install
to migrate it. Each exception is a line pattern, so a new mention in an excepted file still fails.
Usage: python tools/check-identity.py
       python tools/check-identity.py --artifacts FILE...   scan built files (zip, apk, exe) instead of the sources
"""
import io
import re
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
# the organisation is matched with its "net." prefix: four letters alone turn up by chance in compressed data
OLD = re.compile(r"phone[\s_-]?box|net\.oxog|ersinkoc", re.IGNORECASE)

# path or folder prefix -> what a matching line must look like
ALLOWED = {
    "docs/history/": r".",
    "docs/custom/IDENTITY.md": r".",
    "tools/check-identity.py": r".",
    "THIRD-PARTY-NOTICES.md": r"## PhoneBox|derived from \[PhoneBox\]",
    "agent/ORVEX.Agent/THIRD-PARTY-NOTICES.txt": r"derived from PhoneBox",
    "README.md": r"ORVEX deriva de \[PhoneBox",
    "AGENTS.md": r"Deriva de PhoneBox \(MIT\)",
    "CHANGELOG.md": r"derivada de PhoneBox",
    "tools/check-release.py": r"'Upstream attribution missing'",
    "agent/ORVEX.Agent/LegacyMigration.cs": r'LegacyMutexName =|"PhoneBox(Pilot)?"',
    "packaging/orvex/Install-Orvex.ps1": r"\$LegacyProcess =|'PhoneBox\.lnk'|PhoneBoxAgent\.exe",
    "packaging/orvex/ORVEX.iss": r"PhoneBoxAgent\.exe|PhoneBox\.lnk|PhoneBox\.Agent",
    "tools/test-orvex-install.ps1": r"PhoneBox\.lnk|PhoneBoxAgent\.exe",
    "tools/test-orvex-migration.ps1": r"'PhoneBoxPilot'|PhoneBox\.lnk|PhoneBoxAgent\.exe|PhoneBox\.Agent",
}


def allowed(path: str, line: str) -> bool:
    return any((path.startswith(key) if key.endswith("/") else path == key) and re.search(pattern, line)
               for key, pattern in ALLOWED.items())


# what a built file may legitimately hold: the names the migration recognises and the attribution it must ship
IN_ARTIFACTS = [r"Local\\PhoneBox\.Agent", r"PhoneBoxPilot", r"PhoneBox(?![A-Za-z0-9 _.\-])", r"PhoneBoxAgent(\.exe)?", r"PhoneBox\.lnk",
                r"derived from (\[)?PhoneBox\]?( \(https://github\.com/ersinkoc/phonebox\))?", r"## PhoneBox",
                r"https://github\.com/ersinkoc/phonebox"]
ALLOWED_IN = {"ORVEX.exe": IN_ARTIFACTS, "ORVEX.dll": IN_ARTIFACTS, "THIRD-PARTY-NOTICES.txt": IN_ARTIFACTS,
              "Install-Orvex.ps1": IN_ARTIFACTS}


def entries(name: str, data: bytes):
    """The files inside a built file. A zip's own bytes are compressed: only what it holds is read."""
    if data[:2] != b"PK":
        yield name, data
    else:
        with zipfile.ZipFile(io.BytesIO(data)) as archive:
            for info in archive.infolist():
                yield from entries(f"{name}!{info.filename}", archive.read(info))


def artifacts(paths) -> int:
    failures, excepted, scanned = [], 0, 0
    for path in map(Path, paths):
        for name, data in entries(path.name, path.read_bytes()):
            scanned += 1
            base = name.rsplit("!", 1)[-1].rsplit("/", 1)[-1]
            if OLD.search(name):
                failures.append(f"{name}: file name")
            # .NET and PE resources store text as UTF-16, at either alignment
            for text in (data.decode("latin-1"), data.decode("utf-16-le", "ignore"), data[1:].decode("utf-16-le", "ignore")):
                spans = [m.span() for p in ALLOWED_IN.get(base, []) for m in re.finditer(p, text)]
                for match in OLD.finditer(text):
                    if any(a <= match.start() and match.end() <= b for a, b in spans):
                        excepted += 1
                    else:
                        around = text[max(0, match.start() - 60):match.end() + 60]
                        failures.append(f"{name}: {''.join(c if c.isprintable() else '.' for c in around)}")
    if failures:
        print("\n".join(sorted(set(failures))).encode("ascii", "replace").decode())
        print(f"FAIL previous identity in built files")
        return 1
    print(f"PASS no previous identity in {scanned} built files and entries ({excepted} excepted matches)")
    return 0


def main() -> int:
    if sys.argv[1:2] == ["--artifacts"]:
        return artifacts(sys.argv[2:]) if sys.argv[2:] else 2
    listed = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"],
                            cwd=ROOT, check=True, capture_output=True).stdout.decode("utf-8")
    failures = []
    excepted = 0
    for path in filter(None, listed.split("\0")):
        file = ROOT / path
        if not file.is_file():
            continue
        if OLD.search(path):
            failures.append(f"{path}: file name")
        data = file.read_bytes()
        if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
            text = data.decode("utf-16", errors="replace")
        else:
            text = data.decode("latin-1")  # binaries too: a name embedded in an image or an archive counts
        for number, line in enumerate(text.splitlines(), 1):
            if not OLD.search(line):
                continue
            if allowed(path, line):
                excepted += 1
            else:
                failures.append(f"{path}:{number}: {line.strip()[:160]}")
    if failures:
        print("\n".join(failures))
        print(f"FAIL {len(failures)} reference(s) to the previous identity outside the documented exceptions")
        return 1
    print(f"PASS no previous identity outside the documented exceptions ({excepted} excepted lines)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
