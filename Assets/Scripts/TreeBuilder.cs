using System.Collections.Generic;
using UnityEngine;

public class FruitSpot { public Vector3 pos; public float h; public bool tip; }

public class ClimbSurface : MonoBehaviour
{
    public bool isBranch; public Vector3 a, b; public float tipA, tipB;
    public float Difficulty(Vector3 p)
    {
        float h = Mathf.Clamp01(p.y / Cfg.TreeHeight);
        float d = 1f + 2.4f * Mathf.Pow(h, 1.15f);
        if (isBranch)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
            float tip = Mathf.Lerp(tipA, tipB, t);
            d += 1.6f * tip * tip + 0.4f * tip;
        }
        return d;
    }
}

public class SellStand : MonoBehaviour
{
    public static SellStand I; public Vector3 half = new Vector3(2f, 1f, 2f);
    void Awake() { I = this; }
}
public class ShopStand : MonoBehaviour { public static ShopStand I; void Awake() { I = this; } }

public class SummitFlag : MonoBehaviour
{
    void OnTriggerEnter(Collider c)
    {
        var pc = c.GetComponentInParent<PlayerController>();
        if (pc != null && pc.IsOwner && GameManager.I != null) GameManager.I.SummitServerRpc();
    }
}

public static class TubeMesh
{
    public static Mesh Make(Vector3 p0, Vector3 p1, float r0, float r1, int sides)
    {
        Vector3 axis = (p1 - p0).normalized;
        Vector3 up = Mathf.Abs(axis.y) > 0.95f ? Vector3.right : Vector3.up;
        Vector3 u = Vector3.Cross(axis, up).normalized, v = Vector3.Cross(axis, u);
        int n = sides + 1;
        var verts = new Vector3[n * 2]; var norms = new Vector3[n * 2]; var uvs = new Vector2[n * 2];
        var tris = new int[sides * 6];
        for (int i = 0; i <= sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            Vector3 d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
            verts[i] = p0 + d * r0; verts[i + n] = p1 + d * r1;
            norms[i] = d; norms[i + n] = d;
            uvs[i] = new Vector2(i / (float)sides, 0); uvs[i + n] = new Vector2(i / (float)sides, 1);
        }
        for (int i = 0; i < sides; i++)
        {
            int a = i, b = i + 1, c = i + n, d = i + n + 1;
            tris[i * 6] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = c;
            tris[i * 6 + 3] = b; tris[i * 6 + 4] = d; tris[i * 6 + 5] = c;
        }
        var m = new Mesh { vertices = verts, normals = norms, uv = uvs, triangles = tris };
        m.RecalculateBounds();
        return m;
    }
}

public class TreeBuilder : MonoBehaviour
{
    public static TreeBuilder I;
    public readonly List<FruitSpot> Spots = new List<FruitSpot>();
    Transform root; Vector3[] tc; float[] tr; const int TS = 26;
    static readonly Color Bark = new Color(0.36f, 0.24f, 0.14f);

    void Awake() { I = this; Build(); }

    public Vector3 TrunkCenter(float y)
    {
        float f = Mathf.Clamp01(y / Cfg.TreeHeight) * TS; int i = Mathf.Min((int)f, TS - 1);
        return Vector3.Lerp(tc[i], tc[i + 1], f - i);
    }
    public float TrunkRadius(float y)
    {
        float f = Mathf.Clamp01(y / Cfg.TreeHeight) * TS; int i = Mathf.Min((int)f, TS - 1);
        return Mathf.Lerp(tr[i], tr[i + 1], f - i);
    }

    GameObject Cube(string n, Vector3 pos, Vector3 scale, Color c, Quaternion? rot = null)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.transform.SetParent(root, false);
        g.transform.position = pos; g.transform.localScale = scale; if (rot.HasValue) g.transform.rotation = rot.Value;
        g.GetComponent<Renderer>().sharedMaterial = GameAssets.Mat(c); return g;
    }
    void Ramp(Vector3 from, Vector3 to, float width, Color c)
    {
        Vector3 d = to - from;
        var g = Cube("Ramp", Vector3.zero, new Vector3(width, 0.5f, d.magnitude), c, Quaternion.LookRotation(d));
        g.transform.position = (from + to) / 2f - g.transform.up * 0.25f;
    }
    GameObject Blob(Vector3 pos, float s, Color c)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.transform.SetParent(root, false);
        Destroy(g.GetComponent<Collider>()); g.transform.position = pos; g.transform.localScale = Vector3.one * s;
        g.GetComponent<Renderer>().sharedMaterial = GameAssets.Mat(c); return g;
    }

    void Seg(Vector3 a, Vector3 b, float ra, float rb, bool branch, float ta, float tb)
    {
        var go = new GameObject("seg"); go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = TubeMesh.Make(a, b, ra, rb, 10);
        go.AddComponent<MeshRenderer>().sharedMaterial = GameAssets.Mat(Bark);
        var cg = new GameObject("col"); cg.transform.SetParent(go.transform, false);
        cg.transform.position = (a + b) / 2f; cg.transform.rotation = Quaternion.LookRotation(b - a);
        var cap = cg.AddComponent<CapsuleCollider>(); cap.direction = 2; cap.radius = (ra + rb) / 2f;
        cap.height = (b - a).magnitude + cap.radius * 0.8f;
        var cs = cg.AddComponent<ClimbSurface>(); cs.isBranch = branch; cs.a = a; cs.b = b; cs.tipA = ta; cs.tipB = tb;
    }

    void Label(Vector3 p, string t) { var g = new GameObject("Label"); g.transform.SetParent(root, false); g.transform.position = p; g.AddComponent<WorldLabel>().text = t; }

    void Build()
    {
        root = new GameObject("TreeWorld").transform;
        var rng = new Rng(1337);
        float H = Cfg.TreeHeight;

        Cube("Ground", new Vector3(0, -0.5f, 0), new Vector3(500, 1, 500), new Color(0.3f, 0.5f, 0.22f));

        // Gövde
        tc = new Vector3[TS + 1]; tr = new float[TS + 1];
        for (int i = 0; i <= TS; i++)
        {
            float y = H * i / TS, k = y / H;
            tc[i] = new Vector3(Mathf.Sin(y * 0.11f) * 0.7f * k, y, Mathf.Cos(y * 0.09f) * 0.7f * k);
            tr[i] = Mathf.Lerp(3.3f, 0.8f, Mathf.Pow(i / (float)TS, 0.8f));
        }
        for (int i = 0; i < TS; i++) Seg(tc[i], tc[i + 1], tr[i], tr[i + 1], false, 0, 0);

        // Dallar
        int NB = 32;
        for (int b = 0; b < NB; b++)
        {
            float u = b / (float)(NB - 1), h01 = Mathf.Pow(u, 0.85f);
            float y = Mathf.Lerp(5f, 62f, h01) + rng.Range(-1f, 1f);
            float ang = b * 2.399963f + rng.Range(-0.3f, 0.3f);
            float len = Mathf.Lerp(13f, 5.5f, h01) + rng.Range(-1.5f, 1.5f);
            float rad0 = Mathf.Lerp(0.95f, 0.38f, h01);
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            Vector3 perp = Vector3.Cross(dir, Vector3.up);
            Vector3 p = TrunkCenter(y) + dir * (TrunkRadius(y) * 0.6f);
            float climb = rng.Range(0.10f, 0.30f);
            int ns = 5; var pts = new Vector3[ns + 1]; pts[0] = p;
            for (int s = 0; s < ns; s++)
            {
                Vector3 d = (dir + Vector3.up * (climb + s * 0.06f) + perp * rng.Range(-0.12f, 0.12f)).normalized;
                Vector3 q = p + d * (len / ns);
                float t0 = s / (float)ns, t1 = (s + 1) / (float)ns;
                Seg(p, q, Mathf.Lerp(rad0, 0.2f, t0), Mathf.Lerp(rad0, 0.2f, t1), true, t0, t1);
                pts[s + 1] = q; p = q;
            }
            int count = 4 + (h01 > 0.25f ? 1 : 0);
            for (int k = 0; k < count; k++)
            {
                float t = (k == count - 1) ? 1f : Mathf.Lerp(0.3f, 0.92f, k / (float)(count - 1));
                float f = t * ns; int si = Mathf.Min((int)f, ns - 1);
                Vector3 pt = Vector3.Lerp(pts[si], pts[si + 1], f - si);
                float rr = Mathf.Lerp(rad0, 0.2f, t);
                Vector3 pos = pt + Vector3.down * (rr + 0.45f) + perp * rng.Range(-0.5f, 0.5f);
                Spots.Add(new FruitSpot { pos = pos, h = pos.y / H, tip = (k == count - 1) });
            }
            Color lc = new Color(0.15f + rng.Range(0, 0.1f), 0.45f + rng.Range(0, 0.2f), 0.15f);
            for (int l = 0; l < 3; l++)
                Blob(pts[Mathf.Min(ns, 2 + l)] + Vector3.up * 1.3f + perp * rng.Range(-1, 1), rng.Range(3f, 5f), lc);
        }
        for (int i = 0; i < 6; i++)
            Blob(tc[TS] + new Vector3(rng.Range(-2.5f, 2.5f), rng.Range(-3f, 1.5f), rng.Range(-2.5f, 2.5f)), rng.Range(5f, 8f), new Color(0.18f, 0.55f, 0.2f));

        // Zirve bayrağı
        Vector3 top = tc[TS] + Vector3.up * 0.8f;
        Cube("Pole", top + Vector3.up * 1.5f, new Vector3(0.12f, 3f, 0.12f), Color.white);
        Cube("Flag", top + new Vector3(0.6f, 2.6f, 0), new Vector3(1.2f, 0.7f, 0.05f), new Color(0.95f, 0.2f, 0.2f));
        var sf = new GameObject("Summit"); sf.transform.SetParent(root, false); sf.transform.position = top + Vector3.up * 1.2f;
        var sc = sf.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.radius = 1.8f; sf.AddComponent<SummitFlag>();
        Label(top + Vector3.up * 4f, "ZİRVE!");

        // Kamp
        Label(new Vector3(0, 3f, 15f), "KAMP – Meyve arabası burada");
        Label(new Vector3(0, 4f, 3f), "Dev Ağaç – sol/sağ tıkla sırayla tırman");

        // Market yolu: rampalar, tümsekler, platform
        Color path = new Color(0.55f, 0.45f, 0.3f);
        Ramp(new Vector3(0, 0, 24), new Vector3(0, 3.5f, 44), 7f, path);
        Cube("Plateau", new Vector3(0, 3.25f, 49), new Vector3(7, 0.5f, 10), path);
        Cube("Bump1", new Vector3(0, 3.55f, 46.5f), new Vector3(7, 0.3f, 0.6f), new Color(0.4f, 0.3f, 0.2f));
        Cube("Bump2", new Vector3(0, 3.55f, 50.5f), new Vector3(7, 0.3f, 0.6f), new Color(0.4f, 0.3f, 0.2f));
        Cube("Bump3", new Vector3(0, 3.55f, 52.2f), new Vector3(7, 0.3f, 0.6f), new Color(0.4f, 0.3f, 0.2f));
        Ramp(new Vector3(0, 3.5f, 54), new Vector3(0, 6.5f, 64), 7f, path);
        Cube("Market", new Vector3(0, 6.25f, 73), new Vector3(14, 0.5f, 18), new Color(0.6f, 0.55f, 0.45f));
        Label(new Vector3(0, 3f, 26f), "MARKET → (rampa, dikkat!)");

        var pad = Cube("SellPad", new Vector3(-3f, 6.55f, 70), new Vector3(4f, 0.1f, 4f), new Color(0.2f, 0.7f, 0.3f));
        Destroy(pad.GetComponent<Collider>());
        pad.AddComponent<SellStand>().half = new Vector3(2f, 1.2f, 2f);
        Label(new Vector3(-3f, 9f, 70), "SATIŞ NOKTASI – arabayı buraya çek, [E] ile sat");
        var shop = Cube("Shop", new Vector3(4f, 7.4f, 73f), new Vector3(3f, 1.8f, 1.2f), new Color(0.7f, 0.3f, 0.2f));
        shop.AddComponent<ShopStand>();
        Label(new Vector3(4f, 9.8f, 73f), "DÜKKAN – [E]");
    }
}
