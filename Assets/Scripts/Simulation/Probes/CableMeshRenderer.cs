using UnityEngine;
using UnityEngine.Rendering;

namespace TechnicalAssessment.Simulation.Probes
{
    /// <summary>
    /// Draws a round test-lead cable between two transforms (meter socket and probe back)
    /// as a tube mesh along a sagging cubic Bezier curve. The mesh is rebuilt only when
    /// either end moves, and all buffers are allocated once, so dragging causes no garbage.
    /// Runs in edit mode as well so the cables are visible while laying out the scene.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CableMeshRenderer : MonoBehaviour
    {
        [Header("Ends")]
        [Tooltip("Socket the cable is plugged into.")]
        [SerializeField] private Transform start;

        [Tooltip("Direction the cable leaves the socket, in the socket's local space.")]
        [SerializeField] private Vector3 startDirection = Vector3.forward;

        [Tooltip("Anchor at the back of the probe.")]
        [SerializeField] private Transform end;

        [Tooltip("Direction the cable leaves the probe, in the anchor's local space.")]
        [SerializeField] private Vector3 endDirection = Vector3.up;

        [Header("Shape")]
        [SerializeField, Min(0.0005f)] private float radius = 0.0022f;

        [Tooltip("How far the cable runs straight out of each end before curving.")]
        [SerializeField, Min(0f)] private float tangentLength = 0.05f;

        [Tooltip("Downward sag as a fraction of the distance between the ends.")]
        [SerializeField, Range(0f, 1f)] private float sag = 0.3f;

        [Tooltip("World height the cable cannot sink below (the table top).")]
        [SerializeField] private float floorHeight;

        [Header("Resolution")]
        [SerializeField, Range(4, 64)] private int segments = 28;
        [SerializeField, Range(3, 16)] private int sides = 8;

        private Mesh mesh;
        private Vector3[] centers;
        private Vector3[] vertices;
        private Vector3[] normals;
        private int builtSegments;
        private int builtSides;

        private Vector3 lastStartPos;
        private Vector3 lastEndPos;
        private Quaternion lastStartRot;
        private Quaternion lastEndRot;
        private bool dirty = true;

        /// <summary>Assigns both ends (used by scene setup tools).</summary>
        public void SetEnds(Transform socket, Transform probeAnchor)
        {
            start = socket;
            end = probeAnchor;
            dirty = true;
        }

        public void SetFloorHeight(float height)
        {
            floorHeight = height;
            dirty = true;
        }

        /// <summary>Rebuilds the cable immediately (e.g. after ends were assigned in the editor).</summary>
        public void Refresh()
        {
            dirty = true;
            Rebuild();
        }

        private void OnEnable()
        {
            dirty = true;
            EnsureMesh();
            Rebuild();
        }

        private void OnDisable()
        {
            if (mesh == null) return;
            GetComponent<MeshFilter>().sharedMesh = null;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
            mesh = null;
        }

        private void OnValidate()
        {
            dirty = true;
        }

        private void LateUpdate()
        {
            if (start == null || end == null) return;

            if (!dirty
                && start.position == lastStartPos && end.position == lastEndPos
                && start.rotation == lastStartRot && end.rotation == lastEndRot)
            {
                return;
            }

            Rebuild();
        }

        private void EnsureMesh()
        {
            if (mesh != null && builtSegments == segments && builtSides == sides) return;

            if (mesh == null)
            {
                mesh = new Mesh { name = "Cable (generated)", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                GetComponent<MeshFilter>().sharedMesh = mesh;
            }

            int ringCount = segments + 1;
            centers = new Vector3[ringCount];
            vertices = new Vector3[ringCount * sides];
            normals = new Vector3[ringCount * sides];

            var triangles = new int[segments * sides * 6];
            int t = 0;
            for (int s = 0; s < segments; s++)
            {
                int ring = s * sides;
                int next = ring + sides;
                for (int i = 0; i < sides; i++)
                {
                    int i1 = (i + 1) % sides;
                    // clockwise when seen from outside the tube (Unity front faces)
                    triangles[t++] = ring + i;
                    triangles[t++] = ring + i1;
                    triangles[t++] = next + i;
                    triangles[t++] = ring + i1;
                    triangles[t++] = next + i1;
                    triangles[t++] = next + i;
                }
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            builtSegments = segments;
            builtSides = sides;

            var meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
        }

        private void Rebuild()
        {
            if (start == null || end == null) return;
            EnsureMesh();

            Vector3 p0 = start.position;
            Vector3 p3 = end.position;
            float sagDepth = sag * Vector3.Distance(p0, p3);

            // Ends leave straight out of the socket / probe; gravity is added as a droop that is
            // zero (with zero slope) at both ends, so the cable never dives back into the meter.
            Vector3 p1 = p0 + start.TransformDirection(startDirection).normalized * tangentLength;
            Vector3 p2 = p3 + end.TransformDirection(endDirection).normalized * tangentLength;

            float minY = floorHeight + radius;
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float droop = 16f * u * u * (1f - u) * (1f - u);
                Vector3 c = Bezier(p0, p1, p2, p3, u) + Vector3.down * (sagDepth * droop);
                // keep the cable resting on the table instead of passing through it
                if (i > 0 && i < segments && c.y < minY) c.y = minY;
                centers[i] = c;
            }

            BuildTube();

            lastStartPos = start.position;
            lastEndPos = end.position;
            lastStartRot = start.rotation;
            lastEndRot = end.rotation;
            dirty = false;
        }

        private void BuildTube()
        {
            Matrix4x4 toLocal = transform.worldToLocalMatrix;

            // Parallel-transport a reference normal along the curve to avoid twisting.
            Vector3 tangent = (centers[1] - centers[0]).normalized;
            Vector3 normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.95f ? Vector3.up : Vector3.right).normalized;

            for (int i = 0; i <= segments; i++)
            {
                Vector3 nextTangent = i < segments
                    ? (centers[i + 1] - centers[i]).normalized
                    : tangent;
                Vector3 avgTangent = (tangent + nextTangent).normalized;
                if (avgTangent.sqrMagnitude < 1e-6f) avgTangent = tangent;

                normal = Vector3.ProjectOnPlane(normal, avgTangent).normalized;
                Vector3 binormal = Vector3.Cross(avgTangent, normal);

                int ring = i * sides;
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * (Mathf.PI * 2f / sides);
                    Vector3 dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                    vertices[ring + k] = toLocal.MultiplyPoint3x4(centers[i] + dir * radius);
                    normals[ring + k] = toLocal.MultiplyVector(dir).normalized;
                }

                tangent = nextTangent;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }
    }
}
