using System.Collections.Generic;
using UnityEngine;

internal sealed class LoopThread
{
    private readonly List<Vector2> points = new List<Vector2>();
    private readonly LineRenderer line;
    private readonly LineRenderer highlight;
    private const float CloseDistance = 0.24f;
    // Keep the distance between a sampled point and the next movement endpoint within closure tolerance.
    internal const float MaxTravelSample = 0.15f;
    private const float SampleSpacing = 0.08f;
    private const float PreviewDistance = 0.95f;
    private float length;
    private int loopStart;
    private Vector2 closure;
    private Vector2 tip;
    public bool HasCandidate => loopStart >= 0;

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

        var candidate = new GameObject("Closure candidate");
        candidate.transform.SetParent(root, false);
        highlight = candidate.AddComponent<LineRenderer>();
        highlight.sharedMaterial = material;
        highlight.sortingOrder = 3;
        highlight.widthMultiplier = 0.14f;
        highlight.startColor = highlight.endColor = new Color(1f, 0.88f, 0.48f);
        highlight.positionCount = 2;
    }

    public void Reset(Vector2 position)
    {
        points.Clear();
        points.Add(position);
        length = 0f;
        loopStart = -1;
        highlight.enabled = false;
        line.positionCount = 1;
        line.SetPosition(0, position);
    }

    public bool Advance(Vector2 position, float limit)
    {
        Vector2 last = points[points.Count - 1];
        float distance = Vector2.Distance(position, last);
        if (distance >= SampleSpacing)
        {
            points.Add(position);
            length += distance;
            while (length > limit && points.Count > 2)
            {
                length -= Vector2.Distance(points[0], points[1]);
                points.RemoveAt(0);
            }
        }
        tip = position;
        line.positionCount = points.Count + 1;
        for (int i = 0; i < points.Count; i++)
            line.SetPosition(i, points[i]);
        line.SetPosition(points.Count, position);

        loopStart = -1;
        float bestDistance = PreviewDistance * PreviewDistance;
        float twiceArea = 0f;
        for (int i = points.Count - 2; i >= 0; i--)
        {
            Vector2 a = points[i], b = points[i + 1];
            Vector2 edge = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(position - a, edge) / edge.sqrMagnitude);
            Vector2 nearest = a + t * edge;
            float gap = (nearest - position).sqrMagnitude;
            if (gap <= bestDistance &&
                Mathf.Abs(twiceArea + Cross(nearest - position, b - position)) >= 1.6f)
            {
                loopStart = i + 1;
                closure = nearest;
                bestDistance = gap;
            }
            twiceArea += Cross(a - position, b - position);
        }
        highlight.enabled = HasCandidate;
        if (HasCandidate)
        {
            Vector2 direction = (points[loopStart] - points[loopStart - 1]).normalized;
            highlight.SetPosition(0, closure - direction * 0.28f);
            highlight.SetPosition(1, closure + direction * 0.28f);
        }
        return HasCandidate && bestDistance <= CloseDistance * CloseDistance;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    public Vector2[] CopyClosedBoundary()
    {
        var boundary = new Vector2[points.Count - loopStart + 2];
        boundary[0] = closure;
        points.CopyTo(loopStart, boundary, 1, points.Count - loopStart);
        boundary[boundary.Length - 1] = tip;
        return boundary;
    }

    public bool Contains(Vector2 point)
    {
        bool inside = false;
        Vector2 a = closure;
        for (int i = loopStart; i <= points.Count + 1; i++)
        {
            Vector2 b = i < points.Count ? points[i] : i == points.Count ? tip : closure;
            if ((a.y > point.y) != (b.y > point.y) &&
                point.x < a.x + (point.y - a.y) * (b.x - a.x) / (b.y - a.y))
                inside = !inside;
            a = b;
        }
        return inside;
    }
}
