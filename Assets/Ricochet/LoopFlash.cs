using System.Collections.Generic;
using UnityEngine;

internal sealed class LoopFlash
{
    private readonly LineRenderer outline;
    private readonly LineRenderer spark;
    private readonly Mesh mesh;
    private readonly MeshRenderer fill;
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<int> indices = new List<int>();
    private readonly List<Color32> colors = new List<Color32>();
    private readonly List<float> levels = new List<float>();
    private readonly List<Vector2> spans = new List<Vector2>();
    private Vector2[] boundary;
    private float[] lengths;
    private double started;
    private bool captured;
    private bool hasFill;

    public LoopFlash(Transform root, Material material)
    {
        outline = CreateLine(root, material, "Closed loop");
        outline.loop = true;
        spark = CreateLine(root, material, "Loop pulse");
        spark.positionCount = 2;
        var surface = new GameObject("Loop interior");
        surface.transform.SetParent(root, false);
        mesh = new Mesh();
        mesh.MarkDynamic();
        surface.AddComponent<MeshFilter>().sharedMesh = mesh;
        fill = surface.AddComponent<MeshRenderer>();
        fill.sharedMaterial = material;
        fill.sortingOrder = 0;
        Clear();
    }

    private static LineRenderer CreateLine(Transform root, Material material, string name)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(root, false);
        var line = obj.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.sortingOrder = 3;
        line.widthMultiplier = 0.08f;
        return line;
    }

    public void Show(LoopCapture capture, double time)
    {
        boundary = capture.Boundary;
        captured = capture.Targets.Length > 0;
        started = time;
        lengths = new float[boundary.Length + 1];
        outline.positionCount = boundary.Length;
        for (int i = 0; i < boundary.Length; i++)
        {
            outline.SetPosition(i, boundary[i]);
            lengths[i + 1] = lengths[i] + Vector2.Distance(boundary[i], boundary[(i + 1) % boundary.Length]);
        }
        hasFill = captured && MakeFill();
        Update(time);
    }

    public void Update(double time)
    {
        if (boundary == null) return;
        float age = (float)(time - started);
        float duration = captured ? 0.48f : 0.18f;
        if (age >= duration) { Clear(); return; }

        var color = new Color(0.48f, 0.92f, 1f, (captured ? 0.74f : 0.25f) * (1f - age / duration));
        outline.enabled = true;
        outline.startColor = outline.endColor = color;
        fill.enabled = hasFill && age < 0.15f;
        spark.enabled = captured;
        if (captured)
        {
            float distance = lengths[lengths.Length - 1] * age / duration;
            spark.startColor = Color.clear;
            spark.endColor = color;
            spark.SetPosition(0, Along(Mathf.Max(0, distance - 0.18f)));
            spark.SetPosition(1, Along(distance));
        }
    }

    private Vector2 Along(float distance)
    {
        for (int i = 0; i < boundary.Length; i++)
            if (lengths[i + 1] > distance)
                return Vector2.Lerp(boundary[i], boundary[(i + 1) % boundary.Length],
                    (distance - lengths[i]) / (lengths[i + 1] - lengths[i]));
        return boundary[0];
    }

    // Fill between pairs of crossings, using the same even–odd rule as capture.
    // If edges cross inside a slab, use the exact outline alone.
    private bool MakeFill()
    {
        levels.Clear();
        vertices.Clear();
        indices.Clear();
        colors.Clear();
        foreach (Vector2 point in boundary) levels.Add(point.y);
        levels.Sort();
        for (int row = 1; row < levels.Count; row++)
        {
            float low = levels[row - 1], high = levels[row];
            if (high - low < 0.00001f) continue;
            spans.Clear();
            for (int i = 0; i < boundary.Length; i++)
            {
                Vector2 a = boundary[i], b = boundary[(i + 1) % boundary.Length];
                if (Mathf.Min(a.y, b.y) >= high || Mathf.Max(a.y, b.y) <= low || a.y == b.y) continue;
                float slope = (b.x - a.x) / (b.y - a.y);
                spans.Add(new Vector2(a.x + (low - a.y) * slope, a.x + (high - a.y) * slope));
            }
            spans.Sort((left, right) => (left.x + left.y).CompareTo(right.x + right.y));
            if (spans.Count % 2 != 0) return false;
            for (int i = 1; i < spans.Count; i++)
                if (spans[i - 1].x > spans[i].x + 0.0001f || spans[i - 1].y > spans[i].y + 0.0001f)
                    return false;
            for (int i = 0; i < spans.Count; i += 2)
            {
                if (vertices.Count >= 8192) return false;
                int start = vertices.Count;
                Vector2 a = spans[i], b = spans[i + 1];
                vertices.Add(new Vector3(a.x, low)); vertices.Add(new Vector3(b.x, low));
                vertices.Add(new Vector3(b.y, high)); vertices.Add(new Vector3(a.y, high));
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
                for (int j = 0; j < 4; j++) colors.Add(new Color32(96, 225, 255, 27));
            }
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        return indices.Count > 0;
    }

    public void Clear()
    {
        boundary = null;
        outline.enabled = spark.enabled = fill.enabled = false;
    }

    public void Dispose() => Object.Destroy(mesh);
}
