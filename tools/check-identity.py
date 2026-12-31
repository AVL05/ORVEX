"""Fails when an earlier identity comes back: the project ORVEX was derived from, or its own working name (docs/custom/IDENTITY.md).

Every occurrence must fall inside an exact phrase listed here for that file: the licence and attribution, and what is
needed to recognise a previous install and migrate it. No file or folder is excepted as a whole; the archived documents
that mention it are pinned by content, so a change to any of them is looked at again.

Usage: python tools/check-identity.py                      the sources
       python tools/check-identity.py --artifacts FILE...  built files (zip, apk, exe)
       python tools/check-identity.py --self-test          proves that the exceptions stay narrow
"""
import hashlib
import io
import re
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
# the organisation is matched with its "net." prefix: four letters alone turn up by chance in compressed data
OLD = re.compile(r"phone[\s_-]?box|net\.oxog|ersinkoc|jarvis", re.IGNORECASE)
# their abbreviations, as prefixes of ids, storage keys and classes; the page bar and the page background keep their own "pb"
SHORT = re.compile(r"(?<![A-Za-z0-9])(?:pb-(?!(?:vertical|tight|h|w|blur|dim)(?![A-Za-z0-9-]))|jv-|__pb|__PB_)")

URL = r"https://github\.com/ersinkoc/phonebox"
ALLOWED = {
    "AGENTS.md": [r"Deriva de PhoneBox \(MIT\)"],
    "CHANGELOG.md": [r"derivada de PhoneBox 0\.10\.14"],
    "README.md": [r"\[PhoneBox, de Ersin KOÇ\]\(" + URL + r"\)"],
    "THIRD-PARTY-NOTICES.md": [r"^## PhoneBox$", r"derived from \[PhoneBox\]\(" + URL + r"\)"],
    "agent/ORVEX.Agent/THIRD-PARTY-NOTICES.txt": [r"derived from PhoneBox \(" + URL + r"\)"],
    "tools/check-release.py": [r"'" + URL + r"' in links"],
    "docs/custom/IDENTITY.md": [r"ORVEX deriva de PhoneBox \(Ersin KOÇ, MIT\)", r"`%LOCALAPPDATA%\\PhoneBoxPilot` \(piloto\)",
                                r"`%APPDATA%\\PhoneBox`\.", r"`net\.oxog\.phonebox\.deskpanel`", r"^El nombre de trabajo «Jarvis» y", r"`/jarvis` redirige, solo en el puerto local"],
    "agent/ORVEX.Agent/LegacyMigration.cs": [r'LegacyMutexName = @"Local\\PhoneBox\.Agent"',
                                             r'LocalApplicationData\), "PhoneBoxPilot"\)', r'ApplicationData\), "PhoneBox"\)\)'],
    "packaging/orvex/Install-Orvex.ps1": [r"\$LegacyProcess = 'PhoneBoxAgent'", r"\$StartupDir 'PhoneBox\.lnk'",
                                          r"-like '\*\\PhoneBoxAgent\.exe'"],
    "packaging/orvex/ORVEX.iss": [r"'PhoneBoxAgent\.exe'\) = 0", r"\{userstartup\}\\PhoneBox\.lnk'",
                                  r"CheckForMutexes\('Local\\PhoneBox\.Agent'\)"],
    "tools/test-orvex-install.ps1": [r"\$target\.StartupDir 'PhoneBox\.lnk'", r"'old\\PhoneBoxAgent\.exe'"],
    "tools/test-orvex-migration.ps1": [r"\$env:LOCALAPPDATA 'PhoneBoxPilot'", r"\$env:APPDATA 'PhoneBox'", r"\$old 'PhoneBoxAgent\.exe'",
                                       r"\$startup 'PhoneBox\.lnk'", r"'Local\\PhoneBox\.Agent'", r"\$settings 'PhoneBoxAgent\.exe'"],
    # the address of the management page before its name changed: a redirect on the local port, and the proof that no tablet reaches it
    "agent/ORVEX.Agent/OrvexLocal.cs": [r'MapGet\("/jarvis", \(HttpContext ctx\) => Local\(ctx, endpoint\) \? Results\.Redirect\("/orvex"\)'],
    "agent/ORVEX.Agent.Tests/DailyOperationTests.cs": [r'\[InlineData\("GET", "/jarvis"\)\]', r'\[InlineData\("GET", "/api/jarvis/status"\)\]'],
    "agent/ORVEX.Agent.Tests/WirelessTests.cs": [r'^    \[InlineData\("/jarvis"\)\]$'],
    "tools/smoke-agent.py": [r"urlopen\(base\+'/jarvis'", r"in \('/orvex','/jarvis',"],
    # the prototype's own check that the name is gone
    "design/orvex/tests/shots.cjs": [r"/JARVIS/i\.test\(document\.body\.innerText\)\)\), 'sin rótulos JARVIS en Inicio'",
                                     r"/jarvis/i\.test\(k\)\)\)\), 'sin claves JARVIS'"],
    # this file: only inside its own string literals (the table above and the self-test), never in prose or code
    "tools/check-identity.py": [r'[rbu]{0,2}"(?:[^"\\\n]|\\.)*"'],
}

# archived documents, by SHA-256 with LF line ends
HISTORY = {
    "docs/history/CHANGELOG-upstream.md":
        "823c83b75261e69929785b77eab992cf74863af99bfaebaa669e8779fc951e68",
    "docs/history/DECISIONS.md":
        "957c8e7392ea755372582740706f705c82832cb002de03187dbcf7e313a3247b",
    "docs/history/HANDOFF.md":
        "a0165ff642eeb4bf41471b3eabcaa2853dc802388f4f9f48cf4caed1966ca76d",
    "docs/history/MIGRATION-ORVEX.md":
        "3986bef9825471beff4f17d4a5123735d164a0f351c46b19339a557920378b24",
    "docs/history/PERFORMANCE-1.0.md":
        "40879d2a602cd0942a1c84f823c23f326f70135bab7ecd76fdddcbb60e29e59f",
    "docs/history/PERFORMANCE-BASELINE.md":
        "f56e9caf1de8cd4082c6cfd5f554a8553b6dd0931b748021ee05370686b8d2a6",
    "docs/history/PERFORMANCE.md":
        "7ab9602fc4687ecc61422a644bb0ed3f6e57c6724c506be4c6e41ad33af813ae",
    "docs/history/PILOT-PROCEDURE.md":
        "99645d8d3797b4e9af65bbb02869bbd3faff19d75b54cd9d93843c433153dd00",
    "docs/history/PORTFOLIO.md":
        "bacaa59af941b2d3b3028fbdd83f6197eb4b21a85cb6e0a2b2f72765b752aa0e",
    "docs/history/REPORT-1.0.md":
        "be86050e7ba17f4185f364cacf31a0b5367da8eca3616a5caab56e3b5eed8ccf",
}


def wide(text: str) -> bytes:
    return text.encode("utf-16-le")


def literal(text: str) -> bytes:
    """A string literal as .NET stores it: its length in bytes plus one, UTF-16, and a flag byte."""
    return bytes([len(wide(text)) + 1]) + wide(text) + b"\0"


# what a built file may hold, as exact bytes and at most so many times
MUTEX = r"Local\PhoneBox.Agent"
CODE = [(wide(MUTEX), 2), (literal("PhoneBoxPilot"), 1), (literal("PhoneBox"), 1), (literal("/jarvis"), 1)]
ATTRIBUTION = (b"derived from PhoneBox (https://github.com/ersinkoc/phonebox), MIT License", 1)
IN_ARTIFACTS = {
    "ORVEX.exe": CODE,
    "ORVEX.dll": CODE,
    "THIRD-PARTY-NOTICES.txt": [ATTRIBUTION],
    "Install-Orvex.ps1": [(b"$LegacyProcess = 'PhoneBoxAgent'", 1), (b"$StartupDir 'PhoneBox.lnk'", 1),
                          (rb"-like '*\PhoneBoxAgent.exe'", 1)],
}


def stray(line: str, patterns) -> int:
    """How many mentions in a line fall outside the allowed phrases."""
    spans = [m.span() for p in patterns for m in re.finditer(p, line)]
    return sum(not any(a <= m.start() and m.end() <= b for a, b in spans) for m in OLD.finditer(line))


def inspect(name: str, data: bytes):
    """(mentions excepted, contexts of the ones that are not) for one built file."""
    excepted = 0
    for sequence, most in IN_ARTIFACTS.get(name, []):
        found = min(data.count(sequence), most)
        data = data.replace(sequence, b" " * len(sequence), found)
        excepted += found
    failures = []
    # .NET and PE resources store text as UTF-16, at either alignment
    for text in (data.decode("latin-1"), data.decode("utf-16-le", "ignore"), data[1:].decode("utf-16-le", "ignore")):
        for match in OLD.finditer(text):
            around = text[max(0, match.start() - 60):match.end() + 60]
            failures.append("".join(c if c.isprintable() else "." for c in around))
    return excepted, failures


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
            if OLD.search(name):
                failures.append(f"{name}: file name")
            count, found = inspect(name.rsplit("!", 1)[-1].rsplit("/", 1)[-1], data)
            excepted += count
            failures += [f"{name}: {context}" for context in found]
    if failures:
        print("\n".join(sorted(set(failures))).encode("ascii", "replace").decode())
        print("FAIL previous identity in built files")
        return 1
    print(f"PASS no previous identity in {scanned} built files and entries ({excepted} excepted matches)")
    return 0


def self_test() -> int:
    must_fail = [wide("ProductName\0PhoneBox\0"), b"<title>PhoneBox</title>", b"Welcome to PhoneBox!", wide("Welcome to PhoneBox!"),
                 b"https://github.com/ersinkoc/phonebox/releases/latest", b"PhoneBoxAgentTray", wide("PhoneBoxAgent"),
                 literal("PhoneBox") + literal("PhoneBox"), b"net.oxog.phonebox.deskpanel",
                 b"/api/jarvis/status", wide("JARVIS"), literal("/jarvis") + literal("/jarvis")]
    must_pass = [literal("PhoneBox"), literal("PhoneBoxPilot"), wide(MUTEX), literal("/jarvis")]
    wrong = [f"accepted: {d!r}" for d in must_fail if not inspect("ORVEX.exe", d)[1]]
    wrong += [f"refused: {d!r}" for d in must_pass if inspect("ORVEX.exe", d)[1]]
    wrong += ["refused: attribution"] if inspect("THIRD-PARTY-NOTICES.txt", ATTRIBUTION[0])[1] else []
    wrong += ["accepted: a second mention on an allowed line"] if not stray("Deriva de PhoneBox (MIT) PhoneBox", ALLOWED["AGENTS.md"]) else []
    wrong += [f"accepted: {t}" for t in ("'pb-lang'", "--pb-cqw", '"jv-top"', "window.__pbUp") if not SHORT.search(t)]
    wrong += [f"refused: {t}" for t in (".pb-vertical", "--pb-h: 52px", "var(--pb-blur, 0px)", "orvex-lang", "jvm-target") if SHORT.search(t)]
    print("\n".join(wrong) if wrong else "PASS the identity exceptions accept only what they name")
    return 1 if wrong else 0


def main() -> int:
    if sys.argv[1:2] == ["--artifacts"]:
        return artifacts(sys.argv[2:]) if sys.argv[2:] else 2
    if sys.argv[1:] == ["--self-test"]:
        return self_test()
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
        binary = False
        if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
            text = data.decode("utf-16", errors="replace")
        else:
            try:
                text = data.decode("utf-8-sig")
            except UnicodeDecodeError:
                binary = True
                text = data.decode("latin-1")  # binaries too: a name embedded in an image or an archive counts
        if not binary and not path.startswith("docs/history/") and path != "tools/check-identity.py":
            failures += [f"{path}:{n}: {line.strip()[:160]}" for n, line in enumerate(text.splitlines(), 1) if SHORT.search(line)]
        mentions = len(OLD.findall(text))
        if not mentions:
            continue
        if path in HISTORY:
            if hashlib.sha256(data.replace(b"\r\n", b"\n")).hexdigest() == HISTORY[path]:
                excepted += mentions
            else:
                failures.append(f"{path}: the archived document changed; review it and pin it again")
            continue
        for number, line in enumerate(text.splitlines(), 1):
            outside = stray(line, ALLOWED.get(path, []))
            excepted += len(OLD.findall(line)) - outside
            if outside:
                failures.append(f"{path}:{number}: {line.strip()[:160]}")
    if failures:
        print("\n".join(failures).encode("ascii", "replace").decode())
        print(f"FAIL {len(failures)} reference(s) to the previous identity outside the documented exceptions")
        return 1
    print(f"PASS no previous identity outside the documented exceptions ({excepted} excepted mentions)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
