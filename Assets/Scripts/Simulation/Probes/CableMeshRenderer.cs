using UnityEngine;
using UnityEngine.Rendering;

namespace TechnicalAssessment.Simulation.Probes
{
    /// <summary>
    /// Draws a round test-lead cable between two transforms (meter socket and probe back)
    /// as a tube mesh along a sagging cubic Bezier curve, draped over obstacles. The cable can
    /// be loosely coiled like a real curly lead: the coil is added only to the rendered path
    /// (the drape is solved on a coarse centre line), with straight runs at both ends. The mesh
    /// is rebuilt only when either end moves, and all buffers are allocated once, so dragging
    /// causes no garbage. Runs in edit mode as well so the cables are visible while laying out
    /// the scene.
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

        [Tooltip("How far the cable runs straight out of the socket before curving.")]
        [SerializeField, Min(0f)] private float tangentLength = 0.05f;

        [Tooltip("How far the cable runs straight out of the back of the probe before curving.")]
        [SerializeField, Min(0f)] private float endTangentLength = 0.03f;

        [Tooltip("Downward sag as a fraction of the distance between the ends.")]
        [SerializeField, Range(0f, 1f)] private float sag = 0.3f;

        [Tooltip("World height the cable cannot sink below (the table top).")]
        [SerializeField] private float floorHeight;

        [Tooltip("Colliders the cable drapes over instead of passing through (e.g. the motor housing).")]
        [SerializeField] private LayerMask obstacleLayers;

        [Tooltip("How far above each cable point to start the downward obstacle check.")]
        [SerializeField, Min(0.01f)] private float obstacleProbeHeight = 0.4f;

        [Tooltip("Bend radius used where the cable rolls over an edge (stiffness); 0 = sharp drape.")]
        [SerializeField, Min(0f)] private float drapeBendRadius = 0.014f;

        [Header("Coil")]
        [Tooltip("Radius of the coil (centre line to the cable's middle); 0 = straight cable.")]
        [SerializeField, Min(0f)] private float coilRadius = 0.0026f;

        [Tooltip("Cable length per full turn of the coil when the cable is relaxed.")]
        [SerializeField, Min(0.002f)] private float coilPitch = 0.011f;

        [Tooltip("Cable length up to which the coil keeps its relaxed shape. Stretched further, it keeps the same number of turns: they spread apart and flatten, like a real curly cord.")]
        [SerializeField, Min(0.01f)] private float coilRelaxedLength = 0.2f;

        [Tooltip("Straight run at each end before the coil starts (it fades in over this length).")]
        [SerializeField, Min(0f)] private float coilStraightEnds = 0.035f;

        [Tooltip("Rendered points per simulated segment (enough for smooth coil turns).")]
        [SerializeField, Range(1, 16)] private int coilDetail = 10;

        [Header("Resolution")]
        [SerializeField, Range(4, 64)] private int segments = 48;

        [Tooltip("Smoothing passes applied after draping, so lifted sections curve instead of stepping.")]
        [SerializeField, Range(0, 12)] private int smoothingPasses = 10;
        [SerializeField, Range(3, 16)] private int sides = 8;

        private Mesh mesh;
        private Vector3[] centers;   // simulated centre line (segments + 1)
        private Vector3[] path;      // rendered line: smooth resample of the centre line + coil
        private float[] pathLength;  // arc length along the resampled centre line
        private Vector3[] vertices;
        private Vector3[] normals;
        private int builtSegments;
        private int builtSides;
        private int builtDetail;

        /// <summary>How far the cable's outer surface reaches from its centre line.</summary>
        private float Clearance => radius + coilRadius;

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
            if (mesh != null && builtSegments == segments && builtSides == sides && builtDetail == coilDetail) return;

            if (mesh == null)
            {
                mesh = new Mesh { name = "Cable (generated)", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                GetComponent<MeshFilter>().sharedMesh = mesh;
            }

            centers = new Vector3[segments + 1];
            int renderSegments = segments * coilDetail;
            int ringCount = renderSegments + 1;
            path = new Vector3[ringCount];
            pathLength = new float[ringCount];
            vertices = new Vector3[ringCount * sides];
            normals = new Vector3[ringCount * sides];

            var triangles = new int[renderSegments * sides * 6];
            int t = 0;
            for (int s = 0; s < renderSegments; s++)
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
            builtDetail = coilDetail;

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
            Vector3 p2 = p3 + end.TransformDirection(endDirection).normalized * endTangentLength;

            float minY = floorHeight + Clearance;
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float droop = 16f * u * u * (1f - u) * (1f - u);
                Vector3 c = Bezier(p0, p1, p2, p3, u) + Vector3.down * (sagDepth * droop);
                if (i > 0 && i < segments)
                {
                    // keep the cable resting on the table / draped over obstacles
                    if (c.y < minY) c.y = minY;
                    c.y = LiftAboveObstacles(c);
                }
                centers[i] = c;
            }

            Smooth(minY);
            BuildPath();
            BuildTube();

            lastStartPos = start.position;
            lastEndPos = end.position;
            lastStartRot = start.rotation;
            lastEndRot = end.rotation;
            dirty = false;
        }

        /// <summary>
        /// Relaxes interior points towards their neighbours (ends stay fixed), re-applying the
        /// floor and obstacle limits each pass. Works in place on the centre buffer.
        /// </summary>
        private void Smooth(float minY)
        {
            for (int pass = 0; pass < smoothingPasses; pass++)
            {
                Vector3 previous = centers[0];
                for (int i = 1; i < segments; i++)
                {
                    Vector3 current = centers[i];
                    Vector3 relaxed = (previous + current * 2f + centers[i + 1]) * 0.25f;
                    if (relaxed.y < minY) relaxed.y = minY;
                    relaxed.y = LiftAboveObstacles(relaxed);
                    centers[i] = relaxed;
                    previous = current;
                }
            }
        }

        /// <summary>
        /// Raises a cable point onto the top of any obstacle collider below/around it. A sphere of
        /// the bend radius is dropped instead of a ray, so near an edge the cable is lifted
        /// partially and rolls over it in a curve rather than falling off a vertical cliff.
        /// </summary>
        private float LiftAboveObstacles(Vector3 point)
        {
            if (obstacleLayers.value == 0) return point.y;

            float bend = Mathf.Max(drapeBendRadius, Clearance);
            var origin = new Vector3(point.x, point.y + obstacleProbeHeight, point.z);
            if (Physics.SphereCast(origin, bend, Vector3.down, out RaycastHit hit, obstacleProbeHeight, obstacleLayers, QueryTriggerInteraction.Ignore))
            {
                // Bottom of the resting sphere, plus the cable's own radius.
                float top = origin.y - hit.distance - bend + Clearance;
                if (top > point.y) return top;
            }
            return point.y;
        }

        /// <summary>
        /// Resamples the simulated centre line smoothly (Catmull-Rom) and winds the coil around
        /// it: a helix in a twist-free frame, faded out over the straight run at each end.
        /// </summary>
        private void BuildPath()
        {
            int last = segments;
            int k = 0;
            for (int s = 0; s < segments; s++)
            {
                Vector3 a = centers[Mathf.Max(s - 1, 0)], b = centers[s], c = centers[s + 1], d = centers[Mathf.Min(s + 2, last)];
                for (int j = 0; j < coilDetail; j++) path[k++] = CatmullRom(a, b, c, d, (float)j / coilDetail);
            }
            path[k] = centers[last];

            pathLength[0] = 0f;
            for (int i = 1; i < path.Length; i++) pathLength[i] = pathLength[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            if (coilRadius <= 0f) return;

            float total = pathLength[path.Length - 1];
            float fade = Mathf.Max(coilStraightEnds, 1e-4f);
            float stretch = Mathf.Max(1f, total / coilRelaxedLength);
            float pitch = coilPitch * stretch;                       // same number of turns
            float coil = coilRadius / Mathf.Sqrt(stretch);           // turns flatten as they open up
            Vector3 tangent = (path[1] - path[0]).normalized;
            Vector3 normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.95f ? Vector3.up : Vector3.right).normalized;

            // The first point is not moved, so start from it; each point is offset after its
            // frame is advanced. Offsets are written in place: the frame uses the unwound line,
            // so the previous point is remembered before it is changed.
            Vector3 previous = path[0];
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 current = path[i];
                Vector3 nextPoint = i < path.Length - 1 ? path[i + 1] : current;
                Vector3 newTangent = (i < path.Length - 1 ? nextPoint - previous : current - previous).normalized;
                if (newTangent.sqrMagnitude > 1e-8f) tangent = newTangent;
                normal = Vector3.ProjectOnPlane(normal, tangent).normalized;
                Vector3 binormal = Vector3.Cross(tangent, normal);

                float along = pathLength[i];
                float ends = Mathf.Min(along, total - along);
                float amount = Mathf.SmoothStep(0f, 1f, ends / fade);
                float angle = along / pitch * (Mathf.PI * 2f);
                path[i] = current + (normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle)) * (coil * amount);
                previous = current;
            }
        }

        private void BuildTube()
        {
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            int last = path.Length - 1;

            // Parallel-transport a reference normal along the curve to avoid twisting.
            Vector3 tangent = (path[1] - path[0]).normalized;
            Vector3 normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.95f ? Vector3.up : Vector3.right).normalized;

            for (int i = 0; i <= last; i++)
            {
                Vector3 nextTangent = i < last ? (path[i + 1] - path[i]).normalized : tangent;
                Vector3 avgTangent = (tangent + nextTangent).normalized;
                if (avgTangent.sqrMagnitude < 1e-6f) avgTangent = tangent;

                normal = Vector3.ProjectOnPlane(normal, avgTangent).normalized;
                Vector3 binormal = Vector3.Cross(avgTangent, normal);

                int ring = i * sides;
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * (Mathf.PI * 2f / sides);
                    Vector3 dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                    vertices[ring + k] = toLocal.MultiplyPoint3x4(path[i] + dir * radius);
                    normals[ring + k] = toLocal.MultiplyVector(dir).normalized;
                }

                tangent = nextTangent;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
        }

        private static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3);
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }
    }
}
