"""Fail if the Python package and the C# add-on do not carry the same version."""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
py = re.search(r'__version__\s*=\s*"([^"]+)"', (ROOT / "mcp-server/src/citavi_mcp/__init__.py").read_text(encoding="utf-8"))
cs = re.search(
    r"<Version>([^<]+)</Version>",
    (ROOT / "bridge/src/CitaviMcp.Bridge/CitaviMcp.Bridge.csproj").read_text(encoding="utf-8-sig"),
)
if not py or not cs:
    sys.exit("Could not read a version from the Python package or the csproj.")
if py.group(1) != cs.group(1):
    sys.exit(f"Version mismatch: Python {py.group(1)} vs. add-on {cs.group(1)}")
print(f"Versions match: {py.group(1)}")
