// 「みんなでみがけ！ミュータンス大作戦」サーバー
// 追加インストール不要（Node.js だけで動く）。教室の Wi-Fi の中だけで通信する。
const http = require("http");
const crypto = require("crypto");
const fs = require("fs");
const path = require("path");
const os = require("os");

const PORT = +(process.env.PORT || 8080);
const PUB = path.join(__dirname, "..");
const TYPES = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".png": "image/png", ".svg": "image/svg+xml" };

function lanAddresses() {
  const list = [];
  for (const [name, addrs] of Object.entries(os.networkInterfaces())) {
    for (const a of addrs || []) if (a.family === "IPv4" && !a.internal) list.push({ name, address: a.address });
  }
  // Wi-Fi らしい名前を先に
  list.sort((a, b) => (/wi-?fi|wlan|ワイヤレス/i.test(b.name) ? 1 : 0) - (/wi-?fi|wlan|ワイヤレス/i.test(a.name) ? 1 : 0));
  return list;
}

const server = http.createServer((req, res) => {
  const url = new URL(req.url, "http://x");
  if (url.pathname === "/info") {
    res.writeHead(200, { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" });
    return res.end(JSON.stringify({ port: PORT, addresses: lanAddresses() }));
  }
  let p = url.pathname === "/" ? "/index.html" : url.pathname === "/p" || url.pathname === "/p/" ? "/play.html" : url.pathname;
  const file = path.normalize(path.join(PUB, decodeURIComponent(p)));
  if (!file.startsWith(PUB + path.sep)) { res.writeHead(403); return res.end(); }
  fs.readFile(file, (err, data) => {
    if (err) { res.writeHead(404, { "Content-Type": "text/plain; charset=utf-8" }); return res.end("見つかりません"); }
    res.writeHead(200, { "Content-Type": TYPES[path.extname(file)] || "application/octet-stream", "Cache-Control": "no-store" });
    res.end(data);
  });
});

// ---------- 最小限の WebSocket ----------
function encode(str) {
  const payload = Buffer.from(str);
  const len = payload.length;
  let head;
  if (len < 126) head = Buffer.from([0x81, len]);
  else if (len < 65536) { head = Buffer.alloc(4); head[0] = 0x81; head[1] = 126; head.writeUInt16BE(len, 2); }
  else { head = Buffer.alloc(10); head[0] = 0x81; head[1] = 127; head.writeBigUInt64BE(BigInt(len), 2); }
  return Buffer.concat([head, payload]);
}
function makeConn(socket, onMessage, onClose) {
  let buf = Buffer.alloc(0); let closed = false;
  const conn = {
    send(obj) { if (!closed && socket.writable) socket.write(encode(typeof obj === "string" ? obj : JSON.stringify(obj))); },
    close() { if (!closed) { closed = true; try { socket.end(Buffer.from([0x88, 0])); } catch {} onClose(); } },
  };
  socket.on("data", (chunk) => {
    buf = Buffer.concat([buf, chunk]);
    while (buf.length >= 2) {
      const op = buf[0] & 0x0f; const masked = buf[1] & 0x80; let len = buf[1] & 0x7f; let off = 2;
      if (len === 126) { if (buf.length < 4) return; len = buf.readUInt16BE(2); off = 4; }
      else if (len === 127) { if (buf.length < 10) return; len = Number(buf.readBigUInt64BE(2)); off = 10; }
      const mlen = masked ? 4 : 0;
      if (buf.length < off + mlen + len) return;
      const mask = masked ? buf.slice(off, off + 4) : null; off += mlen;
      const data = Buffer.from(buf.slice(off, off + len));
      if (mask) for (let i = 0; i < data.length; i++) data[i] ^= mask[i & 3];
      buf = buf.slice(off + len);
      if (op === 0x8) return conn.close();
      if (op === 0x9) { socket.write(Buffer.concat([Buffer.from([0x8a, data.length]), data])); continue; }
      if (op === 0x1) { try { onMessage(JSON.parse(data.toString("utf8"))); } catch {} }
    }
  });
  socket.on("close", () => { if (!closed) { closed = true; onClose(); } });
  socket.on("error", () => {});
  return conn;
}

let host = null;
const players = new Map(); // pid -> conn
const joins = new Map();   // pid -> 名前（先生の画面が後から来ても参加できるように）

server.on("upgrade", (req, socket) => {
  const url = new URL(req.url, "http://x");
  const key = req.headers["sec-websocket-key"];
  if (url.pathname !== "/ws" || !key) return socket.destroy();
  const accept = crypto.createHash("sha1").update(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").digest("base64");
  socket.write("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
  socket.setNoDelay(true);
  const role = url.searchParams.get("role");

  if (role === "host") {
    if (host) host.close();
    const me = makeConn(socket, (m) => {
      if (m.t === "to") { const c = players.get(m.pid); if (c) c.send(m.m); }
      else if (m.t === "all") { const s = JSON.stringify(m.m); players.forEach((c) => c.send(s)); }
    }, () => { if (host === me) { host = null; players.forEach((c) => c.send({ t: "wait" })); } });
    host = me;
    players.forEach((_, pid) => { me.send({ t: "hello", pid }); if (joins.has(pid)) me.send({ t: "join", pid, name: joins.get(pid) }); }); // 先に来ていたスマホを知らせる
    console.log("先生用の画面がつながりました");
    return;
  }

  const pid = (url.searchParams.get("pid") || "").replace(/[^a-zA-Z0-9_-]/g, "").slice(0, 40) || crypto.randomUUID();
  const old = players.get(pid); if (old) old.close();
  const me = makeConn(socket, (m) => {
    if (m.t === "join") joins.set(pid, String(m.name || "").slice(0, 8));
    if (!host) return me.send({ t: "wait" });
    if (m.t === "join") host.send({ t: "join", pid, name: String(m.name || "").slice(0, 8) });
    else if (m.t === "in") host.send({ t: "in", pid, l: !!m.l, r: !!m.r, f: !!m.f });
    else if (m.t === "b") host.send({ t: "b", pid });
  }, () => { if (players.get(pid) === me) { players.delete(pid); joins.delete(pid); if (host) host.send({ t: "leave", pid }); } });
  players.set(pid, me);
  if (!host) me.send({ t: "wait" });
});

server.listen(PORT, "0.0.0.0", () => {
  console.log("==============================================");
  console.log(" みんなでみがけ！ミュータンス大作戦  サーバー起動");
  console.log("==============================================");
  console.log(` 先生のパソコン（プロジェクター）: http://localhost:${PORT}/`);
  const a = lanAddresses();
  if (a.length) a.forEach((x) => console.log(` 生徒のスマホ: http://${x.address}:${PORT}/play.html   （${x.name}）`));
  else console.log(" ※ Wi-Fi のアドレスが見つかりません。パソコンを Wi-Fi につないでください。");
  console.log(" 終わるときは、この黒い画面を閉じてください。");
});
