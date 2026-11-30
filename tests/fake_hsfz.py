#!/usr/bin/env python3
"""Fake EntryNav2 HSFZ server for the bench tests. Usage: fake_hsfz.py MODE"""
import socket, struct, sys, threading, time

MODE = sys.argv[1]
HU, TESTER = 0x63, 0xF4
seen = []
state = {"session": 1}

def frame(ctrl, src, tgt, data):
    body = bytes([src, tgt]) + data
    return struct.pack(">IH", len(body), ctrl) + body

def open_ssh_later():
    time.sleep(6)
    s = socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    s.bind(("127.0.0.3", 22)); s.listen(5)
    while True:
        c, _ = s.accept(); c.close()

def answer(req):
    h = req.hex(" ").upper()
    if h == "10 01": state["session"] = 1; return [bytes.fromhex("50 01 00 32 01 F4")]
    if h == "10 03":
        if MODE == "nosess": return [bytes.fromhex("7F 10 12")]
        state["session"] = 3; return [bytes.fromhex("50 03 00 32 01 F4")]
    if h == "22 F1 90": return [bytes.fromhex("62 F1 90") + b"WMWXR31060TEST123"]
    if h == "22 F1 86": return [bytes([0x62, 0xF1, 0x86, state["session"]])]
    if h == "22 F1 8C": return [bytes.fromhex("62 F1 8C") + b"SN0001"]
    if h == "22 F1 01":
        if MODE == "silent": return []
        return [bytes.fromhex("62 F1 01 01 02 03")]
    if h in ("31 03 A0 B0", "31 03 10 0E"): return [bytes.fromhex("7F 31 24")]
    # as in the bench capture of 19/11/2026
    if h == "31 03 A0 FD": return [bytes.fromhex("71 03 A0 FD 00" if MODE == "closed" else "71 03 A0 FD 01")]
    if h == "31 01 A0 FC":
        if MODE == "refuse": return [bytes.fromhex("7F 31 22")]
        return [bytes.fromhex("7F 31 78"), bytes.fromhex("71 01 A0 FC")]
    if h == "31 01 10 0E":
        if MODE == "sec": return [bytes.fromhex("7F 31 33")]
        if MODE == "unknown": return [bytes.fromhex("7F 31 31")]
        if MODE in ("sess", "nosess") and state["session"] != 3: return [bytes.fromhex("7F 31 7F")]
        if MODE == "accept_closed": return [bytes.fromhex("71 01 10 0E 00")]
        threading.Thread(target=open_ssh_later, daemon=True).start()
        return [bytes.fromhex("7F 31 78"), bytes.fromhex("7F 31 78"), bytes.fromhex("71 01 10 0E 00")]
    if h == "31 01 A0 B0":
        if state["session"] != 3: return [bytes.fromhex("7F 31 7F")]
        return [bytes.fromhex("71 01 A0 B0 00")]
    if h == "11 01": return [bytes.fromhex("51 01")]
    return [bytes.fromhex("7F") + req[:1] + bytes.fromhex("11")]

def readn(c, n):
    b = b""
    while len(b) < n:
        x = c.recv(n - len(b))
        if not x: raise EOFError
        b += x
    return b

def serve(c):
    try:
        while True:
            ln, ctrl = struct.unpack(">IH", readn(c, 6))
            body = readn(c, ln)
            src, tgt, req = body[0], body[1], body[2:]
            seen.append(req.hex(" ").upper())
            with open("/tmp/fake_hsfz_seen.txt", "a") as f: f.write(MODE + " " + req.hex(" ").upper() + "\n")
            c.sendall(struct.pack(">IH", ln, 0x0002) + body)          # ack echo
            c.sendall(frame(0x0001, 0x40, TESTER, b"\x62\x00\x00"))     # noise from another unit
            c.sendall(struct.pack(">IH", 2, 0x0012) + b"\x00\x00")       # alive-check style frame
            for a in answer(req):
                if a == bytes.fromhex("7F 31 78"): time.sleep(1.5)
                c.sendall(frame(0x0001, HU, TESTER, a))
    except (EOFError, ConnectionError):
        pass
    c.close()

s = socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
s.bind(("127.0.0.1", 6801)); s.listen(5)
print("ready", flush=True)
while True:
    c, _ = s.accept()
    threading.Thread(target=serve, args=(c,), daemon=True).start()
