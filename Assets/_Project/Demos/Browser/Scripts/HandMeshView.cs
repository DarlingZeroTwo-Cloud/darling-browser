using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Hands
{
    // Shows the tracked hand as a smooth, skinned-looking mesh instead of a joint-and-rod skeleton.
    // Each finger is a tapered tube that follows its joints (smoothed with Catmull-Rom so the bends
    // look natural), and the palm is a rounded shape covering the knuckles to the wrist. The mesh
    // topology is built once; every frame only the vertex positions move to follow the tracker's 21
    // joints, so it is cheap to render.
    //
    // It hides in passthrough, where the real hand is already in the picture (the one camera gives
    // both eyes the same flat image, so a hand drawn in 3D over it does not fuse).
    public class HandMeshView : MonoBehaviour
    {
        // Each finger's joint chain, in MediaPipe's order: thumb, index, middle, ring, little.
        static readonly int[][] k_Fingers =
        {
            new[] { 1, 2, 3, 4 },
            new[] { 5, 6, 7, 8 },
            new[] { 9, 10, 11, 12 },
            new[] { 13, 14, 15, 16 },
            new[] { 17, 18, 19, 20 },
        };

        // Rings per finger tube and vertices per ring. More of either is smoother but costs more to
        // update each frame.
        const int k_RingsPerFinger = 14;
        const int k_SegmentsPerRing = 10;
        // Radius at a finger's base and at its tip, in meters. Tapers linearly in between.
        const float k_FingerBaseRadius = 0.011f;
        const float k_FingerTipRadius = 0.0065f;
        // The palm: half-extents of its rounded shape, in meters.
        const float k_PalmWidth = 0.040f;
        const float k_PalmLength = 0.055f;
        const float k_PalmThickness = 0.012f;

        [SerializeField] PassthroughController m_Passthrough;
        [SerializeField] Material m_Material;

        // The tracked hand's joints. Set with Configure: either the 6DoF HandTracker or the 3DoF
        // PinchHandSource (rear camera, no ARCore), which the browser uses.
        IHandJointsSource m_Source;

        Mesh m_Mesh;
        Vector3[] m_Vertices;
        bool m_Shown;

        // Per finger: the base index into the vertex array and how many vertices it owns.
        int[] m_FingerVertexStart;
        int m_PalmVertexStart;
        int m_PalmVertexCount;

        public Mesh Mesh => m_Mesh;

        // Wires the joint source this mesh follows. Call before the first LateUpdate.
        public void Configure(IHandJointsSource source, PassthroughController passthrough, Material material)
        {
            m_Source = source;
            if (passthrough != null) m_Passthrough = passthrough;
            if (material != null) m_Material = material;
        }

        void Start()
        {
            BuildMesh();
            SetShown(false);
        }

        // Builds the hand mesh once: one tapered tube per finger and a rounded palm, all in one mesh
        // with shared vertices so the normals come out smooth.
        void BuildMesh()
        {
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            m_FingerVertexStart = new int[k_Fingers.Length];

            for (var f = 0; f < k_Fingers.Length; f++)
            {
                m_FingerVertexStart[f] = vertices.Count;
                var joints = k_Fingers[f];
                var rings = k_RingsPerFinger;
                // The finger's own vertices: `rings` rings of k_SegmentsPerRing, plus a tip cap vertex.
                for (var r = 0; r < rings; r++)
                for (var s = 0; s < k_SegmentsPerRing; s++)
                    vertices.Add(Vector3.zero);
                vertices.Add(Vector3.zero); // tip cap

                // Quads between consecutive rings.
                for (var r = 0; r < rings - 1; r++)
                {
                    var a0 = m_FingerVertexStart[f] + r * k_SegmentsPerRing;
                    var b0 = m_FingerVertexStart[f] + (r + 1) * k_SegmentsPerRing;
                    for (var s = 0; s < k_SegmentsPerRing; s++)
                    {
                        var s1 = (s + 1) % k_SegmentsPerRing;
                        triangles.Add(a0 + s);
                        triangles.Add(b0 + s);
                        triangles.Add(a0 + s1);
                        triangles.Add(a0 + s1);
                        triangles.Add(b0 + s);
                        triangles.Add(b0 + s1);
                    }
                }
                // Tip cap: last ring fan to the tip vertex.
                var lastRing = m_FingerVertexStart[f] + (rings - 1) * k_SegmentsPerRing;
                var tip = m_FingerVertexStart[f] + rings * k_SegmentsPerRing;
                for (var s = 0; s < k_SegmentsPerRing; s++)
                {
                    var s1 = (s + 1) % k_SegmentsPerRing;
                    triangles.Add(lastRing + s);
                    triangles.Add(tip);
                    triangles.Add(lastRing + s1);
                }
            }

            // The palm: a flattened ellipsoid. Build it as a latitude/longitude grid.
            m_PalmVertexStart = vertices.Count;
            const int palmRows = 9;
            const int palmCols = 13;
            for (var r = 0; r <= palmRows; r++)
            for (var c = 0; c <= palmCols; c++)
                vertices.Add(Vector3.zero);
            m_PalmVertexCount = (palmRows + 1) * (palmCols + 1);

            for (var r = 0; r < palmRows; r++)
            for (var c = 0; c < palmCols; c++)
            {
                var a0 = m_PalmVertexStart + r * (palmCols + 1) + c;
                var a1 = a0 + 1;
                var b0 = a0 + (palmCols + 1);
                var b1 = b0 + 1;
                triangles.Add(a0);
                triangles.Add(b0);
                triangles.Add(a1);
                triangles.Add(a1);
                triangles.Add(b0);
                triangles.Add(b1);
            }

            m_Mesh = new Mesh { name = "Hand Mesh" };
            m_Mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m_Vertices = vertices.ToArray();
            m_Mesh.vertices = m_Vertices;
            m_Mesh.triangles = triangles.ToArray();
            m_Mesh.RecalculateNormals();

            var meshFilter = gameObject.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = m_Mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = m_Material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void LateUpdate()
        {
            var tracking = m_Source != null && m_Source.IsTracking;
            var passthroughOn = m_Passthrough != null && m_Passthrough.IsOn;
            SetShown(tracking && !passthroughOn);
            if (!m_Shown)
                return;

            var joints = m_Source.Joints;
            for (var f = 0; f < k_Fingers.Length; f++)
                UpdateFinger(f, joints);
            UpdatePalm(joints);

            m_Mesh.vertices = m_Vertices;
            m_Mesh.RecalculateNormals();
            m_Mesh.RecalculateBounds();
        }

        // Moves one finger's tube vertices along its joint chain, smoothed with Catmull-Rom and
        // tapered from base to tip. The finger's direction at each ring sets the ring's orientation.
        void UpdateFinger(int finger, Vector3[] joints)
        {
            var chain = k_Fingers[finger];
            var start = m_FingerVertexStart[finger];
            var rings = k_RingsPerFinger;

            // A reference direction across the hand, to keep each ring's "up" stable as the finger
            // bends: the vector from this finger's base to the middle finger's base.
            var side = (joints[k_Fingers[1][0]] - joints[k_Fingers[3][0]]);
            if (side.sqrMagnitude < 1e-10f) side = Vector3.right;
            side.Normalize();

            for (var r = 0; r < rings; r++)
            {
                var t = r / (float)(rings - 1);
                // Catmull-Rom through the 4 joints, extended a little past each end so the base sits
                // inside the palm and the tip is rounded.
                var point = CatmullRom(joints[chain[0]], joints[chain[1]], joints[chain[2]], joints[chain[3]], t);
                var tangent = CatmullRomTangent(joints[chain[0]], joints[chain[1]], joints[chain[2]], joints[chain[3]], t);
                if (tangent.sqrMagnitude < 1e-10f) tangent = Vector3.forward;
                tangent.Normalize();

                // Build a frame perpendicular to the tangent.
                var sideDir = Vector3.Cross(tangent, side);
                if (sideDir.sqrMagnitude < 1e-10f) sideDir = Vector3.Cross(tangent, Vector3.up);
                sideDir.Normalize();
                var upDir = Vector3.Cross(sideDir, tangent).normalized;

                // Radius tapers from base to tip, with a slight bulge at the joints.
                var radius = Mathf.Lerp(k_FingerBaseRadius, k_FingerTipRadius, t);

                for (var s = 0; s < k_SegmentsPerRing; s++)
                {
                    var angle = s / (float)k_SegmentsPerRing * Mathf.PI * 2f;
                    var offset = sideDir * (Mathf.Cos(angle) * radius) + upDir * (Mathf.Sin(angle) * radius);
                    m_Vertices[start + r * k_SegmentsPerRing + s] = point + offset;
                }
                if (r == rings - 1)
                    m_Vertices[start + rings * k_SegmentsPerRing] = point + tangent * radius;
            }
        }

        // Moves the palm's ellipsoid vertices to cover the knuckles to the wrist, oriented along the
        // hand (wrist to middle-finger base) and flattened front to back.
        void UpdatePalm(Vector3[] joints)
        {
            var wrist = joints[0];
            var middleBase = joints[9];
            var indexBase = joints[5];
            var littleBase = joints[17];

            var forward = middleBase - wrist;
            if (forward.sqrMagnitude < 1e-10f) forward = Vector3.forward;
            forward.Normalize();
            var right = (indexBase - littleBase);
            if (right.sqrMagnitude < 1e-10f) right = Vector3.right;
            right = Vector3.ProjectOnPlane(right, forward).normalized;
            var up = Vector3.Cross(forward, right).normalized;

            var center = (wrist + middleBase) * 0.5f;

            const int palmRows = 9;
            const int palmCols = 13;
            for (var r = 0; r <= palmRows; r++)
            {
                var latitude = (r / (float)palmRows - 0.5f) * Mathf.PI;
                for (var c = 0; c <= palmCols; c++)
                {
                    var longitude = (c / (float)palmCols - 0.5f) * Mathf.PI * 2f;
                    // A sphere deformed into a rounded, flattened palm shape.
                    var dir = new Vector3(
                        Mathf.Cos(latitude) * Mathf.Sin(longitude),
                        Mathf.Sin(latitude),
                        Mathf.Cos(latitude) * Mathf.Cos(longitude));
                    var local = new Vector3(
                        dir.x * k_PalmWidth,
                        dir.y * k_PalmThickness,
                        dir.z * k_PalmLength);
                    m_Vertices[m_PalmVertexStart + r * (palmCols + 1) + c] = center + right * local.x + up * local.y + forward * local.z;
                }
            }
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        static Vector3 CatmullRomTangent(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            var t2 = t * t;
            return 0.5f * ((-p0 + p2) + 2f * (2f * p0 - 5f * p1 + 4f * p2 - p3) * t + 3f * (-p0 + 3f * p1 - 3f * p2 + p3) * t2);
        }

        void SetShown(bool shown)
        {
            if (shown == m_Shown)
                return;
            m_Shown = shown;
            // Toggle the renderer rather than clearing the mesh, so showing again needs no rebuild.
            if (TryGetComponent<MeshRenderer>(out var renderer))
                renderer.enabled = shown;
        }
    }
}
