#!/usr/bin/env python3
"""Read-only local Sea Fantasy save bridge. Python 3 standard library only."""
import argparse
import hashlib
import json
import os
from pathlib import Path
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import socket
import threading
import re
import time
import urllib.request
import webbrowser

HOST = "127.0.0.1"
PORT = 17654
APP_ID = "sea-fantasy-sync-v1"
RELEASE = "1.3.6"
MAX_SAVE = 16 * 1024 * 1024
ROOT = Path(__file__).resolve().parent
HTML = ROOT / "Sea-Fantasy-Tracker.html"


def default_save_dir():
    return Path(os.environ.get("USERPROFILE") or str(Path.home())) / "AppData" / "LocalLow" / "METASLA" / "SeaFantasy"


class SavePending(Exception):
    pass


def snapshot(path):
    """Open for READ ONLY; concurrent game writes are retried by the browser."""
    if not path.is_file():
        raise FileNotFoundError
    if path.is_symlink():
        raise SavePending("Save is a symbolic link; not reading it.")
    before = path.stat()
    if before.st_size > MAX_SAVE:
        raise SavePending("Save exceeds the supported size.")
    with path.open("rb") as stream:
        data = stream.read(MAX_SAVE + 1)
        opened = os.fstat(stream.fileno())
    after = path.stat()
    if (before.st_mtime_ns, before.st_size, before.st_ino) != (after.st_mtime_ns, after.st_size, after.st_ino) or (opened.st_mtime_ns, opened.st_size, opened.st_ino) != (after.st_mtime_ns, after.st_size, after.st_ino) or len(data) != after.st_size or len(data) > MAX_SAVE:
        raise SavePending("Save is being written; retrying.")
    return data, after.st_mtime_ns // 1_000_000, '"' + hashlib.sha256(data).hexdigest() + '"'


def native_context(data, rows):
    """Derive context from the exact validated save bytes, not browser claims."""
    def unwrap(x):
        while isinstance(x, dict) and "value" in x and len(x) <= 3:
            x = x["value"]
        return x
    def integer(x):
        x = unwrap(x)
        if type(x) is int:
            return x
        if isinstance(x, dict):
            h, k = x.get("hiddenValue"), x.get("currentCryptoKey")
            if type(h) is int and type(k) is int:
                return h ^ k
        raise ValueError("Unknown save integer")
    d = json.loads(data.decode("utf-8-sig"))
    root = unwrap(d["keySaveData"])
    player = unwrap(root["sT_PLAYER_DATA"])
    amounts = {}
    for m in unwrap(d["ItemMatData"]):
        n = integer(m["num"])
        if n < 0: raise ValueError("Invalid material count")
        if n:
            key = f"{integer(m['fish_id'])}:{integer(m['mat_id'])}"
            amounts[key] = amounts.get(key, 0) + n
    if amounts != {r["key"]: r["owned"] for r in rows if r["owned"] > 0}:
        raise ValueError("Tracker inventory differs from save")
    rods = [{"id": integer(r["id"]), "num": integer(r["num"])} for r in unwrap(d["GetRodData"])]
    return {"rod": integer(player["rod_id"]), "quest": integer(root["FinEvCPNum"]),
            "sub": [integer(x) for x in unwrap(root["SubStorySts"])],
            "craft": integer(d["CraftLVData"]), "rods": rods,
            "hook": [integer(player[k]) for k in ("CharmHp","CharmAtk","CharmVit","CharmTec","CharmEye","CharmLuc")]}


class Server(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True
    advisor_lock = threading.Lock()
    advisor = None
    advisor_time = 0
    farm_pin = {"version": 1, "slot": 1, "rod": -1}
    farm_live = None
    farm_live_time = 0


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.0"

    def log_message(self, *_):
        pass

    def setup(self):
        super().setup()
        self.connection.settimeout(8)

    def reply(self, code, body=b"", content_type="application/json; charset=utf-8", extra=None):
        self.send_response(code)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Cross-Origin-Resource-Policy", "same-origin")
        self.send_header("Referrer-Policy", "no-referrer")
        self.send_header("X-Frame-Options", "DENY")
        self.send_header("Connection", "close")
        for k, v in (extra or {}).items():
            self.send_header(k, str(v))
        self.end_headers()
        if body:
            self.wfile.write(body)

    def error_json(self, status, message):
        self.reply(status, json.dumps({"error": message}).encode())

    def do_GET(self):
        host = f"{HOST}:{self.server.server_port}"
        origin = "http://" + host
        if self.headers.get("Host") != host or self.headers.get("Origin", origin) != origin or self.headers.get("Sec-Fetch-Site", "none") not in ("none", "same-origin"):
            self.error_json(403, "Local requests only.")
            return
        if self.path in ("/", "/Sea-Fantasy-Tracker.html"):
            try:
                data = self.server.html.read_bytes()
                self.reply(200, data, "text/html; charset=utf-8")
            except OSError:
                self.error_json(503, "Tracker HTML unavailable. Place it beside the launcher.")
            return
        if self.path == "/api/health":
            self.reply(200, json.dumps({"app": APP_ID, "release": RELEASE, "features": ["save", "advisor", "farm", "farm-live"]}).encode())
            return
        if self.path == "/api/farm/live":
            if self.headers.get("X-Sea-Fantasy-Tracker") != "1":
                self.error_json(403, "Missing local tracker header.")
                return
            with self.server.advisor_lock:
                live = self.server.farm_live
                if time.monotonic() - self.server.farm_live_time > 6: live = None
            self.reply(200, json.dumps({"valid": live is not None, "live": live}).encode())
            return
        if self.path == "/api/farm":
            if self.headers.get("X-Sea-Fantasy-Tracker") != "1":
                self.error_json(403, "Missing local tracker header.")
                return
            with self.server.advisor_lock:
                pin = dict(self.server.farm_pin)
                snap = self.server.advisor
                age = time.monotonic() - self.server.advisor_time
            # Same save-validated recommendation policy as the sale advisor.
            if snap and age <= 90 and snap["slot"] == pin["slot"] and "keepTargets" in snap:
                try:
                    data, _, sig = snapshot(self.server.save_dir / f"SaveFile{snap['slot']}.es3")
                    if sig == snap["signature"]:
                        # Verify inventory against the exact saved bytes.
                        native_context(data, snap["rows"])
                        pin["keepTargets"] = snap["keepTargets"]
                        pin["mode"] = snap["mode"]
                except (OSError, ValueError, KeyError, TypeError, SavePending):
                    pass
            self.reply(200, json.dumps(pin).encode())
            return
        if self.path in ("/api/advisor", "/api/advisor/native"):
            if self.headers.get("X-Sea-Fantasy-Tracker") != "1":
                self.error_json(403, "Missing local tracker header.")
                return
            with self.server.advisor_lock:
                snap = self.server.advisor
                age = time.monotonic() - self.server.advisor_time
            # Fail closed if the browser is paused, closed, or background-throttled.
            if not snap or age > 90:
                self.reply(200, b'{"valid":false,"rows":[]}')
            else:
                try:
                    data, _, current = snapshot(self.server.save_dir / f"SaveFile{snap['slot']}.es3")
                    if current != snap["signature"]: raise SavePending("Save changed")
                    result = dict(snap, age=round(age, 1))
                    if self.path.endswith("/native"):
                        result["context"] = native_context(data, snap["rows"])
                    self.reply(200, json.dumps(result).encode())
                except (OSError, SavePending, ValueError, KeyError, TypeError):
                    self.reply(200, b'{"valid":false,"rows":[]}')
            return
        slots = {f"/api/save?slot={n}": n for n in (1, 2, 3)}
        if self.path not in slots:
            self.error_json(404, "Unknown route.")
            return
        if self.headers.get("X-Sea-Fantasy-Tracker") != "1":
            self.error_json(403, "Missing local tracker header.")
            return
        try:
            file = self.server.save_dir / f"SaveFile{slots[self.path]}.es3"
            data, modified, etag = snapshot(file)
            headers = {"ETag": etag, "X-Save-Modified": modified}
            if self.headers.get("If-None-Match") == etag:
                self.reply(304, extra=headers)
                return
            try:
                obj = json.loads(data.decode("utf-8-sig"))
                if not isinstance(obj, dict) or "keySaveData" not in obj:
                    raise ValueError("unrecognized")
            except (ValueError, UnicodeError):
                raise SavePending("Save is not readable JSON yet; retrying.")
            self.reply(200, data, extra=headers)
        except FileNotFoundError:
            self.error_json(404, "Save slot not found. Start the game and save in this slot.")
        except (SavePending, OSError) as e:
            self.error_json(503, str(e) if isinstance(e, SavePending) else "Save temporarily unavailable; retrying.")

    def do_POST(self):
        # The sole writable route stores non-save recommendation metadata in RAM.
        # No disk writes, no CORS, no game inputs.
        host = f"{HOST}:{self.server.server_port}"
        if self.path == "/api/farm/live":
            self.post_farm_live(host)
            return
        if self.path not in ("/api/advisor", "/api/farm"):
            self.error_json(405, "Game saves are read only.")
            return
        if (self.headers.get("Host") != host or self.headers.get("Origin") != "http://" + host
            or self.headers.get("Sec-Fetch-Site", "same-origin") != "same-origin"
            or self.headers.get("X-Sea-Fantasy-Tracker") != "1"
            or not self.headers.get("Content-Type", "").startswith("application/json")):
            self.error_json(403, "Local same-origin tracker only.")
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 131072: raise ValueError
            p = json.loads(self.rfile.read(length))
            if not isinstance(p, dict) or p.get("version") != 1: raise ValueError
            if self.path == "/api/farm":
                if length > 1024 or set(p) != {"version", "slot", "rod"} or type(p["version"]) is not int or type(p["slot"]) is not int or p["slot"] not in (1, 2, 3) or type(p["rod"]) is not int or not -1 <= p["rod"] < 66:
                    raise ValueError("Invalid farm pin")
                with self.server.advisor_lock:
                    if self.server.farm_pin != p: self.server.farm_live = None
                    self.server.farm_pin = dict(p)
                self.reply(200, b'{"ok":true}')
                return
            if not p.get("valid"):
                with self.server.advisor_lock:
                    self.server.advisor = None
                self.reply(200, b'{"ok":true}')
                return
            if p.get("slot") not in (1, 2, 3) or p.get("mode") not in ("conservative", "aggressive") or not isinstance(p.get("signature"), str): raise ValueError
            # Verify the actual file still has the same read-only ETag before accepting.
            _, _, sig = snapshot(self.server.save_dir / f"SaveFile{p['slot']}.es3")
            if p["signature"] != sig: raise ValueError("Save changed")
            rows = p.get("rows")
            if not isinstance(rows, list) or len(rows)>300: raise ValueError
            keys=set()
            for r in rows:
                if not isinstance(r,dict) or not re.fullmatch(r"\d{1,3}:[0-2]",str(r.get("key",""))) or r["key"] in keys or not isinstance(r.get("name"),str) or len(r["name"])>100: raise ValueError
                keys.add(r["key"])
                for k in ("owned","keep","sell","gain","unitPrice"):
                    if type(r.get(k)) is not int or not 0<=r[k]<=1000000000: raise ValueError
                if r["keep"]+r["sell"]!=r["owned"] or r["gain"]!=r["sell"]*r["unitPrice"]: raise ValueError
            targets = p.get("keepTargets")
            if targets is not None:
                if not isinstance(targets,list) or len(targets)>500: raise ValueError("Invalid keep targets")
                target_map={}
                for t in targets:
                    if not isinstance(t,dict) or set(t)!={"key","qty"} or not isinstance(t["key"],str) or not re.fullmatch(r"\d{1,3}:[0-2]",t["key"]) or t["key"] in target_map or type(t["qty"]) is not int or not 0<=t["qty"]<=1000000000: raise ValueError("Invalid keep target")
                    target_map[t["key"]]=t["qty"]
                if any(r["key"] not in target_map or min(r["owned"],target_map[r["key"]])!=r["keep"] for r in rows): raise ValueError("Keep targets do not match sale advice")
            # Optional hook policy from the same tracker calculation. Old HTML
            # remains compatible with the sell overlay, never with unverified hook advice.
            hook = p.get("hook")
            if hook is not None:
                if not isinstance(hook, dict) or hook.get("focus") not in ("progress","damage","precision","farm","defense") or type(hook.get("goldReserve")) is not int or not 0 <= hook["goldReserve"] <= 1000000000:
                    raise ValueError("Invalid hook settings")
                reserves = hook.get("reserves")
                if not isinstance(reserves,list) or len(reserves)>500: raise ValueError("Invalid hook reserves")
                seen=set()
                for reserve in reserves:
                    if not isinstance(reserve,dict) or not re.fullmatch(r"\d{1,3}:[0-2]",str(reserve.get("key",""))) or reserve["key"] in seen or type(reserve.get("qty")) is not int or not 0 <= reserve["qty"] <= 1000000000:
                        raise ValueError("Invalid hook reserve")
                    seen.add(reserve["key"])
            with self.server.advisor_lock:
                self.server.advisor = {k:p[k] for k in ("version","valid","slot","mode","signature","rows")}
                if hook is not None: self.server.advisor["hook"]=hook
                if targets is not None: self.server.advisor["keepTargets"]=targets
                self.server.advisor_time = time.monotonic()
            self.reply(200, b'{"ok":true}')
        except (ValueError, OSError, SavePending, TypeError, KeyError):
            if self.path == "/api/farm":
                self.error_json(400, "Invalid farm pin.")
                return
            with self.server.advisor_lock:
                self.server.advisor = None
            self.error_json(400, "Invalid or outdated advisor snapshot.")

    def post_farm_live(self, host):
        # Native plugin only. Like farm pin and advisor routes, memory only.
        if (self.headers.get("Host") != host or self.headers.get("Origin") is not None
            or self.headers.get("Sec-Fetch-Site", "none") != "none"
            or self.headers.get("X-Sea-Fantasy-Tracker") != "1"
            or not self.headers.get("Content-Type", "").startswith("application/json")):
            self.error_json(403, "Local native tracker only.")
            return
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if not 0 < n <= 16000: raise ValueError
            p = json.loads(self.rfile.read(n))
            if not isinstance(p,dict) or set(p)!={"version","slot","rod","owned","rows"} or type(p["version"]) is not int or p["version"]!=1 or type(p["slot"]) is not int or p["slot"] not in (1,2,3) or type(p["rod"]) is not int or not 0<=p["rod"]<66 or type(p["owned"]) is not bool or not isinstance(p["rows"],list) or len(p["rows"])>200: raise ValueError
            seen=set()
            for row in p["rows"]:
                if not isinstance(row,dict) or set(row)!={"key","have","qty"} or not isinstance(row["key"],str) or not re.fullmatch(r"\d{1,3}:[0-2]",row["key"]) or row["key"] in seen or type(row["qty"]) is not int or not 0<row["qty"]<=100000 or type(row["have"]) is not int or not 0<=row["have"]<=1000000000: raise ValueError
                seen.add(row["key"])
            with self.server.advisor_lock:
                pin=self.server.farm_pin
                if (pin["slot"],pin["rod"])!=(p["slot"],p["rod"]): raise ValueError
                self.server.farm_live=p
                self.server.farm_live_time=time.monotonic()
            self.reply(200,b'{"ok":true}')
        except (ValueError,TypeError,KeyError):
            self.error_json(400,"Invalid or out-of-date live farming progress.")

    def reject_write(self):
        self.error_json(405, "Game saves are read only.")

    do_PUT = do_DELETE = do_PATCH = do_OPTIONS = do_HEAD = reject_write


def existing_helper(url):
    try:
        with urllib.request.urlopen(url + "api/health", timeout=2) as response:
            info = json.load(response)
            return info.get("app") == APP_ID and info.get("release") == RELEASE
    except Exception:
        return False


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--save-dir", type=Path, default=default_save_dir(), help="Optional folder override")
    parser.add_argument("--port", type=int, default=PORT, help="Test only: normal tracker uses 17654")
    parser.add_argument("--no-browser", action="store_true")
    args = parser.parse_args()
    url = f"http://{HOST}:{args.port}/"
    try:
        server = Server((HOST, args.port), Handler)
    except OSError:
        if existing_helper(url):
            print("Sea Fantasy Sync is already running. Opening tracker.")
            if not args.no_browser:
                webbrowser.open(url)
            return 0
        print(f"Port {args.port} is in use. Close the old Sea Fantasy sync console or other application before starting this release.")
        return 1
    server.save_dir = args.save_dir
    server.html = HTML
    print("Sea Fantasy Sync | read-only | " + url, flush=True)
    print("Save folder: " + str(args.save_dir), flush=True)
    if not args.save_dir.is_dir():
        print("Save folder not found yet. Waiting for the game to create it.", flush=True)
    print("Leave this window open while playing. Close it or press Ctrl+C to stop.", flush=True)
    if not args.no_browser:
        webbrowser.open(url)
    try:
        server.serve_forever(poll_interval=0.3)
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
