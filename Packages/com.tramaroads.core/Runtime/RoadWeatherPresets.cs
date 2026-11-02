using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadWeatherPreset
    {
        Normal,
        Rain,
        DryDusty
    }

    /// <summary>One weather look: asphalt state, rain for VFX controllers, sun and fog.</summary>
    [Serializable]
    public sealed class RoadWeatherLook
    {
        public string label = "Normal";
        public RoadSurfaceSettings surface = new RoadSurfaceSettings();
        [Tooltip("Sun intensity as a fraction of the intensity captured when the component starts.")]
        [Range(0f, 2f)] public float sunIntensityScale = 1f;
        public Color sunColor = Color.white;
        public bool fog;
        public Color fogColor = new Color(0.55f, 0.58f, 0.62f);
        [Tooltip("Exponential fog density: 0.002 keeps about 80 % visibility at 100 m.")]
        [Min(0f)] public float fogDensity = 0.002f;
        [Tooltip("Shows the optional falling-rain effect object.")]
        public bool rainEffect;
    }

    /// <summary>
    /// Switches every road piece in the scene between weather presets (normal, rain, dry and dusty) to
    /// preview how surfaces and road VFX look. Shows buttons in Play mode; the inspector has the same buttons
    /// in Edit mode. Only surface values are changed, so meshes are not rebuilt.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Weather Presets")]
    public sealed class RoadWeatherPresets : MonoBehaviour
    {
        public RoadWeatherPreset current = RoadWeatherPreset.Normal;
        public RoadWeatherLook normal = Normal();
        public RoadWeatherLook rain = Rain();
        public RoadWeatherLook dryDusty = DryDusty();
        [Tooltip("Directional light dimmed and tinted by the presets. Empty leaves lighting unchanged.")]
        public Light sun;
        [Tooltip("Optional falling-rain object (for example a particle system that plays on awake). It is active only in " +
                 "Play mode and only for presets that ask for it.")]
        public GameObject rainEffect;
        [Tooltip("Keeps the rain effect above this camera. Empty uses Camera.main.")]
        public Camera followCamera;
        public bool showButtons = true;
        public string title = "Weather";
        public Vector2 panelPosition = new Vector2(12f, 12f);

        [SerializeField, HideInInspector] private float baseSunIntensity = -1f;

        /// <summary>Pieces changed by the last <see cref="Apply"/>.</summary>
        public int LastAppliedCount { get; private set; }

        public RoadWeatherLook Look(RoadWeatherPreset preset) =>
            preset == RoadWeatherPreset.Rain ? rain : preset == RoadWeatherPreset.DryDusty ? dryDusty : normal;

        /// <summary>Road pieces of the component's scene that a preset changes.</summary>
        public List<MonoBehaviour> FindHosts()
        {
            var hosts = new List<MonoBehaviour>();
            foreach (MonoBehaviour item in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                if (item is IRoadSurfaceHost && item.gameObject.scene == gameObject.scene)
                    hosts.Add(item);
            return hosts;
        }

        public void Apply(RoadWeatherPreset preset)
        {
            current = preset;
            RoadWeatherLook look = Look(preset);
            int count = 0;
            foreach (MonoBehaviour item in FindHosts())
            {
                var host = (IRoadSurfaceHost)item;
                look.surface.ApplyTo(host);
                host.RefreshSurfacePreview();
                RoadVfxController vfx = item.GetComponent<RoadVfxController>();
                if (vfx != null)
                {
                    vfx.rainfall = Mathf.Clamp01(look.surface.rainfall);
                    if (look.surface.rainfall <= 0f && Application.isPlaying)
                        vfx.ClearEffects();
                }
                count++;
            }
            LastAppliedCount = count;

            if (sun != null)
            {
                if (baseSunIntensity < 0f)
                    baseSunIntensity = sun.intensity;
                sun.intensity = baseSunIntensity * look.sunIntensityScale;
                sun.color = look.sunColor;
            }
            RenderSettings.fog = look.fog;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = look.fogColor;
            RenderSettings.fogDensity = look.fogDensity;
            if (rainEffect != null)
                rainEffect.SetActive(look.rainEffect && Application.isPlaying);
        }

        private void OnEnable()
        {
            if (sun != null && baseSunIntensity < 0f)
                baseSunIntensity = sun.intensity;
        }

        private void Start()
        {
            if (Application.isPlaying)
                Apply(current);
        }

        private void LateUpdate()
        {
            if (rainEffect == null || !rainEffect.activeSelf || !Application.isPlaying)
                return;
            Camera view = followCamera != null ? followCamera : Camera.main;
            if (view != null)
                rainEffect.transform.position = view.transform.position + Vector3.up * 18f;
        }

        private void OnGUI()
        {
            if (!showButtons || !Application.isPlaying)
                return;
            const float width = 170f;
            GUILayout.BeginArea(new Rect(panelPosition.x, panelPosition.y, width, 150f), title, GUI.skin.window);
            foreach (RoadWeatherPreset preset in (RoadWeatherPreset[])Enum.GetValues(typeof(RoadWeatherPreset)))
            {
                bool active = preset == current;
                GUI.enabled = !active;
                if (GUILayout.Button((active ? "● " : string.Empty) + Look(preset).label, GUILayout.Height(28f)))
                    Apply(preset);
            }
            GUI.enabled = true;
            GUILayout.EndArea();
        }

        private static RoadWeatherLook Normal() => new RoadWeatherLook { label = "Normal" };

        private static RoadWeatherLook Rain() => new RoadWeatherLook
        {
            label = "Rain",
            surface = new RoadSurfaceSettings { wetness = 0.9f, puddleCoverage = 0.65f, rainfall = 1f },
            sunIntensityScale = 0.35f,
            sunColor = new Color(0.72f, 0.78f, 0.9f),
            fog = true,
            fogColor = new Color(0.5f, 0.54f, 0.6f),
            fogDensity = 0.0022f,
            rainEffect = true
        };

        private static RoadWeatherLook DryDusty() => new RoadWeatherLook
        {
            label = "Dry and dusty",
            surface = new RoadSurfaceSettings { dirtAmount = 0.8f },
            sunIntensityScale = 1.15f,
            sunColor = new Color(1f, 0.9f, 0.74f),
            fog = true,
            fogColor = new Color(0.78f, 0.7f, 0.56f),
            fogDensity = 0.0012f
        };
    }
}
