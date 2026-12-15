#!/usr/bin/env python3
"""Report how each Jellyfin user uses favorites.

Read-only. Needs an admin API key (Dashboard -> API Keys). Python 3.8+, no dependencies.

    JELLYFIN_URL=http://localhost:8096 JELLYFIN_API_KEY=xxxx python3 favorites_report.py
    python3 favorites_report.py --anonymize   # replace user names with User 1, User 2, ...

For each user it counts favorites by type. For movies and series it splits them into
watched (movie played / at least one episode played) and unwatched.
"""
import argparse
import json
import os
import sys
import urllib.parse
import urllib.request
from collections import Counter


def get(base, key, path, **params):
    url = f"{base.rstrip('/')}{path}"
    if params:
        url += "?" + urllib.parse.urlencode(params)
    req = urllib.request.Request(url, headers={
        "Authorization": f'MediaBrowser Client="jelly-recs", Token="{key}"',
        "Accept": "application/json",
    })
    with urllib.request.urlopen(req, timeout=60) as r:
        return json.load(r)


def watched(item):
    ud = item.get("UserData") or {}
    if ud.get("Played") or ud.get("PlayCount", 0) > 0:
        return True
    if item.get("Type") == "Series":
        total = item.get("RecursiveItemCount") or 0
        unplayed = ud.get("UnplayedItemCount")
        return unplayed is not None and total > 0 and unplayed < total
    return False


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--url", default=os.environ.get("JELLYFIN_URL"))
    ap.add_argument("--key", default=os.environ.get("JELLYFIN_API_KEY"))
    ap.add_argument("--anonymize", action="store_true")
    a = ap.parse_args()
    if not a.url or not a.key:
        sys.exit("Set JELLYFIN_URL and JELLYFIN_API_KEY (or pass --url/--key).")

    users = sorted(get(a.url, a.key, "/Users"), key=lambda u: u["Name"].lower())
    rows, union_any, union_watched = [], set(), set()
    for i, u in enumerate(users, 1):
        res = get(a.url, a.key, "/Items", userId=u["Id"], recursive="true",
                  filters="IsFavorite", enableUserData="true",
                  fields="RecursiveItemCount")
        items = res.get("Items", [])
        by_type = Counter(it.get("Type", "?") for it in items)
        mv = [it for it in items if it.get("Type") in ("Movie", "Series")]
        w = [it for it in mv if watched(it)]
        union_any.update(it["Id"] for it in mv)
        union_watched.update(it["Id"] for it in w)
        name = f"User {i}" if a.anonymize else u["Name"]
        rows.append((name, len(items), len(mv), len(w), len(mv) - len(w), by_type))

    print(f"{'user':<20}{'all favs':>9}{'mov+ser':>9}{'watched':>9}{'unwatched':>10}  other types")
    for name, total, mv, w, uw, bt in rows:
        other = ", ".join(f"{t}:{n}" for t, n in bt.most_common() if t not in ("Movie", "Series"))
        print(f"{name:<20}{total:>9}{mv:>9}{w:>9}{uw:>10}  {other}")
    active = sum(1 for r in rows if r[2] > 0)
    print(f"\n{active}/{len(rows)} users have favorited at least one movie/series.")
    print(f"Collection size if all movie/series favorites count: {len(union_any)}")
    print(f"Collection size with watched-only rule:            {len(union_watched)}")


if __name__ == "__main__":
    main()
