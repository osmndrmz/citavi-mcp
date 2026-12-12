"""citavi-mcp: setup for the signed-in user (Python, no PowerShell scripts).

Mode "macro" (option C, package citavi-mcp-<version>-Macro.zip):
  - places CitaviMcp.Bridge.dll and the Citavi macro StartCitaviMcpBridge.cs in %APPDATA%\\citavi-mcp
  - installs the MCP server in %LOCALAPPDATA%\\citavi-mcp\\mcp-server (packages from the wheelhouse, SHA256-checked)
  - registers the MCP server in Claude Desktop and, if present, Claude Code
Mode "user" (option B, after IT has installed the add-on):
  - registers the MCP server installed by IT in Claude Desktop and Claude Code

Usage: py -3.12 setup.py --mode macro | --mode user   [--no-claude]
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
APPDATA = Path(os.environ["APPDATA"])
LOCALAPPDATA = Path(os.environ["LOCALAPPDATA"])
PROGRAM_FILES_MCP = Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "citavi-mcp" / "mcp-server"


def fail(message: str) -> None:
    print(f"\nERROR: {message}")
    sys.exit(1)


def check_dll() -> Path:
    dll = HERE / "AddOn" / "CitaviMcp.Bridge.dll"
    expected = (HERE / "AddOn" / "CitaviMcp.Bridge.dll.sha256").read_text().split()[0].upper()
    actual = hashlib.sha256(dll.read_bytes()).hexdigest().upper()
    if actual != expected:
        fail("The DLL checksum does not match. Do not use this package; download it again.")
    return dll


def install_bridge_files(dll: Path) -> Path:
    target = APPDATA / "citavi-mcp"
    target.mkdir(parents=True, exist_ok=True)
    shutil.copy2(dll, target / dll.name)
    shutil.copy2(HERE / "StartCitaviMcpBridge.cs", target / "StartCitaviMcpBridge.cs")
    print(f"Bridge and macro placed in {target}")
    return target


def install_mcp_server() -> Path:
    if sys.version_info[:2] != (3, 12) or sys.maxsize <= 2**32:
        fail("Please use Python 3.12, 64-bit version (python.org).")
    venv = LOCALAPPDATA / "citavi-mcp" / "mcp-server" / ".venv"
    if venv.exists():
        shutil.rmtree(venv)  # update: always a clean environment
    venv.parent.mkdir(parents=True, exist_ok=True)
    print("Installing the MCP server (a few seconds) ...")
    subprocess.run([sys.executable, "-m", "venv", str(venv)], check=True)
    python = venv / "Scripts" / "python.exe"
    wheelhouse = HERE / "wheelhouse"
    result = subprocess.run(
        [str(python), "-m", "pip", "install", "--no-index", "--find-links", str(wheelhouse),
         "--require-hashes", "-r", str(wheelhouse / "requirements.txt"), "--quiet"],
        check=False,
    )
    if result.returncode != 0:
        fail("Installing the MCP server failed.")
    exe = venv / "Scripts" / "citavi-mcp.exe"
    print(f"MCP server installed: {exe}")
    return exe


def register_claude(exe: Path) -> None:
    config = APPDATA / "Claude" / "claude_desktop_config.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    data = {}
    if config.exists():
        shutil.copy2(config, config.with_suffix(".json.bak"))
        data = json.loads(config.read_text(encoding="utf-8-sig") or "{}")
    data.setdefault("mcpServers", {})["citavi"] = {"command": str(exe), "args": []}
    config.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"Claude Desktop: registered in {config} (backup .bak). Please restart Claude Desktop.")

    claude = shutil.which("claude")
    if claude:
        subprocess.run([claude, "mcp", "remove", "citavi", "--scope", "user"], capture_output=True, check=False)
        subprocess.run([claude, "mcp", "add", "--scope", "user", "citavi", "--", str(exe)], check=False)
        print("Claude Code: MCP server 'citavi' registered.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--mode", choices=["macro", "user"], required=True)
    parser.add_argument("--no-claude", action="store_true", help="do not change the Claude configuration (test)")
    args = parser.parse_args()

    if args.mode == "macro":
        bridge_dir = install_bridge_files(check_dll())
        exe = install_mcp_server()
        if not args.no_claude:
            register_claude(exe)
        print("\nDone. Start the macro once in every Citavi session:")
        print(f"  Citavi > Tools > Macro Editor (Alt+F11) > Open: {bridge_dir}\\StartCitaviMcpBridge.cs > Run (F5)")
    else:
        exe = PROGRAM_FILES_MCP / ".venv" / "Scripts" / "citavi-mcp.exe"
        if not exe.exists():
            fail(f"MCP server not found ({exe}). The installation by IT is still missing.")
        if not args.no_claude:
            register_claude(exe)
        print("\nDone. Start Citavi and ask Claude: 'Check the connection to Citavi.'")


if __name__ == "__main__":
    main()
