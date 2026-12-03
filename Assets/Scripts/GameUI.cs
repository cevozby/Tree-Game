using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class GameUI : MonoBehaviour
{
    public static bool ShopOpen, Paused;
    public static bool Blocking { get { return ShopOpen || Paused || (GameManager.I != null && GameManager.I.IsSpawned && GameManager.I.Phase.Value != 0); } }
    static readonly List<KeyValuePair<string, float>> toasts = new List<KeyValuePair<string, float>>();
    public static void Toast(string m) { toasts.Add(new KeyValuePair<string, float>(m, Time.time + 6f)); if (toasts.Count > 7) toasts.RemoveAt(0); }
    bool help; Vector2 shopScroll;

    static bool Connected { get { return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening; } }

    void Update()
    {
        if (!Connected) { ShopOpen = false; Paused = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; return; }
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.escapeKey.wasPressedThisFrame) { if (ShopOpen) ShopOpen = false; else Paused = !Paused; }
            if (k.f1Key.wasPressedThisFrame) help = !help;
        }
        bool free = Blocking; Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = free;
    }

    GUIStyle box, bigL, midL, small;
    void Styles()
    {
        GUI.skin.label.fontSize = 15; GUI.skin.button.fontSize = 15;
        bigL = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        midL = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
        small = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
    }
    void Panel(Rect r, float a = 0.65f) { GUI.color = new Color(0, 0, 0, a); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

    void OnGUI()
    {
        if (!Connected) return;
        var gm = GameManager.I; if (gm == null || !gm.IsSpawned) return;
        float s = Screen.height / 720f; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
        float W = Screen.width / s, H = 720f; Styles();
        var pc = PlayerController.Local;

        DrawWorldLabels(s);

        // ---- Üst sol: gün bilgisi ----
        Panel(new Rect(10, 10, 420, 96));
        float t = gm.TimeOfDay01; float hour = 6f + 14f * t;
        GUI.Label(new Rect(18, 12, 410, 24), "GÜN " + gm.Day.Value + "   " + Mathf.FloorToInt(hour).ToString("00") + ":" + Mathf.FloorToInt((hour % 1f) * 60f).ToString("00") + "   " + Cfg.WeatherName(gm.W) + "   (yarın: " + Cfg.WeatherName((Weather)gm.NextW.Value) + ")");
        GUI.Label(new Rect(18, 36, 410, 24), "PARA: " + gm.Money.Value + "$     Rekor irtifa: " + Mathf.RoundToInt(gm.MaxH.Value) + " m");
        GUI.Label(new Rect(18, 60, 410, 44), Cfg.WeatherInfo(gm.W), small);
        GUI.color = new Color(1, 1, 1, 0.6f); GUI.DrawTexture(new Rect(18, 98, 404 * t, 4), Texture2D.whiteTexture); GUI.color = Color.white;

        // ---- Üst sağ: oturum ----
        Panel(new Rect(W - 330, 10, 320, 56));
        GUI.Label(new Rect(W - 322, 12, 310, 24), "Oturum kodu: " + NetBootstrap.SessionCode);
        GUI.Label(new Rect(W - 322, 34, 310, 24), "Oyuncu: " + NetworkManager.Singleton.ConnectedClientsIds.Count + "/4   [F1] kontroller");

        // ---- Alt sol: stamina / çanta / eşya ----
        if (pc != null && pc.IsSpawned)
        {
            var inv = pc.GetComponent<PlayerInventory>(); var act = pc.GetComponent<PlayerActions>();
            Panel(new Rect(10, H - 190, 430, 180));
            float sp = pc.stamina / pc.MaxStamina;
            GUI.Label(new Rect(18, H - 186, 300, 22), "STAMINA " + Mathf.CeilToInt(pc.stamina) + "/" + Mathf.CeilToInt(pc.MaxStamina));
            GUI.color = Color.black; GUI.DrawTexture(new Rect(18, H - 162, 414, 16), Texture2D.whiteTexture);
            GUI.color = Color.Lerp(Color.red, Color.green, sp); GUI.DrawTexture(new Rect(20, H - 160, 410 * sp, 12), Texture2D.whiteTexture); GUI.color = Color.white;
            var sb = new StringBuilder();
            sb.Append("ÇANTA " + inv.Bag.Count + "/" + inv.Capacity + ": ");
            for (int i = 0; i < inv.Bag.Count; i++) sb.Append(Cfg.FruitNames[inv.Bag[i].type] + (inv.Bag[i].quality == 0 ? "(ezik)" : inv.Bag[i].quality == 1 ? "(çürük)" : "") + (i < inv.Bag.Count - 1 ? ", " : ""));
            GUI.Label(new Rect(18, H - 140, 414, 60), sb.ToString(), small);
            GUI.Label(new Rect(18, H - 84, 414, 22), "[1] Makara x" + inv.Pulleys.Value + "  [2] Ağ x" + inv.Nets.Value + "  [3] Kalas x" + inv.Planks.Value + "  [4] İçecek x" + inv.Drinks.Value, small);
            GUI.Label(new Rect(18, H - 64, 414, 22), (inv.Spikes.Value ? "Dikenli ayakkabı ✓  " : "") + (inv.Gloves.Value ? "Eldiven ✓" : "") + "   " + (act.HoldingCart ? "ARABAYI TUTUYORSUN" : ""), small);
            string rope = ""; foreach (var p in PlayerController.All) if (p != pc && RopeManager.I != null && RopeManager.I.IsRoped(pc.OwnerClientId, p.OwnerClientId)) rope += "Oyuncu " + (p.OwnerClientId + 1) + " ";
            GUI.Label(new Rect(18, H - 44, 414, 22), rope.Length > 0 ? "İp bağlı: " + rope : "[R] yakındaki oyuncuya ip bağla", small);

            // durum / istem
            if (pc.Current == PlayerController.St.Grip) GUI.Label(new Rect(W / 2 - 250, H - 150, 500, 26), "TUTUNUYORSUN – sol/sağ tık SIRAYLA tıkla  |  zorluk x" + pc.GripDifficulty.ToString("0.0") + "  |  [Space] zıpla [C] bırak", midL);
            if (pc.Current == PlayerController.St.Dead) { Panel(new Rect(W / 2 - 260, 200, 520, 90)); GUI.Label(new Rect(W / 2 - 260, 215, 520, 40), "ÖLDÜN", bigL); GUI.Label(new Rect(W / 2 - 260, 255, 520, 30), "Arkadaşın kaldırabilir ya da " + Mathf.CeilToInt(pc.DeadTimeLeft) + " sn sonra kampta doğarsın", midL); }
            else if (pc.Current == PlayerController.St.Stunned) GUI.Label(new Rect(W / 2 - 200, 220, 400, 40), "SERSEMLEDİN...", bigL);
            if (!string.IsNullOrEmpty(act.Prompt))
            {
                Panel(new Rect(W / 2 - 270, H - 110, 540, 40)); GUI.Label(new Rect(W / 2 - 270, H - 106, 540, 30), act.Prompt, midL);
                if (act.HoldProgress > 0f) { GUI.color = Color.black; GUI.DrawTexture(new Rect(W / 2 - 100, H - 66, 200, 10), Texture2D.whiteTexture); GUI.color = Color.green; GUI.DrawTexture(new Rect(W / 2 - 98, H - 64, 196 * act.HoldProgress, 6), Texture2D.whiteTexture); GUI.color = Color.white; }
            }
        }
        GUI.DrawTexture(new Rect(W / 2 - 2, H / 2 - 2, 4, 4), Texture2D.whiteTexture);

        // ---- Toast ----
        toasts.RemoveAll(x => x.Value < Time.time);
        float ty = 120; foreach (var tt in toasts) { Panel(new Rect(10, ty, 520, 40), 0.5f); GUI.Label(new Rect(16, ty + 2, 510, 38), tt.Key, small); ty += 42; }

        DrawNameTags(s);
        if (help) DrawHelp(W, H);
        if (ShopOpen) DrawShop(W, H);
        if (gm.Phase.Value == 1) DrawSummary(W, H, gm);
        if (Paused) DrawPause(W, H, gm);
    }

    void DrawWorldLabels(float s)
    {
        var cam = Camera.main; if (cam == null) return;
        foreach (var l in WorldLabel.All)
        {
            Vector3 sp = cam.WorldToScreenPoint(l.transform.position); if (sp.z < 0 || sp.z > 45f) continue;
            GUI.Label(new Rect(sp.x / s - 160, (Screen.height - sp.y) / s - 12, 320, 24), l.text, new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold, normal = { textColor = Color.yellow } });
        }
    }
    void DrawNameTags(float s)
    {
        var cam = Camera.main; if (cam == null) return;
        foreach (var p in PlayerController.All)
        {
            if (p == PlayerController.Local || !p.IsSpawned) continue;
            Vector3 sp = cam.WorldToScreenPoint(p.rb.position + Vector3.up * 2.2f); if (sp.z < 0 || sp.z > 60f) continue;
            GUI.Label(new Rect(sp.x / s - 80, (Screen.height - sp.y) / s - 12, 160, 24), "Oyuncu " + (p.OwnerClientId + 1) + (p.Current == PlayerController.St.Dead ? " (ölü)" : ""), new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, normal = { textColor = Color.white } });
        }
    }
    void DrawHelp(float W, float H)
    {
        Panel(new Rect(W / 2 - 330, 110, 660, 460), 0.85f);
        GUI.Label(new Rect(W / 2 - 320, 118, 640, 440),
            "KONTROLLER\n\nWASD hareket · Mouse kamera · Shift koşu · Space zıpla\n" +
            "Ağaca yaklaş → SOL/SAĞ TIK sırayla tırman (aynı tuşa iki kez basma!). WASD yönü seçer (varsayılan yukarı).\n" +
            "Tutunurken Space: zıpla, C: bırak. Stamina bitince düşersin. Dallarda ayakta durarak stamina yenilenir.\n" +
            "E: etkileşim (meyve topla - basılı tut, kaldır, araba, sat, dükkan, makara)\n" +
            "G: çantayı arabaya boşalt · Q: meyve at (ağda yakala!) · X: ezik meyveleri at\n" +
            "F: it · V (basılı): kendine çek · R: iple bağla/çöz · Z (basılı): ipi sar (arkadaşını çek)\n" +
            "1 makara kur · 2 trambolin/ağ yerleştir · 3 kalas tut/bırak · 4 enerji içeceği\n" +
            "Esc: menü · F1: bu pencere\n\n" +
            "İPUCU: Fall > ~6m ve çantada meyve varsa ölürsün, meyveler ezilir. Ağ/trambolin düşmeyi yumuşatır.\n" +
            "Meyveleri arabaya boşalt, arabayı rampadan markete çek, satış alanında [E] ile sat.", small);
    }
    void DrawShop(float W, float H)
    {
        var gm = GameManager.I;
        Rect r = new Rect(W / 2 - 360, 70, 720, 580); Panel(r, 0.9f);
        GUI.Label(new Rect(r.x, r.y + 6, r.width, 40), "DÜKKAN   –   Para: " + gm.Money.Value + "$", bigL);
        GUILayout.BeginArea(new Rect(r.x + 14, r.y + 56, r.width - 28, r.height - 110));
        shopScroll = GUILayout.BeginScrollView(shopScroll);
        GUILayout.Label("YÜKSELTMELER (takım için ortak)");
        for (int i = 0; i < 4; i++)
        {
            int lv = gm.UpVar(i).Value; GUILayout.BeginHorizontal();
            GUILayout.Label(Cfg.UpName[i] + " Sv." + lv + "/" + Cfg.MaxLevel + " – " + Cfg.UpDesc[i], GUILayout.Width(470));
            GUI.enabled = lv < Cfg.MaxLevel && gm.Money.Value >= Cfg.UpCost(i, lv);
            if (GUILayout.Button(lv >= Cfg.MaxLevel ? "MAKS" : "Al (" + Cfg.UpCost(i, lv) + "$)", GUILayout.Width(150))) gm.BuyUpgradeServerRpc(i);
            GUI.enabled = true; GUILayout.EndHorizontal();
        }
        GUILayout.Space(10); GUILayout.Label("EŞYALAR (satın alan oyuncuya)");
        for (int i = 0; i < 6; i++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Cfg.ItemName[i] + " – " + Cfg.ItemDesc[i], small, GUILayout.Width(470));
            GUI.enabled = gm.Money.Value >= Cfg.ItemCost[i];
            if (GUILayout.Button("Al (" + Cfg.ItemCost[i] + "$)", GUILayout.Width(150))) gm.BuyItemServerRpc(i);
            GUI.enabled = true; GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView(); GUILayout.EndArea();
        if (GUI.Button(new Rect(r.x + r.width / 2 - 80, r.y + r.height - 46, 160, 36), "Kapat (Esc)")) ShopOpen = false;
    }
    void DrawSummary(float W, float H, GameManager gm)
    {
        Rect r = new Rect(W / 2 - 280, 120, 560, 420); Panel(r, 0.92f);
        GUI.Label(new Rect(r.x, r.y + 10, r.width, 40), "GÜN " + gm.Day.Value + " TAMAMLANDI", bigL);
        GUI.Label(new Rect(r.x + 40, r.y + 70, 480, 220),
            "Hava: " + Cfg.WeatherName(gm.W) + "\nBugünkü kazanç: " + gm.DayEarned.Value + "$\nSatılan meyve: " + gm.FruitSold.Value +
            "\nDüşme sayısı: " + gm.Falls.Value + "   Ölüm: " + gm.Deaths.Value + "\nBugünkü en yüksek nokta: " + Mathf.RoundToInt(gm.MaxH.Value) + " m / " + Mathf.RoundToInt(Cfg.TreeHeight) + " m" +
            "\nToplam para: " + gm.Money.Value + "$\nZirve: " + (gm.SummitDone.Value ? "ULAŞILDI ✓" : "henüz değil") +
            "\n\nYarın: " + Cfg.WeatherName((Weather)gm.NextW.Value) + " – " + Cfg.WeatherInfo((Weather)gm.NextW.Value), midL);
        if (NetworkManager.Singleton.IsHost)
        { if (GUI.Button(new Rect(r.x + r.width / 2 - 110, r.y + r.height - 60, 220, 44), "Sonraki Gün ▶")) gm.NextDayServerRpc(); }
        else GUI.Label(new Rect(r.x, r.y + r.height - 56, r.width, 30), "Host'un sonraki günü başlatması bekleniyor...", midL);
    }
    void DrawPause(float W, float H, GameManager gm)
    {
        Rect r = new Rect(W / 2 - 170, 200, 340, 330); Panel(r, 0.9f);
        GUI.Label(new Rect(r.x, r.y + 8, r.width, 36), "DURAKLAT", bigL);
        if (GUI.Button(new Rect(r.x + 30, r.y + 60, 280, 40), "Devam")) Paused = false;
        if (GUI.Button(new Rect(r.x + 30, r.y + 108, 280, 40), "Kampa dön (takıldım)")) { Paused = false; if (PlayerController.Local != null) PlayerController.Local.Respawn(); }
        if (NetworkManager.Singleton.IsHost && GUI.Button(new Rect(r.x + 30, r.y + 156, 280, 40), "Günü şimdi bitir (host)")) { Paused = false; gm.EndDayServerRpc(); }
        if (GUI.Button(new Rect(r.x + 30, r.y + 204, 280, 40), "Oyundan çık")) { Paused = false; var nb = FindFirstObjectByType<NetBootstrap>(); if (nb != null) nb.Leave(); }
    }
}
