"""Local stand-in for an OpenAI-compatible cloud endpoint, for testing only.

Usage: py -I stub_cloud.py <log.jsonl> <port>
Listens on 127.0.0.1 only, appends every request body to the log, and answers
POST .../chat/completions with a fixed reply so callers can tell it was reached.
"""
import datetime
import http.server
import json
import sys

LOG = sys.argv[1]
PORT = int(sys.argv[2])


class Handler(http.server.BaseHTTPRequestHandler):
    def _send(self, payload):
        out = json.dumps(payload).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(out)))
        self.end_headers()
        self.wfile.write(out)

    def _read_body(self):
        if "chunked" in (self.headers.get("Transfer-Encoding") or "").lower():
            parts = []
            while True:
                size = int(self.rfile.readline().strip().split(b";")[0] or b"0", 16)
                if size == 0:
                    self.rfile.readline()
                    break
                parts.append(self.rfile.read(size))
                self.rfile.readline()
            return b"".join(parts)
        return self.rfile.read(int(self.headers.get("Content-Length") or 0))

    def do_POST(self):
        body = self._read_body().decode("utf-8", "replace")
        with open(LOG, "a", encoding="utf-8") as f:
            f.write(json.dumps({"t": datetime.datetime.now().isoformat(), "path": self.path, "body": body},
                               ensure_ascii=False) + "\n")
        self._send({"choices": [{"message": {"role": "assistant", "content": "STUB-REPLY-OK"}}]})

    def do_GET(self):
        self._send({"data": [{"id": "stub-model"}]})

    def log_message(self, *args):
        pass


http.server.HTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
