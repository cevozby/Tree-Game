using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class WorldFruit : NetworkBehaviour
{
    public static readonly List<WorldFruit> All = new List<WorldFruit>();
    public NetworkVariable<byte> FruitType = new NetworkVariable<byte>(0, NP.R, NP.Srv);
    public NetworkVariable<byte> Quality = new NetworkVariable<byte>(2, NP.R, NP.Srv);
    Renderer rend; float spawnTime;

    public float BaseValue { get { return Cfg.FruitBase[FruitType.Value] * (Quality.Value == 2 ? 1f : Quality.Value == 1 ? 0.6f : 0f); } }

    public override void OnNetworkSpawn()
    {
        All.Add(this); rend = GetComponentInChildren<Renderer>(); spawnTime = Time.time;
        Quality.OnValueChanged += (a, b) => Refresh(); FruitType.OnValueChanged += (a, b) => Refresh();
        Refresh();
    }
    public override void OnNetworkDespawn() { All.Remove(this); }
    void Refresh()
    {
        if (rend == null) return;
        Color c = Cfg.FruitColor[FruitType.Value];
        if (Quality.Value == 1) c = Color.Lerp(c, new Color(.35f, .25f, .1f), 0.45f);
        if (Quality.Value == 0) c = new Color(.25f, .2f, .15f);
        rend.sharedMaterial = GameAssets.Mat(c);
        transform.localScale = Vector3.one * (FruitType.Value >= 5 ? 0.42f : 0.3f);
    }
    void OnCollisionEnter(Collision c)
    {
        if (!IsServer || !IsSpawned || Time.time - spawnTime < 0.6f) return;
        if (c.collider.GetComponentInParent<NetItem>() != null) return; // ağ/trambolin korur
        float s = c.relativeVelocity.magnitude;
        if (s > 11f) Quality.Value = 0;
        else if (s > 6f && Quality.Value > 1) Quality.Value = 1;
    }
    void FixedUpdate() { if (IsServer && IsSpawned && transform.position.y < -20f) NetworkObject.Despawn(); }
}

public class Cart : NetworkBehaviour
{
    public static readonly List<Cart> All = new List<Cart>();
    public NetworkVariable<ulong> Holder = new NetworkVariable<ulong>(ulong.MaxValue, NP.R, NP.Srv);
    Rigidbody rb; Vector3 pushDir; float pushTime;
    public Vector3 HandlePos { get { return transform.TransformPoint(new Vector3(0f, 0.95f, -1.55f)); } }
    public Vector3 BasketPos { get { return transform.TransformPoint(new Vector3(0f, 0.8f, 0.1f)); } }

    public override void OnNetworkSpawn() { All.Add(this); rb = GetComponent<Rigidbody>(); }
    public override void OnNetworkDespawn() { All.Remove(this); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void GrabServerRpc(bool grab, RpcParams p = default)
    {
        ulong id = p.Receive.SenderClientId;
        if (grab) { if (Holder.Value == ulong.MaxValue) Holder.Value = id; }
        else if (Holder.Value == id) Holder.Value = ulong.MaxValue;
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void PushServerRpc(Vector3 dir, RpcParams p = default)
    {
        if (p.Receive.SenderClientId != Holder.Value) return;
        pushDir = dir; pushTime = Time.time;
    }
    public void ServerReset(Vector3 pos)
    {
        Holder.Value = ulong.MaxValue; rb.position = pos; transform.position = pos; rb.rotation = Quaternion.identity;
        rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
    }
    void FixedUpdate()
    {
        if (!IsServer || !IsSpawned || rb == null || GameManager.I == null) return;
        if (Holder.Value != ulong.MaxValue && !NetworkManager.ConnectedClients.ContainsKey(Holder.Value)) Holder.Value = ulong.MaxValue;
        if (transform.position.y < -15f) ServerReset(new Vector3(3f, 0.7f, 15f));
        if (Holder.Value != ulong.MaxValue && Time.time - pushTime < 0.25f && pushDir.sqrMagnitude > 0.01f)
        {
            int sp = GameManager.I.UpCart.Value, st = GameManager.I.UpStrength.Value;
            Vector3 d = pushDir.normalized; d.y = 0;
            float maxSp = 2.8f * (1f + 0.15f * sp);
            Vector3 v = rb.linearVelocity;
            if (Vector3.Dot(new Vector3(v.x, 0, v.z), d) < maxSp)
                rb.AddForce(d * (420f * (1f + 0.1f * st) * (1f + 0.1f * sp)), ForceMode.Force);
            if (Vector3.Dot(transform.forward, d) > -0.3f)
                rb.AddTorque(Vector3.up * Vector3.SignedAngle(transform.forward, d, Vector3.up) * 2f, ForceMode.Force);
        }
    }
}

public class NetItem : NetworkBehaviour
{
    public static readonly List<NetItem> All = new List<NetItem>();
    public override void OnNetworkSpawn() { All.Add(this); }
    public override void OnNetworkDespawn() { All.Remove(this); }
    public static bool Covers(Vector3 p)
    {
        foreach (var n in All)
        {
            if (n == null) continue; Vector3 d = p - n.transform.position;
            if (Mathf.Abs(d.x) < 2.8f && Mathf.Abs(d.z) < 2.8f && d.y < 1.3f && d.y > -1f) return true;
        }
        return false;
    }
}

public class PulleyStation : NetworkBehaviour
{
    public static readonly List<PulleyStation> All = new List<PulleyStation>();
    public NetworkVariable<Vector3> Anchor = new NetworkVariable<Vector3>(Vector3.zero, NP.R, NP.Srv);
    public NetworkVariable<Vector3> Ground = new NetworkVariable<Vector3>(Vector3.zero, NP.R, NP.Srv);
    LineRenderer lr;

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        lr = gameObject.AddComponent<LineRenderer>(); lr.positionCount = 2; lr.startWidth = lr.endWidth = 0.07f; lr.useWorldSpace = true;
        lr.sharedMaterial = GameAssets.Mat(new Color(0.2f, 0.2f, 0.2f));
        var a = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(a.GetComponent<Collider>()); a.transform.SetParent(transform);
        a.transform.position = Anchor.Value; a.transform.localScale = Vector3.one * 0.5f; a.GetComponent<Renderer>().sharedMaterial = GameAssets.Mat(new Color(0.9f, 0.6f, 0.1f));
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(g.GetComponent<Collider>()); g.transform.SetParent(transform);
        g.transform.position = Ground.Value; g.transform.localScale = Vector3.one * 0.5f; g.GetComponent<Renderer>().sharedMaterial = GameAssets.Mat(new Color(0.9f, 0.6f, 0.1f));
    }
    public override void OnNetworkDespawn() { All.Remove(this); }
    void Update() { if (lr != null) { lr.SetPosition(0, Anchor.Value); lr.SetPosition(1, Ground.Value); } }
}

public class PlankItem : NetworkBehaviour
{
    public static readonly List<PlankItem> All = new List<PlankItem>();
    Rigidbody rb;
    public override void OnNetworkSpawn() { All.Add(this); rb = GetComponent<Rigidbody>(); rb.isKinematic = true; }
    public override void OnNetworkDespawn() { All.Remove(this); }
    void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner || rb == null) return;
        var pc = PlayerController.Local; if (pc == null) return;
        Vector3 fwd = pc.LookDir;
        rb.MovePosition(pc.ChestPos + fwd * 2.2f - Vector3.up * 0.15f);
        rb.MoveRotation(Quaternion.LookRotation(fwd));
    }
}
