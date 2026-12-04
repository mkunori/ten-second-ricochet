using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class RicochetGraphics : IDisposable
{
    public static readonly Color Cyan = new Color32(103, 225, 255, 255);
    private const int TextureSize = 64;
    private readonly Material material;
    private readonly Material trailMaterial;
    private readonly List<Sprite> sprites = new List<Sprite>();
    private readonly SpriteRenderer grid;
    private readonly Transform effectsRoot;
    private readonly Sprite particle;
    private readonly List<Effect> effects = new List<Effect>();
    private readonly Stack<SpriteRenderer> effectPool = new Stack<SpriteRenderer>();

    public Sprite[] EnemyShapes { get; }
    public Sprite[] HitMarks { get; }
    public Sprite Ring { get; }
    public Sprite CaptureRing { get; }
    public Sprite[] Variants { get; }
    public TrailRenderer Trail { get; }

    private struct Effect
    {
        public SpriteRenderer Sprite;
        public Vector2 Origin;
        public Vector2 Drift;
        public Color Color;
        public float Size;
        public double Start;
        public float Duration;
        public bool Attract;
    }

    public RicochetGraphics(Shader shader, Shader trailShader, Transform player, Transform root, float playerRadius)
    {
        material = new Material(shader);
        trailMaterial = new Material(trailShader);
        EnemyShapes = new[] { Shape(0), Shape(1), Shape(2) };
        // S travels in a wave, M orbits, T fires straight, X anchors and V fires a fan.
        Variants = new[] {
            Letter("01111","11000","11000","01110","00011","00011","11110"),
            Letter("10001","11011","11111","10101","10001","10001","10001"),
            Letter("11111","11111","00100","00100","00100","00100","00100"),
            Letter("10001","11011","01010","00100","01010","11011","10001"),
            Letter("10001","10001","10001","11011","01010","01110","00100"),
            Letter("11000","11000","11000","11000","11000","11000","11111"),
            Letter("11110","11011","11011","11110","11011","11011","11110")
        };
        HitMarks = new[] { CreateMarks(1), CreateMarks(2), CreateMarks(3) };
        Ring = CreateSprite(point => Pixel(255, Edge(point.magnitude, 1f) * (1f - Edge(point.magnitude, 0.82f))));
        CaptureRing = CreateSprite(point => Pixel(255, Edge(point.magnitude, 0.98f) * (1f - Edge(point.magnitude, 0.91f))));
        particle = EnemyShapes[2];

        SpriteRenderer puck = AddSprite(player, "Puck", EnemyShapes[0], 4);
        puck.transform.localScale = Vector3.one * (playerRadius * 2f);
        puck.color = Cyan;
        SpriteRenderer dot = AddSprite(player, "Puck center", EnemyShapes[0], 5);
        dot.transform.localScale = Vector3.one * (playerRadius * 0.67f);
        dot.color = new Color32(224, 250, 255, 255);

        Trail = Child(player, "Ricochet Trail").gameObject.AddComponent<TrailRenderer>();
        Trail.sharedMaterial = trailMaterial;
        Trail.sortingOrder = 2;
        Trail.time = 0.23f;
        Trail.minVertexDistance = 0.035f;
        Trail.startWidth = playerRadius * 1.14f;
        Trail.endWidth = 0.025f;
        Trail.numCapVertices = 4;
        PaintTrail(false);

        Sprite gridTile = CreateSprite(point =>
        {
            float line = Mathf.Max(0f, (0.081f - Mathf.Min(point.x + 1f, point.y + 1f)) / 0.081f);
            return Pixel(255, line * 0.68f);
        });
        grid = AddSprite(root, "Arena Grid", gridTile, -1);
        grid.drawMode = SpriteDrawMode.Tiled;
        effectsRoot = Child(root, "Hit and Reward Effects");
    }

    public SpriteRenderer AddSprite(Transform parent, string name, Sprite sprite, int order)
    {
        SpriteRenderer renderer = Child(parent, name).gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.sortingOrder = order;
        return renderer;
    }

    internal Sprite LetterSprite(char letter) => Variants["SMTXVLB".IndexOf(letter)];

    public void PaintTrail(bool boosted)
    {
        Color color = boosted ? Color.white : Cyan;
        Trail.startColor = new Color(color.r, color.g, color.b, boosted ? 1f : 0.58f);
        Trail.endColor = new Color(color.r, color.g, color.b, 0f);
    }

    public void Follow(Camera camera, Vector2 player, Vector2 halfView)
    {
        camera.transform.position = new Vector3(player.x, player.y, camera.transform.position.z);
        grid.transform.position = new Vector3(Mathf.Round(player.x), Mathf.Round(player.y), 0f);
        Vector2 size = new Vector2(2f * Mathf.Ceil(halfView.x) + 4f, 2f * Mathf.Ceil(halfView.y) + 4f);
        if (grid.size != size)
            grid.size = size;
    }

    public void SetArea(Camera camera, int area)
    {
        float hue = Mathf.Repeat(0.605f + (area - 1) * 0.153f, 1f);
        camera.backgroundColor = Color.HSVToRGB(hue, 0.62f, 0.15f);
        grid.color = Color.HSVToRGB(hue, 0.36f, 0.34f);
    }

    public void Burst(Vector2 where, Vector2 direction, double time, bool bounced, bool boosted)
    {
        int count = boosted ? 9 : bounced ? 5 : 6;
        Color color = boosted ? Cyan : bounced ? new Color32(255, 205, 92, 255) : new Color32(113, 242, 164, 255);
        float heading = Mathf.Atan2(direction.y, direction.x);
        for (int index = 0; index < count; index++)
        {
            float angle = heading + (bounced ? (index - 2) * 0.32f : index * Mathf.PI * 2f / count);
            Vector2 drift = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (0.4f + index % 3 * 0.16f);
            AddEffect(where, drift, color, time, boosted ? 0.27f : 0.19f, boosted ? 0.19f : 0.13f, false);
        }
    }

    public void Reward(Vector2 from, double time, float duration, bool hasEquipment)
    {
        Color color = hasEquipment ? new Color32(255, 220, 141, 255) : new Color32(187, 160, 255, 255);
        AddEffect(from, Vector2.zero, color, time, duration, hasEquipment ? 0.28f : 0.20f, true);
    }

    internal void CapturedLetter(char letter, Vector2 origin, float radius, double time)
    {
        AddEffect(origin, Vector2.up * 0.33f, Cyan, time, 0.27f, radius * 2.2f, false, LetterSprite(letter));
        AddEffect(origin, new Vector2(-0.5f, 0.32f), Cyan, time, 0.2f, 0.11f, false);
        AddEffect(origin, new Vector2(0.52f, 0.2f), Cyan, time, 0.2f, 0.11f, false);
    }

    internal void Unlink(Vector2 first, Vector2 second, double time)
    {
        Vector2 axis = (second - first).normalized;
        for (int i = 0; i < 7; i++)
        {
            float t = (i + 1f) / 8f;
            Vector2 origin = Vector2.Lerp(first, second, t);
            Vector2 drift = axis * ((t - 0.5f) * 1.6f);
            AddEffect(origin, drift, new Color32(249, 194, 255, 255),
                time + Mathf.Min(t, 1f - t) * 0.22f, 0.25f, 0.14f, false);
        }
    }

    private void AddEffect(Vector2 origin, Vector2 drift, Color color, double time, float duration, float size, bool attract, Sprite image = null)
    {
        if (effects.Count >= 72)
            return;
        SpriteRenderer sprite = effectPool.Count > 0 ? effectPool.Pop() : AddSprite(effectsRoot, "Fragment", particle, 3);
        sprite.sprite = image != null ? image : particle;
        sprite.transform.position = origin;
        sprite.transform.localScale = Vector3.one * size;
        sprite.color = color;
        sprite.gameObject.SetActive(false);
        effects.Add(new Effect
        {
            Sprite = sprite, Origin = origin, Drift = drift, Color = color, Size = size,
            Start = time, Duration = duration, Attract = attract
        });
    }

    public void UpdateEffects(double time, Vector2 player)
    {
        for (int index = effects.Count - 1; index >= 0; index--)
        {
            Effect effect = effects[index];
            float t = (float)((time - effect.Start) / effect.Duration);
            if (t < 0f) continue;
            if (t >= 1f)
            {
                ReturnEffect(index);
                continue;
            }
            Vector2 position = effect.Attract ? Vector2.Lerp(effect.Origin, player, t * t) :
                effect.Origin + effect.Drift * (1f - (1f - t) * (1f - t));
            effect.Sprite.transform.position = position;
            effect.Sprite.transform.localScale = Vector3.one * (effect.Size * (1f - 0.6f * t));
            Color color = effect.Color;
            color.a = effect.Attract ? 1f : 1f - t;
            effect.Sprite.color = color;
            effect.Sprite.gameObject.SetActive(true);
        }
    }

    public void Hit(Vector2 position, double time)
    {
        for (int i = 0; i < 10; i++)
        {
            float angle = i * Mathf.PI / 5f;
            Vector2 drift = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            AddEffect(position, drift, new Color32(255, 92, 165, 255), time, 0.32f, 0.2f, false);
        }
    }

    public void ClearEffects()
    {
        for (int index = effects.Count - 1; index >= 0; index--)
            ReturnEffect(index);
    }

    private void ReturnEffect(int index)
    {
        SpriteRenderer sprite = effects[index].Sprite;
        sprite.gameObject.SetActive(false);
        effectPool.Push(sprite);
        effects.RemoveAt(index);
    }

    public void Dispose()
    {
        foreach (Sprite sprite in sprites)
        {
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }
        Object.Destroy(material);
        Object.Destroy(trailMaterial);
    }

    private Sprite Letter(params string[] rows) => CreateSprite(point =>
    {
        int x = Mathf.FloorToInt((point.x + 0.74f) * 5f / 1.48f);
        int y = Mathf.FloorToInt((0.86f - point.y) * 7f / 1.72f);
        return Pixel(255, x >= 0 && x < 5 && y >= 0 && y < 7 && rows[y][x] == '1' ? 1f : 0f);
    });

    private Sprite Shape(int type) => CreateSprite(point =>
    {
        float distance = point.magnitude;
        if (type == 1)
        {
            float x = Mathf.Abs(point.x);
            float y = Mathf.Abs(point.y);
            distance = Mathf.Max(y, 0.8660254f * x + 0.5f * y) / 0.8660254f;
        }
        else if (type == 2)
        {
            distance = Mathf.Max(distance, 0.83f * (Mathf.Abs(point.x) + Mathf.Abs(point.y)));
        }
        if (type >= 3)
            distance = point.magnitude / (0.80f + 0.19f * Mathf.Cos(type * Mathf.Atan2(point.y, point.x)));
        float coverage = Edge(distance, 0.99f);
        if (type != 0)
        {
            float radial = point.magnitude;
            float contactOutline = Edge(radial, 0.995f) * (1f - Edge(radial, 0.946f));
            coverage = Mathf.Max(coverage, contactOutline * 0.42f);
        }
        return Pixel(distance < 0.82f ? (byte)255 : (byte)150, coverage);
    });

    private Sprite CreateMarks(int count) => CreateSprite(point =>
    {
        float coverage = 0f;
        for (int index = 0; index < count; index++)
        {
            float x = (index - (count - 1) * 0.5f) * 0.37f;
            float distance = new Vector2(point.x - x, Mathf.Max(0f, Mathf.Abs(point.y) - 0.13f)).magnitude;
            coverage = Mathf.Max(coverage, Edge(distance, 0.102f));
        }
        return Pixel(255, coverage);
    });

    private Sprite CreateSprite(Func<Vector2, Color32> getPixel)
    {
        Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                Vector2 point = new Vector2((x + 0.5f) * 2f / TextureSize - 1f, (y + 0.5f) * 2f / TextureSize - 1f);
                pixels[y * TextureSize + x] = getPixel(point);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, TextureSize, TextureSize),
            Vector2.one * 0.5f, TextureSize, 0, SpriteMeshType.FullRect);
        sprites.Add(sprite);
        return sprite;
    }

    private static float Edge(float distance, float radius) => Mathf.Clamp01((radius - distance) * 32f + 0.5f);

    private static Color32 Pixel(byte shade, float alpha) =>
        new Color32(shade, shade, shade, (byte)Mathf.RoundToInt(alpha * 255f));

    private static Transform Child(Transform parent, string name)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }
}
