// 通信のしくみ（2通り）
//  P2P：GitHub Pages などで開いたとき。PeerJS の無料サーバーで最初につなぎ、あとはスマホと先生のパソコンが直接やりとり（WebRTC）。
//  教室サーバー：server/server.js から開いたとき。同じ Wi-Fi の中だけでやりとり（WebSocket）。
(function () {
  const PREFIX = "mutans-taisakusen-v1-";

  async function detectLan() {
    if (new URLSearchParams(location.search).get("mode") === "p2p") return null;
    try {
      const r = await fetch("info", { cache: "no-store" });
      if (!r.ok) return null;
      const j = await r.json();
      return j && j.port ? j : null;
    } catch { return null; }
  }
  const dir = () => location.href.replace(/[?#].*$/, "").replace(/[^/]*$/, "");

  // ---------- 先生（プロジェクター）側 ----------
  async function host(onMsg, onStatus) {
    const lan = await detectLan();
    if (lan) {
      let ws, api = {};
      const ip = (lan.addresses[0] || {}).address || location.hostname;
      api.mode = "教室サーバー（同じWi-Fi）";
      api.joinUrl = `http://${ip}:${lan.port}/play.html`;
      api.room = "";
      const open = () => {
        ws = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws?role=host`);
        ws.onopen = () => onStatus("ok");
        ws.onmessage = (e) => { const m = JSON.parse(e.data); onMsg(m.pid, m); };
        ws.onclose = () => { onStatus("lost"); setTimeout(open, 1500); };
      };
      open();
      api.send = (pid, m) => ws && ws.readyState === 1 && ws.send(JSON.stringify({ t: "to", pid, m }));
      api.broadcast = (m) => ws && ws.readyState === 1 && ws.send(JSON.stringify({ t: "all", m }));
      return api;
    }
    // P2P
    const conns = new Map(); // pid -> conn
    const api = { mode: "インターネット経由（P2P）" };
    const start = () => new Promise((resolve, reject) => {
      const code = String(Math.floor(1000 + Math.random() * 9000));
      const peer = new Peer(PREFIX + code, { debug: 0 });
      peer.on("open", () => resolve({ peer, code }));
      peer.on("error", (e) => { if (e.type === "unavailable-id") { peer.destroy(); start().then(resolve, reject); } else { onStatus("error:" + e.type); } });
    });
    const { peer, code } = await start();
    onStatus("ok");
    api.room = code;
    api.joinUrl = `${dir()}play.html?room=${code}`;
    peer.on("disconnected", () => { onStatus("lost"); setTimeout(() => { try { peer.reconnect(); } catch {} }, 1500); });
    peer.on("connection", (conn) => {
      let pid = null;
      conn.on("data", (m) => {
        if (!m || typeof m !== "object") return;
        if (m.t === "hello") {
          pid = String(m.pid || "").replace(/[^a-zA-Z0-9_-]/g, "").slice(0, 40) || conn.peer;
          const old = conns.get(pid); if (old && old !== conn) try { old.close(); } catch {}
          conns.set(pid, conn); onMsg(pid, { t: "hello", pid });
          return;
        }
        if (!pid) return;
        if (m.t === "join") onMsg(pid, { t: "join", pid, name: String(m.name || "").slice(0, 8) });
        else if (m.t === "in") onMsg(pid, { t: "in", pid, l: !!m.l, r: !!m.r, f: !!m.f });
        else if (m.t === "b") onMsg(pid, { t: "b", pid });
      });
      const bye = () => { if (pid && conns.get(pid) === conn) { conns.delete(pid); onMsg(pid, { t: "leave", pid }); } };
      conn.on("close", bye); conn.on("error", bye);
    });
    api.send = (pid, m) => { const c = conns.get(pid); if (c && c.open) c.send(m); };
    api.broadcast = (m) => conns.forEach((c) => c.open && c.send(m));
    api.debug = () => [...conns].map(([k, c]) => [k, c.open, c.dataChannel && c.dataChannel.readyState, c.dataChannel && c.dataChannel.bufferedAmount]);
    return api;
  }

  // ---------- 生徒（スマホ）側 ----------
  function player(pid, onMsg, onStatus) {
    const room = new URLSearchParams(location.search).get("room");
    const api = { send() {} };
    if (!room) {
      let ws;
      const open = () => {
        onStatus("connecting");
        ws = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws?role=player&pid=${encodeURIComponent(pid)}`);
        ws.onopen = () => { onStatus("ok"); onMsg({ t: "connected" }); };
        ws.onmessage = (e) => onMsg(JSON.parse(e.data));
        ws.onclose = () => { onStatus("lost"); setTimeout(open, 1500); };
      };
      open();
      api.send = (m) => ws && ws.readyState === 1 && ws.send(JSON.stringify(m));
      return api;
    }
    let peer = null, conn = null;
    const connect = () => {
      onStatus("connecting");
      if (!peer || peer.destroyed) {
        peer = new Peer(undefined, { debug: 0 });
        peer.on("error", (e) => { onStatus(e.type === "peer-unavailable" ? "noroom" : "lost"); setTimeout(connect, 2500); });
        peer.on("open", dial);
      } else dial();
    };
    const dial = () => {
      conn = peer.connect(PREFIX + room, { serialization: "json", reliable: true });
      conn.on("open", () => { conn.send({ t: "hello", pid }); onStatus("ok"); onMsg({ t: "connected" }); });
      conn.on("data", (m) => onMsg(m));
      conn.on("close", () => { onStatus("lost"); setTimeout(connect, 2000); });
    };
    connect();
    api.send = (m) => conn && conn.open && conn.send(m);
    return api;
  }

  window.Net = { host, player };
})();
