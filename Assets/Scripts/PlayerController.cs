using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class PlayerController : NetworkBehaviour
{
    public enum St : byte { Free, Grip, Stunned, Dead, Ride }
    public static PlayerController Local;
    public static readonly List<PlayerController> All = new List<PlayerController>();
    static readonly Color[] Palette = { new Color(.9f, .3f, .25f), new Color(.25f, .55f, .95f), new Color(.95f, .8f, .2f), new Color(.4f, .8f, .4f) };

    public NetworkVariable<byte> State = new NetworkVariable<byte>(0, NP.R, NP.Own);
    public NetworkVariable<bool> Reeling = new NetworkVariable<bool>(false, NP.R, NP.Own);

    [HideInInspector] public Rigidbody rb;
    CapsuleCollider col; NetSync sync; PlayerInventory inv; PlayerActions act; PlayerRagdoll rag; Camera cam;
    public float stamina = 100f, yaw, pitch, ropeStrain;
    public Vector3 MoveWorld;
    public bool grounded;
    Vector2 moveIn; bool sprint; float jumpBuf;
    // grip
    ClimbSurface gripSurf; Vector3 gripNormal = Vector3.back, gripPoint; float gh = 1f;
    float stepTimer, stepSpeed; Vector3 stepDir; int lastBtn = -1;
    // fall
    bool wasAir; float peakY, airTime;
    float stunTimer, deadTimer, lastReportedH; Vector3 rideTo;
    float hudSlip;

    const float StepLen = 0.75f, StepTime = 0.16f;
    public St Current { get { return (St)State.Value; } }
    public int Str { get { return GameManager.I != null ? GameManager.I.UpStrength.Value : 0; } }
    public float MaxStamina { get { return 100f + 20f * (GameManager.I != null ? GameManager.I.UpStamina.Value : 0); } }
    public Vector3 ChestPos { get { return rb.position + Vector3.up * 1.1f; } }
    public Vector3 LookDir { get { return Quaternion.Euler(Mathf.Clamp(pitch, -25f, 25f), yaw, 0) * Vector3.forward; } }
    public float DeadTimeLeft { get { return deadTimer; } }
    public float PlanarSpeed
    {
        get
        {
            Vector3 v = IsOwner ? rb.linearVelocity : (sync != null ? sync.EstVel : Vector3.zero);
            return new Vector2(v.x, v.z).magnitude;
        }
    }
    public float GripDifficulty { get { return gripSurf != null ? gripSurf.Difficulty(gripPoint) : 1f; } }
    bool Spikes { get { return inv.Spikes.Value; } }
    bool Gloves { get { return inv.Gloves.Value; } }

    public override void OnNetworkSpawn()
    {
        rb = GetComponent<Rigidbody>(); col = GetComponent<CapsuleCollider>(); sync = GetComponent<NetSync>();
        inv = GetComponent<PlayerInventory>(); act = GetComponent<PlayerActions>(); rag = GetComponent<PlayerRagdoll>();
        All.Add(this);
        rag.Build(Palette[(int)(OwnerClientId % 4)]);
        if (IsOwner)
        {
            Local = this; cam = Camera.main; stamina = MaxStamina;
            Teleport(GameManager.SpawnPos((int)(OwnerClientId % 4)));
            ApplyConfig(St.Free);
        }
    }
    public override void OnNetworkDespawn() { All.Remove(this); if (Local == this) Local = null; }

    public void Teleport(Vector3 p)
    {
        rb.position = p; transform.position = p; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
        wasAir = false; airTime = 0;
    }

    void ApplyConfig(St s)
    {
        switch (s)
        {
            case St.Free: rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ; rb.useGravity = true; col.isTrigger = false; break;
            case St.Grip:
            case St.Ride: rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ; rb.useGravity = false; col.isTrigger = true; break;
            default: rb.constraints = RigidbodyConstraints.None; rb.useGravity = true; col.isTrigger = false; break;
        }
    }
    void SetState(St s)
    {
        if (Current == s) return;
        St old = Current;
        State.Value = (byte)s; ApplyConfig(s);
        if (s == St.Free && (old == St.Stunned || old == St.Dead))
        {
            rb.angularVelocity = Vector3.zero; rb.rotation = Quaternion.Euler(0, rb.rotation.eulerAngles.y, 0); rb.position += Vector3.up * 0.4f;
        }
    }

    [ClientRpc]
    public void NewDayClientRpc(Vector3 p, ClientRpcParams cp = default)
    {
        if (!IsOwner) return;
        SetState(St.Free); ApplyConfig(St.Free); Teleport(p); stamina = MaxStamina; act.ResetLocal();
    }
    [ClientRpc]
    public void ReviveClientRpc(ClientRpcParams cp = default)
    {
        if (!IsOwner || Current != St.Dead) return;
        SetState(St.Free); stamina = MaxStamina * 0.4f; GameUI.Toast("Arkadaşların seni kaldırdı!");
    }
    [ClientRpc]
    public void AddStaminaClientRpc(float v, ClientRpcParams cp = default) { if (IsOwner) stamina = Mathf.Min(MaxStamina, stamina + v); }
    [ClientRpc]
    public void ImpulseClientRpc(Vector3 imp, ClientRpcParams cp = default)
    {
        if (!IsOwner || Current == St.Ride) return;
        if (Current == St.Grip)
        {
            stamina -= 10f;
            if (imp.magnitude > 4f && Random.value < (Spikes ? 0.2f : 0.45f)) ReleaseGrip(imp * 0.5f);
            return;
        }
        rb.AddForce(imp, ForceMode.VelocityChange);
    }

    public void Respawn()
    {
        SetState(St.Free); ApplyConfig(St.Free); Teleport(GameManager.SpawnPos((int)(OwnerClientId % 4))); stamina = MaxStamina; act.ResetLocal();
    }
    public void StartRide(PulleyStation p)
    {
        Vector3 a = p.Anchor.Value, g = p.Ground.Value;
        rideTo = Vector3.Distance(rb.position, g) < Vector3.Distance(rb.position, a) ? a - Vector3.up * 1.1f : g;
        SetState(St.Ride);
    }
    void Stun(float t) { stunTimer = t; SetState(St.Stunned); rb.AddTorque(Random.onUnitSphere * 4f, ForceMode.VelocityChange); }
    void Die()
    {
        deadTimer = Cfg.RespawnTime; SetState(St.Dead);
        inv.CrushBagServerRpc();
        if (GameManager.I != null) GameManager.I.ReportDeathServerRpc(OwnerClientId);
        act.ResetLocal();
    }

    // ---------------- surface ----------------
    readonly Collider[] buf = new Collider[24];
    bool FindSurface(Vector3 chest, float radius, out Vector3 p, out Vector3 n, out ClimbSurface cs)
    {
        p = chest; n = Vector3.back; cs = null; float best = float.MaxValue;
        int c = Physics.OverlapSphereNonAlloc(chest, radius, buf, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < c; i++)
        {
            var s = buf[i].GetComponent<ClimbSurface>(); if (s == null) continue;
            Vector3 cp = buf[i].ClosestPoint(chest); float d = (cp - chest).sqrMagnitude;
            if (d < best)
            {
                best = d; cs = s; p = cp;
                n = d < 1e-6f ? (chest - buf[i].bounds.center).normalized : (chest - cp).normalized;
            }
        }
        return cs != null;
    }
    bool CheckGround()
    {
        int c = Physics.OverlapSphereNonAlloc(rb.position + Vector3.up * 0.28f, 0.36f, buf, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < c; i++)
        {
            var o = buf[i]; if (o == col || o.attachedRigidbody == rb) continue;
            if (o.GetComponent<LimbTag>() != null) continue;
            if (o.GetComponentInParent<PlayerController>() != null) continue;
            return true;
        }
        return false;
    }

    // ---------------- grip ----------------
    void TryStartGrip(int btn)
    {
        if (stamina <= 1f) return;
        Vector3 p, n; ClimbSurface cs;
        if (!FindSurface(ChestPos, 1.4f, out p, out n, out cs)) return;
        gripSurf = cs; gripNormal = n; gripPoint = p; gh = 1f;
        rb.linearVelocity = Vector3.zero; SetState(St.Grip); lastBtn = -1; stepTimer = 0;
        DoClimbClick(btn);
    }
    void ReleaseGrip(Vector3 impulse)
    {
        SetState(St.Free); rb.AddForce(impulse, ForceMode.VelocityChange);
        wasAir = true; peakY = rb.position.y; airTime = 0; lastBtn = -1; stepTimer = 0;
    }
    Vector3 ClimbDir()
    {
        Vector3 n = gripNormal;
        Vector3 camF = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        Vector3 upT = Vector3.ProjectOnPlane(Vector3.up, n);
        if (upT.sqrMagnitude < 0.12f) upT = Vector3.ProjectOnPlane(camF, n);
        upT.Normalize();
        Vector3 rightT = Vector3.Cross(n, upT).normalized;
        float f = moveIn.y, s = moveIn.x;
        if (Mathf.Abs(f) < 0.1f && Mathf.Abs(s) < 0.1f) f = 1f;
        Vector3 d = upT * f + rightT * s;
        return d.sqrMagnitude < 0.001f ? upT : d.normalized;
    }
    void DoClimbClick(int btn)
    {
        bool valid = btn != lastBtn; lastBtn = btn; rag.Pulse(btn);
        if (!valid) { stamina -= 1.5f; return; }
        int bag = inv.Bag.Count;
        float cost = 2.0f * GripDifficulty * (1f + 0.06f * bag) / (1f + 0.1f * Str);
        stamina -= cost;
        bool rain = GameManager.I != null && GameManager.I.W == Weather.Rainy;
        bool slip = rain && Random.value < 0.07f * (Gloves ? 0.4f : 1f) * (Spikes ? 0.5f : 1f);
        stepDir = slip ? Vector3.down : ClimbDir();
        stepTimer = StepTime * (slip ? 1.6f : 1f); stepSpeed = StepLen / StepTime;
        if (slip) GameUI.Toast("Kaydın!");
    }
    bool TryMantle(Vector3 chest, Vector3 n)
    {
        Vector3 start = chest + Vector3.up * 1.4f - n * 0.3f;
        RaycastHit h;
        if (Physics.Raycast(start, Vector3.down, out h, 1.6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponent<ClimbSurface>() != null && h.normal.y > 0.6f && h.point.y > chest.y - 0.1f && h.point.y < chest.y + 1.3f)
            {
                SetState(St.Free); rb.position = h.point + Vector3.up * 0.05f; rb.linearVelocity = Vector3.zero;
                wasAir = false; airTime = 0; return true;
            }
        }
        return false;
    }

    // ---------------- Update ----------------
    void Update()
    {
        if (!IsSpawned || !IsOwner) return;
        var k = Keyboard.current; var m = Mouse.current; if (k == null || m == null) return;
        float dt = Time.deltaTime; var gm = GameManager.I;
        bool play = gm != null && gm.Phase.Value == 0 && !GameUI.Blocking;
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 d = m.delta.ReadValue();
            yaw += d.x * 0.1f; pitch = Mathf.Clamp(pitch - d.y * 0.1f, -35f, 70f);
        }
        Vector2 mi = Vector2.zero;
        if (play && (Current == St.Free || Current == St.Grip || Current == St.Ride))
        {
            mi.x = (k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0);
            mi.y = (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0);
        }
        moveIn = Vector2.ClampMagnitude(mi, 1f);
        MoveWorld = Quaternion.Euler(0, yaw, 0) * new Vector3(moveIn.x, 0, moveIn.y);
        sprint = play && k.leftShiftKey.isPressed;
        bool jump = play && k.spaceKey.wasPressedThisFrame; if (jump) jumpBuf = 0.15f; else jumpBuf -= dt;
        bool cl = play && m.leftButton.wasPressedThisFrame, cr = play && m.rightButton.wasPressedThisFrame;
        bool sunny = gm != null && gm.W == Weather.Sunny, rain = gm != null && gm.W == Weather.Rainy;

        switch (Current)
        {
            case St.Free:
                if (grounded) stamina += 14f * (sunny ? 1.25f : 1f) * dt;
                if (sprint && grounded && MoveWorld.sqrMagnitude > 0.1f) stamina -= 4f * dt;
                if (cl || cr) TryStartGrip(cl ? 0 : 1);
                break;
            case St.Grip:
                {
                    float h01 = Mathf.Clamp01(rb.position.y / Cfg.TreeHeight);
                    float idle = 1.2f * GripDifficulty * (Spikes ? 0.45f : 1f) * (rain ? 1.4f : 1f) * (Gloves && rain ? 0.8f : 1f)
                               + (gm != null ? gm.WindNow * 3f * h01 : 0f) + ropeStrain * 0.04f + 0.15f * inv.Bag.Count;
                    stamina -= idle * dt;
                    if (cl || cr) DoClimbClick(cl ? 0 : 1);
                    if (stamina <= 0f) { stamina = 0f; GameUI.Toast("Gücün bitti!"); ReleaseGrip(Vector3.zero); }
                    else if (jump) ReleaseGrip(gripNormal * 4.5f + Vector3.up * 3.5f);
                    else if (k.cKey.wasPressedThisFrame) ReleaseGrip(gripNormal * 1f);
                    else if (ropeStrain > 90f * (1f + 0.1f * Str)) { GameUI.Toast("İp seni koparttı!"); ReleaseGrip(Vector3.zero); }
                    break;
                }
            case St.Ride:
                if (jump) { SetState(St.Free); }
                break;
            case St.Stunned:
                stunTimer -= dt; if (stunTimer <= 0f) SetState(St.Free);
                break;
            case St.Dead:
                deadTimer -= dt; if (deadTimer <= 0f) Respawn();
                break;
        }
        stamina = Mathf.Clamp(stamina, 0f, MaxStamina);
        if (rb.position.y > lastReportedH + 1f && gm != null) { lastReportedH = rb.position.y; gm.ReportHeightServerRpc(rb.position.y); }
    }

    // ---------------- Physics ----------------
    void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner) return;
        float dt = Time.fixedDeltaTime;
        if (rb.position.y < -15f) { Respawn(); return; }
        switch (Current)
        {
            case St.Free: FixedFree(dt); break;
            case St.Grip: FixedGrip(dt); break;
            case St.Ride: FixedRide(dt); break;
        }
    }

    void FixedFree(float dt)
    {
        grounded = CheckGround();
        var gm = GameManager.I; Vector3 v = rb.linearVelocity;
        float spd = (sprint && stamina > 3f && !act.HoldingCart ? 8.5f : 5.5f) * (act.HoldingCart ? 0.7f : 1f);
        if (MoveWorld.sqrMagnitude > 0.01f)
        {
            Vector3 want = MoveWorld * spd, hv = new Vector3(v.x, 0, v.z);
            rb.AddForce(Vector3.ClampMagnitude((want - hv) * (grounded ? 12f : 4f), grounded ? 40f : 8f), ForceMode.Acceleration);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, Quaternion.LookRotation(MoveWorld), 0.25f));
        }
        else if (grounded) rb.AddForce(new Vector3(-v.x, 0, -v.z) * 8f, ForceMode.Acceleration);
        if (jumpBuf > 0f && grounded) { rb.linearVelocity = new Vector3(v.x, 6.2f, v.z); jumpBuf = 0f; }
        if (!grounded && gm != null && gm.WindNow > 0f)
            rb.AddForce(gm.WindDir * gm.WindNow * 7f * Mathf.Clamp01(rb.position.y / 30f), ForceMode.Acceleration);
        // düşme takibi
        if (!grounded)
        {
            airTime += dt;
            if (!wasAir) { wasAir = true; peakY = rb.position.y; }
            peakY = Mathf.Max(peakY, rb.position.y);
        }
        else
        {
            if (wasAir) { wasAir = false; if (airTime > 0.25f) OnLanded(peakY - rb.position.y); }
            airTime = 0f;
        }
    }
    void OnLanded(float h)
    {
        if (h < 3.2f || NetItem.Covers(rb.position)) return;
        if (GameManager.I != null) GameManager.I.ReportFallServerRpc(h);
        if (h > 6f && inv.Bag.Count > 0) Die();
        else Stun(h > 6f ? 3f : 0.8f + (h - 3.2f) * 0.35f);
    }

    void FixedGrip(float dt)
    {
        grounded = false;
        Vector3 chest = rb.position + Vector3.up * gh;
        Vector3 p, n; ClimbSurface cs;
        if (!FindSurface(chest, 1.6f, out p, out n, out cs)) { ReleaseGrip(Vector3.zero); return; }
        gripSurf = cs; gripNormal = n; gripPoint = p;
        Vector3 vel = Vector3.zero;
        if (stepTimer > 0f)
        {
            vel = stepDir * stepSpeed; stepTimer -= dt;
            if (moveIn.y > 0.1f || (Mathf.Abs(moveIn.x) < 0.1f && Mathf.Abs(moveIn.y) < 0.1f))
                if (TryMantle(chest, n)) return;
        }
        gh = n.y > 0f ? Mathf.Lerp(1f, 0.1f, Mathf.Clamp01(n.y * 1.6f)) : Mathf.Lerp(1f, 1.75f, Mathf.Clamp01(-n.y * 1.6f));
        float off = n.y > 0f ? Mathf.Lerp(0.42f, 0.08f, Mathf.Clamp01(n.y * 1.5f)) : 0.3f;
        Vector3 desired = p + n * off + vel * dt - Vector3.up * gh;
        if (desired.y < 0f) desired.y = 0f;
        rb.linearVelocity = Vector3.ClampMagnitude((desired - rb.position) / dt, 14f);
        Vector3 face = Vector3.ProjectOnPlane(-n, Vector3.up);
        if (face.sqrMagnitude < 0.05f) face = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        rb.MoveRotation(Quaternion.Slerp(rb.rotation, Quaternion.LookRotation(face.normalized), 0.2f));
    }

    void FixedRide(float dt)
    {
        grounded = false;
        Vector3 d = rideTo - rb.position;
        if (d.magnitude < 0.6f) { SetState(St.Free); rb.linearVelocity = Vector3.zero; return; }
        rb.linearVelocity = d.normalized * 6f;
    }

    // ---------------- Kamera ----------------
    readonly RaycastHit[] camHits = new RaycastHit[16];
    void LateUpdate()
    {
        if (!IsSpawned || !IsOwner) return;
        if (cam == null) cam = Camera.main; if (cam == null) return;
        Vector3 pivot = rb.position + Vector3.up * 1.6f;
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
        Vector3 dir = rot * Vector3.back; float dist = 5.5f, dd = dist;
        int n = Physics.RaycastNonAlloc(pivot, dir, camHits, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = camHits[i].collider;
            if (c.GetComponentInParent<PlayerController>() != null || c.GetComponent<LimbTag>() != null) continue;
            if (c.GetComponent<ClimbSurface>() != null && Current == St.Grip) continue;
            dd = Mathf.Min(dd, camHits[i].distance - 0.2f);
        }
        cam.transform.SetPositionAndRotation(pivot + dir * Mathf.Max(0.8f, dd), rot);
    }
}
