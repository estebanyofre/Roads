using UnityEngine;

namespace TramaRoads
{
    [CreateAssetMenu(menuName = "Trama Roads/VFX/Profile", fileName = "RoadVfxProfile")]
    public sealed class RoadVfxProfile : ScriptableObject
    {
        public bool rainRipples = true;
        public bool vehicleSpray = true;
        public bool vehicleDust = true;
        [Range(8, 512)] public int maximumParticles = 128;
        [Min(1f)] public float visibilityDistance = 45f;
        [Tooltip("Base impacts per second for the entire section, multiplied by Rainfall, Wetness and Puddle Coverage. This is an emission rate, not the simultaneous particle count.")]
        [Min(0f)] public float rainImpactsPerSecond = 12f;
        public bool checkRainOcclusion = true;
        public LayerMask rainOcclusionLayers = ~0;
        [Min(0.1f)] public float rainCeilingCheckHeight = 30f;
        [Tooltip("Lifetime in seconds. Approximate simultaneous ripples = effective impacts per second × lifetime, limited by the shared particle budget and reduced by occlusion.")]
        [Range(0.05f, 2f)] public float rippleLifetime = 0.8f;
        [Range(0.05f, 1f)] public float rippleDiameter = 0.45f;
        [Min(0f)] public float minimumVehicleSpeed = 2f;
        [Min(0.02f)] public float wheelEmissionInterval = 0.08f;
        [Range(0.05f, 2f)] public float sprayLifetime = 0.65f;
        [Range(0.1f, 5f)] public float dustLifetime = 1.8f;
        public Color waterColor = new Color(0.65f, 0.75f, 0.82f, 0.28f);
        public Color dustColor = new Color(0.48f, 0.39f, 0.27f, 0.18f);
        [Tooltip("Assign the VFX material supplied by the active URP/HDRP visual package. No error or temporary material is created.")]
        public Material rippleMaterial;
        public Material sprayMaterial;
        public Material dustMaterial;

        public bool TryValidate(out string reason)
        {
            if (maximumParticles < 8 || maximumParticles > 512 || !Positive(visibilityDistance) ||
                !Nonnegative(rainImpactsPerSecond) || !Positive(rainCeilingCheckHeight) || !Positive(rippleLifetime) || !Positive(rippleDiameter) ||
                !Nonnegative(minimumVehicleSpeed) || !Positive(wheelEmissionInterval) ||
                !Positive(sprayLifetime) || !Positive(dustLifetime))
            { reason = "VFX requires finite positive dimensions/lifetimes and a particle budget between 8 and 512."; return false; }
            if (!Finite(waterColor) || !Finite(dustColor))
            { reason = "VFX colors must be finite."; return false; }
            if ((rainRipples && !Usable(rippleMaterial)) || (vehicleSpray && !Usable(sprayMaterial)) ||
                (vehicleDust && !Usable(dustMaterial)))
            { reason = "Assign supported VFX materials for every enabled effect."; return false; }
            reason = null;
            return true;
        }

        private static bool Usable(Material value) => value != null && value.shader != null &&
            value.shader.isSupported && value.shader.name != "Hidden/InternalErrorShader";
        private static bool Positive(float value) => Nonnegative(value) && value > 0f;
        private static bool Nonnegative(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        private static bool Finite(Color value) => Nonnegative(Mathf.Abs(value.r)) && Nonnegative(Mathf.Abs(value.g)) &&
            Nonnegative(Mathf.Abs(value.b)) && Nonnegative(Mathf.Abs(value.a));
    }
}
