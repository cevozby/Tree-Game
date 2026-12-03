using System.Collections.Generic;
using UnityEngine;

// Oyuncunun görsel ragdoll'u: gövde kapsülü ana rigidbody, uzuvlar ConfigurableJoint ile bağlı fiziksel parçalar.
public class PlayerRagdoll : MonoBehaviour
{
    const float ArmSign = 1f; // kollar ters dönerse -1 yapın
    PlayerController pc; Rigidbody root; bool built;
    readonly List<GameObject> parts = new List<GameObject>();
    readonly List<ConfigurableJoint> joints = new List<ConfigurableJoint>();
    ConfigurableJoint armL, armR, foreL, foreR, legL, legR, shinL, shinR;
    float phase, pulseL, pulseR, curSpring = -1f;

    public void Pulse(int btn) { if (btn == 0) pulseL = 0.35f; else pulseR = 0.35f; }

    GameObject Prim(PrimitiveType t, string n, Color c, Vector3 worldPos, Vector3 scale, Transform parent)
    {
        var g = GameObject.CreatePrimitive(t); g.name = n; if (parent != null) g.transform.SetParent(parent, true);
        g.transform.position = worldPos; g.transform.localScale = scale; g.GetComponent<Renderer>().sharedMaterial = GameAssets.Mat(c); return g;
    }

    Rigidbody Limb(string n, Vector3 localCenter, float len, float rad, Rigidbody parent, Color col, out ConfigurableJoint j)
    {
        Vector3 wc = root.transform.TransformPoint(localCenter);
        var g = Prim(PrimitiveType.Capsule, n, col, wc, new Vector3(rad * 2f, len / 2f, rad * 2f), null);
        g.transform.rotation = root.rotation;
        g.AddComponent<LimbTag>(); var rb = g.AddComponent<Rigidbody>(); rb.mass = 0.6f; rb.linearDamping = 0.2f; rb.angularDamping = 1f;
        j = g.AddComponent<ConfigurableJoint>();
        j.connectedBody = parent; j.autoConfigureConnectedAnchor = false;
        j.anchor = new Vector3(0, 1f, 0); // kapsülün üst ucu (yerel, ölçekli)
        j.connectedAnchor = parent.transform.InverseTransformPoint(g.transform.TransformPoint(j.anchor));
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
        j.angularXMotion = ConfigurableJointMotion.Limited; j.angularYMotion = ConfigurableJointMotion.Limited; j.angularZMotion = ConfigurableJointMotion.Limited;
        j.lowAngularXLimit = new SoftJointLimit { limit = -110f }; j.highAngularXLimit = new SoftJointLimit { limit = 110f };
        j.angularYLimit = new SoftJointLimit { limit = 35f }; j.angularZLimit = new SoftJointLimit { limit = 45f };
        j.rotationDriveMode = RotationDriveMode.Slerp; j.projectionMode = JointProjectionMode.PositionAndRotation;
        parts.Add(g); joints.Add(j);
        return rb;
    }

    public void Build(Color c)
    {
        if (built) return; built = true;
        pc = GetComponent<PlayerController>(); root = GetComponent<Rigidbody>();
        Vector3 o = root.position; Transform t = transform;
        // gövde ve kafa (kök objenin çocukları, collider yok)
        var torso = Prim(PrimitiveType.Cube, "Torso", c, t.TransformPoint(new Vector3(0, 1.15f, 0)), new Vector3(0.55f, 0.7f, 0.3f), t);
        var head = Prim(PrimitiveType.Sphere, "Head", new Color(0.95f, 0.8f, 0.65f), t.TransformPoint(new Vector3(0, 1.65f, 0)), Vector3.one * 0.33f, t);
        var pack = Prim(PrimitiveType.Cube, "Pack", new Color(0.45f, 0.3f, 0.15f), t.TransformPoint(new Vector3(0, 1.2f, -0.25f)), new Vector3(0.4f, 0.5f, 0.2f), t);
        var nose = Prim(PrimitiveType.Cube, "Nose", Color.black, t.TransformPoint(new Vector3(0, 1.67f, 0.17f)), new Vector3(0.08f, 0.05f, 0.08f), t);
        foreach (var g in new[] { torso, head, pack, nose }) Destroy(g.GetComponent<Collider>());

        Color skin = c * 0.8f; skin.a = 1f;
        ConfigurableJoint j;
        var uaL = Limb("UpperArmL", new Vector3(-0.42f, 1.2f, 0), 0.5f, 0.09f, root, skin, out j); armL = j;
        var uaR = Limb("UpperArmR", new Vector3(0.42f, 1.2f, 0), 0.5f, 0.09f, root, skin, out j); armR = j;
        Limb("ForeArmL", new Vector3(-0.42f, 0.72f, 0), 0.5f, 0.08f, uaL, skin, out j); foreL = j;
        Limb("ForeArmR", new Vector3(0.42f, 0.72f, 0), 0.5f, 0.08f, uaR, skin, out j); foreR = j;
        var thL = Limb("ThighL", new Vector3(-0.15f, 0.7f, 0), 0.5f, 0.11f, root, new Color(0.2f, 0.25f, 0.45f), out j); legL = j;
        var thR = Limb("ThighR", new Vector3(0.15f, 0.7f, 0), 0.5f, 0.11f, root, new Color(0.2f, 0.25f, 0.45f), out j); legR = j;
        Limb("ShinL", new Vector3(-0.15f, 0.27f, 0), 0.42f, 0.1f, thL, new Color(0.15f, 0.15f, 0.2f), out j); shinL = j;
        Limb("ShinR", new Vector3(0.15f, 0.27f, 0), 0.42f, 0.1f, thR, new Color(0.15f, 0.15f, 0.2f), out j); shinR = j;

        // çarpışmaları kapat: kendi uzuvları + ana kapsül
        var cols = new List<Collider>(); var rootCol = GetComponent<Collider>();
        foreach (var p in parts) cols.Add(p.GetComponent<Collider>());
        for (int a = 0; a < cols.Count; a++)
        {
            Physics.IgnoreCollision(cols[a], rootCol);
            for (int b = a + 1; b < cols.Count; b++) Physics.IgnoreCollision(cols[a], cols[b]);
        }
        SetSprings(300f);
    }

    void SetSprings(float s)
    {
        if (Mathf.Approximately(s, curSpring)) return; curSpring = s;
        foreach (var j in joints) j.slerpDrive = new JointDrive { positionSpring = s, positionDamper = s * 0.08f + 1f, maximumForce = 1e6f };
    }
    static Quaternion X(float a) { return Quaternion.Euler(a, 0, 0); }

    void Update()
    {
        if (!built || pc == null || !pc.IsSpawned) return;
        var st = pc.Current; bool limp = st == PlayerController.St.Dead || st == PlayerController.St.Stunned;
        SetSprings(limp ? 0f : 300f);
        if (limp) return;
        float dt = Time.deltaTime; pulseL -= dt; pulseR -= dt;
        float speed = pc.PlanarSpeed; phase += speed * 0.35f * dt;
        float sw = Mathf.Sin(phase * Mathf.PI * 2f) * Mathf.Clamp01(speed / 4f) * 45f * ArmSign;
        if (st == PlayerController.St.Grip || st == PlayerController.St.Ride)
        {
            float l = 125f + (pulseL > 0 ? 40f : 0f), r = 125f + (pulseR > 0 ? 40f : 0f);
            armL.targetRotation = X(l * ArmSign); armR.targetRotation = X(r * ArmSign);
            foreL.targetRotation = X(0); foreR.targetRotation = X(0);
            legL.targetRotation = X(15f * ArmSign); legR.targetRotation = X(-10f * ArmSign);
            shinL.targetRotation = X(-20f * ArmSign); shinR.targetRotation = X(-10f * ArmSign);
        }
        else
        {
            armL.targetRotation = X(-sw); armR.targetRotation = X(sw);
            foreL.targetRotation = X(0); foreR.targetRotation = X(0);
            legL.targetRotation = X(sw); legR.targetRotation = X(-sw);
            shinL.targetRotation = X(0); shinR.targetRotation = X(0);
        }
    }

    void OnDestroy() { foreach (var p in parts) if (p != null) Destroy(p); }
}
