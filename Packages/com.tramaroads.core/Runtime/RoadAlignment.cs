using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    [Serializable]
    public sealed class RoadAlignmentElement
    {
        [Min(0.01f)] public float length = 30f;
        [Tooltip("Signed curvature in 1/metres. Zero is straight; equal nonzero ends form an arc; different ends form a clothoid.")]
        public float startCurvature;
        public float endCurvature;
    }

    /// <summary>Arc-length parameterized line/arc/clothoid chain. Cached integration keeps repeated queries allocation-free.</summary>
    [Serializable]
    public sealed class RoadAlignment
    {
        public List<RoadAlignmentElement> elements = new List<RoadAlignmentElement>();
        [NonSerialized] private int cachedHash;
        [NonSerialized] private float[] stations;
        [NonSerialized] private Vector3[] positions;
        [NonSerialized] private double[] headings;
        [NonSerialized] private int[] owners;
        [NonSerialized] private float[] elementStarts;

        public float Length { get { Prepare(); return stations[stations.Length - 1]; } }
        public float MaximumCurvature
        {
            get
            {
                float result = 0f;
                foreach (var e in elements) if (e != null)
                    result = Mathf.Max(result, Mathf.Abs(e.startCurvature), Mathf.Abs(e.endCurvature));
                return result;
            }
        }

        public bool TryValidate(out string error)
        {
            error = null;
            if (elements == null || elements.Count == 0) { error = "Composite alignment needs at least one element."; return false; }
            float total = 0f;
            for (int i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                if (e == null || !Finite(e.length) || e.length < 0.01f || !Finite(e.startCurvature) ||
                    !Finite(e.endCurvature) || Mathf.Max(Mathf.Abs(e.startCurvature), Mathf.Abs(e.endCurvature)) > 2f)
                { error = "Invalid alignment element " + i + ". Length must be positive and curvature finite (radius >= 0.5 m)."; return false; }
                if (i > 0 && Mathf.Abs(elements[i - 1].endCurvature - e.startCurvature) > 0.00001f)
                { error = "Curvature is discontinuous at alignment element " + i + ". Add a transition."; return false; }
                total += e.length;
            }
            if (total > 100000f) { error = "Split alignments longer than 100 km into sections."; return false; }
            return true;
        }

        public void Evaluate(float station, out Vector3 position, out Quaternion rotation)
        {
            Prepare();
            float s = Mathf.Clamp(station, 0f, stations[stations.Length - 1]);
            int index = Array.BinarySearch(stations, s);
            if (index < 0) index = Mathf.Max(0, ~index - 1);
            if (index == stations.Length - 1)
            { position = positions[index]; rotation = Quaternion.Euler(0f, (float)(headings[index] * Mathf.Rad2Deg), 0f); return; }
            int owner = owners[index];
            var element = elements[owner];
            float from = stations[index] - elementStarts[owner];
            double heading = headings[index];
            position = positions[index] + Integrate(element, from, s - stations[index], heading);
            heading += Turn(element, from, s - stations[index]);
            rotation = Quaternion.Euler(0f, (float)(heading * Mathf.Rad2Deg), 0f);
        }

        public static RoadAlignment Loop(float radius, float degrees = 270f, float transitionLength = 20f)
        {
            if (!Finite(radius) || radius < 0.5f || !Finite(degrees) || Mathf.Abs(degrees) < 1f ||
                Mathf.Abs(degrees) >= 360f || !Finite(transitionLength) || transitionLength < 0f)
                throw new ArgumentException("Loop radius/angle/transition are invalid.");
            float k = Mathf.Sign(degrees) / radius;
            float arcLength = Mathf.Abs(degrees) * Mathf.Deg2Rad * radius - transitionLength;
            if (arcLength <= 0f) throw new ArgumentException("Transitions exceed the requested loop turn.");
            var result = new RoadAlignment();
            if (transitionLength > 0f) result.elements.Add(new RoadAlignmentElement { length = transitionLength, endCurvature = k });
            result.elements.Add(new RoadAlignmentElement { length = arcLength, startCurvature = k, endCurvature = k });
            if (transitionLength > 0f) result.elements.Add(new RoadAlignmentElement { length = transitionLength, startCurvature = k });
            return result;
        }

        private void Prepare()
        {
            int hash = 17;
            if (elements != null) foreach (var e in elements)
                unchecked { hash = hash * 31 + (e == null ? 0 : e.length.GetHashCode() ^ e.startCurvature.GetHashCode() * 397 ^ e.endCurvature.GetHashCode()); }
            if (stations != null && hash == cachedHash) return;
            if (!TryValidate(out string error)) throw new InvalidOperationException(error);
            var ss = new List<float>(); var pp = new List<Vector3>(); var hh = new List<double>(); var oo = new List<int>();
            elementStarts = new float[elements.Count];
            float cumulative = 0f; Vector3 p = Vector3.zero; double h = 0;
            for (int e = 0; e < elements.Count; e++)
            {
                var item = elements[e]; elementStarts[e] = cumulative;
                int count = Mathf.CeilToInt(item.length); float step = item.length / count;
                for (int j = 0; j < count; j++)
                {
                    ss.Add(cumulative + j * step); pp.Add(p); hh.Add(h); oo.Add(e);
                    p += Integrate(item, j * step, step, h); h += Turn(item, j * step, step);
                }
                cumulative += item.length;
            }
            ss.Add(cumulative); pp.Add(p); hh.Add(h); oo.Add(elements.Count - 1);
            stations = ss.ToArray(); positions = pp.ToArray(); headings = hh.ToArray(); owners = oo.ToArray(); cachedHash = hash;
        }

        private static double Turn(RoadAlignmentElement e, double start, double distance) =>
            (e.startCurvature + (e.endCurvature - e.startCurvature) * start / e.length) * distance +
            0.5 * (e.endCurvature - e.startCurvature) / e.length * distance * distance;

        private static Vector3 Integrate(RoadAlignmentElement e, double start, double distance, double heading)
        {
            // Four-point Gauss-Legendre integration over <=1 m cache intervals.
            double x = 0, z = 0;
            Accumulate(e, start, distance, heading, 0.0694318442029737, 0.173927422568727, ref x, ref z);
            Accumulate(e, start, distance, heading, 0.330009478207572, 0.326072577431273, ref x, ref z);
            Accumulate(e, start, distance, heading, 0.669990521792428, 0.326072577431273, ref x, ref z);
            Accumulate(e, start, distance, heading, 0.930568155797026, 0.173927422568727, ref x, ref z);
            return new Vector3((float)(x * distance), 0f, (float)(z * distance));
        }
        private static void Accumulate(RoadAlignmentElement e, double start, double distance, double heading,
            double t, double weight, ref double x, ref double z)
        { double a = heading + Turn(e, start, distance * t); x += Math.Sin(a) * weight; z += Math.Cos(a) * weight; }
        internal static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}
