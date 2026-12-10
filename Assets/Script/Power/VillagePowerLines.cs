using System.Collections.Generic;
using UnityEngine;

namespace InfraTown.Power
{
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class VillagePowerLines : MonoBehaviour
    {
        [SerializeField] private Transform startingPoles;
        private readonly List<Transform> poles = new List<Transform>();
        private readonly List<Matrix4x4> lastTransforms = new List<Matrix4x4>();
        private int lastRevision = -1;
        private Mesh mesh;
        private Matrix4x4 lastNetworkTransform;

        private void LateUpdate()
        {
            bool changed = mesh == null;
            if (Application.IsPlaying(gameObject))
            {
                if (lastRevision != UtilityPoleInstance.LayoutRevision || changed)
                {
                    lastRevision = UtilityPoleInstance.LayoutRevision;
                    poles.Clear();
                    foreach (var pole in FindObjectsOfType<UtilityPoleInstance>())
                        if (pole.isActiveAndEnabled && pole.gameObject.scene == gameObject.scene)
                            poles.Add(pole.transform);
                    changed = true;
                }
            }
            else
            {
                lastRevision = -1;
                poles.Clear();
                if (startingPoles)
                    foreach (Transform pole in startingPoles)
                        if (pole.gameObject.activeInHierarchy) poles.Add(pole);
            }

            changed |= lastTransforms.Count != poles.Count || lastNetworkTransform != transform.localToWorldMatrix;
            for (int i = 0; !changed && i < poles.Count; i++)
                changed = lastTransforms[i] != poles[i].localToWorldMatrix;
            if (!changed) return;

            lastTransforms.Clear();
            foreach (var pole in poles) lastTransforms.Add(pole.localToWorldMatrix);
            lastNetworkTransform = transform.localToWorldMatrix;
            Rebuild();
        }

        private void Rebuild()
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = "Overhead power lines", hideFlags = HideFlags.DontSave };
                GetComponent<MeshFilter>().sharedMesh = mesh;
            }
            mesh.Clear();
            if (poles.Count < 2) return;

            // Prim's minimum spanning tree connects every pole without redundant spans.
            var distances = new float[poles.Count];
            var parents = new int[poles.Count];
            var connected = new bool[poles.Count];
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 1; i < distances.Length; i++) distances[i] = float.PositiveInfinity;
            for (int step = 0; step < poles.Count; step++)
            {
                int next = -1;
                for (int i = 0; i < poles.Count; i++)
                    if (!connected[i] && (next < 0 || distances[i] < distances[next])) next = i;
                connected[next] = true;
                if (step > 0)
                {
                    var a = poles[parents[next]];
                    var b = poles[next];
                    float sign = Vector3.Dot(a.right, b.right) < 0f ? -1f : 1f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var start = a.TransformPoint(new Vector3(side * 0.5f, 2.56f, 0));
                        var end = b.TransformPoint(new Vector3(side * sign * 0.5f, 2.56f, 0));
                        AddCable(start, end, vertices, triangles);
                    }
                }
                for (int i = 0; i < poles.Count; i++)
                {
                    float distance = (poles[next].position - poles[i].position).sqrMagnitude;
                    if (connected[i] || distance >= distances[i]) continue;
                    distances[i] = distance;
                    parents[i] = next;
                }
            }
            mesh.indexFormat = vertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
        }

        private void AddCable(Vector3 a, Vector3 b, List<Vector3> vertices, List<int> triangles)
        {
            const int segments = 12;
            const int sides = 5;
            const float radius = 0.038f;
            var direction = b - a;
            var lateral = Vector3.Cross(Vector3.up, direction).normalized;
            float sag = Mathf.Min(direction.magnitude * 0.035f, 0.65f);
            int first = vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                var center = a + direction * t - Vector3.up * (4f * sag * t * (1f - t));
                var tangent = direction - Vector3.up * (4f * sag * (1f - 2f * t));
                var vertical = Vector3.Cross(tangent, lateral).normalized;
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * (2f * Mathf.PI / sides);
                    var offset = radius * (Mathf.Cos(angle) * lateral + Mathf.Sin(angle) * vertical);
                    vertices.Add(transform.InverseTransformPoint(center + offset));
                    if (i == segments) continue;
                    int left = first + i * sides + j;
                    int right = first + i * sides + (j + 1) % sides;
                    triangles.Add(left); triangles.Add(right); triangles.Add(left + sides);
                    triangles.Add(right); triangles.Add(right + sides); triangles.Add(left + sides);
                }
            }
        }

        private void OnDisable()
        {
            if (!mesh) return;
            GetComponent<MeshFilter>().sharedMesh = null;
            if (Application.IsPlaying(gameObject)) Destroy(mesh);
            else DestroyImmediate(mesh);
            mesh = null;
        }
    }
}
