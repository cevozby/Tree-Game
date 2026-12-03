using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class TreeClimbersSetup
{
    const string Root = "Assets/TreeClimbers";
    const string ScenePath = Root + "/Scenes/Game.unity";

    [InitializeOnLoadMethod]
    static void AutoPrompt()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists(ScenePath) || SessionState.GetBool("TC_setup_asked", false)) return;
            SessionState.SetBool("TC_setup_asked", true);
            if (EditorUtility.DisplayDialog("Ağaç Tırmanıcıları", "Sahne ve prefablar otomatik kurulsun mu?", "Kur", "Sonra")) Build();
        };
    }

    static void Dir(string p) { if (!Directory.Exists(p)) Directory.CreateDirectory(p); }

    static GameObject Child(GameObject parent, PrimitiveType t, string n, Vector3 pos, Vector3 scale, Color c, bool collider = true)
    {
        var g = GameObject.CreatePrimitive(t); g.name = n; g.transform.SetParent(parent.transform, false);
        g.transform.localPosition = pos; g.transform.localScale = scale;
        g.AddComponent<Tint>().color = c;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }
    static GameObject Save(GameObject go, string name)
    {
        var p = PrefabUtility.SaveAsPrefabAsset(go, Root + "/Prefabs/" + name + ".prefab"); Object.DestroyImmediate(go); return p;
    }
    static T SaveAsset<T>(T a, string path) where T : Object { AssetDatabase.CreateAsset(a, path); return a; }

    [MenuItem("TreeClimbers/1 - Sahne ve Prefabları Kur")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Dir(Root + "/Prefabs"); Dir(Root + "/Scenes"); Dir(Root + "/Materials");

        // Materyal
        Shader sh = GraphicsSettings.currentRenderPipeline != null ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard");
        if (sh == null) sh = Shader.Find("Standard");
        var mat = new Material(sh); AssetDatabase.CreateAsset(mat, Root + "/Materials/Base.mat");

        // Fizik materyalleri
        var playerMat = new PhysicsMaterial("PlayerMat") { dynamicFriction = 0.9f, staticFriction = 0.9f, bounciness = 0f };
        SaveAsset(playerMat, Root + "/Materials/PlayerMat.asset");
        var bounce = new PhysicsMaterial("Bounce") { dynamicFriction = 0.6f, staticFriction = 0.6f, bounciness = 0.85f, bounceCombine = PhysicsMaterialCombine.Maximum };
        SaveAsset(bounce, Root + "/Materials/Bounce.asset");
        var slick = new PhysicsMaterial("Wheel") { dynamicFriction = 0.35f, staticFriction = 0.4f };
        SaveAsset(slick, Root + "/Materials/Wheel.asset");
        var plankMat = new PhysicsMaterial("Plank") { dynamicFriction = 1f, staticFriction = 1f };
        SaveAsset(plankMat, Root + "/Materials/Plank.asset");

        // ---- Oyuncu ----
        var pl = new GameObject("Player");
        var prb = pl.AddComponent<Rigidbody>(); prb.mass = 6f; prb.interpolation = RigidbodyInterpolation.Interpolate; prb.linearDamping = 0.05f;
        var cc = pl.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 0.85f, 0); cc.height = 1.7f; cc.radius = 0.35f; cc.sharedMaterial = playerMat;
        pl.AddComponent<NetworkObject>();
        pl.AddComponent<NetSync>().ownerAuth = true;
        pl.AddComponent<PlayerInventory>(); pl.AddComponent<PlayerActions>(); pl.AddComponent<PlayerRagdoll>(); pl.AddComponent<PlayerController>();
        var playerPrefab = Save(pl, "Player");

        // ---- Meyve ----
        var fr = GameObject.CreatePrimitive(PrimitiveType.Sphere); fr.name = "WorldFruit"; fr.transform.localScale = Vector3.one * 0.3f;
        var frb = fr.AddComponent<Rigidbody>(); frb.mass = 0.3f; frb.interpolation = RigidbodyInterpolation.Interpolate;
        fr.AddComponent<NetworkObject>(); fr.AddComponent<NetSync>().ownerAuth = false; fr.AddComponent<WorldFruit>(); fr.AddComponent<Tint>();
        var fruitPrefab = Save(fr, "WorldFruit");

        // ---- Araba ----
        var cart = new GameObject("Cart");
        var crb = cart.AddComponent<Rigidbody>(); crb.mass = 35f; crb.linearDamping = 0.8f; crb.angularDamping = 2.5f; crb.interpolation = RigidbodyInterpolation.Interpolate;
        cart.AddComponent<NetworkObject>(); cart.AddComponent<NetSync>().ownerAuth = false; cart.AddComponent<Cart>();
        Color wood = new Color(0.55f, 0.35f, 0.18f);
        Child(cart, PrimitiveType.Cube, "Floor", new Vector3(0, 0.38f, 0), new Vector3(1.2f, 0.1f, 1.9f), wood);
        Child(cart, PrimitiveType.Cube, "Left", new Vector3(-0.6f, 0.6f, 0), new Vector3(0.1f, 0.5f, 1.9f), wood);
        Child(cart, PrimitiveType.Cube, "Right", new Vector3(0.6f, 0.6f, 0), new Vector3(0.1f, 0.5f, 1.9f), wood);
        Child(cart, PrimitiveType.Cube, "Front", new Vector3(0, 0.6f, 0.95f), new Vector3(1.2f, 0.5f, 0.1f), wood);
        Child(cart, PrimitiveType.Cube, "Rear", new Vector3(0, 0.5f, -0.95f), new Vector3(1.2f, 0.3f, 0.1f), wood);
        Child(cart, PrimitiveType.Cube, "Handle", new Vector3(0, 0.95f, -1.5f), new Vector3(1.2f, 0.08f, 0.08f), new Color(0.3f, 0.2f, 0.1f), false);
        Child(cart, PrimitiveType.Cube, "StrutL", new Vector3(-0.5f, 0.7f, -1.2f), new Vector3(0.06f, 0.06f, 0.8f), new Color(0.3f, 0.2f, 0.1f), false).transform.localRotation = Quaternion.Euler(-20, 0, 0);
        Child(cart, PrimitiveType.Cube, "StrutR", new Vector3(0.5f, 0.7f, -1.2f), new Vector3(0.06f, 0.06f, 0.8f), new Color(0.3f, 0.2f, 0.1f), false).transform.localRotation = Quaternion.Euler(-20, 0, 0);
        foreach (var p in new[] { new Vector3(-0.65f, 0.22f, 0.6f), new Vector3(0.65f, 0.22f, 0.6f), new Vector3(-0.65f, 0.22f, -0.6f), new Vector3(0.65f, 0.22f, -0.6f) })
        { var w = Child(cart, PrimitiveType.Sphere, "Wheel", p, Vector3.one * 0.44f, new Color(0.15f, 0.15f, 0.15f)); w.GetComponent<Collider>().sharedMaterial = slick; }
        var cartPrefab = Save(cart, "Cart");

        // ---- Makara ----
        var pu = new GameObject("Pulley"); pu.AddComponent<NetworkObject>(); pu.AddComponent<PulleyStation>();
        var pulleyPrefab = Save(pu, "Pulley");

        // ---- Ağ / trambolin ----
        var net = new GameObject("Net"); net.AddComponent<NetworkObject>(); net.AddComponent<NetItem>();
        var top = Child(net, PrimitiveType.Cube, "Mesh", new Vector3(0, 0, 0), new Vector3(5f, 0.3f, 5f), new Color(0.9f, 0.9f, 0.3f));
        top.GetComponent<Collider>().sharedMaterial = bounce;
        foreach (var p in new[] { new Vector3(-2.5f, 0.3f, -2.5f), new Vector3(2.5f, 0.3f, -2.5f), new Vector3(-2.5f, 0.3f, 2.5f), new Vector3(2.5f, 0.3f, 2.5f) })
            Child(net, PrimitiveType.Cube, "Post", p, new Vector3(0.15f, 0.8f, 0.15f), new Color(0.4f, 0.25f, 0.1f), false);
        var netPrefab = Save(net, "Net");

        // ---- Kalas ----
        var pk = new GameObject("Plank");
        var pkrb = pk.AddComponent<Rigidbody>(); pkrb.isKinematic = true; pkrb.interpolation = RigidbodyInterpolation.Interpolate;
        pk.AddComponent<NetworkObject>(); pk.AddComponent<NetSync>().ownerAuth = true; pk.AddComponent<PlankItem>();
        var pb = Child(pk, PrimitiveType.Cube, "Board", Vector3.zero, new Vector3(0.9f, 0.12f, 3f), new Color(0.65f, 0.45f, 0.25f));
        pb.GetComponent<Collider>().sharedMaterial = plankMat;
        var plankPrefab = Save(pk, "Plank");

        // ---- Network prefab listesi ----
        //var list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
        //foreach (var g in new[] { fruitPrefab, cartPrefab, pulleyPrefab, netPrefab, plankPrefab }) list.Add(new NetworkPrefab { Prefab = g });
        //AssetDatabase.CreateAsset(list, Root + "/Prefabs/TCNetworkPrefabs.asset");

        // ---- Sahne ----
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main; if (cam != null) { cam.transform.position = new Vector3(0, 3, 20); cam.clearFlags = CameraClearFlags.Skybox; cam.farClipPlane = 600f; }
        var sun = Object.FindFirstObjectByType<Light>(); if (sun != null) { sun.shadows = LightShadows.Soft; RenderSettings.sun = sun; }

        var ga = new GameObject("GameAssets").AddComponent<GameAssets>();
        ga.baseMat = mat; ga.fruitPrefab = fruitPrefab; ga.cartPrefab = cartPrefab; ga.pulleyPrefab = pulleyPrefab; ga.netPrefab = netPrefab; ga.plankPrefab = plankPrefab;

        new GameObject("TreeWorldBuilder").AddComponent<TreeBuilder>();

        var nmGo = new GameObject("NetworkManager");
        var nm = nmGo.AddComponent<NetworkManager>(); var ut = nmGo.AddComponent<UnityTransport>();
        nm.NetworkConfig.NetworkTransport = ut; nm.NetworkConfig.PlayerPrefab = playerPrefab;
        //nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);

        var gmGo = new GameObject("GameManager");
        gmGo.AddComponent<NetworkObject>(); gmGo.AddComponent<GameManager>(); gmGo.AddComponent<FruitManager>(); gmGo.AddComponent<RopeManager>();

        var bs = new GameObject("Bootstrap"); bs.AddComponent<NetBootstrap>(); bs.AddComponent<GameUI>(); bs.AddComponent<WeatherFX>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        // Input System aktif olsun (Both)
        var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (assets != null && assets.Length > 0)
        {
            var so = new SerializedObject(assets[0]); var prop = so.FindProperty("activeInputHandler");
            if (prop != null && prop.intValue == 0) { prop.intValue = 2; so.ApplyModifiedProperties(); }
        }
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Ağaç Tırmanıcıları", "Kurulum tamam!\nSahne: " + ScenePath + "\n\nEğer Unity 'Input Handling değişti, yeniden başlat' derse EVET deyin.\nSonra Play'e basın.", "Tamam");
    }
}
