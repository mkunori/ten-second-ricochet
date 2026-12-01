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

    public void SetFormation(Vector2 center, double now)
    {
        mobile = true;
        home = Position;
        phase = center.x * 0.7f + center.y * 0.31f;
        nextShot = now + 1.5;
        body.sprite = graphics.Variants[(int)kind];
    }

    public bool Advance(double time, float step, Vector2 player, RicochetBalance balance)
    {
        if (!mobile || !IsAlive) return false;
        float t = (float)(time % (2 * System.Math.PI)) + phase;
        Vector2 target = home + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * balance.formationRadius;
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
        marks.color = new Color32(18, 26, 45, 255);
        ring.color = new Color32(103, 225, 255, 255);
    }

    public void Spawn(RicochetEnemyKind type, int area, RicochetBalance balance)
    {
        kind = type;
        mobile = false;
        SpawnArea = area;
        Radius = balance.Stats(type).radius;
        Health = balance.SpawnHealth(type, area);
        body.sprite = graphics.EnemyShapes[(int)type];
        body.transform.localScale = Vector3.one * (2f * Radius);
        marks.transform.localScale = Vector3.one * (1.46f * Radius);
        ring.transform.localScale = Vector3.one * (2f * Radius + 0.24f);
        gameObject.SetActive(true);
    }

    public void TakeHit(int damage)
    {
        Health = Mathf.Max(0, Health - damage);
        if (!IsAlive)
            gameObject.SetActive(false);
    }

    public void Refresh(int attack, int boostedAttack, RicochetEnemy bounceSource)
    {
        if (!IsAlive)
            return;

        int hits = 1 + (Health - 1) / attack;
        body.color = hits switch { 1 => OneHit, 2 => TwoHits, _ => ThreeHits };
        marks.sprite = graphics.HitMarks[Mathf.Min(hits, 3) - 1];
        ring.enabled = bounceSource != null && bounceSource != this && Health > attack && Health <= boostedAttack;
    }
}
