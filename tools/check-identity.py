"""Fails when the identity of the project ORVEX was derived from comes back (docs/custom/IDENTITY.md).

Allowed: the licence and attribution, the archived history, and the few lines that must name the previous install
to migrate it. Each exception is a line pattern, so a new mention in an excepted file still fails.
Usage: python tools/check-identity.py
"""
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OLD = re.compile(r"phone[\s_-]?box|oxog|ersinkoc", re.IGNORECASE)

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
}


def allowed(path: str, line: str) -> bool:
    return any((path.startswith(key) if key.endswith("/") else path == key) and re.search(pattern, line)
               for key, pattern in ALLOWED.items())


def main() -> int:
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
