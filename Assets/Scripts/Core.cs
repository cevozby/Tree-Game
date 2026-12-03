using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum Weather : byte { Sunny = 0, Rainy = 1, Windy = 2 }

public static class NP
{
    public const NetworkVariableReadPermission R = NetworkVariableReadPermission.Everyone;
    public const NetworkVariableWritePermission Srv = NetworkVariableWritePermission.Server;
    public const NetworkVariableWritePermission Own = NetworkVariableWritePermission.Owner;
}

public static class Cfg
{
    public const float TreeHeight = 70f;
    public const float DayLength = 420f;      // saniye (gerçek zaman)
    public const float RespawnTime = 20f;
    public const float ReviveHold = 2f;
    public const int MaxLevel = 8;

    public static readonly string[] FruitNames = { "Elma", "Armut", "Şeftali", "Mango", "Ejder Meyvesi", "Altın Elma", "Ay Meyvesi" };
    public static readonly int[] FruitBase = { 10, 18, 32, 55, 95, 450, 700 };
    public static readonly float[] FruitPick = { 0.5f, 0.8f, 1.2f, 1.7f, 2.4f, 4f, 5f };
    public static readonly Color[] FruitColor = {
        new Color(0.85f,0.12f,0.1f), new Color(0.7f,0.85f,0.2f), new Color(1f,0.6f,0.45f), new Color(1f,0.7f,0.1f),
        new Color(0.85f,0.2f,0.75f), new Color(1f,0.84f,0.1f), new Color(0.6f,0.9f,1f) };

    public static string WeatherName(Weather w) { return w == Weather.Sunny ? "Güneşli" : w == Weather.Rainy ? "Yağmurlu" : "Rüzgarlı"; }
    public static string WeatherInfo(Weather w)
    {
        switch (w)
        {
            case Weather.Sunny: return "+%25 stamina yenilenmesi, kolay tırmanış. Normal fiyatlar.";
            case Weather.Rainy: return "Kaygan dallar: daha çok stamina, kayma riski. Meyveler +%25 değerli, Ay Meyvesi çıkar.";
            default: return "Rüzgar yüksekte savurur. Ağaçta %40 daha fazla meyve var.";
        }
    }

    public static readonly string[] UpName = { "Dayanıklılık", "Güç", "Büyük Çanta", "Araba Hızı" };
    public static readonly string[] UpDesc = { "+20 maksimum stamina", "Tırmanış verimi, itme/çekme, araba ve ip gücü", "+2 çanta kapasitesi", "Araba daha hızlı ve güçlü gider" };
    public static readonly int[] UpBase = { 140, 160, 120, 130 };
    public static int UpCost(int id, int level) { return Mathf.RoundToInt(UpBase[id] * (1f + 0.7f * level)); }

    public static readonly string[] ItemName = { "Dikenli Ayakkabı", "Makara İstasyonu", "Trambolin / Ağ", "Tahta Kalas", "Enerji İçeceği", "Tırmanış Eldivenleri" };
    public static readonly string[] ItemDesc = {
        "Tutunurken stamina harcamaz (yarısı), kaymayı azaltır. (kalıcı, kişisel)",
        "Bulunduğun noktaya makara kurar: yere inip çıkabilirsin (kayıt noktası). [1]",
        "Yere serilir. Düşen meyve ezilmez, sen düşersen zıplarsın. [2]",
        "Elinde tutarsın, dallar arası köprü olur. Tutan kişinin stamina'sı gider. [3]",
        "Anında +50 stamina. [4]",
        "Yağmurda kaymayı azaltır, meyve toplamayı hızlandırır. (kalıcı, kişisel)" };
    public static readonly int[] ItemCost = { 150, 220, 130, 90, 45, 170 };
}

public class Rng
{
    uint s;
    public Rng(int seed) { s = (uint)seed * 2654435761u + 1013904223u; if (s == 0) s = 1; }
    public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }
    public float Range(float a, float b) { return a + (b - a) * Next(); }
}

public class GameAssets : MonoBehaviour
{
    static GameAssets _i;
    public static GameAssets I { get { if (_i == null) _i = FindFirstObjectByType<GameAssets>(); return _i; } }
    public Material baseMat;
    public GameObject fruitPrefab, cartPrefab, pulleyPrefab, netPrefab, plankPrefab;
    static readonly Dictionary<int, Material> cache = new Dictionary<int, Material>();

    void Awake()
    {
        _i = this;
        Physics.defaultSolverIterations = 12;
        Application.runInBackground = true;
    }

    public static Material Mat(Color c)
    {
        int key = c.GetHashCode();
        Material m;
        if (cache.TryGetValue(key, out m) && m != null) return m;
        m = new Material(DefaultShader());
        m.color = c;
        cache[key] = m;
        return m;
    }

    static Shader DefaultShader()
    {
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        if (rp != null && rp.defaultShader != null) return rp.defaultShader; // URP/HDRP aktifse onun Lit shader'ı
        var s = Shader.Find("Standard");                                       // Built-in
        if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
        return s;
    }
}

public class Tint : MonoBehaviour
{
    public Color color = Color.white;
    void Awake() { var r = GetComponent<Renderer>(); if (r != null) r.sharedMaterial = GameAssets.Mat(color); }
}

public class WorldLabel : MonoBehaviour
{
    public string text;
    public static readonly List<WorldLabel> All = new List<WorldLabel>();
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }
}

public class LimbTag : MonoBehaviour { }

// Basit ağ senkronu: ownerAuth=true -> sahibi yazar (oyuncu), false -> sunucu yazar (araba, meyve)
public class NetSync : NetworkBehaviour
{
    public bool ownerAuth;
    readonly NetworkVariable<Vector3> posO = new NetworkVariable<Vector3>(Vector3.zero, NP.R, NP.Own);
    readonly NetworkVariable<Quaternion> rotO = new NetworkVariable<Quaternion>(Quaternion.identity, NP.R, NP.Own);
    readonly NetworkVariable<Vector3> posS = new NetworkVariable<Vector3>(Vector3.zero, NP.R, NP.Srv);
    readonly NetworkVariable<Quaternion> rotS = new NetworkVariable<Quaternion>(Quaternion.identity, NP.R, NP.Srv);
    Rigidbody rb; Vector3 last;
    public Vector3 EstVel;
    bool Auth { get { return ownerAuth ? IsOwner : IsServer; } }

    public override void OnNetworkSpawn()
    {
        rb = GetComponent<Rigidbody>();
        last = rb.position;
        if (!Auth)
        {
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            Vector3 t = ownerAuth ? posO.Value : posS.Value;
            if (t != Vector3.zero) { rb.position = t; transform.position = t; }
        }
    }

    void FixedUpdate()
    {
        if (!IsSpawned || rb == null) return;
        float dt = Time.fixedDeltaTime;
        if (Auth)
        {
            if (ownerAuth) { posO.Value = rb.position; rotO.Value = rb.rotation; }
            else { posS.Value = rb.position; rotS.Value = rb.rotation; }
            EstVel = rb.linearVelocity;
        }
        else
        {
            Vector3 t = ownerAuth ? posO.Value : posS.Value;
            Quaternion q = ownerAuth ? rotO.Value : rotS.Value;
            if ((t - rb.position).sqrMagnitude > 36f) { rb.position = t; transform.position = t; }
            else rb.MovePosition(Vector3.Lerp(rb.position, t, 0.4f));
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, q, 0.4f));
            EstVel = Vector3.Lerp(EstVel, (rb.position - last) / dt, 0.2f);
            last = rb.position;
        }
    }
}
