"""Pads a zip archive to an exact byte size using the archive comment.

The end-to-end proof serves several stub PostgreSQL versions, and the
standing-consent rule records the download size the user approved: a
newer minor may be downloaded without asking only when it is no larger.
Every stub version's archive is therefore padded to one fixed size, so
the proof does not depend on how well two nearly identical binaries
happen to compress.

Usage: python3 pad-zip.py <archive.zip> <target-bytes>
"""

import os
import sys
import zipfile


def main() -> int:
    if len(sys.argv) != 3:
        print("usage: pad-zip.py <archive.zip> <target-bytes>", file=sys.stderr)
        return 2

    path, target_text = sys.argv[1], sys.argv[2]
    target = int(target_text)
    current = os.path.getsize(path)
    if current > target:
        print(f"{path} is {current} bytes, larger than the target {target}", file=sys.stderr)
        return 1

    pad = target - current
    with zipfile.ZipFile(path, "a") as archive:
        archive.comment = b"x" * pad

    actual = os.path.getsize(path)
    if actual != target:
        print(f"{path} padded to {actual} bytes, expected {target}", file=sys.stderr)
        return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
