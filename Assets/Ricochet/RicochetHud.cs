using System;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

internal enum RicochetState { Title, Ready, Playing, Paused, Results }

internal sealed class RicochetHud
{
    private static readonly Color Ink = new Color32(13, 20, 35, 244);
    private static readonly Color Deep = new Color32(8, 13, 23, 220);
    private static readonly Color Pale = new Color32(189, 208, 225, 255);
    private static readonly Color Alert = new Color32(255, 123, 135, 255);
    private readonly Font font;
    private readonly RectTransform canvas;
    private readonly List<Text> labels = new List<Text>();
    private readonly List<Image> panels = new List<Image>();
    private int labelCount;
    private int panelCount;
    private int renderOrder;
    private float scale;

    public RicochetHud(Font font)
    {
        this.font = font;
        var root = new GameObject("Game HUD", typeof(RectTransform), typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        canvas = (RectTransform)root.transform;
    }

    public void SetVisible(bool visible) => canvas.gameObject.SetActive(visible);

    public void Dispose()
    {
        if (canvas != null)
            UnityEngine.Object.Destroy(canvas.gameObject);
    }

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
        Layout layout = new Layout(Screen.safeArea);
        scale = layout.Scale;
        labelCount = panelCount = renderOrder = 0;

        if (run.State == RicochetState.Ready || run.State == RicochetState.Playing)
            DrawPlaying(run, layout.Safe);
        else
            DrawOverlay(run, layout);
        if (run.State == RicochetState.Ready || run.State == RicochetState.Playing || run.State == RicochetState.Paused)
            DrawMeters(run, layout.Safe);

        for (int i = labelCount; i < labels.Count; i++)
            labels[i].enabled = false;
        for (int i = panelCount; i < panels.Count; i++)
            panels[i].enabled = false;
    }

    private void DrawPlaying(RicochetRound run, Rect safe)
    {
        bool landscape = safe.width >= 555f;
        float width = landscape ? 250f : Mathf.Min(340f, safe.width - 18f);
        float x = landscape ? safe.x + 9f : safe.center.x - width * 0.5f;
        float y = safe.y + 15f;
        const float panelHeight = 24f;
        Fill(new Rect(x, y, width, panelHeight), Ink);
        string stats = $"生存時間 {Seconds(run.Elapsed)}  Lv {run.Level}";
        Label(new Rect(x, y, width, panelHeight), stats, 12, Pale);

        string status = run.PreviewNotice ?? run.CatchNotice ?? $"エリア {run.Area}";
        float statusWidth = run.PreviewNotice != null || run.CatchNotice != null ? 154f : 88f;
        float statusX = landscape ? x + width + 7f : safe.center.x - statusWidth * 0.5f;
        float statusY = landscape ? y : y + panelHeight + 3f;
        Fill(new Rect(statusX, statusY, statusWidth, 24f), Deep);
        Label(new Rect(statusX, statusY, statusWidth, 24f), status, 13, Pale);

        if (run.State == RicochetState.Ready)
            Toast(safe, safe.yMax - 55f, "小型だけ囲む ／ 2体まとめて囲む", Pale);
        else if (!string.IsNullOrEmpty(run.AreaNotice))
            Toast(safe, safe.yMax - 87f, run.AreaNotice, RicochetGraphics.Cyan);

        if (!string.IsNullOrEmpty(run.GrowthNotice))
            Toast(safe, safe.yMax - 48f, run.GrowthNotice, new Color32(255, 224, 159, 255));
    }

    private void DrawMeters(RicochetRound run, Rect safe)
    {
        const float timeHeight = 9f;
        const float experienceHeight = 6f;
        Fill(new Rect(safe.x, safe.y, safe.width, timeHeight), Ink);
        Color timeColor = run.JustHit || run.Remaining <= 3 ? Alert : RicochetGraphics.Cyan;
        Fill(new Rect(safe.x, safe.y, safe.width * run.RemainingFraction, timeHeight), timeColor);

        float experienceY = safe.yMax - experienceHeight;
        float progress = Mathf.Clamp01((float)run.Experience / run.RequiredExperience);
        Fill(new Rect(safe.x, experienceY, safe.width, experienceHeight), Ink);
        Fill(new Rect(safe.x, experienceY, safe.width * progress, experienceHeight), new Color32(255, 224, 159, 255));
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
            Label(Row(panel, 82f, 28f), "敵を囲み、自分の軌跡に戻って輪を閉じよう。", 14, Pale);
            Label(Row(panel, 108f, 25f), "囲んだ敵を倒すと残り時間が増えます。", 14, Pale);
            Label(Row(panel, 138f, 25f), "移動は WASD・ドラッグ・フリック", 14, RicochetGraphics.Cyan);
            Button(button, "はじめる");
        }
        else if (run.State == RicochetState.Paused)
        {
            Label(Row(panel, 19f, 47f), "一時停止", 27, Color.white);
            Button(button, "再開");
        }
        else
        {
            Label(Row(panel, 13f, 25f), "時間切れ ／ 生存時間", 14, Pale);
            Label(Row(panel, 39f, 63f), Seconds(run.Elapsed), 47, Color.white);
            Label(Row(panel, 105f, 25f), $"自己ベスト  {Seconds(run.Best)}", 16, RicochetGraphics.Cyan);
            Label(Row(panel, 143f, 26f), $"撃破 {run.Kills}", 15, Pale);
            Label(Row(panel, 176f, 26f), $"到達エリア {run.Area}     最終Lv {run.Level}", 15, Pale);
            Label(Row(panel, 204f, 22f), $"一度に囲んだ最多数 {run.BestCatch}体", 14, RicochetGraphics.Cyan);
            Button(button, "もう一度 ／ R");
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
        if (labelCount == labels.Count)
        {
            Text label = CreateGraphic<Text>("Label");
            label.font = font;
            label.alignment = TextAnchor.MiddleCenter;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            labels.Add(label);
        }
        Text text = labels[labelCount++];
        text.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * scale));
        text.color = color;
        text.text = content;
        Place(text, rect);
    }

    private void Fill(Rect rect, Color color)
    {
        if (panelCount == panels.Count)
            panels.Add(CreateGraphic<Image>("Panel"));
        Image panel = panels[panelCount++];
        panel.color = color;
        Place(panel, rect);
    }

    private T CreateGraphic<T>(string name) where T : Graphic
    {
        var child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(canvas, false);
        T graphic = child.AddComponent<T>();
        graphic.raycastTarget = false;
        graphic.rectTransform.anchorMin = graphic.rectTransform.anchorMax = Vector2.up;
        graphic.rectTransform.pivot = Vector2.up;
        return graphic;
    }

    private void Place(Graphic graphic, Rect rect)
    {
        graphic.rectTransform.anchoredPosition = new Vector2(rect.x, -rect.y) * scale;
        graphic.rectTransform.sizeDelta = rect.size * scale;
        if (graphic.rectTransform.GetSiblingIndex() != renderOrder)
            graphic.rectTransform.SetSiblingIndex(renderOrder);
        renderOrder++;
        graphic.enabled = true;
    }

    private static string Seconds(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + "秒";
}
