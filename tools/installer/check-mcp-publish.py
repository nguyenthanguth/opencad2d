"""Starts OpenCAD2D.Mcp.exe of a published folder as an agent does and asks for its tools.

Usage: python -I tools/installer/check-mcp-publish.py <folder>

The folder is the one make-installer.ps1 publishes (OpenCAD2D.exe and OpenCAD2D.Mcp.exe together). The server is sent
`initialize` and `tools/list` on its standard input; it must answer both, each within 60 seconds. A server that cannot load
one of its assemblies (System.Text.Json or System.Diagnostics.DiagnosticSource 10.0.0.0 beside the app's 8.0, which this
check was made for) dies at `initialize`, and the check fails with what it wrote on standard error. A server that answers
nothing is killed after the time, so the check never hangs. The folder must also hold OpenCAD2D.Mcp.Readme.md, the page for
people that goes beside the exe, and the server must list the `help` tool and give the guide as the resource
opencad2d://guide. Exit code 0 when all of it is there, 1 when it is not.
"""

import json
import os
import queue
import subprocess
import sys
import threading

TIMEOUT = 60  # seconds for each answer


def read_lines(stream, lines):
    """Puts each line of the stream in the queue, and None at its end."""
    for line in iter(stream.readline, b""):
        lines.put(line)
    lines.put(None)


def main(folder):
    exe = os.path.join(folder, "OpenCAD2D.Mcp.exe")
    if not os.path.isfile(os.path.join(folder, "OpenCAD2D.Mcp.Readme.md")):
        print("FAILED: OpenCAD2D.Mcp.Readme.md is not in", folder, "beside OpenCAD2D.Mcp.exe")
        return 1
    process = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    answers = queue.Queue()
    errors = []
    out_reader = threading.Thread(target=read_lines, args=(process.stdout, answers), daemon=True)
    err_reader = threading.Thread(target=lambda: errors.append(process.stderr.read()), daemon=True)
    out_reader.start()
    err_reader.start()

    def send(message):
        process.stdin.write((json.dumps(message) + "\n").encode())
        process.stdin.flush()

    def receive(request_id):
        """The reply to a request, skipping notifications and other lines; None when the server ended or the time ran out."""
        while True:
            try:
                line = answers.get(timeout=TIMEOUT)
            except queue.Empty:
                return None
            if line is None:
                return None
            try:
                message = json.loads(line)
            except ValueError:
                continue
            if message.get("id") == request_id and ("result" in message or "error" in message):
                return message

    def fail(what):
        process.kill()
        process.wait()
        err_reader.join(timeout=10)
        print("FAILED:", what)
        print(b"".join(errors).decode(errors="replace")[:2000])
        return 1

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
        answer = receive(1)
        if answer is None or "result" not in answer:
            return fail("the server gave no answer to initialize (it ended, or none came in %d seconds)" % TIMEOUT)
        print("initialize:", answer["result"]["serverInfo"])

        send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        send({"jsonrpc": "2.0", "id": 2, "method": "tools/list"})
        listed = receive(2)
        if listed is None or "result" not in listed or not listed["result"]["tools"]:
            return fail("the server gave no list of tools (it ended, or none came in %d seconds)" % TIMEOUT)
        print("tools/list:", len(listed["result"]["tools"]), "tools")
        if "help" not in [tool["name"] for tool in listed["result"]["tools"]]:
            return fail("the server does not list the help tool")

        send({"jsonrpc": "2.0", "id": 3, "method": "resources/read", "params": {"uri": "opencad2d://guide"}})
        guide = receive(3)
        if guide is None or "result" not in guide or not guide["result"]["contents"][0]["text"].startswith("# "):
            return fail("the server gave no guide for the resource opencad2d://guide")
        print("resources/read opencad2d://guide:", len(guide["result"]["contents"][0]["text"]), "characters")
        return 0
    except OSError as error:
        return fail("the server could not be written to: %s" % error)
    finally:
        process.kill()
        process.wait()


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
