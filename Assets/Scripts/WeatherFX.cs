using UnityEngine;

public class WeatherFX : MonoBehaviour
{
    ParticleSystem rain; Light sun;
    void Start()
    {
        sun = RenderSettings.sun != null ? RenderSettings.sun : FindFirstObjectByType<Light>();
        var go = new GameObject("Rain"); go.transform.rotation = Quaternion.Euler(90, 0, 0);
        rain = go.AddComponent<ParticleSystem>();
        var main = rain.main; main.loop = true; main.startLifetime = 1.2f; main.startSpeed = 26f; main.startSize = 0.05f;
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 4000; main.startColor = new Color(0.75f, 0.85f, 1f, 0.6f);
        var sh = rain.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(40, 40, 1);
        var em = rain.emission; em.rateOverTime = 1800f;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 3f; r.velocityScale = 0.05f;
        r.sharedMaterial = GameAssets.Mat(new Color(0.8f, 0.9f, 1f));
        RenderSettings.fog = true;
    }
    void Update()
    {
        var gm = GameManager.I; if (gm == null || !gm.IsSpawned) return;
        float t = gm.TimeOfDay01; var w = gm.W;
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(8f, 172f, t), -30f, 0);
            float day = Mathf.Clamp(Mathf.Sin(t * Mathf.PI) * 1.4f, 0.15f, 1.1f);
            sun.intensity = day * (w == Weather.Rainy ? 0.5f : w == Weather.Windy ? 0.8f : 1f);
            sun.color = Color.Lerp(new Color(1f, 0.6f, 0.4f), Color.white, Mathf.Clamp01(Mathf.Sin(t * Mathf.PI) * 2f));
        }
        RenderSettings.fogDensity = w == Weather.Rainy ? 0.012f : w == Weather.Windy ? 0.005f : 0.0022f;
        RenderSettings.fogColor = w == Weather.Rainy ? new Color(0.45f, 0.5f, 0.55f) : new Color(0.7f, 0.8f, 0.9f);
        var cam = Camera.main;
        if (cam != null && rain != null)
        {
            rain.transform.position = cam.transform.position + Vector3.up * 14f;
            var em = rain.emission; em.enabled = w == Weather.Rainy;
        }
    }
}
