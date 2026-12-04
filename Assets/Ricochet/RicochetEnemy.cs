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
    public char Letter { get; private set; }
    internal RicochetEnemy Partner { get; private set; }
    internal bool LeadsLink { get; private set; }
    private bool capturePreview;
    private SpriteRenderer[] signal;
    private readonly RicochetEnemy[] baitTargets = new RicochetEnemy[4];
    private RicochetEnemy baitOwner;
    private Vector2 baitOffset;
    private double baitStart;
    private bool acceptsBait;

    public void SetRelay(int attack, bool finisher)
    {
        mobile = false;
        Health = finisher ? attack : Mathf.Max(Health, attack + 1);
        body.sprite = graphics.Variants[3];
        Letter = 'X';
        marks.color = finisher ? Color.white : new Color32(113, 42, 145, 255);
    }

    public void SetFormation(Vector2 center, double now, bool canBeLured)
    {
        mobile = true;
        home = Position;
        phase = center.x * 0.7f + center.y * 0.31f;
        FanShot = kind == RicochetEnemyKind.Large && Mathf.Cos(phase) > 0;
        nextShot = now + 1.5;
        acceptsBait = canBeLured && kind == RicochetEnemyKind.Small;
        Letter = FanShot ? 'V' : "SMT"[(int)kind];
        body.sprite = graphics.Variants[(int)kind];
        if (FanShot)
        {
            body.sprite = graphics.Variants[4];
            marks.color = new Color32(70, 33, 115, 255);
        }
    }

    internal void SetSpecial(char letter, double now, RicochetEnemy partner = null, bool lead = false)
    {
        Letter = letter;
        Partner = partner;
        LeadsLink = lead;
        mobile = false;
        baitStart = now;
        body.sprite = graphics.LetterSprite(letter);
        if (letter == 'B' || lead)
        {
            if (signal != null) return;
            signal = new SpriteRenderer[7];
            for (int i = 0; i < signal.Length; i++)
            {
                signal[i] = graphics.AddSprite(transform, "Signal dot", graphics.EnemyShapes[0], 1);
                signal[i].enabled = false;
            }
        }
    }

    internal void UpdateBait(double time, RicochetBalance balance, System.Collections.Generic.IReadOnlyList<RicochetEnemy> enemies)
    {
        if (Letter != 'B' || !IsAlive) return;
        float cycle = (float)((time - baitStart) % balance.baitPeriod) / balance.baitPeriod;
        bool pulling = cycle >= 0.20f && cycle < 0.72f;
        for (int i = 0; i < signal.Length; i++)
        {
            var dot = signal[i];
            dot.enabled = cycle < 0.20f;
            if (!dot.enabled) continue;
            float angle = i * Mathf.PI * 2f / signal.Length;
            float radius = Mathf.Lerp(balance.baitRadius * 0.8f, Radius, Mathf.Repeat(cycle * 5f + i * 0.13f, 1f));
            dot.transform.localPosition = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            dot.transform.localScale = Vector3.one * 0.12f;
            dot.color = new Color32(216, 128, 255, 190);
        }
        if (!pulling)
        {
            ReleaseBait();
            return;
        }
        for (int i = 0; i < baitTargets.Length; i++)
        {
            RicochetEnemy current = baitTargets[i];
            if (current != null && current.IsAlive && current.baitOwner == this) continue;
            RicochetEnemy nearest = null;
            float distance = balance.baitRadius * balance.baitRadius;
            foreach (RicochetEnemy enemy in enemies)
            {
                if (!enemy.IsAlive || !enemy.acceptsBait || enemy.baitOwner != null) continue;
                float gap = (enemy.Position - Position).sqrMagnitude;
                if (gap >= distance) continue;
                nearest = enemy;
                distance = gap;
            }
            baitTargets[i] = nearest;
            if (nearest == null) break;
            float angle = i * Mathf.PI * 0.5f;
            nearest.baitOwner = this;
            nearest.baitOffset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Radius + 0.75f);
        }
    }

    private void ReleaseBait()
    {
        for (int i = 0; i < baitTargets.Length; i++)
        {
            if (baitTargets[i] != null && baitTargets[i].baitOwner == this)
                baitTargets[i].baitOwner = null;
            baitTargets[i] = null;
        }
    }

    internal void UpdateLink()
    {
        if (!LeadsLink) return;
        bool connected = IsAlive && Partner != null && Partner.IsAlive;
        for (int i = 0; i < signal.Length; i++)
        {
            var dot = signal[i];
            dot.enabled = connected;
            if (!connected) continue;
            dot.transform.position = Vector2.Lerp(Position, Partner.Position, (i + 1f) / (signal.Length + 1));
            bool ready = capturePreview && Partner.capturePreview;
            dot.color = ready ? new Color32(254, 229, 150, 255) : new Color32(196, 135, 246, 200);
            dot.transform.localScale = Vector3.one * (ready ? 0.15f : 0.1f);
        }
    }

    internal void Detach()
    {
        ReleaseBait();
        baitOwner = null;
        if (Partner != null)
        {
            Partner.Partner = null;
            Partner.UpdateLink();
        }
        Partner = null;
        LeadsLink = false;
        if (signal == null) return;
        foreach (SpriteRenderer dot in signal) dot.enabled = false;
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
        if (baitOwner != null)
            target = baitOwner.Position + baitOffset;
        Vector2 candidate = Vector2.MoveTowards(Position, target, step * (baitOwner != null ? balance.baitSpeed : 1.3f));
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
        Detach();
        acceptsBait = false;
        mobile = false;
        SetCapturePreview(false);
        SpawnArea = area;
        FanShot = false;
        marks.color = new Color32(18, 26, 45, 255);
        Radius = balance.Stats(type).radius;
        Health = balance.SpawnHealth(type, area);
        body.sprite = graphics.Variants[type == RicochetEnemyKind.Medium ? 3 : (int)type];
        Letter = type == RicochetEnemyKind.Medium ? 'X' : "SMT"[(int)type];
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
        {
            Detach();
            gameObject.SetActive(false);
        }
    }

    public void Refresh()
    {
        if (!IsAlive)
            return;

        int hits = (int)Kind + 1;
        body.color = Letter == 'L' ? new Color32(214, 156, 255, 255) :
            Letter == 'B' ? new Color32(250, 143, 200, 255) :
            hits switch { 1 => OneHit, 2 => TwoHits, _ => ThreeHits };
        marks.sprite = graphics.HitMarks[Mathf.Min(hits, 3) - 1];
    }

    public void SetCapturePreview(bool visible) => captureRing.enabled = capturePreview = visible;
}
