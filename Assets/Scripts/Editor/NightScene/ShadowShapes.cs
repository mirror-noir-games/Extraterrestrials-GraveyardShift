using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Shadow casters with their shape drawn by hand, traced from a sprite's opaque pixels or given as a polygon. URP's
    /// own sprite shape is the sprite's whole mesh (a full rectangle for our sprites), which leaves lit floor between a
    /// building and its shadow wherever the picture doesn't reach the sprite's edge, and fills in the empty corner of an
    /// L-shaped roof.
    /// </summary>
    static class ShadowShapes
    {
        /// <summary>A caster shaped like the sprite's drawn outline (its largest opaque part, holes filled).</summary>
        public static ShadowCaster2D FromSprite(GameObject go, Sprite sprite)
        {
            var path = Trace(sprite);
            return path.Length >= 3 ? Polygon(go, path) : null;
        }

        /// <summary>A round caster (a regular polygon) around a local centre.</summary>
        public static ShadowCaster2D Circle(GameObject go, Vector2 centre, float radius, int sides = 10)
        {
            var path = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                // Clockwise, like URP's own default shape.
                float angle = -2f * Mathf.PI * i / sides;
                path[i] = centre + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return Polygon(go, path);
        }

        /// <summary>A caster with the given outline, in the object's local units, that casts shadows only (not on itself).</summary>
        public static ShadowCaster2D Polygon(GameObject go, Vector2[] path)
        {
            var caster = go.AddComponent<ShadowCaster2D>();
            caster.castingOption = ShadowCaster2D.ShadowCastingOptions.CastShadow;
            var so = new SerializedObject(caster);
            so.FindProperty("m_ShadowCastingSource").intValue = 1;   // ShapeEditor: the path below
            var shape = so.FindProperty("m_ShapePath");
            shape.arraySize = path.Length;
            int hash = 17;
            for (int i = 0; i < path.Length; i++)
            {
                shape.GetArrayElementAtIndex(i).vector3Value = path[i];
                hash = hash * 31 + path[i].GetHashCode();
            }
            so.FindProperty("m_ShapePathHash").intValue = hash;
            so.ApplyModifiedPropertiesWithoutUndo();
            // The outline is already where the picture ends, so the shadow mustn't be pulled in from it.
            caster.trimEdge = 0f;
            // Builds the shadow mesh now, so it's saved with the scene or prefab.
            caster.Update();
            return caster;
        }

        /// <summary>
        /// The outline of the sprite's largest opaque area (alpha over half), with holes filled and one-pixel gaps
        /// closed, as a polygon in the sprite's local units around its pivot. Pixel steps are smoothed to within about
        /// a pixel, so the shadow follows the drawn edge.
        /// </summary>
        public static Vector2[] Trace(Sprite sprite)
        {
            var rect = sprite.rect;
            int w = (int)rect.width, h = (int)rect.height;
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)));
            var solid = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    solid[x, y] = texture.GetPixel((int)rect.x + x, (int)rect.y + y).a > 0.5f;
                }
            }
            Object.DestroyImmediate(texture);

            solid = Erode(Dilate(solid));
            solid = FillHoles(solid);
            solid = LargestPart(solid);
            FillPinches(solid);
            var loop = Boundary(solid);
            if (loop.Count < 3)
            {
                return new Vector2[0];
            }
            var simple = Simplify(loop, 1.1f);
            var pivot = sprite.pivot;
            float ppu = sprite.pixelsPerUnit;
            var result = new Vector2[simple.Count];
            for (int i = 0; i < simple.Count; i++)
            {
                result[i] = (simple[i] - pivot) / ppu;
            }
            return result;
        }

        static bool[,] Dilate(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            var r = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    r[x, y] = m[x, y] || (x > 0 && m[x - 1, y]) || (x < w - 1 && m[x + 1, y]) || (y > 0 && m[x, y - 1]) || (y < h - 1 && m[x, y + 1]);
                }
            }
            return r;
        }

        static bool[,] Erode(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            var r = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // The sprite's edge counts as solid here, so erosion doesn't eat a picture that touches it.
                    r[x, y] = m[x, y] && (x == 0 || m[x - 1, y]) && (x == w - 1 || m[x + 1, y]) && (y == 0 || m[x, y - 1]) && (y == h - 1 || m[x, y + 1]);
                }
            }
            return r;
        }

        /// <summary>Everything not reachable from the sprite's border through empty pixels becomes solid.</summary>
        static bool[,] FillHoles(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            var outside = new bool[w, h];
            var stack = new Stack<Vector2Int>();
            void Push(int x, int y)
            {
                if (x >= 0 && y >= 0 && x < w && y < h && !m[x, y] && !outside[x, y])
                {
                    outside[x, y] = true;
                    stack.Push(new Vector2Int(x, y));
                }
            }
            for (int x = 0; x < w; x++) { Push(x, 0); Push(x, h - 1); }
            for (int y = 0; y < h; y++) { Push(0, y); Push(w - 1, y); }
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                Push(p.x + 1, p.y); Push(p.x - 1, p.y); Push(p.x, p.y + 1); Push(p.x, p.y - 1);
            }
            var r = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    r[x, y] = !outside[x, y];
                }
            }
            return r;
        }

        static bool[,] LargestPart(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            var label = new int[w, h];
            int best = 0, bestSize = 0, next = 0;
            var stack = new Stack<Vector2Int>();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!m[x, y] || label[x, y] != 0)
                    {
                        continue;
                    }
                    next++;
                    int size = 0;
                    label[x, y] = next;
                    stack.Push(new Vector2Int(x, y));
                    while (stack.Count > 0)
                    {
                        var p = stack.Pop();
                        size++;
                        foreach (var d in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
                        {
                            var q = p + d;
                            if (q.x >= 0 && q.y >= 0 && q.x < w && q.y < h && m[q.x, q.y] && label[q.x, q.y] == 0)
                            {
                                label[q.x, q.y] = next;
                                stack.Push(q);
                            }
                        }
                    }
                    if (size > bestSize)
                    {
                        bestSize = size;
                        best = next;
                    }
                }
            }
            var r = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    r[x, y] = best != 0 && label[x, y] == best;
                }
            }
            return r;
        }

        /// <summary>Fills a pixel wherever two solid pixels touch only at a corner, so the boundary never crosses itself.</summary>
        static void FillPinches(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int y = 0; y < h - 1; y++)
                {
                    for (int x = 0; x < w - 1; x++)
                    {
                        bool a = m[x, y], b = m[x + 1, y], c = m[x, y + 1], d = m[x + 1, y + 1];
                        if (a && d && !b && !c)
                        {
                            m[x + 1, y] = true;
                            changed = true;
                        }
                        else if (b && c && !a && !d)
                        {
                            m[x, y] = true;
                            changed = true;
                        }
                    }
                }
            }
        }

        /// <summary>The outer boundary along pixel edges, clockwise, as corner points in pixel units.</summary>
        static List<Vector2> Boundary(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            bool Solid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && m[x, y];
            // Each solid pixel's side that faces an empty one is an edge, walked with the solid pixel on the right.
            var edges = new Dictionary<Vector2Int, Vector2Int>();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!m[x, y])
                    {
                        continue;
                    }
                    if (!Solid(x, y + 1)) edges[new Vector2Int(x, y + 1)] = new Vector2Int(x + 1, y + 1);
                    if (!Solid(x + 1, y)) edges[new Vector2Int(x + 1, y + 1)] = new Vector2Int(x + 1, y);
                    if (!Solid(x, y - 1)) edges[new Vector2Int(x + 1, y)] = new Vector2Int(x, y);
                    if (!Solid(x - 1, y)) edges[new Vector2Int(x, y)] = new Vector2Int(x, y + 1);
                }
            }
            var loop = new List<Vector2>();
            if (edges.Count == 0)
            {
                return loop;
            }
            // Start at the lowest-left corner, which is always on the outer boundary.
            var start = new Vector2Int(int.MaxValue, int.MaxValue);
            foreach (var k in edges.Keys)
            {
                if (k.y < start.y || (k.y == start.y && k.x < start.x))
                {
                    start = k;
                }
            }
            var at = start;
            int guard = edges.Count + 1;
            do
            {
                loop.Add(at);
                if (!edges.TryGetValue(at, out var to))
                {
                    break;
                }
                edges.Remove(at);
                at = to;
            }
            while (at != start && --guard > 0);
            return loop;
        }

        /// <summary>Douglas-Peucker on a closed loop, split at its two farthest-apart points.</summary>
        static List<Vector2> Simplify(List<Vector2> loop, float tolerance)
        {
            int far = 0;
            float farDist = 0f;
            for (int i = 1; i < loop.Count; i++)
            {
                float d = (loop[i] - loop[0]).sqrMagnitude;
                if (d > farDist)
                {
                    farDist = d;
                    far = i;
                }
            }
            var first = loop.GetRange(0, far + 1);
            var second = loop.GetRange(far, loop.Count - far);
            second.Add(loop[0]);
            var a = DouglasPeucker(first, tolerance);
            var b = DouglasPeucker(second, tolerance);
            a.RemoveAt(a.Count - 1);
            b.RemoveAt(b.Count - 1);
            a.AddRange(b);
            return a;
        }

        static List<Vector2> DouglasPeucker(List<Vector2> points, float tolerance)
        {
            if (points.Count < 3)
            {
                return new List<Vector2>(points);
            }
            Vector2 a = points[0], b = points[points.Count - 1];
            int index = 0;
            float max = 0f;
            for (int i = 1; i < points.Count - 1; i++)
            {
                float d = DistanceToSegment(points[i], a, b);
                if (d > max)
                {
                    max = d;
                    index = i;
                }
            }
            if (max <= tolerance)
            {
                return new List<Vector2> { a, b };
            }
            var left = DouglasPeucker(points.GetRange(0, index + 1), tolerance);
            var right = DouglasPeucker(points.GetRange(index, points.Count - index), tolerance);
            left.RemoveAt(left.Count - 1);
            left.AddRange(right);
            return left;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + t * ab);
        }
    }
}
