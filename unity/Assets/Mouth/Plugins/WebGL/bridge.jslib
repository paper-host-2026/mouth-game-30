// Unity（C#）からページの JavaScript を呼ぶ橋わたし
mergeInto(LibraryManager.library, {
  JS_Send: function (pid, json) { if (window.__bridge) window.__bridge.send(UTF8ToString(pid), UTF8ToString(json)); },
  JS_Broadcast: function (json) { if (window.__bridge) window.__bridge.broadcast(UTF8ToString(json)); },
  JS_Hud: function (json) { if (window.__bridge) window.__bridge.hud(UTF8ToString(json)); },
  JS_Ready: function () { if (window.__bridge) window.__bridge.ready(); }
});
