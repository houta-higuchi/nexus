"""只在一次性 Compose 网络中接收合成告警，标准输出只记录断言所需字段。"""
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import sys


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        if self.path != "/" + sys.argv[1]:
            self.send_error(404)
            return
        payload = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        for alert in payload["alerts"]:
            labels = alert["labels"]
            print(json.dumps([labels["alertname"], labels.get("route"), alert["status"]]), flush=True)
        self.send_response(204)
        self.end_headers()


if __name__ == "__main__":
    with HTTPServer(("", 8080), Handler) as server:
        print("ready", flush=True)
        server.serve_forever()
