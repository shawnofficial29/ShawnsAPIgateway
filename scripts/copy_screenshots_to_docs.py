"""
Copy portfolio PNGs from Cursor workspace storage into docs/screenshots/.
Run from repo root:  python scripts/copy_screenshots_to_docs.py
Requires: PNGs saved by Cursor under ~/.cursor/projects/c-Users-KID-projects-Shawn-sAPIgateway/assets/
"""
from __future__ import annotations

import errno
import glob
import os
import shutil
import sys

PROJECTS = os.path.expanduser(os.path.join("~", "projects"))
CURSOR_ASSETS = os.path.join(
    os.path.expanduser("~"),
    ".cursor",
    "projects",
    "c-Users-KID-projects-Shawn-sAPIgateway",
    "assets",
)

MAPPING = [
    ("Auth0_client_credentials", "01-auth0-client-credentials.png"),
    ("Authenticated_request_through_gateway", "02-jwt-bearer-gateway-api1.png"),
    ("Four_NET_services_running", "03-four-services-yarp-gateway.png"),
    ("Gateway_readiness_probe", "04-health-ready-redis-apis.png"),
    ("Release_build_ShawnApiGateway", "05-release-build-succeeded.png"),
]


def win_long_path(path: str) -> str:
    p = os.path.normpath(os.path.abspath(path))
    if p.startswith("\\\\?\\"):
        return p
    if p.startswith("\\\\"):
        return "\\\\?\\UNC\\" + p[2:]
    return "\\\\?\\" + p


def find_sln_root() -> str:
    matches = glob.glob(os.path.join(PROJECTS, "**", "ShawnApiGateway.sln"), recursive=True)
    if not matches:
        sys.exit(f"No ShawnApiGateway.sln under {PROJECTS}")
    return os.path.dirname(matches[0])


def pick_source(substring: str) -> str:
    candidates = [
        p
        for p in glob.glob(os.path.join(CURSOR_ASSETS, "*.png"))
        if substring in os.path.basename(p)
    ]
    if not candidates:
        sys.exit(f"No PNG in assets matching: {substring}")
    return candidates[0]


def is_path_too_long(err: OSError) -> bool:
    if getattr(err, "winerror", None) in (3, 206):
        return True
    return err.errno == errno.ENAMETOOLONG


def copy_with_fallback(src: str, dst: str) -> None:
    try:
        shutil.copy2(src, dst)
    except OSError as e:
        if not is_path_too_long(e):
            raise
        shutil.copy2(win_long_path(src), dst)


def main() -> None:
    root = find_sln_root()
    dest_dir = os.path.join(root, "docs", "screenshots")
    os.makedirs(dest_dir, exist_ok=True)
    for substring, dest_name in MAPPING:
        src = pick_source(substring)
        dst = os.path.join(dest_dir, dest_name)
        copy_with_fallback(src, dst)
        print(f"OK {dst}  ({os.path.getsize(dst)} bytes)")


if __name__ == "__main__":
    main()
