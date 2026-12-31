#!/usr/bin/env python3
"""TEST ONLY: a stand-in ComfyUI that answers GET /system_stats, so a seed can show the Connected state
its mockup draws without reaching the owner's real ComfyUI (no test may call 127.0.0.1:8188).
Usage: python3 tests/verify/seed/fake-comfy.py <port>   (runs until stopped)"""
import http.server
import json
import sys

BODY = json.dumps({"system": {"comfyui_version": "0.3.44"}, "devices": []}).encode()


class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path.startswith("/system_stats"):
            self.send_response(200)
            self.send_header("content-type", "application/json")
            self.send_header("content-length", str(len(BODY)))
            self.end_headers()
            self.wfile.write(BODY)
        else:
            self.send_response(404)
            self.end_headers()

    def log_message(self, *args):
        pass


http.server.ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1])), Handler).serve_forever()
