"""Read-only check that a DogSC verification report belongs to the selected build."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys


def digest(path):
    with path.open("rb") as stream:
        result = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            result.update(block)
        return result.hexdigest()


def check(folder, case):
    manifest = json.loads((folder / "verification-manifest.json").read_text(encoding="utf-8-sig"))
    if not isinstance(manifest, dict) or manifest.get("schemaVersion") != 1 or not isinstance(manifest.get("checks"), list):
        raise ValueError("unsupported verification manifest")
    row = next((r for r in reversed(manifest["checks"]) if isinstance(r, dict) and r.get("case") == case), None)
    if row is None:
        raise ValueError(f"no recorded verification for {case}")
    report = row.get("report")
    if not isinstance(report, str) or not re.fullmatch(r"[A-Za-z0-9_-]+\.txt", report):
        raise ValueError("invalid report filename")
    # MCP is optional in verify.ps1; when recorded, it must match.
    assets = [
        ("DogSC.Windows.exe", row.get("appSha256")),
        (report, row.get("reportSha256")),
    ]
    if row.get("mcpSha256") is not None:
        assets.insert(1, ("DogSC.Mcp.exe", row["mcpSha256"]))
    for filename, expected in assets:
        if not isinstance(expected, str) or not re.fullmatch(r"[a-fA-F0-9]{64}", expected):
            raise ValueError(f"{filename}: missing or invalid SHA-256")
        if digest(folder / filename) != expected.lower():
            raise ValueError(f"{filename}: SHA-256 differs from the recorded test")
    # The manifest hash is evidence linkage, not a substitute for independent device tests.
    report_bytes = (folder / report).read_bytes()
    if hashlib.sha256(report_bytes).hexdigest() != row["reportSha256"].lower():
        raise ValueError(f"{report}: changed while checking")
    first = report_bytes.decode("utf-8-sig").partition("\n")[0].rstrip("\r")
    if not first.startswith("PASS:") or first != row.get("summary"):
        raise ValueError(f"{report}: PASS summary does not match")
    return row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case", help="case name from Windows/verify.ps1, e.g. TimelineAttributes")
    parser.add_argument("--bin", type=Path, default=Path(__file__).resolve().parent / "bin")
    args = parser.parse_args()
    try:
        row = check(args.bin, args.case)
    except (OSError, ValueError) as error:
        print(f"UNVERIFIED {args.case}: {error}", file=sys.stderr)
        return 1
    print(f"VERIFIED {args.case} ({row.get('verifiedAtUtc', 'date not recorded')}): {row['report']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
