using UnityEngine;

[DisallowMultipleComponent]
public sealed class RicochetEnemy : MonoBehaviour
{
    private static readonly Color OneHit = new Color32(97, 244, 153, 255);
    private static readonly Color TwoHits = new Color32(255, 214, 83, 255);
    private static readonly Color ThreeHits = new Color32(255, 106, 117, 255);

    [SerializeField] private RicochetEnemyKind kind;

    private RicochetGraphics graphics;
    private SpriteRenderer body;
    private SpriteRenderer marks;
    private SpriteRenderer ring;
    private SpriteRenderer captureRing;

    public RicochetEnemyKind Kind => kind;
    public int Health { get; private set; }
    public int SpawnArea { get; private set; }
    public float Radius { get; private set; }
    public bool IsAlive => Health > 0;
    public Vector2 Position => transform.position;
    private Vector2 home;
    private bool mobile;
    private float phase;
    private double nextShot;
    public bool FanShot { get; private set; }

    public void SetRelay(int attack, bool finisher)
    {
        mobile = false;
        Health = finisher ? attack : Mathf.Max(Health, attack + 1);
        body.sprite = graphics.Variants[3];
        marks.color = finisher ? Color.white : new Color32(113, 42, 145, 255);
    }

    public void SetFormation(Vector2 center, double now)
    {
        mobile = true;
        home = Position;
        phase = center.x * 0.7f + center.y * 0.31f;
        FanShot = kind == RicochetEnemyKind.Large && Mathf.Cos(phase) > 0;
        nextShot = now + 1.5;
        body.sprite = graphics.Variants[(int)kind];
        if (FanShot)
        {
            body.sprite = graphics.Variants[4];
            marks.color = new Color32(70, 33, 115, 255);
        }
    }

    public bool Advance(double time, float step, Vector2 player, RicochetBalance balance)
    {
        if (!mobile || !IsAlive) return false;
        float t = (float)(time % (2 * System.Math.PI)) + phase;
        Vector2 motion = kind switch
        {
            RicochetEnemyKind.Small => new Vector2(Mathf.Sin(t), 0.45f * Mathf.Sin(2f * t)),
            RicochetEnemyKind.Medium => new Vector2(Mathf.Cos(t), Mathf.Sin(t)),
            _ => FanShot ? new Vector2(Mathf.Sin(t), 0f) : Vector2.zero
        };
        Vector2 target = home + motion * balance.formationRadius;
        Vector2 candidate = Vector2.MoveTowards(Position, target, step * 1.3f);
        if (Vector2.Distance(candidate, player) > Radius + balance.playerRadius + 0.05f)
            transform.position = candidate;
        if (kind != RicochetEnemyKind.Large) return false;
        float range = Vector2.Distance(Position, player);
        if (range < 2.4f || range > 7f) nextShot = time + 1;
        float pulse = nextShot - time < 0.55 ? 1f + 0.08f * Mathf.Abs(Mathf.Sin((float)time * 18f)) : 1f;
        body.transform.localScale = Vector3.one * (2f * Radius * pulse);
        if (time < nextShot) return false;
        nextShot = time + balance.shotInterval;
        return true;
    }

    public void Initialize(RicochetGraphics visuals)
    {
        if (body != null)
            return;

        graphics = visuals;
        body = graphics.AddSprite(transform, "Body", null, 0);
        marks = graphics.AddSprite(transform, "Hits remaining", null, 1);
        ring = graphics.AddSprite(transform, "Ricochet target", graphics.Ring, 1);
        captureRing = graphics.AddSprite(transform, "Capture candidate", graphics.CaptureRing, 3);
        captureRing.color = new Color32(255, 227, 123, 255);
        captureRing.enabled = false;
        marks.color = new Color32(18, 26, 45, 255);
        ring.color = new Color32(103, 225, 255, 255);
    }

    public void Spawn(RicochetEnemyKind type, int area, RicochetBalance balance)
    {
        kind = type;
        mobile = false;
        SetCapturePreview(false);
        SpawnArea = area;
        FanShot = false;
        marks.color = new Color32(18, 26, 45, 255);
        Radius = balance.Stats(type).radius;
        Health = balance.SpawnHealth(type, area);
        body.sprite = graphics.Variants[type == RicochetEnemyKind.Medium ? 3 : (int)type];
        SetRadius(Radius);
        gameObject.SetActive(true);
    }

    public void SetRadius(float radius)
    {
        Radius = radius;
        body.transform.localScale = Vector3.one * (2f * Radius);
        marks.transform.localPosition = Vector3.down * Radius * 0.86f;
        marks.transform.localScale = Vector3.one * (0.72f * Radius);
        ring.transform.localScale = Vector3.one * (2f * Radius);
        captureRing.transform.localScale = Vector3.one * (2f * Radius + 0.25f);
        ring.color = new Color(0.6f, 0.73f, 0.85f, 0.18f);
    }

    public void TakeHit(int damage)
    {
        Health = Mathf.Max(0, Health - damage);
        if (!IsAlive)
            gameObject.SetActive(false);
    }

    public void Refresh()
    {
        if (!IsAlive)
            return;

        int hits = (int)Kind + 1;
        body.color = hits switch { 1 => OneHit, 2 => TwoHits, _ => ThreeHits };
        marks.sprite = graphics.HitMarks[Mathf.Min(hits, 3) - 1];
    }

    public void SetCapturePreview(bool visible) => captureRing.enabled = visible;
}
