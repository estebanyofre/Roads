using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadVerticalTangentMode
    {
        Automatic,
        Manual
    }

    [Serializable]
    public sealed class RoadVerticalKey
    {
        [Min(0f)] public float station;
        public float elevation;
        public RoadVerticalTangentMode tangentMode = RoadVerticalTangentMode.Automatic;
        [Tooltip("Signed rise over run, expressed as a percentage. Used when Tangent Mode is Manual.")]
        public float gradePercent;
    }

    /// <summary>
    /// Relative elevation profile evaluated with cubic Hermite interpolation. An empty profile is
    /// flat. Stations use the section's horizontal PathLength so existing serialized distances do
    /// not change when elevation is introduced.
    /// </summary>
    [Serializable]
    public sealed class RoadVerticalProfile
    {
        public const float DesignWarningGradePercent = 8f;
        public const float TechnicalMaximumGradePercent = 20f;
        private const float StationTolerance = 0.0001f;

        public List<RoadVerticalKey> keys = new List<RoadVerticalKey>();

        private struct KeySnapshot
        {
            public RoadVerticalKey Reference;
            public float Station, Elevation, Grade;
            public RoadVerticalTangentMode Mode;
        }
        [NonSerialized] private List<RoadVerticalKey> cachedSorted;
        [NonSerialized] private KeySnapshot[] cachedKeys;
        [NonSerialized] private float cachedPathLength;
        [NonSerialized] private bool cachedValid;
        [NonSerialized] private string cachedError;

        public bool IsFlat
        {
            get
            {
                if (keys == null || keys.Count == 0)
                    return true;
                foreach (RoadVerticalKey key in keys)
                {
                    if (key != null && (Mathf.Abs(key.elevation) > 0.0001f ||
                                        key.tangentMode == RoadVerticalTangentMode.Manual &&
                                        Mathf.Abs(key.gradePercent) > 0.0001f))
                        return false;
                }
                return true;
            }
        }

        public bool TryValidate(float pathLength, out string error, out string warning)
        {
            error = null;
            warning = null;
            if (!IsFinite(pathLength) || pathLength <= 0f)
            {
                error = "The road path length must be finite and greater than zero.";
                return false;
            }

            if (!TryGetSortedKeys(pathLength, out List<RoadVerticalKey> sorted, out error))
                return false;
            if (sorted.Count == 0)
                return true;

            if (sorted.Count > 1)
            {
                if (sorted[0].station > StationTolerance &&
                    Mathf.Abs(GetTangent(sorted, 0) * 100f) > 0.001f)
                {
                    error = "The vertical profile has a grade discontinuity before its first interior key " +
                            "because the profile is held constant outside the keyed range.";
                    return false;
                }

                int lastKey = sorted.Count - 1;
                if (sorted[lastKey].station < pathLength - StationTolerance &&
                    Mathf.Abs(GetTangent(sorted, lastKey) * 100f) > 0.001f)
                {
                    error = "The vertical profile has a grade discontinuity after its last interior key " +
                            "because the profile is held constant outside the keyed range.";
                    return false;
                }
            }

            float peakGrade = 0f;
            for (int i = 0; i < sorted.Count; i++)
            {
                RoadVerticalKey key = sorted[i];
                if (key.tangentMode == RoadVerticalTangentMode.Manual)
                    peakGrade = Mathf.Max(peakGrade, Mathf.Abs(key.gradePercent));
            }

            for (int i = 0; i + 1 < sorted.Count; i++)
            {
                RoadVerticalKey a = sorted[i];
                RoadVerticalKey b = sorted[i + 1];
                float span = b.station - a.station;
                float secantPercent = Mathf.Abs((b.elevation - a.elevation) / span * 100f);
                if (secantPercent > TechnicalMaximumGradePercent + 0.001f)
                {
                    error = "Vertical profile segment " + i + " exceeds the technical maximum grade of " +
                            TechnicalMaximumGradePercent.ToString("0.#") + "%.";
                    return false;
                }

                float m0 = GetTangent(sorted, i);
                float m1 = GetTangent(sorted, i + 1);
                float segmentPeak = GetPeakGradePercent(a.elevation, b.elevation, span, m0, m1);
                peakGrade = Mathf.Max(peakGrade, segmentPeak);
                if (segmentPeak > TechnicalMaximumGradePercent + 0.001f)
                {
                    error = "Hermite interpolation between stations " + a.station.ToString("0.###") +
                            " m and " + b.station.ToString("0.###") +
                            " m exceeds the technical maximum grade of " +
                            TechnicalMaximumGradePercent.ToString("0.#") + "%.";
                    return false;
                }
            }

            if (peakGrade > TechnicalMaximumGradePercent + 0.001f)
            {
                error = "A manual vertical tangent exceeds the technical maximum grade of " +
                        TechnicalMaximumGradePercent.ToString("0.#") + "%.";
                return false;
            }
            if (peakGrade > DesignWarningGradePercent + 0.001f)
            {
                warning = "Vertical profile reaches approximately " + peakGrade.ToString("0.#") +
                          "% grade, above the provisional " +
                          DesignWarningGradePercent.ToString("0.#") + "% design warning threshold.";
            }
            return true;
        }

        /// <summary>Evaluates elevation in metres and signed grade in percent.</summary>
        public void Evaluate(float station, float pathLength, out float elevation, out float gradePercent)
        {
            elevation = 0f;
            gradePercent = 0f;
            if (!TryGetSortedKeys(pathLength, out List<RoadVerticalKey> sorted, out _) || sorted.Count == 0)
                return;

            float clampedStation = Mathf.Clamp(station, 0f, pathLength);
            if (sorted.Count == 1)
            {
                RoadVerticalKey key = sorted[0];
                if (key.tangentMode == RoadVerticalTangentMode.Manual)
                {
                    gradePercent = key.gradePercent;
                    elevation = key.elevation + (clampedStation - key.station) * key.gradePercent * 0.01f;
                }
                else
                {
                    elevation = key.elevation;
                }
                return;
            }
            if (clampedStation < sorted[0].station)
            {
                elevation = sorted[0].elevation;
                return;
            }
            int last = sorted.Count - 1;
            if (clampedStation > sorted[last].station)
            {
                elevation = sorted[last].elevation;
                return;
            }

            int segment = 0;
            while (segment + 1 < sorted.Count && clampedStation > sorted[segment + 1].station)
                segment++;

            RoadVerticalKey a = sorted[segment];
            RoadVerticalKey b = sorted[segment + 1];
            float span = b.station - a.station;
            float t = Mathf.Clamp01((clampedStation - a.station) / span);
            float m0 = GetTangent(sorted, segment);
            float m1 = GetTangent(sorted, segment + 1);
            EvaluateHermite(a.elevation, b.elevation, span, m0, m1, t,
                out elevation, out float gradeRatio);
            gradePercent = gradeRatio * 100f;
        }

        public float EvaluateElevation(float station, float pathLength)
        {
            Evaluate(station, pathLength, out float elevation, out _);
            return elevation;
        }

        public float EvaluateGradePercent(float station, float pathLength)
        {
            Evaluate(station, pathLength, out _, out float gradePercent);
            return gradePercent;
        }

        /// <summary>
        /// Returns a conservative exact bound for the rate of change of grade, in percentage
        /// points per metre, on a range contained by the profile's key boundaries.
        /// </summary>
        public float GetMaximumGradeDerivativePercent(float start, float end, float pathLength)
        {
            if (!TryGetSortedKeys(pathLength, out List<RoadVerticalKey> sorted, out _) || sorted.Count < 2)
                return 0f;

            start = Mathf.Clamp(start, 0f, pathLength);
            end = Mathf.Clamp(end, 0f, pathLength);
            if (end < start)
            {
                float swap = start;
                start = end;
                end = swap;
            }

            float maximum = 0f;
            for (int i = 0; i + 1 < sorted.Count; i++)
            {
                RoadVerticalKey a = sorted[i];
                RoadVerticalKey b = sorted[i + 1];
                float segmentStart = Mathf.Max(start, a.station);
                float segmentEnd = Mathf.Min(end, b.station);
                if (segmentEnd < segmentStart)
                    continue;

                float span = b.station - a.station;
                float m0 = GetTangent(sorted, i);
                float m1 = GetTangent(sorted, i + 1);
                float cubic = 2f * a.elevation - 2f * b.elevation + span * (m0 + m1);
                float quadratic = -3f * a.elevation + 3f * b.elevation -
                                  span * (2f * m0 + m1);
                float startT = Mathf.Clamp01((segmentStart - a.station) / span);
                float endT = Mathf.Clamp01((segmentEnd - a.station) / span);
                maximum = Mathf.Max(maximum,
                    Mathf.Abs((6f * cubic * startT + 2f * quadratic) / (span * span)) * 100f,
                    Mathf.Abs((6f * cubic * endT + 2f * quadratic) / (span * span)) * 100f);
            }
            return maximum;
        }

        private bool TryGetSortedKeys(float pathLength, out List<RoadVerticalKey> sorted, out string error)
        {
            int count = keys != null ? keys.Count : 0;
            bool matches = cachedSorted != null && cachedKeys != null && cachedKeys.Length == count &&
                cachedPathLength.Equals(pathLength);
            for (int i = 0; matches && i < count; i++)
            {
                RoadVerticalKey key = keys[i]; KeySnapshot previous = cachedKeys[i];
                matches = ReferenceEquals(previous.Reference, key) && (key == null ||
                    previous.Station.Equals(key.station) && previous.Elevation.Equals(key.elevation) &&
                    previous.Grade.Equals(key.gradePercent) && previous.Mode == key.tangentMode);
            }
            if (!matches)
            {
                cachedValid = BuildSortedKeys(pathLength, out cachedSorted, out cachedError);
                if (cachedKeys == null || cachedKeys.Length != count) cachedKeys = new KeySnapshot[count];
                for (int i = 0; i < count; i++)
                {
                    RoadVerticalKey key = keys[i];
                    cachedKeys[i] = key == null ? default : new KeySnapshot { Reference = key,
                        Station = key.station, Elevation = key.elevation, Grade = key.gradePercent, Mode = key.tangentMode };
                }
                cachedPathLength = pathLength;
            }
            sorted = cachedSorted; error = cachedError;
            return cachedValid;
        }

        private bool BuildSortedKeys(float pathLength, out List<RoadVerticalKey> sorted, out string error)
        {
            sorted = new List<RoadVerticalKey>();
            error = null;
            if (keys == null || keys.Count == 0)
                return true;

            foreach (RoadVerticalKey key in keys)
            {
                if (key == null)
                {
                    error = "Vertical profile contains a null key.";
                    return false;
                }
                if (!IsFinite(key.station) || !IsFinite(key.elevation) || !IsFinite(key.gradePercent))
                {
                    error = "Vertical profile keys must contain only finite values.";
                    return false;
                }
                if (key.station < -StationTolerance || key.station > pathLength + StationTolerance)
                {
                    error = "Vertical profile key at " + key.station.ToString("0.###") +
                            " m lies outside the section path.";
                    return false;
                }
                if (key.tangentMode == RoadVerticalTangentMode.Manual &&
                    Mathf.Abs(key.gradePercent) > TechnicalMaximumGradePercent + 0.001f)
                {
                    error = "Manual grade at station " + key.station.ToString("0.###") +
                            " m exceeds the technical maximum of " +
                            TechnicalMaximumGradePercent.ToString("0.#") + "%.";
                    return false;
                }
                sorted.Add(key);
            }

            sorted.Sort((a, b) => a.station.CompareTo(b.station));
            for (int i = 1; i < sorted.Count; i++)
            {
                if (sorted[i].station - sorted[i - 1].station <= StationTolerance)
                {
                    error = "Vertical profile contains duplicate stations near " +
                            sorted[i].station.ToString("0.###") + " m.";
                    return false;
                }
            }
            return true;
        }

        private static float GetTangent(IReadOnlyList<RoadVerticalKey> sorted, int index)
        {
            RoadVerticalKey key = sorted[index];
            if (key.tangentMode == RoadVerticalTangentMode.Manual)
                return key.gradePercent / 100f;
            if (sorted.Count <= 1)
                return 0f;
            if (index == 0)
                return Secant(sorted[0], sorted[1]);
            if (index == sorted.Count - 1)
                return Secant(sorted[index - 1], sorted[index]);

            RoadVerticalKey previous = sorted[index - 1];
            RoadVerticalKey next = sorted[index + 1];
            return (next.elevation - previous.elevation) / (next.station - previous.station);
        }

        private static float Secant(RoadVerticalKey a, RoadVerticalKey b)
        {
            return (b.elevation - a.elevation) / (b.station - a.station);
        }

        private static void EvaluateHermite(float y0, float y1, float span, float m0, float m1,
            float t, out float elevation, out float grade)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            elevation = (2f * t3 - 3f * t2 + 1f) * y0 +
                        (t3 - 2f * t2 + t) * span * m0 +
                        (-2f * t3 + 3f * t2) * y1 +
                        (t3 - t2) * span * m1;

            float derivativeByT = (6f * t2 - 6f * t) * y0 +
                                  (3f * t2 - 4f * t + 1f) * span * m0 +
                                  (-6f * t2 + 6f * t) * y1 +
                                  (3f * t2 - 2f * t) * span * m1;
            grade = derivativeByT / span;
        }

        private static float GetPeakGradePercent(float y0, float y1, float span, float m0, float m1)
        {
            float a = 2f * y0 - 2f * y1 + span * (m0 + m1);
            float b = -3f * y0 + 3f * y1 - span * (2f * m0 + m1);
            float c = span * m0;
            float peak = Mathf.Max(Mathf.Abs(c / span), Mathf.Abs((3f * a + 2f * b + c) / span));
            if (Mathf.Abs(a) > 0.000001f)
            {
                float criticalT = -b / (3f * a);
                if (criticalT > 0f && criticalT < 1f)
                    peak = Mathf.Max(peak, Mathf.Abs((3f * a * criticalT * criticalT +
                                                     2f * b * criticalT + c) / span));
            }
            return peak * 100f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
