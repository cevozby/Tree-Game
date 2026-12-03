using Unity.Netcode;
using UnityEngine;

public struct BagEntry : INetworkSerializeByMemcpy, System.IEquatable<BagEntry>
{
    public byte type; public byte quality; // 0 ezik, 1 çürük, 2 taze
    public bool Equals(BagEntry o) { return type == o.type && quality == o.quality; }
}

public class PlayerInventory : NetworkBehaviour
{
    public NetworkList<BagEntry> Bag;
    public NetworkVariable<bool> Spikes = new NetworkVariable<bool>(false, NP.R, NP.Srv);
    public NetworkVariable<bool> Gloves = new NetworkVariable<bool>(false, NP.R, NP.Srv);
    public NetworkVariable<int> Pulleys = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Nets = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Planks = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Drinks = new NetworkVariable<int>(0, NP.R, NP.Srv);

    void Awake() { Bag = new NetworkList<BagEntry>(); }
    public int Capacity { get { return 4 + 2 * (GameManager.I != null ? GameManager.I.UpBag.Value : 0); } }
    public bool Full { get { return Bag.Count >= Capacity; } }
    public bool AddFruit(byte t, byte q) { if (!IsServer || Full) return false; Bag.Add(new BagEntry { type = t, quality = q }); return true; }

    [ServerRpc] public void CrushBagServerRpc()
    {
        for (int i = 0; i < Bag.Count; i++) { var e = Bag[i]; e.quality = 0; Bag[i] = e; }
    }
    [ServerRpc] public void DiscardCrushedServerRpc()
    {
        for (int i = Bag.Count - 1; i >= 0; i--) if (Bag[i].quality == 0) Bag.RemoveAt(i);
    }

    WorldFruit SpawnFruit(byte t, byte q, Vector3 pos, Vector3 vel)
    {
        var go = Instantiate(GameAssets.I.fruitPrefab, pos, Random.rotation);
        var f = go.GetComponent<WorldFruit>(); f.FruitType.Value = t; f.Quality.Value = q;
        go.GetComponent<Rigidbody>().linearVelocity = vel;
        go.GetComponent<NetworkObject>().Spawn();
        return f;
    }

    [ServerRpc] public void DepositServerRpc(NetworkObjectReference cartRef)
    {
        NetworkObject no; if (!cartRef.TryGet(out no)) return;
        var cart = no.GetComponent<Cart>(); if (cart == null) return;
        if (Vector3.Distance(transform.position, cart.BasketPos) > 7f) return;
        for (int i = 0; i < Bag.Count; i++)
            SpawnFruit(Bag[i].type, Bag[i].quality, cart.BasketPos + new Vector3(Random.Range(-.3f, .3f), 0.5f + 0.25f * i, Random.Range(-.4f, .4f)), Vector3.zero);
        Bag.Clear();
    }
    [ServerRpc] public void ThrowServerRpc(Vector3 pos, Vector3 vel)
    {
        if (Bag.Count == 0) return;
        var e = Bag[Bag.Count - 1]; Bag.RemoveAt(Bag.Count - 1);
        SpawnFruit(e.type, e.quality, pos, vel);
    }
    [ServerRpc] public void PickupWorldFruitServerRpc(NetworkObjectReference r)
    {
        NetworkObject no; if (!r.TryGet(out no)) return;
        var f = no.GetComponent<WorldFruit>(); if (f == null || Full) return;
        if (Vector3.Distance(transform.position, f.transform.position) > 5f) return;
        AddFruit(f.FruitType.Value, f.Quality.Value); no.Despawn();
    }
}
