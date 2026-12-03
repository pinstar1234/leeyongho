using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace InfraTown.Map
{
    [ExecuteAlways, RequireComponent(typeof(Terrain))]
    public sealed class MapBuildHills : MonoBehaviour
    {
        private const string DataName = "MapBuildHillTerrain";
        [SerializeField] private TerrainLayer meadow;
        private TerrainData temporaryData;

        private void OnEnable()
        {
#if UNITY_EDITOR
            // Asset creation must happen after scene deserialization and import finish.
            EditorApplication.delayCall += BindTerrain;
#else
            BindTerrain();
#endif
        }

        private void BindTerrain()
        {
            if (!this || !isActiveAndEnabled) return;

            var terrain = GetComponent<Terrain>();
            if (terrain.terrainData) return;

            var data = Resources.Load<TerrainData>(DataName);
            if (!data)
            {
                data = CreateHills();
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    AssetDatabase.CreateAsset(data, "Assets/Resources/" + DataName + ".asset");
                    foreach (var texture in data.alphamapTextures)
                    {
                        if (!AssetDatabase.Contains(texture))
                            AssetDatabase.AddObjectToAsset(texture, data);
                    }
                    EditorUtility.SetDirty(data);
                    AssetDatabase.SaveAssets();
                }
                else
#endif
                {
                    temporaryData = data;
                }
            }
            terrain.terrainData = data;
            terrain.Flush();
        }

        private TerrainData CreateHills()
        {
            const int samples = 257;
            var data = new TerrainData
            {
                name = DataName,
                heightmapResolution = samples,
                size = new Vector3(384f, 20f, 288f),
                alphamapResolution = 32
            };
            var size = data.size;
            var heights = new float[samples, samples];
            for (int z = 0; z < samples; z++)
            {
                for (int x = 0; x < samples; x++)
                {
                    float east = (x / (samples - 1f) - 0.5f) * size.x;
                    float north = (z / (samples - 1f) - 0.5f) * size.z;
                    // Distance from the 120 x 75.8904 m construction plane.
                    float dx = Mathf.Max(0f, Mathf.Abs(east) - 60f);
                    float dz = Mathf.Max(0f, Mathf.Abs(north) - 37.9452f);
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    float noise = Mathf.PerlinNoise(7f + east * 0.036f, 11f + north * 0.036f);
                    float broad = Mathf.PerlinNoise(41f + east * 0.015f, 63f + north * 0.015f);
                    float rise = Mathf.SmoothStep(0f, 1f, (distance - 1.6f) / (12f + broad * 12f));
                    heights[z, x] = rise * (0.18f + broad * 0.50f + noise * 0.25f);
                }
            }
            data.SetHeights(0, 0, heights);
            data.terrainLayers = new[] { meadow };
            var weights = new float[data.alphamapHeight, data.alphamapWidth, 1];
            for (int z = 0; z < weights.GetLength(0); z++)
                for (int x = 0; x < weights.GetLength(1); x++)
                    weights[z, x, 0] = 1f;
            data.SetAlphamaps(0, 0, weights);
            return data;
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorApplication.delayCall -= BindTerrain;
#endif
            if (temporaryData)
            {
                GetComponent<Terrain>().terrainData = null;
                Destroy(temporaryData);
            }
        }
    }
}
