using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one seamless, skinned hand mesh from a soft blend of simple shapes
/// (a signed distance field turned into triangles with surface nets). Each finger
/// blends smoothly into the palm but not into its neighbours, and skin weights are
/// blended around every joint so the fingers bend like skin instead of hinged parts.
/// </summary>
public static class CPRHandMesh
{
    public enum Kind { Ellipsoid, RoundCone, RoundBox }

    public struct Part
    {
        public Kind kind;
        public Vector3 a, b;   // Ellipsoid/RoundBox: a = centre, b = radii / inner half size. RoundCone: end points.
        public float r1, r2;   // RoundCone: end radii. RoundBox: r1 = corner rounding.
        public float k;        // blend radius into the palm (palm parts only)
        public int bone;       // skinning bone index
        public int chain;      // -1 = palm, otherwise the finger it belongs to
        internal Vector3 min, max;
    }

    public class Shape
    {
        public readonly List<Part> parts = new List<Part>();
        public readonly List<float> chainBlend = new List<float>();
        public int boneCount;
        internal int[] boneChain;
        private Part[] arr;
        private Vector3[] chainMin, chainMax;

        public void Add(Part p) { parts.Add(p); }

        internal void Prepare()
        {
            arr = parts.ToArray();
            int chains = chainBlend.Count;
            chainMin = new Vector3[chains]; chainMax = new Vector3[chains];
            for (int c = 0; c < chains; c++) { chainMin[c] = Vector3.one * 1e9f; chainMax[c] = -Vector3.one * 1e9f; }
            boneChain = new int[boneCount];
            for (int i = 0; i < arr.Length; i++)
            {
                Part p = arr[i];
                Vector3 ext;
                switch (p.kind)
                {
                    case Kind.Ellipsoid: p.min = p.a - p.b; p.max = p.a + p.b; break;
                    case Kind.RoundBox: ext = p.b + Vector3.one * p.r1; p.min = p.a - ext; p.max = p.a + ext; break;
                    default:
                        float r = Mathf.Max(p.r1, p.r2);
                        p.min = Vector3.Min(p.a, p.b) - Vector3.one * r; p.max = Vector3.Max(p.a, p.b) + Vector3.one * r; break;
                }
                arr[i] = p;
                boneChain[p.bone] = p.chain;
                if (p.chain >= 0)
                {
                    chainMin[p.chain] = Vector3.Min(chainMin[p.chain], p.min);
                    chainMax[p.chain] = Vector3.Max(chainMax[p.chain], p.max);
                }
            }
        }

        internal Bounds Bounds()
        {
            Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
            foreach (Part p in arr) { mn = Vector3.Min(mn, p.min); mx = Vector3.Max(mx, p.max); }
            var b = new Bounds(); b.SetMinMax(mn, mx); return b;
        }

        /// <summary>Signed distance to the whole hand (negative inside).</summary>
        internal float Sample(Vector3 q)
        {
            float palm = 1e9f;
            for (int i = 0; i < arr.Length; i++)
            {
                Part p = arr[i];
                if (p.chain < 0)
                {
                    if (BoxDistance(q, p.min, p.max) > palm + p.k) continue;   // too far to change the blend
                    palm = SMin(palm, Eval(ref p, q), p.k);
                }
            }
            float d = palm;
            for (int c = 0; c < chainBlend.Count; c++)
            {
                float k = chainBlend[c];
                if (BoxDistance(q, chainMin[c], chainMax[c]) > palm + k) continue;   // finger can't touch the blend here
                float f = 1e9f;
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i].chain == c) f = Mathf.Min(f, Eval(ref arr[i], q));
                d = Mathf.Min(d, SMin(palm, f, k));
            }
            return d;
        }

        internal void BoneDistances(Vector3 q, float[] dist)
        {
            for (int b = 0; b < dist.Length; b++) dist[b] = 1e9f;
            for (int i = 0; i < arr.Length; i++)
                dist[arr[i].bone] = Mathf.Min(dist[arr[i].bone], Eval(ref arr[i], q));
        }
    }

    // ---------------- distance functions ----------------

    private static float SMin(float a, float b, float k)
    {
        float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
        return Mathf.Min(a, b) - h * h * k * 0.25f;
    }

    private static float BoxDistance(Vector3 q, Vector3 mn, Vector3 mx)
    {
        Vector3 d = Vector3.Max(Vector3.Max(mn - q, q - mx), Vector3.zero);
        return d.magnitude;
    }

    private static float Sign(float x) => x > 0f ? 1f : (x < 0f ? -1f : 0f);

    private static float Eval(ref Part p, Vector3 q)
    {
        switch (p.kind)
        {
            case Kind.Ellipsoid:
            {
                Vector3 v = q - p.a;
                float k0 = new Vector3(v.x / p.b.x, v.y / p.b.y, v.z / p.b.z).magnitude;
                float k1 = new Vector3(v.x / (p.b.x * p.b.x), v.y / (p.b.y * p.b.y), v.z / (p.b.z * p.b.z)).magnitude;
                return k1 > 1e-9f ? k0 * (k0 - 1f) / k1 : -Mathf.Min(p.b.x, Mathf.Min(p.b.y, p.b.z));
            }
            case Kind.RoundBox:
            {
                Vector3 v = q - p.a;
                Vector3 d = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)) - p.b;
                float outside = Vector3.Max(d, Vector3.zero).magnitude;
                float inside = Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0f);
                return outside + inside - p.r1;
            }
            default:
            {
                // Exact round cone (capsule with different end radii).
                Vector3 ba = p.b - p.a;
                float l2 = Vector3.Dot(ba, ba);
                float rr = p.r1 - p.r2;
                float a2 = l2 - rr * rr;
                float il2 = 1f / l2;
                Vector3 pa = q - p.a;
                float y = Vector3.Dot(pa, ba);
                float z = y - l2;
                float x2 = (pa * l2 - ba * y).sqrMagnitude;
                float y2 = y * y * l2;
                float z2 = z * z * l2;
                float k = Sign(rr) * rr * rr * x2;
                if (Sign(z) * a2 * z2 > k) return Mathf.Sqrt(x2 + z2) * il2 - p.r2;
                if (Sign(y) * a2 * y2 < k) return Mathf.Sqrt(x2 + y2) * il2 - p.r1;
                return (Mathf.Sqrt(x2 * a2 * il2) + y * rr) * il2 - p.r1;
            }
        }
    }

    // ---------------- mesh generation ----------------

    /// <summary>Turns the shape into a skinned mesh (vertices in the shape's space).</summary>
    public static Mesh Build(Shape shape, float cell, float weightSoftness)
    {
        shape.Prepare();
        Bounds bounds = shape.Bounds();
        bounds.Expand(cell * 6f);
        Vector3 o = bounds.min;
        int nx = Mathf.CeilToInt(bounds.size.x / cell) + 1;
        int ny = Mathf.CeilToInt(bounds.size.y / cell) + 1;
        int nz = Mathf.CeilToInt(bounds.size.z / cell) + 1;

        var f = new float[nx * ny * nz];
        for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                    f[x + nx * (y + ny * z)] = shape.Sample(o + new Vector3(x, y, z) * cell);

        int cx = nx - 1, cy = ny - 1, cz = nz - 1;
        var cellVert = new int[cx * cy * cz];
        var verts = new List<Vector3>();
        var corner = new float[8];
        for (int z = 0; z < cz; z++)
            for (int y = 0; y < cy; y++)
                for (int x = 0; x < cx; x++)
                {
                    int ci = x + cx * (y + cy * z);
                    cellVert[ci] = -1;
                    int mask = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        corner[i] = f[(x + (i & 1)) + nx * ((y + ((i >> 1) & 1)) + ny * (z + ((i >> 2) & 1)))];
                        if (corner[i] < 0f) mask |= 1 << i;
                    }
                    if (mask == 0 || mask == 255) continue;

                    Vector3 sum = Vector3.zero; int n = 0;
                    for (int i = 0; i < 8; i++)
                        for (int bit = 1; bit <= 4; bit <<= 1)
                        {
                            if ((i & bit) != 0) continue;
                            int j = i | bit;
                            if ((corner[i] < 0f) == (corner[j] < 0f)) continue;
                            float t = corner[i] / (corner[i] - corner[j]);
                            sum += Vector3.Lerp(Corner(i), Corner(j), t);
                            n++;
                        }
                    cellVert[ci] = verts.Count;
                    verts.Add(o + (new Vector3(x, y, z) + sum / n) * cell);
                }

        var tris = new List<int>();
        for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    bool inside = f[x + nx * (y + ny * z)] < 0f;
                    float s = inside ? 1f : -1f;
                    if (x < cx && y > 0 && z > 0 && y < cy && z < cz && inside != (f[(x + 1) + nx * (y + ny * z)] < 0f))
                        AddQuad(tris, verts, Vector3.right * s,
                            cellVert[x + cx * ((y - 1) + cy * (z - 1))], cellVert[x + cx * (y + cy * (z - 1))],
                            cellVert[x + cx * (y + cy * z)], cellVert[x + cx * ((y - 1) + cy * z)]);
                    if (y < cy && x > 0 && z > 0 && x < cx && z < cz && inside != (f[x + nx * ((y + 1) + ny * z)] < 0f))
                        AddQuad(tris, verts, Vector3.up * s,
                            cellVert[(x - 1) + cx * (y + cy * (z - 1))], cellVert[x + cx * (y + cy * (z - 1))],
                            cellVert[x + cx * (y + cy * z)], cellVert[(x - 1) + cx * (y + cy * z)]);
                    if (z < cz && x > 0 && y > 0 && x < cx && y < cy && inside != (f[x + nx * (y + ny * (z + 1))] < 0f))
                        AddQuad(tris, verts, Vector3.forward * s,
                            cellVert[(x - 1) + cx * ((y - 1) + cy * z)], cellVert[x + cx * ((y - 1) + cy * z)],
                            cellVert[x + cx * (y + cy * z)], cellVert[(x - 1) + cx * (y + cy * z)]);
                }

        // Snap vertices onto the true surface and take smooth normals from the field.
        var normals = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 p = verts[i];
            for (int it = 0; it < 2; it++)
            {
                Vector3 g = Gradient(shape, p);
                float gl = g.sqrMagnitude;
                if (gl < 1e-12f) break;
                p -= g * (shape.Sample(p) / gl);
            }
            verts[i] = p;
            normals[i] = Gradient(shape, p).normalized;
        }

        var mesh = new Mesh { name = "CPR Hand" };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.normals = normals;
        mesh.SetTriangles(tris, 0);
        mesh.boneWeights = ComputeWeights(shape, verts, weightSoftness);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 Corner(int i) => new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1);

    private static Vector3 Gradient(Shape s, Vector3 p)
    {
        const float e = 0.0003f;
        return new Vector3(
            s.Sample(p + new Vector3(e, 0, 0)) - s.Sample(p - new Vector3(e, 0, 0)),
            s.Sample(p + new Vector3(0, e, 0)) - s.Sample(p - new Vector3(0, e, 0)),
            s.Sample(p + new Vector3(0, 0, e)) - s.Sample(p - new Vector3(0, 0, e))) / (2f * e);
    }

    private static void AddQuad(List<int> tris, List<Vector3> v, Vector3 outward, int a, int b, int c, int d)
    {
        if (a < 0 || b < 0 || c < 0 || d < 0) return;
        if (Vector3.Dot(Vector3.Cross(v[c] - v[a], v[d] - v[b]), outward) < 0f) { int t = b; b = d; d = t; }
        // Split along the shorter diagonal for evenly shaped triangles.
        if ((v[a] - v[c]).sqrMagnitude <= (v[b] - v[d]).sqrMagnitude)
        { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
        else
        { tris.Add(a); tris.Add(b); tris.Add(d); tris.Add(b); tris.Add(c); tris.Add(d); }
    }

    private static BoneWeight[] ComputeWeights(Shape shape, List<Vector3> verts, float softness)
    {
        var weights = new BoneWeight[verts.Count];
        var dist = new float[shape.boneCount];
        var w = new float[shape.boneCount];
        for (int vi = 0; vi < verts.Count; vi++)
        {
            shape.BoneDistances(verts[vi], dist);

            // Only blend the palm with the finger this vertex sits on, never with a neighbouring finger.
            int nearest = 0; float best = 1e9f;
            for (int b = 1; b < dist.Length; b++) if (dist[b] < best) { best = dist[b]; nearest = b; }
            int chain = shape.boneChain[nearest];
            float dmin = dist[0];
            for (int b = 1; b < dist.Length; b++) if (shape.boneChain[b] == chain) dmin = Mathf.Min(dmin, dist[b]);
            for (int b = 0; b < dist.Length; b++)
                w[b] = (b == 0 || shape.boneChain[b] == chain) ? Mathf.Exp(-(dist[b] - dmin) / softness) : 0f;

            // Keep the four strongest influences.
            int i0 = -1, i1 = -1, i2 = -1, i3 = -1;
            for (int b = 0; b < w.Length; b++)
            {
                if (w[b] <= 0f) continue;
                if (i0 < 0 || w[b] > w[i0]) { i3 = i2; i2 = i1; i1 = i0; i0 = b; }
                else if (i1 < 0 || w[b] > w[i1]) { i3 = i2; i2 = i1; i1 = b; }
                else if (i2 < 0 || w[b] > w[i2]) { i3 = i2; i2 = b; }
                else if (i3 < 0 || w[b] > w[i3]) { i3 = b; }
            }
            float w0 = i0 >= 0 ? w[i0] : 1f, w1 = i1 >= 0 ? w[i1] : 0f, w2 = i2 >= 0 ? w[i2] : 0f, w3 = i3 >= 0 ? w[i3] : 0f;
            float sum = w0 + w1 + w2 + w3;
            weights[vi] = new BoneWeight
            {
                boneIndex0 = Mathf.Max(i0, 0), weight0 = w0 / sum,
                boneIndex1 = Mathf.Max(i1, 0), weight1 = w1 / sum,
                boneIndex2 = Mathf.Max(i2, 0), weight2 = w2 / sum,
                boneIndex3 = Mathf.Max(i3, 0), weight3 = w3 / sum,
            };
        }
        return weights;
    }
}
