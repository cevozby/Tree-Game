using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class GameManager : NetworkBehaviour
{
    public static GameManager I;
    public NetworkVariable<int> Money = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Day = new NetworkVariable<int>(1, NP.R, NP.Srv);
    public NetworkVariable<byte> Phase = new NetworkVariable<byte>(0, NP.R, NP.Srv); // 0 oyun, 1 özet
    public NetworkVariable<byte> WeatherV = new NetworkVariable<byte>(0, NP.R, NP.Srv);
    public NetworkVariable<byte> NextW = new NetworkVariable<byte>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Seed = new NetworkVariable<int>(1, NP.R, NP.Srv);
    public NetworkVariable<double> DayStart = new NetworkVariable<double>(0, NP.R, NP.Srv);
    public NetworkVariable<int> DayEarned = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> FruitSold = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Falls = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> Deaths = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<float> MaxH = new NetworkVariable<float>(0, NP.R, NP.Srv);
    public NetworkVariable<bool> SummitDone = new NetworkVariable<bool>(false, NP.R, NP.Srv);
    public NetworkVariable<int> UpStamina = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> UpStrength = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> UpBag = new NetworkVariable<int>(0, NP.R, NP.Srv);
    public NetworkVariable<int> UpCart = new NetworkVariable<int>(0, NP.R, NP.Srv);
    bool started;

    public Weather W { get { return (Weather)WeatherV.Value; } }
    public static Vector3 SpawnPos(int i) { return new Vector3(-3f + 2f * (i % 4), 1.3f, 12f); }
    public float TimeOfDay01
    {
        get
        {
            if (!IsSpawned) return 0f;
            if (Phase.Value == 1) return 1f;
            return Mathf.Clamp01((float)((NetworkManager.ServerTime.Time - DayStart.Value) / Cfg.DayLength));
        }
    }
    public Vector3 WindDir { get { return Quaternion.Euler(0, Seed.Value % 360, 0) * Vector3.forward; } }
    public float WindNow
    {
        get
        {
            if (W != Weather.Windy) return 0f;
            return 0.5f + 0.5f * Mathf.PerlinNoise(Time.time * 0.25f, (Seed.Value % 100) * 0.1f);
        }
    }
    public float MarketMult
    {
        get
        {
            float demand = 0.9f + (Mathf.Abs(Seed.Value) % 30) / 100f;
            return demand * (W == Weather.Rainy ? 1.25f : 1f);
        }
    }
    public NetworkVariable<int> UpVar(int id) { return id == 0 ? UpStamina : id == 1 ? UpStrength : id == 2 ? UpBag : UpCart; }

    void Awake() { I = this; }

    public override void OnNetworkSpawn()
    {
        if (IsServer) NetworkManager.OnClientDisconnectCallback += OnDisc;
    }
    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnDisc;
    }
    void OnDisc(ulong id) { if (RopeManager.I != null && RopeManager.I.IsSpawned) RopeManager.I.RemovePlayer(id); }

    void Update()
    {
        if (!IsServer || !IsSpawned) return;
        if (!started)
        {
            if (FruitManager.I != null && FruitManager.I.IsSpawned && RopeManager.I != null && RopeManager.I.IsSpawned)
            {
                started = true;
                NextW.Value = (byte)Random.Range(0, 3);
                WeatherV.Value = 0;
                StartDay(1);
            }
            return;
        }
        if (Phase.Value == 0 && TimeOfDay01 >= 1f) EndDay();
    }

    void StartDay(int day)
    {
        Day.Value = day;
        if (day > 1) { WeatherV.Value = NextW.Value; NextW.Value = (byte)Random.Range(0, 3); }
        Seed.Value = Random.Range(1, 1000000);
        DayStart.Value = NetworkManager.ServerTime.Time;
        Phase.Value = 0;
        DayEarned.Value = 0; FruitSold.Value = 0; Falls.Value = 0; Deaths.Value = 0; MaxH.Value = 0;
        CleanupWorld();
        FruitManager.I.Regenerate(Seed.Value, W);
        int idx = 0;
        foreach (var p in new List<PlayerController>(PlayerController.All))
        {
            var inv = p.GetComponent<PlayerInventory>(); inv.Bag.Clear();
            p.NewDayClientRpc(SpawnPos(idx++), new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { p.OwnerClientId } } });
        }
        Vector3 cp = new Vector3(3f, 0.7f, 15f);
        if (Cart.All.Count == 0)
        {
            var go = Instantiate(GameAssets.I.cartPrefab, cp, Quaternion.identity);
            go.GetComponent<NetworkObject>().Spawn();
        }
        else foreach (var c in Cart.All) c.ServerReset(cp);
        ToastAll("GÜN " + day + " başladı: " + Cfg.WeatherName(W) + " – " + Cfg.WeatherInfo(W));
    }

    void CleanupWorld()
    {
        foreach (var f in new List<WorldFruit>(WorldFruit.All)) if (f != null && f.IsSpawned) f.NetworkObject.Despawn();
        foreach (var f in new List<PulleyStation>(PulleyStation.All)) if (f != null && f.IsSpawned) f.NetworkObject.Despawn();
        foreach (var f in new List<NetItem>(NetItem.All)) if (f != null && f.IsSpawned) f.NetworkObject.Despawn();
        foreach (var f in new List<PlankItem>(PlankItem.All)) if (f != null && f.IsSpawned) f.NetworkObject.Despawn();
        RopeManager.I.ClearAll();
    }

    void EndDay()
    {
        Phase.Value = 1;
        ToastAll("Gün bitti! Güneş batıyor...");
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void NextDayServerRpc(RpcParams p = default)
    {
        if (p.Receive.SenderClientId != NetworkManager.ServerClientId) return; // sadece host
        if (Phase.Value != 1) return;
        StartDay(Day.Value + 1);
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void EndDayServerRpc(RpcParams p = default)
    {
        if (p.Receive.SenderClientId != NetworkManager.ServerClientId) return;
        if (Phase.Value == 0) EndDay();
    }

    // ---- Satış ----
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SellServerRpc(RpcParams p = default)
    {
        if (Phase.Value != 0 || SellStand.I == null) return;
        var cols = Physics.OverlapBox(SellStand.I.transform.position + Vector3.up * 1f, SellStand.I.half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        var set = new HashSet<WorldFruit>();
        foreach (var c in cols) { var f = c.GetComponentInParent<WorldFruit>(); if (f != null && f.IsSpawned) set.Add(f); }
        if (set.Count == 0) { ToastTo(p.Receive.SenderClientId, "Satış alanında meyve yok. Arabayı pembe-yeşil alana çek."); return; }
        float mult = MarketMult; int total = 0, n = 0, crushed = 0;
        foreach (var f in set)
        {
            int v = Mathf.RoundToInt(f.BaseValue * mult);
            if (v <= 0) crushed++; else n++;
            total += v; f.NetworkObject.Despawn();
        }
        Money.Value += total; DayEarned.Value += total; FruitSold.Value += n;
        ToastAll("SATIŞ: " + n + " meyve → +" + total + "$ (piyasa x" + mult.ToString("0.00") + ")" + (crushed > 0 ? ", " + crushed + " ezik meyve çöpe gitti" : ""));
    }

    // ---- Mağaza ----
    PlayerInventory InvOf(ulong id)
    {
        foreach (var p in PlayerController.All) if (p.OwnerClientId == id) return p.GetComponent<PlayerInventory>();
        return null;
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void BuyUpgradeServerRpc(int id, RpcParams p = default)
    {
        if (id < 0 || id > 3) return;
        var v = UpVar(id); ulong s = p.Receive.SenderClientId;
        if (v.Value >= Cfg.MaxLevel) { ToastTo(s, "Maksimum seviye."); return; }
        int cost = Cfg.UpCost(id, v.Value);
        if (Money.Value < cost) { ToastTo(s, "Yetersiz para."); return; }
        Money.Value -= cost; v.Value++;
        ToastAll(Cfg.UpName[id] + " yükseltildi → Sv." + v.Value);
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void BuyItemServerRpc(int id, RpcParams p = default)
    {
        if (id < 0 || id > 5) return;
        ulong s = p.Receive.SenderClientId; var inv = InvOf(s); if (inv == null) return;
        int cost = Cfg.ItemCost[id];
        if (Money.Value < cost) { ToastTo(s, "Yetersiz para."); return; }
        switch (id)
        {
            case 0: if (inv.Spikes.Value) { ToastTo(s, "Zaten var."); return; } inv.Spikes.Value = true; break;
            case 1: if (inv.Pulleys.Value >= 3) { ToastTo(s, "En fazla 3 taşınır."); return; } inv.Pulleys.Value++; break;
            case 2: if (inv.Nets.Value >= 3) { ToastTo(s, "En fazla 3 taşınır."); return; } inv.Nets.Value++; break;
            case 3: if (inv.Planks.Value >= 2) { ToastTo(s, "En fazla 2 taşınır."); return; } inv.Planks.Value++; break;
            case 4: if (inv.Drinks.Value >= 5) { ToastTo(s, "En fazla 5 taşınır."); return; } inv.Drinks.Value++; break;
            case 5: if (inv.Gloves.Value) { ToastTo(s, "Zaten var."); return; } inv.Gloves.Value = true; break;
        }
        Money.Value -= cost;
        ToastTo(s, Cfg.ItemName[id] + " satın alındı.");
    }

    // ---- İstatistik ----
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)] public void ReportFallServerRpc(float h) { Falls.Value++; }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)] public void ReportHeightServerRpc(float y) { if (y > MaxH.Value) MaxH.Value = y; }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ReportDeathServerRpc(ulong who)
    {
        Deaths.Value++; ToastAll("Oyuncu " + (who + 1) + " düştü! Meyveleri ezildi. Arkadaşları kaldırabilir (E basılı tut).");
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SummitServerRpc()
    {
        if (SummitDone.Value) return;
        SummitDone.Value = true; Money.Value += 2500;
        ToastAll("*** ZİRVEYE ULAŞTINIZ! +2500$ bonus ***");
    }

    // ---- Mesajlar ----
    public void ToastAll(string m) { ToastClientRpc(m); }
    [ClientRpc] void ToastClientRpc(string m) { GameUI.Toast(m); }
    public void ToastTo(ulong id, string m) { ToastOneClientRpc(m, new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { id } } }); }
    [ClientRpc] void ToastOneClientRpc(string m, ClientRpcParams cp = default) { GameUI.Toast(m); }
}
