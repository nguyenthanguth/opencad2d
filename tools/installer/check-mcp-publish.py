"""Starts OpenCAD2D.Mcp.exe of a published folder as an agent does and asks for its tools.

Usage: python -I tools/installer/check-mcp-publish.py <folder>

The folder is the one make-installer.ps1 publishes (OpenCAD2D.exe and OpenCAD2D.Mcp.exe together). The server is sent
`initialize` and `tools/list` on its standard input; it must answer both. A server that cannot load one of its assemblies
(System.Text.Json 10.0.0.0 beside the app's 8.0, which this check was made for) dies at `initialize` and the check fails
with what it wrote on standard error. Exit code 0 when it answers, 1 when it does not.
"""

import json
import os
import subprocess
import sys
import threading


def main(folder):
    exe = os.path.join(folder, "OpenCAD2D.Mcp.exe")
    process = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    errors = []
    threading.Thread(target=lambda: errors.append(process.stderr.read()), daemon=True).start()

    def send(message):
        process.stdin.write((json.dumps(message) + "\n").encode())
        process.stdin.flush()

    def receive():
        line = process.stdout.readline()
        return json.loads(line) if line else None

    try:
        send(
            {
                "jsonrpc": "2.0",
                "id": 1,
                "method": "initialize",
                "params": {
                    "protocolVersion": "2025-06-18",
                    "capabilities": {},
                    "clientInfo": {"name": "check-mcp-publish", "version": "1"},
                },
            }
        )
        answer = receive()
        if answer is None:
            process.wait(timeout=10)
            print("FAILED: the server ended at initialize, exit code", process.returncode)
            print(b"".join(errors).decode(errors="replace")[:2000])
            return 1
        print("initialize:", answer["result"]["serverInfo"])
        send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        send({"jsonrpc": "2.0", "id": 2, "method": "tools/list"})
        tools = receive()["result"]["tools"]
        print("tools/list:", len(tools), "tools")
        return 0 if tools else 1
    finally:
        process.kill()


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
