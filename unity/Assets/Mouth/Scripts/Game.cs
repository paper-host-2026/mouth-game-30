using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// みんなでみがけ！ミュータンス大作戦（Unity 版・先生のパソコン用）
// 開いた口を真正面から見る。歯には最初から歯石がついていて、書かれた点数を撃ち落とすと点が入る。
// 泡は手前（見ている人の側）から奥の歯へ飛ぶ。スマホとの通信はページの JavaScript（net.js）が受け持つ。
public class Game : MonoBehaviour
{
    public Material enamel, gum, mouth, tongue, lip, tartarMat, germMat, germPowerMat, eyeWhite, eyeBlack, bubbleMat, sugarMat, starMat, bossMat, cursorMat, labelMat;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void JS_Send(string pid, string json);
    [DllImport("__Internal")] static extern void JS_Broadcast(string json);
    [DllImport("__Internal")] static extern void JS_Hud(string json);
    [DllImport("__Internal")] static extern void JS_Ready();
#else
    static void JS_Send(string pid, string json) { }
    static void JS_Broadcast(string json) { }
    static void JS_Hud(string json) { }
    static void JS_Ready() { }
#endif

    const int MAX = 30;
    static readonly int[] SIDE_KINDS = { 0, 1, 2, 3, 3, 4, 4, 5 }; // 前歯から奥歯へ
    static readonly float[] SLOT_U = { -0.6f, 0f, 0.6f }, SLOT_V = { 0.1f, 0.32f, 0.1f }; // まん中は少し先端側（点数札が重ならないように）
    static readonly string[] WAVE_NAMES = { "ステージ1　朝ごはんのあと", "ステージ2　おやつタイム", "ラストステージ　歯垢キング" };
    static readonly float[] WAVE_DUR = { 45f, 50f, 60f };
    static readonly float[] WAVE_RATE = { 0.06f, 0.08f, 0.05f };

    // ---------------- データ ----------------
    class Tartar { public int slot, value, hp, max; public GameObject go; public TextMesh label; public bool alive; }
    class Germ { public float u, v, age, life; public bool power; public int hp; public GameObject go; }
    class Item { public int type; public float u, v, life; public GameObject go; } // 0 砂糖 1 フッ素の星
    class Tooth
    {
        public int idx, kind, number; public bool upper; public Transform tr; public Vector3 normal;
        public Player owner; public float hp = 100, regrow;
        public Tartar[] tartar = new Tartar[3]; public List<Germ> germs = new List<Germ>(); public List<Item> items = new List<Item>();
        public MeshRenderer mr; public TextMesh numLabel; public GameObject numPlate;
    }
    class Player
    {
        public string pid, name; public bool bot, online = true, l, r, f; public float hue, cursor, cool, aiT, aiTarget; public int score;
        public Color color; public Tooth tooth; public GameObject cursorGo;
    }
    class Bubble { public Player p; public Vector3 from, to; public float t, dur; public object target; public Tooth tooth; public GameObject go; }
    class Falling { public GameObject go; public Vector3 vel, spin; public float life; }
    class Float3D { public GameObject go; public TextMesh tm; public float life; public Vector3 vel; }

    readonly List<Tooth> teeth = new List<Tooth>();
    readonly List<Tooth> seatOrder = new List<Tooth>();
    readonly Dictionary<string, Player> players = new Dictionary<string, Player>();
    readonly List<string> order = new List<string>();
    readonly List<Bubble> bubbles = new List<Bubble>();
    readonly List<Falling> falling = new List<Falling>();
    readonly List<Float3D> floats = new List<Float3D>();
    Camera cam; Vector3 camPos = new Vector3(0, 0.1f, -12.5f);
    Mesh[] toothMesh = new Mesh[6]; Mesh lumpMesh, germMesh, ringMesh; Mesh sphere;
    Font font;
    string phase = "lobby"; int wave = -1; float waveT, phaseT, spawnAcc, itemAcc, shield, hudT, stT, viewT, layT;
    float diff = 1f; int colorSeq; int teamBonus;
    GameObject bossGo; float bossHp, bossMax, bossT;
    System.Random rnd = new System.Random();
    float Rand() { return (float)rnd.NextDouble(); }

    // ---------------- 準備 ----------------
    void Awake()
    {
        Application.targetFrameRate = 60;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        for (int k = 0; k < 6; k++) toothMesh[k] = ToothGen.Build(k);
        lumpMesh = ToothGen.Lump(7, 0.35f); germMesh = ToothGen.Lump(3, 0.18f); ringMesh = ToothGen.Torus(0.5f, 0.07f);
        sphere = ToothGen.Lump(1, 0f); // 自前の球（物理の部品を使わない）
        BuildCamera(); BuildMouth(); BuildTeeth();
        foreach (var t in teeth) FillTartar(t, true);
    }
    void Start() { JS_Ready(); SendHud(); }

    void BuildCamera()
    {
        var go = new GameObject("Camera"); cam = go.AddComponent<Camera>();
        go.transform.position = camPos; go.transform.LookAt(new Vector3(0, 0, 1.2f));
        cam.fieldOfView = 34f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 60f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.10f, 0.03f, 0.05f);
        var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        // 光：正面やや上からのメイン、口の中を照らす暖かい補助光
        var key = new GameObject("Key").AddComponent<Light>(); key.type = LightType.Directional; key.intensity = 1.25f; key.color = new Color(1f, 0.97f, 0.92f);
        key.transform.rotation = Quaternion.Euler(28f, -12f, 0f); key.shadows = LightShadows.Soft;
        var fill = new GameObject("Fill").AddComponent<Light>(); fill.type = LightType.Point; fill.range = 14f; fill.intensity = 6f; fill.color = new Color(1f, 0.75f, 0.7f);
        fill.transform.position = new Vector3(0, 0, -2.5f);
        var rim = new GameObject("Rim").AddComponent<Light>(); rim.type = LightType.Point; rim.range = 10f; rim.intensity = 4f; rim.color = new Color(1f, 0.45f, 0.5f);
        rim.transform.position = new Vector3(0, 0.2f, 4f);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.32f, 0.22f, 0.24f);
        // 仕上げ（光のにじみ・色の整え）
        var vol = new GameObject("Volume").AddComponent<Volume>(); vol.isGlobal = true;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>();
        var bloom = prof.Add<Bloom>(true); bloom.intensity.Override(0.35f); bloom.threshold.Override(1.05f);
        var tone = prof.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.Neutral);
        var vig = prof.Add<Vignette>(true); vig.intensity.Override(0.28f);
        vol.profile = prof;
    }

    static float ZOf(float x) { return 0.045f * x * x; }

    void BuildMouth()
    {
        // 口の中（奥の壁・舌・のど）
        var back = Obj("Back", sphere, mouth, null); back.transform.position = new Vector3(0, 0, 5.5f); back.transform.localScale = new Vector3(17f, 8.5f, 9f);
        // 内側から見えるように法線を反転したメッシュを使う
        var inv = Instantiate(sphere); var tr = inv.triangles; for (int i = 0; i < tr.Length; i += 3) { int t = tr[i + 1]; tr[i + 1] = tr[i + 2]; tr[i + 2] = t; } inv.triangles = tr;
        var nn = inv.normals; for (int i = 0; i < nn.Length; i++) nn[i] = -nn[i]; inv.normals = nn;
        back.GetComponent<MeshFilter>().sharedMesh = inv;
        var tg = Obj("Tongue", sphere, tongue, null); tg.transform.position = new Vector3(0, -1.75f, 3.4f); tg.transform.localScale = new Vector3(7.2f, 1.6f, 6.5f);

        // くちびる（口のまわりの輪）
        var lp = Obj("Lips", ToothGen.Torus(1f, 0.16f, 72, 16), lip, null); lp.transform.position = new Vector3(0, 0, -1.3f); lp.transform.localScale = new Vector3(8.6f, 3.9f, 3.2f);
    }

    void BuildTeeth()
    {
        for (int row = 0; row < 2; row++)
        {
            bool upper = row == 0; float y = upper ? 1.62f : -1.62f;
            var list = new List<Tooth>(); var xs = new List<float>(); var ws = new List<float>();
            for (int side = -1; side <= 1; side += 2)
            {
                float x = 0.03f;
                for (int j = 0; j < SIDE_KINDS.Length; j++)
                {
                    int k = SIDE_KINDS[j]; float w = ToothGen.W[k];
                    float cx = side * (x + w / 2f); x += w + 0.06f;
                    var t = new Tooth { kind = k, upper = upper };
                    float z = ZOf(cx); var n = new Vector3(2f * 0.045f * cx, 0, -1f).normalized; t.normal = n;
                    var go = Obj("Tooth", toothMesh[k], enamel, null);
                    go.transform.position = new Vector3(cx, y, z);
                    go.transform.rotation = Quaternion.LookRotation(n, upper ? Vector3.down : Vector3.up);
                    t.tr = go.transform; t.mr = go.GetComponent<MeshRenderer>();
                    list.Add(t);
                }
            }
            list.Sort((a, b) => a.tr.position.x.CompareTo(b.tr.position.x));
            foreach (var t in list) { xs.Add(t.tr.position.x); ws.Add(ToothGen.W[t.kind]); }
            foreach (var t in list) { t.idx = teeth.Count; t.number = teeth.Count + 1; teeth.Add(t); }
            var gm = Obj("Gum", ToothGen.Gum(xs, ws, upper ? -1f : 1f, ZOf, 1.2f), gum, null);
            gm.transform.position = new Vector3(0, y, 0);
        }
        // 席の順番：まん中の歯から外へ、上下交互
        var up = teeth.GetRange(0, 16); var lo = teeth.GetRange(16, 16);
        for (int i = 0; i < 8; i++) { seatOrder.Add(up[7 - i]); seatOrder.Add(up[8 + i]); seatOrder.Add(lo[7 - i]); seatOrder.Add(lo[8 + i]); }
        // 番号の札（数字だけ）
        foreach (var t in teeth)
        {
            var p = t.tr.position + new Vector3(0, t.upper ? 1.15f : -1.15f, -0.9f);
            t.numPlate = Obj("Plate", sphere, labelMat, null); t.numPlate.transform.position = p + new Vector3(0, 0, 0.05f); t.numPlate.transform.localScale = new Vector3(0.5f, 0.5f, 0.05f);
            t.numLabel = Text(p, t.number.ToString(), 0.07f, Color.white); t.numPlate.SetActive(false); t.numLabel.gameObject.SetActive(false);
        }
    }

    GameObject Obj(string name, Mesh mesh, Material mat, Transform parent)
    {
        var go = new GameObject(name); if (parent) go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        return go;
    }
    TextMesh Text(Vector3 pos, string s, float size, Color c)
    {
        var go = new GameObject("Text"); go.transform.position = pos; go.transform.rotation = Quaternion.LookRotation(pos - camPos);
        var tm = go.AddComponent<TextMesh>(); tm.font = font; tm.text = s; tm.characterSize = size; tm.fontSize = 64; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = c; tm.fontStyle = FontStyle.Bold;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        return tm;
    }
    void Tint(GameObject go, Color c)
    {
        var mpb = new MaterialPropertyBlock(); mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(mpb);
    }
    // u: 画面で右が＋（下の歯は歯の向きの都合で左右が逆になるので直す）
    Vector3 FaceW(Tooth t, float u, float v, float lift = 0.05f) { return t.tr.TransformPoint(ToothGen.Face(t.kind, t.upper ? u : -u, v, lift)); }

    // ---------------- 歯石・菌 ----------------
    void FillTartar(Tooth t, bool all)
    {
        int[] vals = { 10, 30, 50 };
        for (int s = 0; s < 3; s++) if (t.tartar[s] == null || !t.tartar[s].alive) { if (all || Rand() < 0.5f) { MakeTartar(t, s, vals[(s + t.idx) % 3]); if (!all) return; } }
    }
    void MakeTartar(Tooth t, int slot, int value)
    {
        if (t.tartar[slot] != null && t.tartar[slot].alive) { Destroy(t.tartar[slot].go); Destroy(t.tartar[slot].label.gameObject); } // 落ちている途中のものは落下側で消す
        var tt = new Tartar { slot = slot, value = value, hp = value / 10, max = value / 10, alive = true };
        var pos = FaceW(t, SLOT_U[slot], SLOT_V[slot], 0.06f);
        tt.go = Obj("Tartar", lumpMesh, tartarMat, null); float s = 0.26f + value * 0.0024f;
        tt.go.transform.position = pos; tt.go.transform.rotation = Quaternion.LookRotation(t.normal) * Quaternion.Euler(0, 0, rnd.Next(360)); tt.go.transform.localScale = new Vector3(s * 1.25f, s * 0.8f, s * 0.7f);
        tt.label = Text(pos + (camPos - pos).normalized * 0.32f, value.ToString(), 0.021f + value * 0.00008f, new Color(1f, 0.97f, 0.8f));
        // 点数の札（色つきの丸）を文字のうしろに。文字の子なので一緒に消える
        var plate = Obj("Plate", sphere, labelMat, tt.label.transform); float ps = 0.19f + value * 0.0005f;
        plate.transform.localPosition = new Vector3(0, 0, 0.03f); plate.transform.localRotation = Quaternion.identity; plate.transform.localScale = new Vector3(ps, ps, 0.02f);
        Tint(plate, value >= 50 ? new Color(0.62f, 0.08f, 0.12f) : value >= 30 ? new Color(0.72f, 0.33f, 0.02f) : new Color(0.3f, 0.2f, 0.06f));
        t.tartar[slot] = tt;
    }
    void SpawnGerm(Tooth t, bool power)
    {
        if (t.germs.Count >= 3) return;
        var g = new Germ { u = Rand() * 1.5f - 0.75f, v = 0.4f + Rand() * 0.4f, power = power, hp = power ? 3 : 1 };
        g.go = Obj("Germ", germMesh, power ? germPowerMat : germMat, null);
        var eyeL = Obj("Eye", sphere, eyeWhite, g.go.transform); eyeL.transform.localPosition = new Vector3(-0.17f, 0.1f, -0.36f); eyeL.transform.localScale = Vector3.one * 0.3f;
        var eyeR = Obj("Eye", sphere, eyeWhite, g.go.transform); eyeR.transform.localPosition = new Vector3(0.17f, 0.1f, -0.36f); eyeR.transform.localScale = Vector3.one * 0.3f;
        var pl = Obj("Pupil", sphere, eyeBlack, eyeL.transform); pl.transform.localPosition = new Vector3(0.1f, -0.05f, -0.4f); pl.transform.localScale = Vector3.one * 0.5f;
        var pr = Obj("Pupil", sphere, eyeBlack, eyeR.transform); pr.transform.localPosition = new Vector3(-0.1f, -0.05f, -0.4f); pr.transform.localScale = Vector3.one * 0.5f;
        t.germs.Add(g);
        if (t.owner != null && !t.owner.bot) Send(t.owner.pid, "{\"t\":\"hit\"}");
    }
    void KillGerm(Tooth t, Germ g) { t.germs.Remove(g); Burst(g.go.transform.position, new Color(0.4f, 0.9f, 0.5f)); Destroy(g.go); }

    // ---------------- 操作 ----------------
    void Fire(Player p)
    {
        var t = p.tooth; if (t == null) return;
        object target = null; Vector3 to; float best = 0.32f;
        foreach (var g in t.germs) { float d = Mathf.Abs(g.u - p.cursor); if (d < best) { best = d; target = g; } }
        foreach (var it in t.items) { float d = Mathf.Abs(it.u - p.cursor); if (d < best) { best = d; target = it; } }
        if (target == null) { best = 0.32f; foreach (var tt in t.tartar) if (tt != null && tt.alive) { float d = Mathf.Abs(SLOT_U[tt.slot] - p.cursor); if (d < best) { best = d; target = tt; } } }
        if (target == null && bossGo != null) target = "boss";
        if (target is Germ ge) to = ge.go.transform.position; else if (target is Item ie) to = ie.go.transform.position; else if (target is Tartar ta) to = ta.go.transform.position;
        else if (target is string) to = bossGo.transform.position + new Vector3(Rand() - 0.5f, Rand() - 0.5f, 0) * 1.2f;
        else to = FaceW(t, p.cursor, 0.45f);
        var from = to + (camPos - to).normalized * 8f + new Vector3((t.tr.position.x) * -0.15f, -1.8f, 0);
        var b = new Bubble { p = p, from = from, to = to, dur = Vector3.Distance(from, to) / 26f, target = target, tooth = t };
        b.go = Obj("Bubble", sphere, bubbleMat, null); b.go.transform.localScale = Vector3.one * 0.26f; Tint(b.go, Color.Lerp(Color.white, p.color, 0.35f));
        b.go.transform.position = from;
        bubbles.Add(b);
        p.cool = 0.2f;
    }
    void Land(Bubble b)
    {
        var p = b.p; var t = b.tooth; bool ok = phase == "play" || phase == "lobby";
        if (b.target is Germ g && t.germs.Contains(g))
        {
            g.hp--; Burst(b.to, Color.white, 6);
            if (g.hp <= 0) { KillGerm(t, g); if (ok && phase == "play") { int pts = g.power ? 30 : 10; p.score += pts; Pop(b.to, "+" + pts, new Color(0.5f, 1f, 0.6f)); } }
        }
        else if (b.target is Tartar tt && tt.alive)
        {
            tt.hp--; Burst(b.to, new Color(1f, 0.9f, 0.6f), 6);
            tt.go.transform.localScale *= 0.93f;
            if (tt.hp <= 0)
            {
                tt.alive = false; Destroy(tt.label.gameObject);
                if (phase == "play") { p.score += tt.value; Pop(b.to, "+" + tt.value, new Color(1f, 0.85f, 0.3f)); }
                // 歯石がころがり落ちる
                falling.Add(new Falling { go = tt.go, vel = new Vector3((Rand() - 0.5f) * 2f, t.upper ? -1f : 2.5f, -1.5f), spin = new Vector3(Rand(), Rand(), Rand()) * 400f, life = 1.6f });
                t.regrow = 6f + Rand() * 5f;
            }
        }
        else if (b.target is Item it && t.items.Contains(it))
        {
            t.items.Remove(it); Destroy(it.go); Burst(b.to, it.type == 0 ? Color.white : new Color(1f, 0.85f, 0.3f), 10);
            if (phase == "play") { if (it.type == 0) { p.score += 5; Pop(b.to, "+5", Color.white); } else { p.score += 20; shield = 6f; Pop(b.to, "フッ素バリア", new Color(0.6f, 0.85f, 1f)); } }
        }
        else if (b.target is string && bossGo != null)
        {
            bossHp -= 1; p.score += 2; Burst(b.to, new Color(0.9f, 0.9f, 0.4f), 4);
            if (bossHp <= 0) { Burst(bossGo.transform.position, new Color(1f, 0.9f, 0.3f), 60); Destroy(bossGo); bossGo = null; teamBonus += 500; Finish(true); }
        }
        else Burst(b.to, Color.white, 3);
    }

    // ---------------- 通信（ページの JavaScript から呼ばれる） ----------------
    [Serializable] class Msg { public string pid, t, name; public bool l, r, f; }
    public void OnNet(string json)
    {
        Msg m; try { m = JsonUtility.FromJson<Msg>(json); } catch { return; }
        if (m == null || string.IsNullOrEmpty(m.pid)) return;
        players.TryGetValue(m.pid, out var p);
        if (m.t == "hello") { if (p != null) { p.online = true; SendSeat(p); } return; }
        if (m.t == "join")
        {
            if (p == null)
            {
                if (phase != "lobby") { Send(m.pid, "{\"t\":\"full\",\"why\":\"playing\"}"); return; }
                if (order.Count >= MAX) { Send(m.pid, "{\"t\":\"full\",\"why\":\"full\"}"); return; }
                p = NewPlayer(m.pid, m.name, false); players[m.pid] = p; order.Add(m.pid); Layout();
            }
            else if (!string.IsNullOrEmpty(m.name)) p.name = Clip(m.name);
            p.online = true; SendSeat(p); SendHud(); return;
        }
        if (p == null) return;
        if (m.t == "in") { p.l = m.l; p.r = m.r; p.f = m.f; }
        else if (m.t == "b") { if (p.cool <= 0) Fire(p); }
        else if (m.t == "leave")
        {
            p.online = false; p.l = p.r = p.f = false;
            if (phase == "lobby") { RemovePlayer(p); Layout(); SendHud(); }
        }
    }
    public void Cmd(string c)
    {
        if (c == "start") StartGame();
        else if (c == "lobby") ToLobby();
        else if (c.StartsWith("diff:")) { float.TryParse(c.Substring(5), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out diff); if (diff <= 0) diff = 1; }
        else if (c.StartsWith("bots:"))
        {
            int n = int.Parse(c.Substring(5));
            for (int i = 0; i < n && order.Count < MAX; i++) { string pid = "cpu" + (colorSeq + 100); var p = NewPlayer(pid, "CPU" + (order.Count + 1), true); players[pid] = p; order.Add(pid); }
            Layout(); SendHud();
        }
    }
    static string Clip(string s) { s = (s ?? "").Trim(); if (s.Length > 6) s = s.Substring(0, 6); return s.Length > 0 ? s : "なまえなし"; }
    Player NewPlayer(string pid, string name, bool bot)
    {
        float hue = (colorSeq++ * 137.508f) % 360f;
        var p = new Player { pid = pid, name = Clip(name), bot = bot, hue = hue, color = Color.HSVToRGB(hue / 360f, 0.75f, 1f) };
        p.cursorGo = Obj("Cursor", ringMesh, cursorMat, null); p.cursorGo.transform.localScale = Vector3.one * 0.42f; Tint(p.cursorGo, p.color * 1.6f);
        return p;
    }
    void RemovePlayer(Player p) { if (p.cursorGo) Destroy(p.cursorGo); if (p.tooth != null) p.tooth.owner = null; players.Remove(p.pid); order.Remove(p.pid); }
    void Layout()
    {
        foreach (var t in teeth) { t.owner = null; t.numPlate.SetActive(false); t.numLabel.gameObject.SetActive(false); }
        for (int i = 0; i < order.Count; i++)
        {
            var p = players[order[i]]; var t = seatOrder[i]; p.tooth = t; t.owner = p;
            t.numPlate.SetActive(true); t.numLabel.gameObject.SetActive(true); Tint(t.numPlate, p.color);
        }
        SendLayout();
        foreach (var pid in order) SendSeat(players[pid]);
    }
    void SendSeat(Player p) { if (!p.bot) Send(p.pid, "{\"t\":\"seat\",\"seat\":" + p.tooth.number + ",\"name\":" + Q(p.name) + ",\"hue\":" + Mathf.RoundToInt(p.hue) + "}"); }

    // ---------------- ゲームの流れ ----------------
    void StartGame()
    {
        if (order.Count == 0) return;
        foreach (var pid in order) { var p = players[pid]; p.score = 0; p.cursor = 0; p.cool = 0; }
        foreach (var t in teeth) { t.hp = 100; foreach (var g in t.germs) Destroy(g.go); t.germs.Clear(); foreach (var it in t.items) Destroy(it.go); t.items.Clear(); FillTartar(t, true); }
        foreach (var b in bubbles) Destroy(b.go); bubbles.Clear();
        teamBonus = 0; shield = 0; wave = -1; NextWave();
    }
    void NextWave()
    {
        wave++;
        if (wave >= 3) { Finish(false); return; }
        phase = "intro"; phaseT = 4f; waveT = WAVE_DUR[wave]; spawnAcc = 0; itemAcc = 0;
        if (wave == 2)
        {
            bossGo = Obj("Boss", lumpMesh, bossMat, null); bossGo.transform.position = new Vector3(0, -0.3f, 5.2f); bossGo.transform.localScale = Vector3.one * 2.6f;
            var eL = Obj("Eye", sphere, eyeWhite, bossGo.transform); eL.transform.localPosition = new Vector3(-0.16f, 0.1f, -0.42f); eL.transform.localScale = Vector3.one * 0.2f;
            var eR = Obj("Eye", sphere, eyeWhite, bossGo.transform); eR.transform.localPosition = new Vector3(0.16f, 0.1f, -0.42f); eR.transform.localScale = Vector3.one * 0.2f;
            var p1 = Obj("Pupil", sphere, eyeBlack, eL.transform); p1.transform.localPosition = new Vector3(0, -0.1f, -0.42f); p1.transform.localScale = Vector3.one * 0.5f;
            var p2 = Obj("Pupil", sphere, eyeBlack, eR.transform); p2.transform.localPosition = new Vector3(0, -0.1f, -0.42f); p2.transform.localScale = Vector3.one * 0.5f;
            bossMax = Mathf.Max(150, order.Count * 90); bossHp = bossMax;
        }
        SendHud(); BroadcastState();
    }
    void Finish(bool win)
    {
        if (phase == "result") return;
        phase = "result";
        var ranked = new List<Player>(); foreach (var pid in order) ranked.Add(players[pid]);
        ranked.Sort((a, b) => b.score.CompareTo(a.score));
        int team = TeamScore();
        for (int i = 0; i < ranked.Count; i++)
        {
            var p = ranked[i]; if (p.bot) continue;
            Send(p.pid, "{\"t\":\"result\",\"win\":" + (win ? "true" : "false") + ",\"score\":" + p.score + ",\"rank\":" + (i + 1) + ",\"of\":" + ranked.Count + ",\"hp\":" + Mathf.RoundToInt(p.tooth.hp) + ",\"team\":" + team + "}");
        }
        var sb = new StringBuilder("[");
        for (int i = 0; i < Mathf.Min(5, ranked.Count); i++) { if (i > 0) sb.Append(','); sb.Append("[" + Q(ranked[i].name) + "," + ranked[i].tooth.number + "," + ranked[i].score + "]"); }
        sb.Append("]");
        JS_Hud("{\"ph\":\"result\",\"win\":" + (win ? "true" : "false") + ",\"team\":" + team + ",\"healthy\":" + Healthy() + ",\"n\":" + order.Count + ",\"rank\":" + sb + "}");
        BroadcastState();
    }
    void ToLobby()
    {
        phase = "lobby"; wave = -1; if (bossGo) Destroy(bossGo); bossGo = null;
        var gone = new List<Player>(); foreach (var pid in order) if (!players[pid].online && !players[pid].bot) gone.Add(players[pid]);
        foreach (var p in gone) RemovePlayer(p);
        foreach (var t in teeth) { t.hp = 100; foreach (var g in t.germs) Destroy(g.go); t.germs.Clear(); FillTartar(t, true); }
        Layout(); SendHud(); BroadcastState();
    }
    int TeamScore() { int s = teamBonus; foreach (var pid in order) s += players[pid].score; return s; }
    int Healthy() { int n = 0; foreach (var pid in order) if (players[pid].tooth.hp > 40) n++; return n; }

    // ---------------- 毎フレーム ----------------
    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f); float now = Time.time;
        if (phase == "intro") { phaseT -= dt; if (phaseT <= 0) { phase = "play"; SendHud(); } }
        else if (phase == "break") { phaseT -= dt; if (phaseT <= 0) NextWave(); }
        else if (phase == "play")
        {
            waveT -= dt; if (shield > 0) shield -= dt;
            if (waveT <= 0) { if (wave == 2) Finish(false); else { phase = "break"; phaseT = 3.5f; SendHud(); } }
            int N = order.Count;
            spawnAcc += dt * WAVE_RATE[Mathf.Clamp(wave, 0, 2)] * N * diff;
            while (spawnAcc >= 1f && N > 0) { spawnAcc -= 1f; if (shield <= 0) { var t = players[order[rnd.Next(N)]].tooth; SpawnGerm(t, wave >= 1 && Rand() < 0.25f); } }
            if (wave == 1 && N > 0) { itemAcc += dt; if (itemAcc > 5f / Mathf.Max(1, N / 8f)) { itemAcc = 0; SpawnItem(players[order[rnd.Next(N)]].tooth, Rand() < 0.25f ? 1 : 0); } }
            if (bossGo) { bossT += dt; bossGo.transform.position = new Vector3(Mathf.Sin(bossT * 0.7f) * 2.4f, -0.3f + Mathf.Sin(bossT * 2.1f) * 0.25f, 5.2f); bossGo.transform.rotation = Quaternion.Euler(0, Mathf.Sin(bossT) * 15f, Mathf.Sin(bossT * 1.3f) * 8f); }
            // 歯の状態（菌がいると元気が減り、7秒で歯石になる）
            foreach (var t in teeth)
            {
                if (t.owner == null) continue;
                for (int i = t.germs.Count - 1; i >= 0; i--)
                {
                    var g = t.germs[i]; g.age += dt; t.hp -= dt * (g.power ? 1.6f : 1.0f) / diff * 0.9f;
                    if (g.age > (g.power ? 9f : 7f))
                    {
                        int slot = -1; float bd = 9; for (int s = 0; s < 3; s++) if (t.tartar[s] == null || !t.tartar[s].alive) { float d = Mathf.Abs(SLOT_U[s] - g.u); if (d < bd) { bd = d; slot = s; } }
                        if (slot >= 0) MakeTartar(t, slot, g.power ? 50 : 30);
                        t.hp -= 6; KillGerm(t, g);
                    }
                }
                foreach (var tt in t.tartar) if (tt != null && tt.alive) t.hp -= dt * 0.12f;
                t.hp = Mathf.Clamp(t.hp, 0, 100);
                for (int i = t.items.Count - 1; i >= 0; i--) { var it = t.items[i]; it.life -= dt; if (it.life <= 0) { if (it.type == 0) foreach (var g in t.germs) PowerUp(g); t.items.RemoveAt(i); Destroy(it.go); } }
            }
        }
        // 歯石がまた生えてくる（的が切れないように）
        foreach (var t in teeth)
        {
            int alive = 0; foreach (var tt in t.tartar) if (tt != null && tt.alive) alive++;
            if (alive < 3) { t.regrow -= dt; if (t.regrow <= 0) { t.regrow = 5f + Rand() * 5f; int[] v = { 10, 30, 50 }; for (int s = 0; s < 3; s++) if (t.tartar[s] == null || !t.tartar[s].alive) { MakeTartar(t, s, v[rnd.Next(3)]); break; } } }
            // 歯の色（元気が減ると黄ばむ）
            var c = t.hp > 70 ? new Color(1f, 0.98f, 0.94f) : t.hp > 40 ? new Color(1f, 0.92f, 0.7f) : t.hp > 15 ? new Color(0.85f, 0.68f, 0.42f) : new Color(0.5f, 0.36f, 0.24f);
            if (shield > 0) c = Color.Lerp(c, new Color(0.7f, 0.9f, 1.2f), 0.45f);
            Tint(t.mr.gameObject, c);
        }
        // プレイヤー（照準の移動・CPU）
        foreach (var pid in order)
        {
            var p = players[pid]; var t = p.tooth; if (t == null) continue;
            if (p.bot) Bot(p, dt);
            float dir = (p.r ? 1 : 0) - (p.l ? 1 : 0); p.cursor = Mathf.Clamp(p.cursor + dir * 2.4f * dt, -0.9f, 0.9f);
            p.cool -= dt; if (p.f && p.cool <= 0 && !p.bot) Fire(p);
            var cp = FaceW(t, p.cursor, 0.45f, 0.12f);
            p.cursorGo.transform.position = cp; p.cursorGo.transform.rotation = Quaternion.LookRotation(cp - camPos);
            p.cursorGo.transform.localScale = Vector3.one * (0.42f + Mathf.Sin(now * 6f + t.idx) * 0.03f);
        }
        // 菌のゆらゆら
        foreach (var t in teeth) foreach (var g in t.germs)
            {
                float grow = Mathf.Min(1f, g.age * 4f + 0.1f) * (g.power ? 0.5f : 0.38f) * (1f + g.age * 0.03f);
                var pos = FaceW(t, g.u, g.v, 0.14f) + new Vector3(Mathf.Sin(now * 3f + g.u * 9f) * 0.03f, Mathf.Sin(now * 4f + g.v * 7f) * 0.03f, 0);
                g.go.transform.position = pos; g.go.transform.rotation = Quaternion.LookRotation(pos - camPos) * Quaternion.Euler(0, 0, Mathf.Sin(now * 5f + g.u) * 12f);
                g.go.transform.localScale = new Vector3(1f + Mathf.Sin(now * 8f) * 0.06f, 1f - Mathf.Sin(now * 8f) * 0.06f, 1f) * grow;
            }
        // 泡
        for (int i = bubbles.Count - 1; i >= 0; i--)
        {
            var b = bubbles[i]; b.t += dt; float k = Mathf.Clamp01(b.t / b.dur);
            var pos = Vector3.Lerp(b.from, b.to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.9f;
            b.go.transform.position = pos;
            if (k >= 1f) { Land(b); Destroy(b.go); bubbles.RemoveAt(i); }
        }
        for (int i = falling.Count - 1; i >= 0; i--)
        {
            var f = falling[i]; f.life -= dt; f.vel += Vector3.down * 9f * dt; f.go.transform.position += f.vel * dt; f.go.transform.Rotate(f.spin * dt);
            if (f.life <= 0) { Destroy(f.go); falling.RemoveAt(i); }
        }
        for (int i = floats.Count - 1; i >= 0; i--)
        {
            var f = floats[i]; f.life -= dt; f.go.transform.position += f.vel * dt; f.vel *= 0.96f;
            var c = f.tm.color; c.a = Mathf.Clamp01(f.life * 2f); f.tm.color = c;
            if (f.life <= 0) { Destroy(f.go); floats.RemoveAt(i); }
        }
        // 送信
        hudT -= dt; if (hudT <= 0) { hudT = 0.25f; SendHud(); }
        stT -= dt; if (stT <= 0) { stT = 0.4f; BroadcastState(); }
        viewT -= dt; if (viewT <= 0) { viewT = 0.05f; SendViews(); }
        layT -= dt; if (layT <= 0) { layT = 2f; SendLayout(); }
    }
    void PowerUp(Germ g) { if (g.power) return; g.power = true; g.hp = 3; g.go.GetComponent<MeshRenderer>().sharedMaterial = germPowerMat; }
    void SpawnItem(Tooth t, int type)
    {
        if (t.items.Count > 0) return;
        var it = new Item { type = type, u = Rand() * 1.4f - 0.7f, v = 0.75f, life = type == 0 ? 4.5f : 4f };
        it.go = Obj(type == 0 ? "Sugar" : "Star", type == 0 ? lumpMesh : sphere, type == 0 ? sugarMat : starMat, null);
        it.go.transform.position = FaceW(t, it.u, it.v, 0.2f); it.go.transform.localScale = type == 0 ? new Vector3(0.3f, 0.3f, 0.3f) : Vector3.one * 0.32f;
        t.items.Add(it);
    }
    void Bot(Player p, float dt)
    {
        var t = p.tooth; p.aiT -= dt;
        if (p.aiT <= 0)
        {
            p.aiT = 0.3f + Rand() * 0.4f; p.aiTarget = Rand() * 1.6f - 0.8f;
            if (t.germs.Count > 0) p.aiTarget = t.germs[0].u;
            else foreach (var tt in t.tartar) if (tt != null && tt.alive) { p.aiTarget = SLOT_U[tt.slot]; break; }
        }
        float d = p.aiTarget - p.cursor; p.l = d < -0.06f; p.r = d > 0.06f;
        if (Mathf.Abs(d) < 0.15f && p.cool <= 0 && Rand() < 0.5f * dt * 10f) Fire(p);
    }
    void Burst(Vector3 pos, Color c, int n = 12)
    {
        for (int i = 0; i < n; i++)
        {
            var go = Obj("P", sphere, bubbleMat, null); go.transform.position = pos; go.transform.localScale = Vector3.one * (0.05f + Rand() * 0.06f); Tint(go, c);
            falling.Add(new Falling { go = go, vel = UnityEngine.Random.insideUnitSphere * 3f + Vector3.up, spin = Vector3.zero, life = 0.5f });
        }
    }
    void Pop(Vector3 pos, string s, Color c)
    {
        var tm = Text(pos + (camPos - pos).normalized * 0.6f, s, 0.09f, c);
        floats.Add(new Float3D { go = tm.gameObject, tm = tm, life = 1.1f, vel = Vector3.up * 1.6f });
    }

    // ---------------- 送信 ----------------
    static string Q(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s ?? "") { if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch); else if (ch < 32) sb.Append(' '); else sb.Append(ch); }
        return sb.Append('"').ToString();
    }
    static int I(float v) { return Mathf.RoundToInt(v * 1000f); }
    void Send(string pid, string json) { JS_Send(pid, json); }
    void SendHud()
    {
        int bh = bossGo ? Mathf.RoundToInt(bossHp / bossMax * 100f) : -1;
        var sb = new StringBuilder();
        sb.Append("{\"ph\":\"").Append(phase).Append("\",\"w\":").Append(wave).Append(",\"wn\":").Append(Q(wave >= 0 && wave < 3 ? WAVE_NAMES[wave] : ""));
        sb.Append(",\"tl\":").Append(Mathf.Max(0, Mathf.CeilToInt(waveT))).Append(",\"team\":").Append(TeamScore()).Append(",\"healthy\":").Append(Healthy());
        sb.Append(",\"n\":").Append(order.Count).Append(",\"sh\":").Append(Mathf.CeilToInt(Mathf.Max(0, shield))).Append(",\"boss\":").Append(bh);
        sb.Append(",\"names\":[");
        for (int i = 0; i < order.Count; i++) { var p = players[order[i]]; if (i > 0) sb.Append(','); sb.Append("[" + Q(p.name) + "," + p.tooth.number + "," + Mathf.RoundToInt(p.hue) + "," + p.score + "]"); }
        sb.Append("]}");
        if (phase != "result") JS_Hud(sb.ToString());
    }
    void BroadcastState()
    {
        var sb = new StringBuilder("{\"t\":\"st\",\"ph\":\"" + phase + "\",\"w\":" + Q(wave >= 0 && wave < 3 ? WAVE_NAMES[wave] : "") + ",\"tl\":" + Mathf.Max(0, Mathf.CeilToInt(waveT)) + ",\"sh\":" + (shield > 0 ? "true" : "false") + ",\"p\":{");
        bool first = true;
        foreach (var pid in order)
        {
            var p = players[pid]; if (p.bot) continue; var t = p.tooth; int ta = 0; foreach (var tt in t.tartar) if (tt != null && tt.alive) ta++;
            if (!first) sb.Append(','); first = false;
            sb.Append(Q(pid)).Append(":[").Append(t.number).Append(',').Append(Mathf.RoundToInt(t.hp)).Append(',').Append(p.score).Append(',').Append(t.germs.Count).Append(',').Append(ta).Append(']');
        }
        sb.Append("}}");
        JS_Broadcast(sb.ToString());
    }
    void SendLayout()
    {
        var sb = new StringBuilder("{\"t\":\"lay\",\"teeth\":[");
        for (int i = 0; i < teeth.Count; i++)
        {
            var t = teeth[i]; var p = t.tr.position; if (i > 0) sb.Append(',');
            sb.Append('[').Append(t.kind).Append(',').Append(t.upper ? 1 : 0).Append(',').Append(I(p.x)).Append(',').Append(I(p.y)).Append(',').Append(I(p.z)).Append(',')
              .Append(I(t.normal.x)).Append(',').Append(I(t.normal.z)).Append(',').Append(t.owner != null ? Mathf.RoundToInt(t.owner.hue) : -1).Append(',').Append(t.number).Append(']');
        }
        sb.Append("]}");
        JS_Broadcast(sb.ToString());
    }
    // スマホには「自分の歯とまわりの歯」の様子だけを送る
    void SendViews()
    {
        foreach (var pid in order)
        {
            var p = players[pid]; if (p.bot || !p.online || p.tooth == null) continue;
            var me = p.tooth; var sb = new StringBuilder("{\"t\":\"v\",\"ph\":\"" + phase + "\",\"sd\":" + (shield > 0 ? 1 : 0) + ",\"c\":" + I(p.cursor) + ",\"T\":[");
            bool first = true;
            foreach (var t in teeth)
            {
                if (t.upper != me.upper || Mathf.Abs(t.idx - me.idx) > 2) continue;
                if (!first) sb.Append(','); first = false;
                sb.Append('[').Append(t.idx).Append(',').Append(Mathf.RoundToInt(t.hp)).Append(',').Append(t.owner != null ? I(t.owner.cursor) : -9999).Append(",[");
                for (int i = 0; i < t.germs.Count; i++) { var g = t.germs[i]; if (i > 0) sb.Append(','); sb.Append('[').Append(I(g.u)).Append(',').Append(I(g.v)).Append(',').Append(g.power ? 1 : 0).Append(',').Append(I(Mathf.Min(1f, g.age * 4f + 0.1f) * (1f + g.age * 0.03f))).Append(']'); }
                sb.Append("],[");
                bool f2 = true; foreach (var tt in t.tartar) if (tt != null && tt.alive) { if (!f2) sb.Append(','); f2 = false; sb.Append('[').Append(tt.slot).Append(',').Append(tt.value).Append(',').Append(tt.hp).Append(',').Append(tt.max).Append(']'); }
                sb.Append("],[");
                for (int i = 0; i < t.items.Count; i++) { var it = t.items[i]; if (i > 0) sb.Append(','); sb.Append('[').Append(it.type).Append(',').Append(I(it.u)).Append(',').Append(I(it.v)).Append(']'); }
                sb.Append("]]");
            }
            sb.Append("],\"B\":[");
            first = true;
            foreach (var b in bubbles)
            {
                if (b.tooth == null || b.tooth.upper != me.upper || Mathf.Abs(b.tooth.idx - me.idx) > 2) continue;
                var pos = b.go.transform.position; var vel = (b.to - b.from) / Mathf.Max(0.01f, b.dur);
                if (!first) sb.Append(','); first = false;
                sb.Append('[').Append(I(pos.x)).Append(',').Append(I(pos.y)).Append(',').Append(I(pos.z)).Append(',').Append(I(vel.x)).Append(',').Append(I(vel.y)).Append(',').Append(I(vel.z)).Append(',').Append(Mathf.RoundToInt(b.p.hue)).Append(']');
            }
            sb.Append(']');
            if (bossGo) { var bp = bossGo.transform.position; sb.Append(",\"b\":[").Append(I(bp.x)).Append(',').Append(I(bp.y)).Append(',').Append(I(bp.z)).Append(',').Append(Mathf.RoundToInt(bossHp / bossMax * 100f)).Append(']'); }
            sb.Append('}');
            Send(pid, sb.ToString());
        }
    }
}
