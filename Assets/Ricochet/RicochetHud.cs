using System;
using System.Globalization;
using UnityEngine;

internal enum RicochetState { Title, Ready, Playing, Paused, Results }

internal sealed class RicochetHud
{
    private static readonly Color Ink = new Color32(13, 20, 35, 244);
    private static readonly Color Deep = new Color32(8, 13, 23, 220);
    private static readonly Color Pale = new Color32(189, 208, 225, 255);
    private static readonly Color Alert = new Color32(255, 123, 135, 255);
    private readonly Font font;
    private GUIStyle text;

    public RicochetHud(Font font) => this.font = font;

    private readonly struct Layout
    {
        public readonly float Scale;
        public readonly Rect Safe;

        public Layout(Rect safePixels)
        {
            Scale = Mathf.Max(0.01f, Mathf.Min(safePixels.width / 360f, safePixels.height / 420f));
            Safe = new Rect(safePixels.x / Scale, (Screen.height - safePixels.yMax) / Scale,
                safePixels.width / Scale, safePixels.height / Scale);
        }

        public Rect Panel(RicochetState state)
        {
            float width = Mathf.Min(420f, Safe.width - 28f);
            float height = state == RicochetState.Results ? 300f : state == RicochetState.Paused ? 178f : 246f;
            return new Rect(Safe.center.x - width * 0.5f, Safe.center.y - height * 0.5f, width, height);
        }

        public Rect Button(Rect panel) => new Rect(panel.center.x - 110f, panel.yMax - 68f, 220f, 48f);
    }

    public Rect? ButtonPixels(RicochetState state)
    {
        if (state == RicochetState.Playing || state == RicochetState.Ready)
            return null;

        Layout layout = new Layout(Screen.safeArea);
        Rect logical = layout.Button(layout.Panel(state));
        return new Rect(logical.x * layout.Scale, Screen.height - logical.yMax * layout.Scale,
            logical.width * layout.Scale, logical.height * layout.Scale);
    }

    public void Draw(RicochetRound run)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        text ??= new GUIStyle(GUI.skin.label) { font = font, clipping = TextClipping.Clip };
        Layout layout = new Layout(Screen.safeArea);
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        GUI.matrix = Matrix4x4.Scale(new Vector3(layout.Scale, layout.Scale, 1f));
        GUI.color = Color.white;

        if (run.State == RicochetState.Ready || run.State == RicochetState.Playing)
            DrawPlaying(run, layout.Safe);
        else
            DrawOverlay(run, layout);

        GUI.color = previousColor;
        GUI.matrix = previousMatrix;
    }

    private void DrawPlaying(RicochetRound run, Rect safe)
    {
        bool landscape = safe.width >= 555f;
        float width = landscape ? 250f : Mathf.Min(340f, safe.width - 18f);
        float x = landscape ? safe.x + 9f : safe.center.x - width * 0.5f;
        float y = safe.y + 8f;
        Fill(new Rect(x, y, width, 79f), Ink);
        Fill(new Rect(x, y, 3f, 79f), RicochetGraphics.Cyan);
        Color timerColor = run.JustHit || run.Remaining <= 3 ? Alert : Color.white;
        Label(new Rect(x + 9f, y, width - 18f, 50f), Countdown(run.Remaining), 40, timerColor);
        string stats = $"生存 {Seconds(run.Elapsed)}   Lv {run.Level}   XP {run.Experience}/{run.RequiredExperience}   LOOP {run.ThreadLength:0}";
        Label(new Rect(x + 6f, y + 48f, width - 12f, 27f), stats, 12, Pale);
        float progress = (float)run.Experience / run.RequiredExperience;
        Fill(new Rect(x + 3f, y + 77f, (width - 3f) * progress, 2f), RicochetGraphics.Cyan);

        string status = run.CatchNotice ?? $"AREA {run.Area}";
        float statusWidth = run.CatchNotice != null ? 154f : 88f;
        float statusX = landscape ? x + width + 7f : safe.center.x - statusWidth * 0.5f;
        float statusY = landscape ? y : y + 82f;
        Fill(new Rect(statusX, statusY, statusWidth, 24f), Deep);
        Label(new Rect(statusX, statusY, statusWidth, 24f), status, 13, Pale);

        if (run.State == RicochetState.Ready)
            Toast(safe, safe.yMax - 55f, "Circle enemies and cross your trail", Pale);
        else if (!string.IsNullOrEmpty(run.AreaNotice))
            Toast(safe, safe.yMax - 87f, run.AreaNotice, RicochetGraphics.Cyan);

        if (!string.IsNullOrEmpty(run.GrowthNotice))
            Toast(safe, safe.yMax - 48f, run.GrowthNotice, new Color32(255, 224, 159, 255));
    }

    private void DrawOverlay(RicochetRound run, Layout layout)
    {
        Rect safe = layout.Safe;
        Fill(new Rect(0f, 0f, Screen.width / layout.Scale, Screen.height / layout.Scale), new Color32(7, 12, 22, 155));
        Rect panel = layout.Panel(run.State);
        Fill(panel, Ink);
        Fill(new Rect(panel.x, panel.y, panel.width, 3f), RicochetGraphics.Cyan);
        Rect button = layout.Button(panel);
        if (run.State == RicochetState.Title)
        {
            Label(Row(panel, 25f, 60f), "10 SECOND RICOCHET", 30, Color.white);
            Label(Row(panel, 91f, 31f), "Circle enemies. Cross your trail to capture.", 14, Pale);
            Label(Row(panel, 128f, 27f), "WASD  /  Drag  /  Flick", 15, RicochetGraphics.Cyan);
            Button(button, "START");
        }
        else if (run.State == RicochetState.Paused)
        {
            Label(Row(panel, 19f, 47f), "一時停止", 27, Color.white);
            Label(Row(panel, 66f, 24f), Countdown(run.Remaining), 17, Pale);
            Button(button, "再開");
        }
        else
        {
            Label(Row(panel, 13f, 25f), "TIME UP   /   生存時間", 14, Pale);
            Label(Row(panel, 39f, 63f), Seconds(run.Elapsed), 47, Color.white);
            Label(Row(panel, 105f, 25f), $"自己ベスト  {Seconds(run.Best)}", 16, RicochetGraphics.Cyan);
            Label(Row(panel, 143f, 26f), $"撃破 {run.Kills}", 15, Pale);
            Label(Row(panel, 176f, 26f), $"到達エリア {run.Area}     最終Lv {run.Level}", 15, Pale);
            Label(Row(panel, 204f, 22f), $"BEST LOOP   {run.BestCatch}", 14, RicochetGraphics.Cyan);
            Button(button, "RETRY  /  R");
        }
    }

    private void Toast(Rect safe, float y, string content, Color color)
    {
        float width = Mathf.Min(344f, safe.width - 18f);
        Rect rect = new Rect(safe.center.x - width * 0.5f, y, width, 28f);
        Fill(rect, Deep);
        Label(rect, content, 14, color);
    }

    private static Rect Row(Rect panel, float y, float height) => new Rect(panel.x, panel.y + y, panel.width, height);

    private void Button(Rect rect, string content)
    {
        Fill(rect, RicochetGraphics.Cyan);
        Label(rect, content, 21, Ink);
    }

    private void Label(Rect rect, string content, int size, Color color)
    {
        text.fontSize = size;
        text.normal.textColor = color;
        text.alignment = TextAnchor.MiddleCenter;
        GUI.Label(rect, content, text);
    }

    private static void Fill(Rect rect, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private static string Countdown(double seconds) => Seconds(Math.Ceiling(Math.Max(0, seconds) * 10 - 0.000001) / 10);

    private static string Seconds(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + " s";
}
