using UnityEngine;
using UnityEngine.UI;

public sealed class LoopDiagram : MaskableGraphic
{
    private LoopCapture capture;
    private Vector2 center;
    private Vector2 extent;

    internal void SetCapture(LoopCapture value)
    {
        if (capture == value) return;
        capture = value;
        Vector2 min = value.Boundary[0], max = min;
        foreach (Vector2 point in value.Boundary)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        center = (min + max) * 0.5f;
        extent = max - min;
        SetVerticesDirty();
    }

    internal Vector2 Map(Vector2 point, Vector2 size)
    {
        float scale = Mathf.Min(size.x / Mathf.Max(0.1f, extent.x), size.y / Mathf.Max(0.1f, extent.y));
        return (point - center) * (scale * 0.78f);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (capture == null) return;
        Rect rect = rectTransform.rect;
        Vector2[] points = capture.Boundary;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 a = rect.center + Map(points[i], rect.size);
            Vector2 b = rect.center + Map(points[(i + 1) % points.Length], rect.size);
            Vector2 delta = b - a;
            if (delta.sqrMagnitude < 0.0001f) continue;
            Vector2 normal = new Vector2(-delta.y, delta.x).normalized;
            int first = mesh.currentVertCount;
            mesh.AddVert(a + normal, RicochetGraphics.Cyan, Vector2.zero);
            mesh.AddVert(a - normal, RicochetGraphics.Cyan, Vector2.zero);
            mesh.AddVert(b - normal, RicochetGraphics.Cyan, Vector2.zero);
            mesh.AddVert(b + normal, RicochetGraphics.Cyan, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
