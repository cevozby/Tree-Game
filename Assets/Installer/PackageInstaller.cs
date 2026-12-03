using System.Collections.Generic;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

// Ayrı asmdef: oyun scriptleri paket eksikliğinden derlenemese bile bu çalışır.
[InitializeOnLoad]
public static class TCPackageInstaller
{
    static readonly string[] Needed = { "com.unity.netcode.gameobjects", "com.unity.services.multiplayer", "com.unity.inputsystem" };
    static ListRequest list; static AddAndRemoveRequest add;

    static TCPackageInstaller()
    {
        if (SessionState.GetBool("TC_pkg_checked", false)) return;
        SessionState.SetBool("TC_pkg_checked", true);
        list = Client.List(true, false);
        EditorApplication.update += Tick;
    }

    [MenuItem("TreeClimbers/0 - Gerekli Paketleri Yükle")]
    static void Manual() { list = Client.List(true, false); EditorApplication.update += Tick; }

    static void Tick()
    {
        if (list != null && list.IsCompleted)
        {
            var have = new HashSet<string>(); if (list.Status == StatusCode.Success) foreach (var p in list.Result) have.Add(p.name);
            list = null;
            var missing = new List<string>(); foreach (var n in Needed) if (!have.Contains(n)) missing.Add(n);
            if (missing.Count == 0) { EditorApplication.update -= Tick; return; }
            if (EditorUtility.DisplayDialog("Ağaç Tırmanıcıları", "Eksik paketler yüklenecek:\n" + string.Join("\n", missing) + "\n\nDevam?", "Yükle", "İptal"))
                add = Client.AddAndRemove(missing.ToArray(), null);
            else EditorApplication.update -= Tick;
        }
        if (add != null && add.IsCompleted)
        {
            Debug.Log("[TreeClimbers] Paket kurulumu: " + add.Status + (add.Status == StatusCode.Failure ? " " + add.Error.message : ""));
            add = null; EditorApplication.update -= Tick;
        }
    }
}
