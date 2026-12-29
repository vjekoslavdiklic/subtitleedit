"""Integration checks for the Windows helper with an isolated Ollama stub.

Run with Python 3 on Windows. The test binary uses an ephemeral loopback
endpoint. It never contacts the user's server or downloads a real model.
"""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import threading
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


class OllamaStub(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send_json(self, *messages):
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        for message in messages:
            self.wfile.write(json.dumps(message).encode() + b"\n")

    def do_GET(self):
        if self.path != "/api/tags":
            return self.send_error(404)
        self.send_json({"models": [{"name": name} for name in self.server.models]})

    def do_POST(self):
        if self.path != "/api/pull":
            return self.send_error(404)
        request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        self.server.pulls.append(request)
        if self.server.mode == "error":
            self.send_json({"error": "Insufficient disk space"})
            return
        if self.server.mode == "complete":
            self.server.models.append(request["model"])
        messages = [{"status": "pulling layer", "completed": 12, "total": 40}]
        if self.server.mode != "interrupted":
            messages.append({"status": "success"})
        self.send_json(*messages)


class ModelTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        server = cls.server = ThreadingHTTPServer(("127.0.0.1", 0), OllamaStub)
        cls.addClassCleanup(server.server_close)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        cls.addClassCleanup(server.shutdown)
        temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(temp.cleanup)
        folder = Path(temp.name)
        cls.exe = folder / "test.exe"
        cls.error = folder / "error.txt"
        source = Path(__file__).with_name("OllamaModel.cs").read_text(encoding="utf-8")
        assert source.count("127.0.0.1:11434/api/") == 1
        isolated = source.replace("127.0.0.1:11434/api/", f"127.0.0.1:{server.server_port}/api/")
        cs = folder / "test.cs"
        cs.write_text(isolated, encoding="utf-8-sig")
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        subprocess.run([compiler, "/nologo", "/target:winexe", "/r:System.Web.Extensions.dll",
                        "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll", f"/out:{cls.exe}", cs], check=True)

    def setUp(self):
        self.server.pulls = []
        self.server.models = ["qwen3:latest"]
        self.server.mode = "complete"
        self.error.unlink(missing_ok=True)

    def invoke(self, *args):
        return subprocess.run([self.exe, *args], timeout=15).returncode

    def ensure(self):
        return self.invoke("silent", "", self.error)

    def test_pull_once_then_reuse(self):
        self.assertEqual(self.invoke("probe"), 3)
        self.assertEqual(self.ensure(), 0)
        self.assertEqual(self.invoke("probe"), 0)
        self.assertEqual(self.ensure(), 0)
        self.assertEqual(self.server.pulls, [{"model": "qwen3.5:latest", "stream": True}])

    def test_missing_after_pull(self):
        self.server.mode = "unverified"
        self.assertNotEqual(self.ensure(), 0)
        self.assertIn("verify", self.error.read_text())

    def test_error(self):
        self.server.mode = "error"
        self.assertNotEqual(self.ensure(), 0)
        self.assertIn("disk space", self.error.read_text())

    def test_interruption(self):
        self.server.mode = "interrupted"
        self.assertNotEqual(self.ensure(), 0)
        self.assertIn("stopped", self.error.read_text())


if __name__ == "__main__":
    unittest.main()
