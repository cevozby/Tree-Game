using Unity.Netcode;
using UnityEngine;

public class FruitManager : NetworkBehaviour
{
    public static FruitManager I;
    public NetworkList<byte> Spots;
    GameObject[] vis; Light[] lights;

    void Awake() { I = this; Spots = new NetworkList<byte>(); }

    public override void OnNetworkSpawn()
    {
        var tb = TreeBuilder.I; int n = tb.Spots.Count;
        vis = new GameObject[n]; lights = new Light[n];
        for (int i = 0; i < n; i++)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.name = "Fruit" + i;
            Destroy(g.GetComponent<Collider>()); g.transform.position = tb.Spots[i].pos; g.SetActive(false); vis[i] = g;
        }
        Spots.OnListChanged += e => { if (e.Index >= 0 && e.Index < n) Refresh(e.Index); else RefreshAll(); };
        RefreshAll();
    }

    void RefreshAll() { if (vis == null) return; for (int i = 0; i < vis.Length; i++) Refresh(i); }
    void Refresh(int i)
    {
        if (vis == null || i >= vis.Length) return;
        byte v = i < Spots.Count ? Spots[i] : (byte)255;
        bool on = v != 255; vis[i].SetActive(on); if (!on) return;
        vis[i].GetComponent<Renderer>().sharedMaterial = GameAssets.Mat(Cfg.FruitColor[v]);
        vis[i].transform.localScale = Vector3.one * (v >= 5 ? 0.55f : 0.32f);
        if (v >= 5)
        {
            if (lights[i] == null) { var l = vis[i].AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.intensity = 2.5f; lights[i] = l; }
            lights[i].color = Cfg.FruitColor[v];
        }
    }

    public bool NearestSpot(Vector3 p, float range, out int idx, out float dist)
    {
        idx = -1; dist = range;
        var tb = TreeBuilder.I;
        for (int i = 0; i < Spots.Count && i < tb.Spots.Count; i++)
        {
            if (Spots[i] == 255) continue;
            float d = Vector3.Distance(p, tb.Spots[i].pos);
            if (d < dist) { dist = d; idx = i; }
        }
        return idx >= 0;
    }

    public void Regenerate(int seed, Weather w)
    {
        var tb = TreeBuilder.I; var rnd = new System.Random(seed); int n = tb.Spots.Count;
        while (Spots.Count < n) Spots.Add(255);
        float density = 0.5f + (w == Weather.Windy ? 0.2f : 0f);
        for (int i = 0; i < n; i++)
        {
            byte v = 255;
            if (rnd.NextDouble() < density)
            {
                int tier = Mathf.Clamp(Mathf.FloorToInt(tb.Spots[i].h * 5f), 0, 4);
                double r = rnd.NextDouble(); if (r < 0.2) tier++; else if (r > 0.85) tier--;
                v = (byte)Mathf.Clamp(tier, 0, 4);
            }
            Spots[i] = v;
        }
        // Eşsiz meyveler: sadece uzak dal uçlarında
        if (rnd.NextDouble() < 0.6) PlaceUnique(rnd, 5, 0.4f);
        if (w == Weather.Rainy) { PlaceUnique(rnd, 6, 0.7f); PlaceUnique(rnd, 6, 0.7f); }
    }
    void PlaceUnique(System.Random rnd, byte type, float minH)
    {
        var tb = TreeBuilder.I; int tries = 200;
        while (tries-- > 0)
        {
            int i = rnd.Next(tb.Spots.Count);
            if (tb.Spots[i].tip && tb.Spots[i].h > minH) { Spots[i] = type; return; }
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void CollectServerRpc(int spot, RpcParams p = default)
    {
        ulong s = p.Receive.SenderClientId;
        if (spot < 0 || spot >= Spots.Count || Spots[spot] == 255) return;
        if (GameManager.I.Phase.Value != 0) return;
        PlayerController pc = null;
        foreach (var c in PlayerController.All) if (c.OwnerClientId == s) pc = c;
        if (pc == null) return;
        if (Vector3.Distance(pc.ChestPos, TreeBuilder.I.Spots[spot].pos) > 5f) return;
        var inv = pc.GetComponent<PlayerInventory>();
        if (inv.Full) { GameManager.I.ToastTo(s, "Çanta dolu! Arabaya boşalt (G)."); return; }
        byte type = Spots[spot];
        inv.AddFruit(type, 2); Spots[spot] = 255;
        if (type >= 5) GameManager.I.ToastAll(Cfg.FruitNames[type] + " toplandı!!");
    }
}
