using System.Collections.Generic;
using UnityEngine;

internal sealed class LoopThread
{
    private readonly List<Vector2> points = new List<Vector2>();
    private readonly LineRenderer line;
    private float length;
    private int loopStart;
    private Vector2 closure;

    public LoopThread(Transform root, Material material)
    {
        var obj = new GameObject("Capture thread");
        obj.transform.SetParent(root, false);
        line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.sharedMaterial = material;
        line.sortingOrder = 2;
        line.widthMultiplier = 0.09f;
        line.startColor = new Color(0.2f, 0.75f, 0.9f, 0.45f);
        line.endColor = Color.cyan;
        line.numCornerVertices = 2;
    }

    public void Reset(Vector2 position)
    {
        points.Clear();
        points.Add(position);
        length = 0f;
        line.positionCount = 1;
        line.SetPosition(0, position);
    }

    public bool Advance(Vector2 position, float limit)
    {
        Vector2 last = points[points.Count - 1];
        float distance = Vector2.Distance(position, last);
        if (distance < 0.12f) return false;
        points.Add(position);
        length += distance;
        while (length > limit && points.Count > 2)
        {
            length -= Vector2.Distance(points[0], points[1]);
            points.RemoveAt(0);
        }
        line.positionCount = points.Count;
        for (int i = 0; i < points.Count; i++)
            line.SetPosition(i, points[i]);

        // A small closing tolerance makes a nearly closed finger-drawn circle count.
        float twiceArea = 0f;
        for (int i = points.Count - 2; i >= 0; i--)
        {
            Vector2 a = points[i], b = points[i + 1];
            Vector2 edge = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(position - a, edge) / edge.sqrMagnitude);
            Vector2 nearest = a + t * edge;
            if ((nearest - position).sqrMagnitude <= 0.24f * 0.24f &&
                Mathf.Abs(twiceArea + Cross(nearest - position, b - position)) >= 1.6f)
            {
                loopStart = i + 1;
                closure = nearest;
                return true;
            }
            twiceArea += Cross(a - position, b - position);
        }
        return false;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    public bool Contains(Vector2 point)
    {
        bool inside = false;
        Vector2 a = closure;
        for (int i = loopStart; i <= points.Count; i++)
        {
            Vector2 b = i == points.Count ? closure : points[i];
            if ((a.y > point.y) != (b.y > point.y) &&
                point.x < a.x + (point.y - a.y) * (b.x - a.x) / (b.y - a.y))
                inside = !inside;
            a = b;
        }
        return inside;
    }
}
