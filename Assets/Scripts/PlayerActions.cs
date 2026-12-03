using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerActions : NetworkBehaviour
{
    PlayerController pc; PlayerInventory inv;
    public string Prompt = ""; public float HoldProgress;
    Cart heldCart; float grabTime, pushTimer, shoveCd, pullTimer, hold; int lastKey = -1; bool needRelease;
    public bool HoldingCart { get { return heldCart != null; } }
    public bool HoldingPlank { get { return MyPlank() != null; } }

    void Awake() { pc = GetComponent<PlayerController>(); inv = GetComponent<PlayerInventory>(); }

    PlankItem MyPlank() { foreach (var p in PlankItem.All) if (p != null && p.OwnerClientId == OwnerClientId) return p; return null; }
    public void ResetLocal()
    {
        if (heldCart != null && heldCart.IsSpawned) heldCart.GrabServerRpc(false);
        heldCart = null; pc.Reeling.Value = false;
        if (MyPlank() != null) PlankServerRpc(false);
    }
    static PlayerController Find(ulong id) { foreach (var p in PlayerController.All) if (p.OwnerClientId == id) return p; return null; }
    PlayerController NearestOther(float range, bool inFront)
    {
        PlayerController best = null; float bd = range;
        foreach (var o in PlayerController.All)
        {
            if (o == pc || o.Current == PlayerController.St.Dead) continue;
            Vector3 d = o.ChestPos - pc.ChestPos; float dist = d.magnitude;
            if (inFront) { Vector3 f = pc.LookDir; f.y = 0; Vector3 dd = d; dd.y = 0; if (Vector3.Dot(f.normalized, dd.normalized) < 0.3f) continue; }
            if (dist < bd) { bd = dist; best = o; }
        }
        return best;
    }

    struct Cand { public float score; public int kind, id; public string label; public float hold; public Object obj; public bool valid; }

    void Update()
    {
        if (!IsSpawned || !IsOwner) return;
        var k = Keyboard.current; if (k == null) return;
        float dt = Time.deltaTime;
        bool play = GameManager.I != null && GameManager.I.Phase.Value == 0 && !GameUI.Blocking;
        var st = pc.Current;
        bool canAct = play && (st == PlayerController.St.Free || st == PlayerController.St.Grip);
        Prompt = ""; 
        if (!canAct) { HoldProgress = 0; if (st == PlayerController.St.Dead || st == PlayerController.St.Stunned) ReleaseCartLocal(); pc.Reeling.Value = false; return; }
        Vector3 me = pc.ChestPos;

        // ---- Etkileşim adayları ----
        Cand best = new Cand { score = 999f };
        int si; float sd;
        if (FruitManager.I != null && FruitManager.I.IsSpawned && FruitManager.I.NearestSpot(me, 3.2f, out si, out sd))
        {
            byte t = FruitManager.I.Spots[si]; float h = Cfg.FruitPick[t] * (inv.Gloves.Value ? 0.7f : 1f);
            Consider(ref best, new Cand { score = sd, kind = 0, id = si, hold = h, valid = true, label = "[E basılı] " + Cfg.FruitNames[t] + " topla (" + Cfg.FruitBase[t] + "$)" + (inv.Full ? " – ÇANTA DOLU" : "") });
        }
        foreach (var o in PlayerController.All)
            if (o != pc && o.Current == PlayerController.St.Dead && Vector3.Distance(o.rb.position, pc.rb.position) < 2.8f)
                Consider(ref best, new Cand { score = Vector3.Distance(o.rb.position, pc.rb.position) - 1f, kind = 1, id = (int)o.OwnerClientId, hold = Cfg.ReviveHold, valid = true, label = "[E basılı] Arkadaşını kaldır" });
        foreach (var c in Cart.All)
        {
            float d = Vector3.Distance(c.HandlePos, pc.rb.position);
            if (heldCart == c) Consider(ref best, new Cand { score = 0.5f, kind = 2, obj = c, valid = true, label = "[E] Arabayı bırak   [G] çantayı arabaya boşalt" });
            else if (d < 2.5f && heldCart == null) Consider(ref best, new Cand { score = d, kind = 2, obj = c, valid = true, label = "[E] Arabayı tut   [G] çantayı boşalt" });
        }
        if (SellStand.I != null && Vector3.Distance(SellStand.I.transform.position, pc.rb.position) < 5f)
            Consider(ref best, new Cand { score = Vector3.Distance(SellStand.I.transform.position, pc.rb.position), kind = 3, valid = true, label = "[E] Satış alanındaki meyveleri sat" });
        if (ShopStand.I != null && Vector3.Distance(ShopStand.I.transform.position, pc.rb.position) < 4.5f)
            Consider(ref best, new Cand { score = Vector3.Distance(ShopStand.I.transform.position, pc.rb.position), kind = 4, valid = true, label = "[E] Dükkanı aç" });
        foreach (var p in PulleyStation.All)
        {
            if (p == null) continue;
            float d = Mathf.Min(Vector3.Distance(me, p.Anchor.Value), Vector3.Distance(pc.rb.position, p.Ground.Value));
            if (d < 3f) Consider(ref best, new Cand { score = d, kind = 5, obj = p, valid = true, label = "[E] Makara ile git" });
        }
        foreach (var f in WorldFruit.All)
        {
            if (f == null) continue; float d = Vector3.Distance(me, f.transform.position);
            if (d < 2.2f && !inv.Full) Consider(ref best, new Cand { score = d + 0.5f, kind = 6, obj = f, valid = true, label = "[E] " + Cfg.FruitNames[f.FruitType.Value] + (f.Quality.Value == 0 ? " (ezik)" : "") + " al" });
        }

        bool down = k.eKey.isPressed, pressed = k.eKey.wasPressedThisFrame;
        if (!down) needRelease = false;
        if (best.valid)
        {
            Prompt = best.label; int key = best.kind * 10000 + best.id;
            if (best.hold > 0f)
            {
                if (down && !needRelease && key == lastKey) { hold += dt; HoldProgress = Mathf.Clamp01(hold / best.hold); if (hold >= best.hold) { Execute(best); hold = 0; HoldProgress = 0; needRelease = true; } }
                else { hold = 0; HoldProgress = 0; }
            }
            else { HoldProgress = 0; if (pressed) Execute(best); }
            lastKey = key;
        }
        else { hold = 0; HoldProgress = 0; lastKey = -1; }

        // ---- Diğer tuşlar ----
        if (k.gKey.wasPressedThisFrame && inv.Bag.Count > 0)
            foreach (var c in Cart.All) if (Vector3.Distance(c.BasketPos, pc.rb.position) < 5f) { inv.DepositServerRpc(c.NetworkObject); break; }
        if (k.xKey.wasPressedThisFrame) inv.DiscardCrushedServerRpc();
        if (k.qKey.wasPressedThisFrame && inv.Bag.Count > 0) inv.ThrowServerRpc(me + pc.LookDir * 0.8f, pc.LookDir * 5f + pc.rb.linearVelocity * 0.5f);
        shoveCd -= dt;
        if (k.fKey.wasPressedThisFrame && shoveCd <= 0f)
        {
            var o = NearestOther(2.8f, true);
            if (o != null) { Vector3 d = o.rb.position - pc.rb.position; d.y = 0; ShoveServerRpc(o.OwnerClientId, d.normalized + Vector3.up * 0.25f); shoveCd = 0.7f; }
        }
        if (k.vKey.isPressed)
        {
            pullTimer -= dt; var o = NearestOther(8f, false);
            if (o != null && pullTimer <= 0f) { PullServerRpc(o.OwnerClientId); pullTimer = 0.15f; pc.stamina -= 0.6f; }
        }
        if (k.rKey.wasPressedThisFrame) { var o = NearestOther(8f, false); if (o != null) RopeManager.I.ToggleServerRpc(o.OwnerClientId); }
        bool reel = k.zKey.isPressed && pc.stamina > 2f;
        if (pc.Reeling.Value != reel) pc.Reeling.Value = reel;
        if (reel) pc.stamina -= 5f * dt;
        if (HoldingPlank) pc.stamina -= 3f * dt;

        if (k.digit1Key.wasPressedThisFrame)
        {
            if (inv.Pulleys.Value <= 0) GameUI.Toast("Makaran yok (dükkandan al).");
            else if (me.y < 3f) GameUI.Toast("Makarayı ağaçta daha yukarıda kur.");
            else SpawnPulleyServerRpc(me);
        }
        if (k.digit2Key.wasPressedThisFrame)
        {
            if (inv.Nets.Value <= 0) GameUI.Toast("Trambolinin yok (dükkandan al).");
            else { Vector3 f = pc.LookDir; f.y = 0; SpawnNetServerRpc(pc.rb.position + f.normalized * 3.5f); }
        }
        if (k.digit3Key.wasPressedThisFrame)
        {
            if (HoldingPlank) PlankServerRpc(false);
            else if (inv.Planks.Value <= 0) GameUI.Toast("Kalasın yok (dükkandan al).");
            else PlankServerRpc(true);
        }
        if (k.digit4Key.wasPressedThisFrame) { if (inv.Drinks.Value > 0) UseDrinkServerRpc(); else GameUI.Toast("Enerji içeceğin yok."); }
    }

    static void Consider(ref Cand best, Cand c) { if (!best.valid || c.score < best.score) best = c; }

    void Execute(Cand c)
    {
        switch (c.kind)
        {
            case 0: FruitManager.I.CollectServerRpc(c.id); break;
            case 1: ReviveServerRpc((ulong)c.id); break;
            case 2:
                var cart = (Cart)c.obj;
                if (heldCart == cart) ReleaseCartLocal();
                else { heldCart = cart; grabTime = Time.time; cart.GrabServerRpc(true); }
                break;
            case 3: GameManager.I.SellServerRpc(); break;
            case 4: GameUI.ShopOpen = true; break;
            case 5: pc.StartRide((PulleyStation)c.obj); break;
            case 6: inv.PickupWorldFruitServerRpc(((WorldFruit)c.obj).NetworkObject); break;
        }
    }
    void ReleaseCartLocal() { if (heldCart != null && heldCart.IsSpawned) heldCart.GrabServerRpc(false); heldCart = null; }

    void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner || heldCart == null) return;
        if (!heldCart.IsSpawned) { heldCart = null; return; }
        if (Time.time - grabTime > 1f && heldCart.Holder.Value != OwnerClientId) { heldCart = null; return; }
        Vector3 d = heldCart.HandlePos - pc.rb.position; d.y = 0; float dist = d.magnitude;
        if (dist > 5f || pc.Current != PlayerController.St.Free) { ReleaseCartLocal(); return; }
        if (dist > 1.1f) pc.rb.AddForce(d.normalized * Mathf.Min(dist - 1f, 3f) * 30f, ForceMode.Acceleration);
        pushTimer += Time.fixedDeltaTime;
        if (pushTimer > 0.05f) { pushTimer = 0; heldCart.PushServerRpc(pc.MoveWorld); }
    }

    // ---------------- Server RPC'ler ----------------
    [ServerRpc]
    void ShoveServerRpc(ulong target, Vector3 dir)
    {
        var o = Find(target); if (o == null || Vector3.Distance(o.rb.position, pc.rb.position) > 4.5f) return;
        float f = 6f + 0.8f * (GameManager.I != null ? GameManager.I.UpStrength.Value : 0);
        o.ImpulseClientRpc(dir.normalized * f, new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { target } } });
    }
    [ServerRpc]
    void PullServerRpc(ulong target)
    {
        var o = Find(target); if (o == null) return;
        Vector3 d = pc.ChestPos - o.ChestPos; if (d.magnitude < 1.5f || d.magnitude > 9f) return;
        float f = 1.6f + 0.25f * (GameManager.I != null ? GameManager.I.UpStrength.Value : 0);
        o.ImpulseClientRpc(d.normalized * f, new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { target } } });
    }
    [ServerRpc]
    void ReviveServerRpc(ulong target)
    {
        var o = Find(target); if (o == null || Vector3.Distance(o.rb.position, pc.rb.position) > 4f) return;
        o.ReviveClientRpc(new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { target } } });
    }
    [ServerRpc]
    void SpawnPulleyServerRpc(Vector3 anchor)
    {
        if (inv.Pulleys.Value <= 0 || anchor.y < 3f) return;
        Vector3 ground = new Vector3(anchor.x, 0.3f, anchor.z);
        var hs = Physics.RaycastAll(anchor, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hs) if (h.collider.GetComponent<ClimbSurface>() == null && h.distance < best) { best = h.distance; ground = h.point + Vector3.up * 0.3f; }
        inv.Pulleys.Value--;
        var go = Instantiate(GameAssets.I.pulleyPrefab, anchor, Quaternion.identity);
        var ps = go.GetComponent<PulleyStation>(); ps.Anchor.Value = anchor; ps.Ground.Value = ground;
        go.GetComponent<NetworkObject>().Spawn();
        GameManager.I.ToastAll("Makara kuruldu! (" + Mathf.RoundToInt(anchor.y) + " m)");
    }
    [ServerRpc]
    void SpawnNetServerRpc(Vector3 pos)
    {
        if (inv.Nets.Value <= 0) return;
        RaycastHit h; Vector3 p = pos;
        if (Physics.Raycast(pos + Vector3.up * 6f, Vector3.down, out h, 30f, ~0, QueryTriggerInteraction.Ignore)) p = h.point;
        inv.Nets.Value--;
        var go = Instantiate(GameAssets.I.netPrefab, p + Vector3.up * 0.15f, Quaternion.identity);
        go.GetComponent<NetworkObject>().Spawn();
    }
    [ServerRpc]
    void PlankServerRpc(bool on)
    {
        PlankItem mine = null; foreach (var p in PlankItem.All) if (p != null && p.OwnerClientId == OwnerClientId) mine = p;
        if (!on) { if (mine != null) mine.NetworkObject.Despawn(); inv.Planks.Value++; return; }
        if (mine != null || inv.Planks.Value <= 0) return;
        inv.Planks.Value--;
        var go = Instantiate(GameAssets.I.plankPrefab, transform.position + Vector3.up * 1f, Quaternion.identity);
        go.GetComponent<NetworkObject>().SpawnWithOwnership(OwnerClientId);
    }
    [ServerRpc]
    void UseDrinkServerRpc()
    {
        if (inv.Drinks.Value <= 0) return; inv.Drinks.Value--;
        pc.AddStaminaClientRpc(50f, new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { OwnerClientId } } });
    }
}
