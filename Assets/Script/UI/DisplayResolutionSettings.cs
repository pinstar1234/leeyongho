using System.Collections.Generic;
using UnityEngine;

namespace InfraTown.UI
{
    internal static class DisplayResolutionSettings
    {
        private const string WidthKey = "InfraTown.ResolutionWidth";
        private const string HeightKey = "InfraTown.ResolutionHeight";
        private static bool restored;

        private static Vector2Int Current => new Vector2Int(Screen.width, Screen.height);
        private static Vector2Int Saved => new Vector2Int(PlayerPrefs.GetInt(WidthKey), PlayerPrefs.GetInt(HeightKey));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession() => restored = false;

        internal static void Restore()
        {
            if (restored) return;
            restored = true;

            Vector2Int saved = Saved;
            if (saved.x > 0 && saved.y > 0 && saved != Current && GetOptions().Contains(saved))
                SetResolution(saved);
        }

        internal static List<Vector2Int> GetOptions()
        {
            var options = new HashSet<Vector2Int> { Current };
            foreach (var mode in Screen.resolutions)
                if (mode.width >= 800 && mode.height >= 600)
                    options.Add(new Vector2Int(mode.width, mode.height));

            var sorted = new List<Vector2Int>(options);
            sorted.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return sorted;
        }

        internal static int InitialIndex(List<Vector2Int> options)
        {
            int savedIndex = options.IndexOf(Saved);
            return savedIndex >= 0 ? savedIndex : options.IndexOf(Current);
        }

        internal static void Apply(Vector2Int resolution)
        {
            SetResolution(resolution);
            PlayerPrefs.SetInt(WidthKey, resolution.x);
            PlayerPrefs.SetInt(HeightKey, resolution.y);
            PlayerPrefs.Save();
        }

        private static void SetResolution(Vector2Int resolution) =>
            Screen.SetResolution(resolution.x, resolution.y, Screen.fullScreenMode);
    }
}
