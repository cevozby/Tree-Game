using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

public class NetBootstrap : MonoBehaviour
{
    public static string SessionCode = "";
    string joinCode = "", ip = "127.0.0.1", status = ""; bool busy;
    ISession session;

    async System.Threading.Tasks.Task EnsureServices()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized) await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    async void HostRelay()
    {
        busy = true; status = "Relay oturumu oluşturuluyor...";
        try
        {
            await EnsureServices();
            var options = new SessionOptions { MaxPlayers = Cfg_Max }.WithRelayNetwork();
            session = await MultiplayerService.Instance.CreateSessionAsync(options);
            SessionCode = session.Code; status = "";
        }
        catch (Exception e) { status = "Hata: " + e.Message + "  (Project Settings > Services: proje bağlı mı? Relay açık mı?)"; Debug.LogException(e); }
        busy = false;
    }
    const int Cfg_Max = 4;

    async void JoinRelay()
    {
        if (string.IsNullOrWhiteSpace(joinCode)) { status = "Kod gir."; return; }
        busy = true; status = "Katılınıyor...";
        try
        {
            await EnsureServices();
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode.Trim().ToUpper());
            SessionCode = session.Code; status = "";
        }
        catch (Exception e) { status = "Hata: " + e.Message; Debug.LogException(e); }
        busy = false;
    }

    void DirectHost()
    {
        var ut = NetworkManager.Singleton.GetComponent<UnityTransport>();
        ut.SetConnectionData("0.0.0.0", 7777, "0.0.0.0");
        NetworkManager.Singleton.StartHost(); SessionCode = "(yerel) port 7777";
    }
    void DirectJoin()
    {
        var ut = NetworkManager.Singleton.GetComponent<UnityTransport>();
        ut.SetConnectionData(ip.Trim(), 7777);
        NetworkManager.Singleton.StartClient(); SessionCode = "(yerel) " + ip;
    }

    public async void Leave()
    {
        try { if (session != null) await session.LeaveAsync(); } catch { }
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.Shutdown();
        SessionCode = ""; Destroy(NetworkManager.Singleton != null ? NetworkManager.Singleton.gameObject : null);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && (nm.IsListening)) return;
        float s = Screen.height / 720f; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
        float W = Screen.width / s, H = 720f;
        GUI.skin.label.fontSize = 16; GUI.skin.button.fontSize = 16; GUI.skin.textField.fontSize = 16;
        GUI.color = new Color(0, 0, 0, 0.75f); GUI.DrawTexture(new Rect(W / 2 - 280, 90, 560, 540), Texture2D.whiteTexture); GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(W / 2 - 260, 110, 520, 500));
        var big = new GUIStyle(GUI.skin.label) { fontSize = 32, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        GUILayout.Label("AĞAÇ TIRMANICILARI", big);
        GUILayout.Label("1-4 kişilik ragdoll tırmanış & meyve ticareti");
        GUILayout.Space(10);
        GUI.enabled = !busy;
        if (GUILayout.Button("Oyun Kur (Relay – Host)", GUILayout.Height(42))) HostRelay();
        GUILayout.BeginHorizontal();
        joinCode = GUILayout.TextField(joinCode, 8, GUILayout.Width(200), GUILayout.Height(36));
        if (GUILayout.Button("Koda Katıl", GUILayout.Height(36))) JoinRelay();
        GUILayout.EndHorizontal();
        GUILayout.Space(14);
        GUILayout.Label("Hızlı test (Relay gerekmez, yerel/LAN):");
        if (GUILayout.Button("Yerel Host (tek başına dene)", GUILayout.Height(36))) DirectHost();
        GUILayout.BeginHorizontal();
        ip = GUILayout.TextField(ip, 40, GUILayout.Width(200), GUILayout.Height(36));
        if (GUILayout.Button("IP'ye Katıl", GUILayout.Height(36))) DirectJoin();
        GUILayout.EndHorizontal();
        GUI.enabled = true;
        GUILayout.Space(10);
        var wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 14 };
        if (!string.IsNullOrEmpty(status)) GUILayout.Label(status, wrap);
        GUILayout.EndArea();
    }
}
