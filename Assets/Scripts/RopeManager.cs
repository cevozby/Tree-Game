using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public struct RopePair : INetworkSerializeByMemcpy, System.IEquatable<RopePair>
{
    public ulong a, b;
    public bool Equals(RopePair o) { return a == o.a && b == o.b; }
}

public class RopeManager : NetworkBehaviour
{
    public static RopeManager I;
    public NetworkList<RopePair> Pairs;
    public const float RopeLen = 7f;
    readonly List<LineRenderer> lines = new List<LineRenderer>();
    static readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake() { I = this; Pairs = new NetworkList<RopePair>(); }

    int CountFor(ulong id) { int c = 0; for (int i = 0; i < Pairs.Count; i++) if (Pairs[i].a == id || Pairs[i].b == id) c++; return c; }
    public bool IsRoped(ulong me, ulong other)
    {
        for (int i = 0; i < Pairs.Count; i++) if ((Pairs[i].a == me && Pairs[i].b == other) || (Pairs[i].a == other && Pairs[i].b == me)) return true;
        return false;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ToggleServerRpc(ulong other, RpcParams p = default)
    {
        ulong me = p.Receive.SenderClientId; if (me == other) return;
        for (int i = 0; i < Pairs.Count; i++)
            if ((Pairs[i].a == me && Pairs[i].b == other) || (Pairs[i].a == other && Pairs[i].b == me))
            { Pairs.RemoveAt(i); GameManager.I.ToastTo(me, "İp çözüldü."); return; }
        if (CountFor(me) >= 2 || CountFor(other) >= 2) { GameManager.I.ToastTo(me, "Bir oyuncuya en fazla 2 ip bağlanabilir."); return; }
        Pairs.Add(new RopePair { a = me, b = other });
        GameManager.I.ToastAll("Oyuncu " + (me + 1) + " ve Oyuncu " + (other + 1) + " iple bağlandı.");
    }
    public void RemovePlayer(ulong id) { for (int i = Pairs.Count - 1; i >= 0; i--) if (Pairs[i].a == id || Pairs[i].b == id) Pairs.RemoveAt(i); }
    public void ClearAll() { Pairs.Clear(); }

    static PlayerController Find(ulong id) { foreach (var p in PlayerController.All) if (p.OwnerClientId == id) return p; return null; }

    // a -> b arasında ağaca takılan nokta (varsa)
    public static bool Snag(Vector3 a, Vector3 b, out Vector3 sp)
    {
        sp = Vector3.zero; Vector3 d = b - a; float dist = d.magnitude; if (dist < 0.5f) return false;
        int n = Physics.RaycastNonAlloc(a, d / dist, hits, dist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; bool found = false;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].distance < 0.35f || hits[i].distance > dist - 0.35f) continue;
            if (hits[i].collider.GetComponent<ClimbSurface>() == null) continue;
            if (hits[i].distance < best) { best = hits[i].distance; sp = hits[i].point + hits[i].normal * 0.2f; found = true; }
        }
        return found;
    }

    void FixedUpdate()
    {
        var me = PlayerController.Local; if (me == null || !me.IsSpawned) return;
        me.ropeStrain = 0f;
        if (!IsSpawned) return;
        for (int i = 0; i < Pairs.Count; i++)
        {
            ulong oid; if (Pairs[i].a == me.OwnerClientId) oid = Pairs[i].b; else if (Pairs[i].b == me.OwnerClientId) oid = Pairs[i].a; else continue;
            var o = Find(oid); if (o == null) continue;
            Vector3 mp = me.ChestPos, op = o.ChestPos, sp;
            bool snag = Snag(mp, op, out sp);
            Vector3 target = snag ? sp : op;
            float path = snag ? Vector3.Distance(mp, sp) + Vector3.Distance(sp, op) : Vector3.Distance(mp, op);
            Vector3 dir = (target - mp).normalized;
            float str = 1f + 0.12f * (GameManager.I != null ? GameManager.I.UpStrength.Value : 0);
            float excess = path - RopeLen;
            if (excess > 0f)
            {
                Vector3 ov = o.GetComponent<NetSync>().EstVel;
                float along = Vector3.Dot(me.rb.linearVelocity - ov, dir);
                float acc = Mathf.Clamp(excess * 35f - along * 6f, 0f, 150f);
                me.ropeStrain += acc;
                if (me.Current != PlayerController.St.Grip && me.Current != PlayerController.St.Ride)
                    me.rb.AddForce(dir * acc, ForceMode.Acceleration);
            }
            if (o.Reeling.Value && Vector3.Distance(mp, op) > 2f)
            {
                float reel = 14f * str;
                me.ropeStrain += reel * 3f;
                if (me.Current != PlayerController.St.Grip && me.Current != PlayerController.St.Ride)
                    me.rb.AddForce(dir * reel, ForceMode.Acceleration);
            }
        }
    }

    void Update()
    {
        if (!IsSpawned) return;
        int used = 0;
        for (int i = 0; i < Pairs.Count; i++)
        {
            var a = Find(Pairs[i].a); var b = Find(Pairs[i].b); if (a == null || b == null) continue;
            if (used >= lines.Count)
            {
                var go = new GameObject("Rope"); var lr = go.AddComponent<LineRenderer>(); lr.startWidth = lr.endWidth = 0.07f; lr.useWorldSpace = true;
                lr.sharedMaterial = GameAssets.Mat(new Color(0.6f, 0.45f, 0.2f)); lines.Add(lr);
            }
            var l = lines[used++]; l.gameObject.SetActive(true);
            Vector3 pa = a.ChestPos, pb = b.ChestPos, sp;
            if (Snag(pa, pb, out sp)) { l.positionCount = 3; l.SetPosition(0, pa); l.SetPosition(1, sp); l.SetPosition(2, pb); }
            else
            {
                float dist = Vector3.Distance(pa, pb); float sag = Mathf.Max(0f, RopeLen - dist) * 0.35f; int n = 8;
                l.positionCount = n + 1;
                for (int k = 0; k <= n; k++) { float t = k / (float)n; l.SetPosition(k, Vector3.Lerp(pa, pb, t) + Vector3.down * sag * 4f * t * (1f - t)); }
            }
        }
        for (int i = used; i < lines.Count; i++) lines[i].gameObject.SetActive(false);
    }
}
