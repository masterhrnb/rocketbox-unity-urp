#!/usr/bin/env python3
"""Download only the Microsoft Rocketbox (MIT) avatars and animations you pick, verified against git blob SHA-1.

  fetch.py --out <dir> --avatar Male_Adult_10 [--avatar Children/Male_Child_01] [--anim m_walk_neutral] [--anim xy/f_walk_neutral]
  fetch.py --out <dir> --avatar Male_Adult_10 --catalog-anims      # plus the 14 clips RocketboxSetup uses
  fetch.py --list avatars | --list anims

Standard library only (Python 3.9+). LICENSE.md is always fetched too.
"""
import argparse
import fnmatch
import hashlib
import json
import os
import sys
import time
import urllib.parse
import urllib.request
from concurrent.futures import ThreadPoolExecutor

REPO = "microsoft/Microsoft-Rocketbox"
API = "https://api.github.com/repos/" + REPO
RAW = "https://raw.githubusercontent.com/" + REPO
AVATARS = "Assets/Avatars/"
ANIMS = "Assets/Animations/"

# Clips the Unity catalog (RocketboxSetup.cs) looks for. Keep in sync with prepare_rocketbox.py.
CATALOG_ANIMS = [
    "xy/m_walk_neutral", "xy/f_walk_neutral", "xy/m_walk_slow_01", "xy/f_walk_slow_01",
    "static/m_idle_neutral_01", "static/f_idle_neutral_02",
    "static/m_gestic_talk_neutral_01", "static/f_gestic_talk_neutral_01",
    "static/m_gestic_listen_accept_01", "static/f_gestic_listen_accept_01",
    "static/m_wave_01", "static/f_wave_01", "xyz/m_turn_left_180", "xyz/f_turn_left_180",
]


def api(url):
    req = urllib.request.Request(url, headers={"Accept": "application/vnd.github+json", "User-Agent": "rocketbox-fetch"})
    with urllib.request.urlopen(req, timeout=60) as r:
        return json.load(r)


def load_tree(ref):
    """Pin ref to a commit SHA first, then read the tree (so a moving branch cannot change files mid-download)."""
    commit = api(f"{API}/commits/{urllib.parse.quote(ref, safe='')}")["sha"]
    tree = api(f"{API}/git/trees/{commit}?recursive=1")
    if tree.get("truncated"):
        sys.exit("tree listing was truncated by the GitHub API; giving up")
    files = {e["path"]: e for e in tree["tree"] if e["type"] == "blob" and not e["path"].endswith(".meta")}
    return commit, files


def blob_sha(path):
    with open(path, "rb") as f:
        b = f.read()
    return hashlib.sha1(b"blob %d\0" % len(b) + b).hexdigest()


def avatar_names(files):
    return sorted({"/".join(p.split("/")[2:4]) for p in files if p.startswith(AVATARS) and len(p.split("/")) > 4})


def anim_key(path):
    name = path.rsplit("/", 1)[1]
    return name[: -len(".max.fbx")] if name.endswith(".max.fbx") else None


def select(files, avatars, anims, match):
    picked = []
    names = avatar_names(files)
    for a in avatars:
        hit = [n for n in names if n == a or n.split("/")[1] == a]
        if len(hit) != 1:
            sys.exit(f"avatar not found or ambiguous: {a} {hit} (see --list avatars)")
        pre = AVATARS + hit[0] + "/"
        got = [p for p in files if p.startswith(pre) and (not match or any(fnmatch.fnmatch(p[len(pre):], m) for m in match))]
        if not got:
            sys.exit(f"no files match --match for {a}")
        picked += got
    for a in anims:
        folder, _, name = a.rpartition("/")
        got = [p for p in files if p.startswith(ANIMS) and anim_key(p) == name
               and (not folder or p.split("/")[-2].endswith("_" + folder))]
        if not got:
            sys.exit(f"animation not found: {a} (see --list anims)")
        picked += got
    picked.append("LICENSE.md")
    return sorted(set(picked))


def fetch(commit, files, dest, path):
    out = os.path.realpath(os.path.join(dest, path))
    if not out.startswith(os.path.realpath(dest) + os.sep):
        return path  # never write outside the output folder
    want = files[path]["sha"]
    if os.path.isfile(out) and blob_sha(out) == want:
        return None
    os.makedirs(os.path.dirname(out), exist_ok=True)
    part = out + ".part"
    for _ in range(3):
        try:
            urllib.request.urlretrieve(f"{RAW}/{commit}/{urllib.parse.quote(path)}", part)
            if blob_sha(part) == want:
                os.replace(part, out)
                return None
        except OSError as e:
            print("retry", path, e, file=sys.stderr)
        time.sleep(2)
    if os.path.exists(part):
        os.remove(part)
    return path


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--out", help="output folder (same layout as the original repository)")
    ap.add_argument("--avatar", action="append", default=[], help="Male_Adult_10 or Adults/Male_Adult_10 (repeatable)")
    ap.add_argument("--anim", action="append", default=[], help="m_walk_neutral, or xy/m_walk_neutral to pick the folder (repeatable)")
    ap.add_argument("--catalog-anims", action="store_true", help="also fetch the 14 clips the Unity catalog uses")
    ap.add_argument("--match", action="append", default=[], help="limit files inside each avatar folder (e.g. 'Export/*' 'Textures/*color*')")
    ap.add_argument("--list", choices=["avatars", "anims"])
    ap.add_argument("--ref", default="master", help="branch, tag or commit (default master)")
    ap.add_argument("--dry-run", action="store_true", help="only print files and total size")
    args = ap.parse_args()
    if args.catalog_anims:
        args.anim += CATALOG_ANIMS
    if not args.list and not (args.avatar or args.anim):
        ap.error("give --avatar and/or --anim")
    if not args.list and not args.dry_run and not args.out:
        ap.error("give --out")

    commit, files = load_tree(args.ref)
    if args.list == "avatars":
        print("\n".join(avatar_names(files)))
        return
    if args.list == "anims":
        print("\n".join(sorted(p.split("/")[-2].rsplit("_", 1)[1] + "/" + anim_key(p)
                               for p in files if p.startswith(ANIMS) and anim_key(p))))
        return

    picked = select(files, args.avatar, args.anim, args.match)
    total = sum(files[p]["size"] for p in picked)
    print(f"commit {commit[:12]}  files {len(picked)}  {total / 1e6:.1f} MB")
    if args.dry_run:
        print("\n".join(picked))
        return
    dest = os.path.expanduser(args.out)
    os.makedirs(dest, exist_ok=True)
    with ThreadPoolExecutor(6) as ex:
        bad = [r for r in ex.map(lambda p: fetch(commit, files, dest, p), picked) if r]
    print(f"ok {len(picked) - len(bad)}  failed {len(bad)}")
    if bad:
        print("\n".join(bad))
        sys.exit(1)


if __name__ == "__main__":
    main()
