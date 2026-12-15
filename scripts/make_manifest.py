#!/usr/bin/env python3
"""Create or update a Jellyfin plugin repository manifest.json with one version.

    make_manifest.py --version 1.0.0.0 --zip friends-recommend_1.0.0.0.zip \
        --source-url https://.../friends-recommend_1.0.0.0.zip \
        [--previous old-manifest.json] [--changelog "..."] --out manifest.json
"""
import argparse
import datetime
import hashlib
import json
import os

GUID = "6c1f3a52-8f0e-4d6b-9a57-2f8e5b7c4d19"
TARGET_ABI = "12.4.0.0"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--version", required=True)
    ap.add_argument("--zip", required=True)
    ap.add_argument("--source-url", required=True)
    ap.add_argument("--previous")
    ap.add_argument("--changelog", default="")
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    with open(a.zip, "rb") as f:
        checksum = hashlib.md5(f.read()).hexdigest()

    versions = []
    if a.previous and os.path.exists(a.previous):
        with open(a.previous) as f:
            prev = json.load(f)
        versions = next((p["versions"] for p in prev if p.get("guid") == GUID), [])

    versions = [v for v in versions if v["version"] != a.version]
    versions.append({
        "version": a.version,
        "changelog": a.changelog,
        "targetAbi": TARGET_ABI,
        "sourceUrl": a.source_url,
        "checksum": checksum,
        "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    })
    versions.sort(key=lambda v: [int(x) for x in v["version"].split(".")], reverse=True)

    manifest = [{
        "guid": GUID,
        "name": "Friends Recommend",
        "description": "Turns everyone's favorites into one shared, anonymous recommendations collection.",
        "overview": "Heart a movie or series to recommend it to everyone on the server.",
        "owner": "itsZeebo",
        "category": "General",
        "versions": versions,
    }]
    with open(a.out, "w") as f:
        json.dump(manifest, f, indent=2)
    print(f"{a.out}: {len(versions)} version(s), {a.version} md5={checksum}")


if __name__ == "__main__":
    main()
