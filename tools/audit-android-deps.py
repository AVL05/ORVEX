"""Ask the OSV database about every Maven artifact on the app's runtime classpaths.

Usage: (cd android && ./gradlew -q app:dependencies > deps.txt) && python3 tools/audit-android-deps.py android/deps.txt
An advisory on the release classpath (what ships in the APK) fails the run; one on a test classpath is only reported.
"""
import json
import re
import sys
import urllib.request


def main():
    configuration, found = None, {}
    with open(sys.argv[1], encoding="utf-8", errors="replace") as report:
        for line in report:
            heading = re.match(r"^(\w+)(?: - |$)", line.rstrip())
            if heading:
                configuration = heading[1]
                continue
            entry = re.search(r"--- ([\w.\-]+):([\w.\-]+):(?:\{strictly )?([\w.\-]+)\}?(?: -> ([\w.\-]+))?", line)
            if entry and configuration and "RuntimeClasspath" in configuration:
                group, name, wanted, resolved = entry.groups()
                found.setdefault((f"{group}:{name}", resolved or wanted), set()).add(configuration)
    keys = sorted(found)
    if not any("releaseRuntimeClasspath" in found[k] for k in keys):
        raise SystemExit("ERROR: the report lists no release dependencies; the audit would check nothing")
    queries = [{"package": {"ecosystem": "Maven", "name": name}, "version": version} for name, version in keys]
    request = urllib.request.Request("https://api.osv.dev/v1/querybatch", json.dumps({"queries": queries}).encode(),
                                     {"User-Agent": "dependency-audit", "Content-Type": "application/json"})
    with urllib.request.urlopen(request, timeout=60) as response:
        results = json.load(response)["results"]
    shipped = 0
    for key, result in zip(keys, results, strict=True):
        ids = [v["id"] for v in result.get("vulns", [])]
        if not ids:
            continue
        in_apk = "releaseRuntimeClasspath" in found[key]
        shipped += in_apk
        print(f"{'RELEASE' if in_apk else 'test only'}: {key[0]}:{key[1]} {', '.join(ids)}")
    if shipped:
        raise SystemExit(f"ERROR: {shipped} shipped artifact(s) with known advisories")
    print(f"PASS {len(keys)} artifacts checked, no advisory on the release classpath")


if __name__ == "__main__":
    main()
