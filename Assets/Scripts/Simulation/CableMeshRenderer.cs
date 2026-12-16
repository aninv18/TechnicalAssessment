using UnityEngine;
using UnityEngine.Rendering;

namespace TechnicalAssessment.Simulation
{
    // Coiled test lead: a fixed-length rope (Verlet) between the meter socket and the back of the
    // probe, drawn as a loosely coiled cord around it. It falls onto the table, keeps its slack lying
    // there with friction, drapes over the motor and is pushed out of solid boxes (the meter body).
    // Rigid plug boot at the socket and a strain relief at the probe. Simulates only while something
    // moves; no allocations after setup.
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CableMeshRenderer : MonoBehaviour
    {
        private const float StepSeconds = 1f / 60f;

        [Header("Ends")]
        [Tooltip("Socket the cable is plugged into.")]
        [SerializeField] private Transform start;

        [Tooltip("Direction the plug leaves the socket, in the socket's local space.")]
        [SerializeField] private Vector3 startDirection = Vector3.forward;

        [Tooltip("Anchor at the back of the probe.")]
        [SerializeField] private Transform end;

        [Tooltip("Direction the cable leaves the probe, in the anchor's local space.")]
        [SerializeField] private Vector3 endDirection = Vector3.up;

        [Header("Cable")]
        [SerializeField, Min(0.05f)] private float length = 0.5f;
        [SerializeField, Min(0.0005f)] private float radius = 0.0021f;

        [Tooltip("Rigid plug boot at the socket.")]
        [SerializeField, Min(0f)] private float bootLength = 0.028f;
        [SerializeField, Min(0.0005f)] private float bootRadius = 0.0046f;

        [Tooltip("Stiff strain relief where the cable enters the probe.")]
        [SerializeField, Min(0f)] private float reliefLength = 0.014f;
        [SerializeField, Min(0.0005f)] private float reliefRadius = 0.003f;

        [Tooltip("World direction the slack lies out towards on the table.")]
        [SerializeField] private Vector3 slackDirection = Vector3.right;

        [Header("Coil")]
        [Tooltip("Radius of the coil (centre line to the cable's middle); 0 = straight cable.")]
        [SerializeField, Min(0f)] private float coilRadius = 0.0026f;

        [Tooltip("Cable length per full turn of the coil when the cable is relaxed.")]
        [SerializeField, Min(0.002f)] private float coilPitch = 0.011f;

        [Tooltip("Length at which the coil is relaxed. Stretched further, the turns spread out and flatten.")]
        [SerializeField, Min(0.01f)] private float coilRelaxedLength = 0.2f;

        [Tooltip("Straight run after the plug boot and before the probe where the coil fades in.")]
        [SerializeField, Min(0f)] private float coilStraightEnds = 0.025f;

        [Header("Surroundings")]
        [Tooltip("World height the cable cannot sink below (the table top).")]
        [SerializeField] private float floorHeight;

        [Tooltip("Surfaces the cable drapes over from above (e.g. the motor housing, any collider type).")]
        [SerializeField] private LayerMask obstacleLayers;

        [Tooltip("Solid boxes / convex colliders the cable is pushed out of (e.g. the meter body).")]
        [SerializeField] private LayerMask solidLayers;

        [Tooltip("How far above each point to start the downward drape check.")]
        [SerializeField, Min(0.01f)] private float obstacleProbeHeight = 0.3f;

        [Header("Simulation")]
        [SerializeField, Range(8, 64)] private int segments = 40;
        [SerializeField, Range(4, 40)] private int iterations = 20;
        [SerializeField, Min(0f)] private float gravity = 9.81f;
        [Tooltip("Share of sideways motion kept per step while lying on a surface.")]
        [SerializeField, Range(0f, 1f)] private float surfaceFriction = 0.25f;
        [SerializeField, Range(0.8f, 1f)] private float damping = 0.97f;
        [Tooltip("Resistance to sharp kinks (0 = limp).")]
        [SerializeField, Range(0f, 1f)] private float stiffness = 0.6f;
        [Tooltip("Steps run when the cable is (re)laid, so it starts at rest.")]
        [SerializeField, Range(0, 600)] private int settleSteps = 240;
        [Tooltip("An end jumping further than this in one frame (a reset) re-lays the cable.")]
        [SerializeField, Min(0.01f)] private float relayDistance = 0.05f;

        [Header("Mesh")]
        [SerializeField, Range(1, 6)] private int renderDetail = 3;
        [SerializeField, Range(3, 16)] private int sides = 10;

        private readonly Collider[] overlaps = new Collider[8];

        private Mesh mesh;
        private Vector3[] points;
        private Vector3[] previous;
        private bool[] grounded;
        private Vector3[] path;
        private float[] pathRadius;
        private float[] pathLength;
        private Vector3[] vertices;
        private Vector3[] normals;
        private int builtSegments;
        private int builtSides;
        private int builtDetail;
        private float rest;
        private int pinnedStart;
        private int pinnedEnd;

        private float Clearance => radius + coilRadius;

        private Vector3 lastStartPos;
        private Vector3 lastEndPos;
        private Quaternion lastStartRot;
        private Quaternion lastEndRot;
        private int awakeSteps;
        private bool needsLay = true;

        private void OnEnable()
        {
            needsLay = true;
            Tick();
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
            needsLay = true;
        }

        private void LateUpdate() => Tick();

        private void Tick()
        {
            if (start == null || end == null) return;
            EnsureBuffers();

            if (!needsLay
                && ((start.position - lastStartPos).sqrMagnitude > relayDistance * relayDistance
                    || (end.position - lastEndPos).sqrMagnitude > relayDistance * relayDistance))
            {
                needsLay = true;
            }

            if (needsLay)
            {
                Lay();
                for (int i = 0; i < settleSteps; i++) Step();
                needsLay = false;
                awakeSteps = 0;
                Remember();
                BuildMesh();
                return;
            }

            bool moved = start.position != lastStartPos || end.position != lastEndPos
                         || start.rotation != lastStartRot || end.rotation != lastEndRot;
            if (moved) awakeSteps = 60;
            if (awakeSteps <= 0) return;

            float motion = Step();
            if (motion > 1e-5f) awakeSteps = Mathf.Max(awakeSteps, 10);
            awakeSteps--;
            Remember();
            BuildMesh();
        }

        private void Remember()
        {
            lastStartPos = start.position;
            lastEndPos = end.position;
            lastStartRot = start.rotation;
            lastEndRot = end.rotation;
        }

        private void EnsureBuffers()
        {
            if (mesh != null && builtSegments == segments && builtSides == sides && builtDetail == renderDetail) return;

            if (mesh == null)
            {
                mesh = new Mesh { name = "Cable (generated)", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                GetComponent<MeshFilter>().sharedMesh = mesh;
            }

            points = new Vector3[segments + 1];
            previous = new Vector3[segments + 1];
            grounded = new bool[segments + 1];
            int rings = segments * renderDetail + 1;
            path = new Vector3[rings];
            pathRadius = new float[rings];
            pathLength = new float[rings];
            vertices = new Vector3[rings * sides];
            normals = new Vector3[rings * sides];

            var triangles = new int[(rings - 1) * sides * 6];
            int t = 0;
            for (int s = 0; s < rings - 1; s++)
            {
                int ring = s * sides;
                int next = ring + sides;
                for (int i = 0; i < sides; i++)
                {
                    int i1 = (i + 1) % sides;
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
            builtDetail = renderDetail;
            GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            needsLay = true;
        }

        // Starting shape: out of the socket, down to the table, slack bowed out sideways, up to the probe.
        private void Lay()
        {
            rest = length / segments;
            pinnedStart = Mathf.Min(Mathf.FloorToInt(bootLength / rest) + 1, segments / 3);
            pinnedEnd = Mathf.Min(Mathf.FloorToInt(reliefLength / rest) + 1, segments / 3);

            Vector3 b = PinnedStart(pinnedStart - 1);
            Vector3 e = PinnedEnd(segments - pinnedEnd + 1);
            float floorY = floorHeight + Clearance;

            Vector3 chord = e - b;
            chord.y = 0f;
            Vector3 side = chord.sqrMagnitude > 1e-6f ? Vector3.Cross(Vector3.up, chord).normalized : Vector3.right;
            Vector3 slack = slackDirection;
            slack.y = 0f;
            if (Vector3.Dot(side, slack) < 0f) side = -side;
            if (chord.sqrMagnitude <= 1e-6f && slack.sqrMagnitude > 1e-6f) side = slack.normalized;

            int first = pinnedStart - 1;
            int last = segments - pinnedEnd + 1;
            float target = (last - first) * rest;

            // widen the bow until the laid-out middle is as long as the cable there
            float low = 0f, high = Mathf.Max(target, 0.01f);
            for (int n = 0; n < 24; n++)
            {
                float mid = 0.5f * (low + high);
                if (LayLength(b, e, side, mid, floorY, first, last) < target) low = mid;
                else high = mid;
            }
            float bow = 0.5f * (low + high);

            for (int i = 0; i <= segments; i++)
            {
                if (i < pinnedStart) points[i] = PinnedStart(i);
                else if (i > segments - pinnedEnd) points[i] = PinnedEnd(i);
                else points[i] = LayPoint(b, e, side, bow, floorY, (float)(i - first) / (last - first));
                previous[i] = points[i];
                grounded[i] = false;
            }
        }

        private float LayLength(Vector3 b, Vector3 e, Vector3 side, float bow, float floorY, int first, int last)
        {
            float total = 0f;
            Vector3 prev = b;
            int count = last - first;
            for (int k = 1; k <= count; k++)
            {
                Vector3 p = LayPoint(b, e, side, bow, floorY, (float)k / count);
                total += Vector3.Distance(prev, p);
                prev = p;
            }
            return total;
        }

        // one smooth arc bowed out sideways
        private static Vector3 LayPoint(Vector3 b, Vector3 e, Vector3 side, float bow, float floorY, float t)
        {
            Vector3 p = Vector3.Lerp(b, e, t) + side * (bow * Mathf.Sin(Mathf.PI * t));
            float drop = Mathf.Exp(-t * 14f), rise = Mathf.Exp(-(1f - t) * 14f);
            p.y = floorY + Mathf.Max(b.y - floorY, 0f) * drop + Mathf.Max(e.y - floorY, 0f) * rise;
            return p;
        }

        private Vector3 PinnedStart(int i) =>
            start.position + start.TransformDirection(startDirection).normalized * (i * rest);

        private Vector3 PinnedEnd(int i) =>
            end.position + end.TransformDirection(endDirection).normalized * ((segments - i) * rest);

        // One Verlet step; returns the largest distance a point moved.
        private float Step()
        {
            float drop = gravity * StepSeconds * StepSeconds;
            int firstFree = pinnedStart, lastFree = segments - pinnedEnd;

            for (int i = firstFree; i <= lastFree; i++)
            {
                Vector3 p = points[i];
                Vector3 v = (p - previous[i]) * damping;
                if (grounded[i])
                {
                    v.x *= surfaceFriction;
                    v.z *= surfaceFriction;
                }
                previous[i] = p;
                p += v;
                p.y -= drop;
                points[i] = p;
            }

            float floorY = floorHeight + Clearance;
            float bendRest = 2f * rest * (0.6f + 0.4f * stiffness);
            for (int k = 0; k < iterations; k++)
            {
                Pin();
                for (int i = 0; i < segments; i++) Constrain(i, i + 1, rest, true);
                if (stiffness > 0f)
                {
                    for (int i = 0; i < segments - 1; i++) Constrain(i, i + 2, bendRest, false);
                }
                for (int i = firstFree; i <= lastFree; i++)
                {
                    if (points[i].y < floorY) points[i].y = floorY;
                }
            }

            float motion = 0f;
            for (int i = firstFree; i <= lastFree; i++)
            {
                grounded[i] = Collide(i, floorY);
                float moved = (points[i] - previous[i]).sqrMagnitude;
                if (moved > motion) motion = moved;
            }
            Pin();
            return Mathf.Sqrt(motion);
        }

        private void Pin()
        {
            for (int i = 0; i < pinnedStart; i++) points[i] = PinnedStart(i);
            for (int i = segments - pinnedEnd + 1; i <= segments; i++) points[i] = PinnedEnd(i);
        }

        // exact: keep the distance; otherwise only push apart when closer (bending)
        private void Constrain(int a, int b, float distance, bool exact)
        {
            bool aFree = a >= pinnedStart && a <= segments - pinnedEnd;
            bool bFree = b >= pinnedStart && b <= segments - pinnedEnd;
            if (!aFree && !bFree) return;

            Vector3 delta = points[b] - points[a];
            float current = delta.magnitude;
            if (current < 1e-7f) return;
            if (!exact && current >= distance) return;

            float strength = exact ? 1f : stiffness;
            Vector3 fix = delta * ((current - distance) / current * strength);
            if (aFree && bFree)
            {
                points[a] += fix * 0.5f;
                points[b] -= fix * 0.5f;
            }
            else if (aFree) points[a] += fix;
            else points[b] -= fix;
        }

        private bool Collide(int i, float floorY)
        {
            Vector3 p = points[i];
            bool onSurface = p.y <= floorY + 1e-4f;

            if (obstacleLayers.value != 0)
            {
                var origin = new Vector3(p.x, p.y + obstacleProbeHeight, p.z);
                if (Physics.SphereCast(origin, Clearance, Vector3.down, out RaycastHit hit, obstacleProbeHeight, obstacleLayers, QueryTriggerInteraction.Ignore))
                {
                    float top = origin.y - hit.distance;
                    if (p.y <= top + 1e-4f)
                    {
                        p.y = top;
                        onSurface = true;
                    }
                }
            }

            if (solidLayers.value != 0)
            {
                int count = Physics.OverlapSphereNonAlloc(p, Clearance, overlaps, solidLayers, QueryTriggerInteraction.Ignore);
                for (int c = 0; c < count; c++)
                {
                    Vector3 pushed = PushOut(overlaps[c], p, previous[i]);
                    if (pushed.y > p.y + 1e-5f) onSurface = true;
                    p = pushed;
                }
            }

            points[i] = p;
            return onSurface;
        }

        private Vector3 PushOut(Collider solid, Vector3 p, Vector3 fallback)
        {
            if (solid is BoxCollider box)
            {
                Transform t = box.transform;
                Vector3 scale = t.lossyScale;
                Vector3 local = t.InverseTransformPoint(p) - box.center;
                Vector3 half = box.size * 0.5f;
                float clearance = Clearance;
                Vector3 margin = new Vector3(clearance / Mathf.Abs(scale.x), clearance / Mathf.Abs(scale.y), clearance / Mathf.Abs(scale.z));

                // depth to each face pair in world units; leave through the shallowest one
                float dx = (half.x + margin.x - Mathf.Abs(local.x)) * Mathf.Abs(scale.x);
                float dy = (half.y + margin.y - Mathf.Abs(local.y)) * Mathf.Abs(scale.y);
                float dz = (half.z + margin.z - Mathf.Abs(local.z)) * Mathf.Abs(scale.z);
                if (dx <= 0f || dy <= 0f || dz <= 0f) return p;

                if (dx <= dy && dx <= dz) local.x = Mathf.Sign(local.x) * (half.x + margin.x);
                else if (dy <= dz) local.y = Mathf.Sign(local.y) * (half.y + margin.y);
                else local.z = Mathf.Sign(local.z) * (half.z + margin.z);
                return t.TransformPoint(local + box.center);
            }

            if (solid is MeshCollider meshCollider && !meshCollider.convex) return p;

            Vector3 closest = solid.ClosestPoint(p);
            Vector3 away = p - closest;
            float distance = away.magnitude;
            if (distance < 1e-6f) return fallback;   // inside: step back to where it was
            return distance < Clearance ? closest + away * (Clearance / distance) : p;
        }

        private void BuildMesh()
        {
            int k = 0;
            for (int s = 0; s < segments; s++)
            {
                Vector3 a = points[Mathf.Max(s - 1, 0)], b = points[s], c = points[s + 1], d = points[Mathf.Min(s + 2, segments)];
                for (int j = 0; j < renderDetail; j++)
                {
                    float u = (float)j / renderDetail;
                    path[k] = CatmullRom(a, b, c, d, u);
                    pathRadius[k] = RadiusAt((s + u) * rest);
                    k++;
                }
            }
            path[k] = points[segments];
            pathRadius[k] = RadiusAt(length);
            Coil();

            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            int last = path.Length - 1;

            // parallel transport the normal so the tube doesn't twist
            Vector3 tangent = (path[1] - path[0]).normalized;
            Vector3 normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.95f ? Vector3.up : Vector3.right).normalized;

            for (int i = 0; i <= last; i++)
            {
                Vector3 nextTangent = i < last ? (path[i + 1] - path[i]).normalized : tangent;
                Vector3 average = (tangent + nextTangent).normalized;
                if (average.sqrMagnitude < 1e-6f) average = tangent;

                normal = Vector3.ProjectOnPlane(normal, average).normalized;
                Vector3 binormal = Vector3.Cross(average, normal);

                int ring = i * sides;
                for (int n = 0; n < sides; n++)
                {
                    float angle = n * (Mathf.PI * 2f / sides);
                    Vector3 dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                    vertices[ring + n] = toLocal.MultiplyPoint3x4(path[i] + dir * pathRadius[i]);
                    normals[ring + n] = toLocal.MultiplyVector(dir).normalized;
                }
                tangent = nextTangent;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
        }

        // wind the cord around the simulated centre line, straight through the boot and relief
        private void Coil()
        {
            pathLength[0] = 0f;
            for (int i = 1; i < path.Length; i++) pathLength[i] = pathLength[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            if (coilRadius <= 0f) return;

            float total = pathLength[path.Length - 1];
            float fade = Mathf.Max(coilStraightEnds, 1e-4f);
            float stretch = Mathf.Max(1f, total / Mathf.Max(coilRelaxedLength, length));
            float pitch = coilPitch * stretch;               // same number of turns
            float coil = coilRadius / Mathf.Sqrt(stretch);   // turns flatten as they open up
            Vector3 tangent = (path[1] - path[0]).normalized;
            Vector3 normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.95f ? Vector3.up : Vector3.right).normalized;

            // the frame follows the unwound line, so keep the previous point before offsetting it
            Vector3 previousPoint = path[0];
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 current = path[i];
                Vector3 next = i < path.Length - 1 ? path[i + 1] : current;
                Vector3 newTangent = (i < path.Length - 1 ? next - previousPoint : current - previousPoint).normalized;
                if (newTangent.sqrMagnitude > 1e-8f) tangent = newTangent;
                normal = Vector3.ProjectOnPlane(normal, tangent).normalized;
                Vector3 binormal = Vector3.Cross(tangent, normal);

                float along = pathLength[i];
                float ends = Mathf.Min(along - bootLength, total - along - reliefLength);
                float amount = Mathf.SmoothStep(0f, 1f, ends / fade);
                float angle = along / pitch * (Mathf.PI * 2f);
                path[i] = current + (normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle)) * (coil * amount);
                previousPoint = current;
            }
        }

        // thick plug boot at the socket, tapering into the cable; short relief into the probe
        private float RadiusAt(float along)
        {
            const float taper = 0.008f;
            float r = radius;
            if (along < bootLength + taper)
                r = along <= bootLength ? bootRadius : Mathf.Lerp(bootRadius, radius, Mathf.SmoothStep(0f, 1f, (along - bootLength) / taper));
            float fromEnd = length - along;
            if (fromEnd < reliefLength + taper)
                r = Mathf.Max(r, fromEnd <= reliefLength ? reliefRadius : Mathf.Lerp(reliefRadius, radius, Mathf.SmoothStep(0f, 1f, (fromEnd - reliefLength) / taper)));
            return r;
        }

        private static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3);
        }
    }
}
