"""Fail when a tracked file looks like it carries a private key, an access token or signing material.

Uses only the Python standard library: python3 tools/check-secrets.py
"""
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]
FORBIDDEN_SUFFIXES = {".jks", ".keystore", ".p12", ".pfx", ".pem", ".key"}
# built from pieces, so that this file does not match itself
PATTERNS = {
    "private key": "-----BEGIN [A-Z ]*PRIVATE" + " KEY-----",
    "GitHub token": r"\b(?:gh[pousr]_[A-Za-z0-9]{36}|github_pat_[A-Za-z0-9_]{60,})",
    "Anthropic or OpenAI key": r"\bsk-(?:ant-[A-Za-z0-9_-]{40,}|proj-[A-Za-z0-9_-]{40,}|[A-Za-z0-9]{48})\b",
    "AWS access key": r"\bAKIA[0-9A-Z]{16}\b",
    "Slack token": r"\bxox[abprs]-[0-9]{8,}-[A-Za-z0-9-]{16,}",
    "Google API key": r"\bAIza[0-9A-Za-z_-]{35}\b",
}
# throwaway test material, reviewed by hand: path -> the one kind of finding it may contain
ALLOWED = {
    "android/app/src/androidTest/assets/tls-test-cert.pem": "signing file",
    "android/app/src/androidTest/assets/tls-test-key.pem": "private key",
}


def main():
    files = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, check=True, capture_output=True).stdout.decode().split("\0")
    findings = []
    for name in filter(None, files):
        path = ROOT / name
        if path.suffix.lower() in FORBIDDEN_SUFFIXES and name not in ALLOWED:
            findings.append(f"{name}: signing file")
        if not path.is_file():
            continue
        text = path.read_bytes().decode("latin-1")
        for kind, pattern in PATTERNS.items():
            found = re.search(pattern, text)
            if found and ALLOWED.get(name) != kind:
                findings.append(f"{name}:{text.count(chr(10), 0, found.start()) + 1}: {kind}")
    if findings:
        raise SystemExit("ERROR: possible secrets in tracked files (values not shown):\n" + "\n".join(findings))
    print(f"PASS no secrets or signing files among {len(files) - 1} tracked files")


if __name__ == "__main__":
    main()
