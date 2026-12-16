using System.Collections.Generic;
using UnityEngine;

// 歯の形をプログラムで作る（スマホ側の tooth.js と同じ計算）
// 歯の向き（ローカル座標）: x = 横幅（となりの歯の方向）、y = 歯ぐきから歯の先へ、z = 前（くちびる側）
public static class ToothGen
{
    // 種類: 0 中切歯 / 1 側切歯 / 2 犬歯 / 3 小臼歯 / 4 大臼歯 / 5 親知らず
    public static readonly float[] W = { 0.86f, 0.68f, 0.78f, 0.72f, 1.00f, 0.90f };
    public static readonly float[] D = { 0.62f, 0.58f, 0.78f, 0.84f, 1.00f, 0.92f };
    public static readonly float[] H = { 1.10f, 1.00f, 1.14f, 0.92f, 0.84f, 0.78f };
    const int NA = 36, NV = 14, NC = 8;
    const float ROOT = -0.5f;

    public static float Bulge(float v) { return 0.86f + 0.14f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(v)); }
    public static float A(int k, float v)
    {
        float a = W[k] * 0.5f * Bulge(v);
        if (k <= 1) a *= 1f - 0.06f * v;
        if (k == 2) a *= 1f - 0.28f * v * v;
        return a;
    }
    public static float B(int k, float v)
    {
        float b = D[k] * 0.5f * Bulge(v);
        if (k <= 1) b *= 1f - 0.70f * Mathf.Pow(Mathf.Clamp01(v), 1.4f);
        else if (k == 2) b *= 1f - 0.38f * v * v;
        return b;
    }
    static Vector2 Sec(int k, float v, float ang)
    {
        float c = Mathf.Cos(ang), s = Mathf.Sin(ang), e = 2f / (k >= 3 ? 3.0f : 2.4f);
        return new Vector2(A(k, v) * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e), B(k, v) * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), e));
    }
    static float G(float x, float z, float cx, float cz, float sg) { return Mathf.Exp(-((x - cx) * (x - cx) + (z - cz) * (z - cz)) / (2f * sg * sg)); }
    // かみ合わせの面のでこぼこ（とがり＝咬頭）
    static float Top(int k, float x, float z, float r)
    {
        float w = W[k], d = D[k];
        if (k <= 1) return 0.025f * Mathf.Sin(x / w * 3f * Mathf.PI) * (1f - r);
        if (k == 2) return 0.11f * Mathf.Pow(1f - r * r, 1.5f); // 犬歯：先を丸く（牙に見えないように）
        if (k == 3) { float sg = 0.16f * w; return 0.17f * (G(x, z, 0, 0.2f * d, sg) + 0.8f * G(x, z, 0, -0.2f * d, sg)) - 0.05f * G(x, z, 0, 0, 0.1f * w); }
        { float sg = 0.14f * w; return 0.15f * (G(x, z, 0.22f * w, 0.2f * d, sg) + G(x, z, -0.22f * w, 0.2f * d, sg) + G(x, z, 0.22f * w, -0.2f * d, sg) + 0.85f * G(x, z, -0.22f * w, -0.2f * d, sg)) - 0.07f * G(x, z, 0, 0, 0.12f * w); }
    }

    // 表面の点（u: 横 -1〜1、v: 高さ 0=歯ぐき〜1=先）。的（歯石・菌）を置く場所
    public static Vector3 Face(int k, float u, float v, float lift = 0.03f)
    {
        return new Vector3(u * A(k, v) * 0.8f, v * H[k], B(k, v) * Mathf.Sqrt(Mathf.Max(0f, 1f - 0.5f * u * u)) + lift);
    }

    public static Mesh Build(int k)
    {
        var vs = new List<Vector3>();
        var tris = new List<int>();
        float h = H[k];
        // 根元（歯ぐきの中）→ 側面 → かみ合わせの面
        var rings = new List<System.Func<float, Vector3>>();
        rings.Add(a => { var p = Sec(k, 0, a) * 0.55f; return new Vector3(p.x, ROOT, p.y); });
        for (int i = 0; i <= NV; i++) { float v = (float)i / NV; rings.Add(a => { var p = Sec(k, v, a); return new Vector3(p.x, v * h, p.y); }); }
        for (int i = 1; i < NC; i++)
        {
            float r = 1f - (float)i / NC;
            rings.Add(a => { var p = Sec(k, 1, a) * r; return new Vector3(p.x, h + Top(k, p.x, p.y, r) * (1f - Mathf.Pow(r, 6f)), p.y); });
        }
        foreach (var f in rings) for (int j = 0; j < NA; j++) vs.Add(f(j * Mathf.PI * 2f / NA));
        int center = vs.Count; vs.Add(new Vector3(0, h + Top(k, 0, 0, 0), 0));
        int bottom = vs.Count; vs.Add(new Vector3(0, ROOT - 0.05f, 0));
        int R = rings.Count;
        for (int i = 0; i < R - 1; i++)
            for (int j = 0; j < NA; j++)
            {
                int a = i * NA + j, b = i * NA + (j + 1) % NA, c = (i + 1) * NA + j, d = (i + 1) * NA + (j + 1) % NA;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
        int last = (R - 1) * NA;
        for (int j = 0; j < NA; j++) tris.AddRange(new[] { last + j, center, last + (j + 1) % NA });
        for (int j = 0; j < NA; j++) tris.AddRange(new[] { j, (j + 1) % NA, bottom });

        var m = new Mesh { name = "tooth" + k };
        m.SetVertices(vs); m.SetTriangles(tris, 0); m.RecalculateNormals();
        // 面の向きを確かめて、内向きなら裏返す
        var n = m.normals; int test = (2 + NV / 2) * NA;
        if (Vector3.Dot(n[test], new Vector3(vs[test].x, 0, vs[test].z)) < 0)
        {
            for (int t = 0; t < tris.Count; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; }
            m.SetTriangles(tris, 0); m.RecalculateNormals();
        }
        m.RecalculateBounds();
        return m;
    }

    // でこぼこの球（歯石・菌）
    public static Mesh Lump(int seed, float rough)
    {
        var rnd = new System.Random(seed);
        int NU = 18, NW = 12;
        var vs = new List<Vector3>(); var tris = new List<int>();
        var bumps = new Vector4[7];
        for (int i = 0; i < bumps.Length; i++) bumps[i] = new Vector4((float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble());
        for (int i = 0; i <= NW; i++)
        {
            float th = Mathf.PI * i / NW;
            for (int j = 0; j < NU; j++)
            {
                float ph = Mathf.PI * 2 * j / NU;
                var dir = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                float r = 0.5f;
                foreach (var b in bumps) r += rough * b.w * Mathf.Max(0, Vector3.Dot(dir, new Vector3(b.x, b.y, b.z).normalized) - 0.4f);
                vs.Add(dir * r);
            }
        }
        for (int i = 0; i < NW; i++)
            for (int j = 0; j < NU; j++)
            {
                int a = i * NU + j, b = i * NU + (j + 1) % NU, c = (i + 1) * NU + j, d = (i + 1) * NU + (j + 1) % NU;
                tris.AddRange(new[] { a, b, c, b, d, c });
            }
        var m = new Mesh { name = "lump" };
        m.SetVertices(vs); m.SetTriangles(tris, 0); m.RecalculateNormals();
        var n = m.normals;
        int t0 = (NW / 2) * NU;
        if (Vector3.Dot(n[t0], vs[t0]) < 0) { for (int t = 0; t < tris.Count; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; } m.SetTriangles(tris, 0); m.RecalculateNormals(); }
        m.RecalculateBounds();
        return m;
    }

    // 輪（照準・くちびる）
    public static Mesh Torus(float R, float r, int nu = 48, int nv = 12)
    {
        var vs = new List<Vector3>(); var tris = new List<int>();
        for (int i = 0; i < nu; i++)
        {
            float a = Mathf.PI * 2 * i / nu;
            for (int j = 0; j < nv; j++)
            {
                float b = Mathf.PI * 2 * j / nv;
                vs.Add(new Vector3((R + r * Mathf.Cos(b)) * Mathf.Cos(a), (R + r * Mathf.Cos(b)) * Mathf.Sin(a), r * Mathf.Sin(b)));
            }
        }
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nv; j++)
            {
                int a = i * nv + j, b = ((i + 1) % nu) * nv + j, c = i * nv + (j + 1) % nv, d = ((i + 1) % nu) * nv + (j + 1) % nv;
                tris.AddRange(new[] { a, b, c, b, d, c });
            }
        var m = new Mesh { name = "torus" };
        m.SetVertices(vs); m.SetTriangles(tris, 0); m.RecalculateNormals();
        var n = m.normals;
        var p0 = vs[0]; var outward = p0 - new Vector3(R, 0, 0);
        if (Vector3.Dot(n[0], outward) < 0) { for (int t = 0; t < tris.Count; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; } m.SetTriangles(tris, 0); m.RecalculateNormals(); }
        m.RecalculateBounds();
        return m;
    }

    // 歯ぐき：1列ぶんの帯（歯と歯のあいだは少し下がる＝歯間乳頭）
    public static Mesh Gum(List<float> xs, List<float> ws, float sign, System.Func<float, float> zOf, float depthBack)
    {
        // sign: 下の歯=+1（歯ぐきは下側）、上の歯=-1（歯ぐきは上側）。xs/ws は歯の中心と幅（左から順）
        var vs = new List<Vector3>(); var tris = new List<int>();
        float x0 = xs[0] - ws[0] * 0.7f, x1 = xs[xs.Count - 1] + ws[ws.Count - 1] * 0.7f;
        int NX = 160, NY = 7;
        System.Func<float, float> edge = x =>
        {
            // 歯の中央では低く、歯と歯のあいだで歯の先側へ伸びる
            float best = 9f; int bi = 0;
            for (int i = 0; i < xs.Count; i++) { float d = Mathf.Abs(x - xs[i]); if (d < best) { best = d; bi = i; } }
            float t = Mathf.Clamp01(best / (ws[bi] * 0.5f));
            return 0.06f + 0.22f * t * t;
        };
        for (int i = 0; i <= NX; i++)
        {
            float x = Mathf.Lerp(x0, x1, (float)i / NX);
            float e = edge(x), z = zOf(x);
            for (int j = 0; j <= NY; j++)
            {
                float t = (float)j / NY; // 0 = 歯ぐきのふち、1 = 奥（くちびるの裏）
                float y = Mathf.Lerp(e, -1.6f, t);     // ローカル: 歯の先方向が +
                float bulge = Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.6f)) * 0.22f;
                float zz = z - 0.22f - bulge + t * t * depthBack;
                vs.Add(new Vector3(x, -sign * -y, zz));
            }
        }
        for (int i = 0; i < NX; i++)
            for (int j = 0; j < NY; j++)
            {
                int a = i * (NY + 1) + j, b = (i + 1) * (NY + 1) + j, c = i * (NY + 1) + j + 1, d = (i + 1) * (NY + 1) + j + 1;
                tris.AddRange(new[] { a, b, c, b, d, c });
            }
        var m = new Mesh { name = "gum" };
        m.SetVertices(vs); m.SetTriangles(tris, 0); m.RecalculateNormals();
        // カメラ側（-z）を向くように
        var n = m.normals; int mid = (NX / 2) * (NY + 1) + 2;
        if (n[mid].z > 0) { for (int t = 0; t < tris.Count; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; } m.SetTriangles(tris, 0); m.RecalculateNormals(); }
        m.RecalculateBounds();
        return m;
    }
}
