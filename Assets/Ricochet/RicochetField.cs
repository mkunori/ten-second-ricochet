using System.Collections.Generic;
using UnityEngine;

internal sealed class RicochetField
{
    private static readonly RicochetEnemyKind[] ScatteredSmall =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small };
    private static readonly RicochetEnemyKind[] ScatteredMedium =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Medium };
    private static readonly RicochetEnemyKind[] ScatteredLarge =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Large };
    private static readonly RicochetEnemyKind[] LinkPair =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small };
    private static readonly RicochetEnemyKind[] BaitGroup =
        { RicochetEnemyKind.Medium, RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Small };
    private static readonly RicochetEnemyKind[] DoubleArc =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Small };
    private static readonly RicochetEnemyKind[] Crossfire =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Large };
    private static readonly RicochetEnemyKind[] SmallRow =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Small };
    private static readonly RicochetEnemyKind[] MediumPair =
        { RicochetEnemyKind.Medium, RicochetEnemyKind.Medium };
    private static readonly RicochetEnemyKind[] RicochetRow =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Medium, RicochetEnemyKind.Medium };
    private static readonly RicochetEnemyKind[] LargeGroup =
        { RicochetEnemyKind.Large, RicochetEnemyKind.Small, RicochetEnemyKind.Small };

    private sealed class Encounter
    {
        public Vector2 Center;
        public RicochetEnemy[] Enemies;
        public double CreatedAt;
    }

    private static readonly RicochetEnemyKind[] Relay =
        { RicochetEnemyKind.Medium, RicochetEnemyKind.Medium, RicochetEnemyKind.Medium, RicochetEnemyKind.Medium };
    private static readonly RicochetEnemyKind[] Chevron =
        { RicochetEnemyKind.Small, RicochetEnemyKind.Small, RicochetEnemyKind.Medium, RicochetEnemyKind.Small, RicochetEnemyKind.Small };
    private uint runSeed;
    private int spawnAttack;
    private int sizeTier;
    private int giantTier;
    private readonly List<Encounter> giants = new List<Encounter>();
    private static readonly RicochetEnemyKind[] Giant = { RicochetEnemyKind.Large };

    public void SetSizeTier(int tier)
    {
        if (tier <= sizeTier) return;
        float factor = Mathf.Pow(balance.shrinkFactor, tier - sizeTier);
        foreach (RicochetEnemy enemy in enemies)
            enemy.SetRadius(Mathf.Max(0.17f, enemy.Radius * factor));
        sizeTier = tier;
        nextStreamAt = 0;
    }

    private float SpawnRadius(RicochetEnemyKind kind, bool giant = false) => giant
        ? balance.large.radius * (1.4f + 0.12f * Mathf.Min(sizeTier, 8))
        : Mathf.Max(0.17f, balance.Stats(kind).radius * Mathf.Pow(balance.shrinkFactor, sizeTier));

    private readonly RicochetBalance balance;
    private readonly RicochetGraphics graphics;
    private readonly RicochetEnemy prefab;
    private readonly RicochetEnemy[] opening;
    private readonly Transform root;
    private readonly List<RicochetEnemy> enemies = new List<RicochetEnemy>();
    private readonly Stack<RicochetEnemy> pool = new Stack<RicochetEnemy>();
    private readonly Dictionary<Vector2Int, Encounter> encounters = new Dictionary<Vector2Int, Encounter>();
    private readonly List<Vector2Int> retiredCells = new List<Vector2Int>();
    private readonly Vector2[] points = new Vector2[5];
    private Encounter firstLarge;
    private bool introducedLarge;
    private double nextStreamAt;

    public RicochetField(RicochetBalance balance, RicochetGraphics graphics, RicochetEnemy prefab, RicochetEnemy[] opening, Transform root)
    {
        this.balance = balance;
        this.graphics = graphics;
        this.prefab = prefab;
        this.opening = opening;
        this.root = root;
        foreach (RicochetEnemy enemy in opening)
            enemy.Initialize(graphics);
    }

    public IReadOnlyList<RicochetEnemy> Enemies => enemies;

    public void Reset(Vector2 player, Vector2 view, int seed, int startArea)
    {
        foreach (Encounter giant in giants) Recycle(giant);
        giants.Clear();
        sizeTier = giantTier = 0;
        runSeed = unchecked((uint)seed);
        spawnAttack = balance.startingAttack;
        foreach (Encounter encounter in encounters.Values)
            Recycle(encounter);
        encounters.Clear();
        if (firstLarge != null)
            Recycle(firstLarge);
        firstLarge = null;
        introducedLarge = startArea > 1;
        nextStreamAt = 0;
        enemies.Clear();
        foreach (RicochetEnemy enemy in opening)
        {
            enemy.Spawn(enemy.Kind, 1, balance);
            enemies.Add(enemy);
        }
        SeedIntroEncounter(new Vector2Int(2, 0), LinkPair);
        SeedIntroEncounter(new Vector2Int(3, 0), BaitGroup);
        Stream(player, Vector2.right, view, 0, startArea, true);
    }

    private void SeedIntroEncounter(Vector2Int key, RicochetEnemyKind[] pattern)
    {
        Vector2 center = (Vector2)key * balance.encounterSpacing;
        uint hash = Hash(key);
        Layout(center, (hash & 3) * 45f, false, pattern);
        encounters.Add(key, Spawn(center, pattern, 0, 1));
    }

    public bool Stream(Vector2 player, Vector2 velocity, Vector2 view, double elapsed, int area, bool seed = false, int attack = 0)
    {
        if (attack > 0) spawnAttack = attack;
        if (!seed && elapsed < nextStreamAt)
            return false;
        nextStreamAt = elapsed + 0.32;
        float spacing = balance.encounterSpacing;
        float extent = Mathf.Max(view.x, view.y) + spacing * 1.8f;
        float retireDistance = extent + spacing * 1.6f;
        Vector2Int origin = new Vector2Int(Mathf.RoundToInt(player.x / spacing), Mathf.RoundToInt(player.y / spacing));
        int reach = Mathf.Min(12, Mathf.CeilToInt(extent / spacing));

        retiredCells.Clear();
        foreach (KeyValuePair<Vector2Int, Encounter> entry in encounters)
        {
            Encounter current = entry.Value;
            Vector2 offset = current.Center - player;
            bool distant = Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y)) > retireDistance;
            bool refill = elapsed - current.CreatedAt >= balance.refillDelay &&
                offset.sqrMagnitude > spacing * spacing * 3f && OutsideView(current.Center, player, view, 3.1f) &&
                IsCleared(current);
            if (distant || refill)
                retiredCells.Add(entry.Key);
        }
        foreach (Vector2Int key in retiredCells)
        {
            Recycle(encounters[key]);
            encounters.Remove(key);
        }

        if (firstLarge != null && (firstLarge.Center - player).sqrMagnitude > retireDistance * retireDistance)
        {
            Recycle(firstLarge);
            firstLarge = null;
        }
        for (int i = giants.Count - 1; i >= 0; i--)
        {
            if ((giants[i].Center - player).magnitude <= retireDistance) continue;
            Recycle(giants[i]);
            giants.RemoveAt(i);
        }
        if (giantTier < sizeTier)
        {
            for (int i = 0; i < 32; i++)
            {
                Vector2 heading = velocity.sqrMagnitude > 0.1f ? velocity.normalized : Vector2.right;
                Vector2 point = player + Rotate(heading, i * 137.5f) * (Mathf.Max(view.x, view.y) + 3f + i * 0.18f);
                points[0] = point;
                if (!CanPlace(player, view, Giant, false)) continue;
                giants.Add(Spawn(point, Giant, elapsed, area));
                giantTier = sizeTier;
                break;
            }
        }
        if (!introducedLarge && elapsed >= balance.firstLargeSeconds)
            IntroduceLarge(player, velocity, view, elapsed, area);

        for (int y = origin.y - reach; y <= origin.y + reach; y++)
        {
            for (int x = origin.x - reach; x <= origin.x + reach; x++)
            {
                Vector2Int key = new Vector2Int(x, y);
                // Keep the hand-placed opening and its reflected approach clear.
                if ((y == 0 && (x == 0 || x == 1)) || encounters.ContainsKey(key))
                    continue;

                uint hash = Hash(key);
                Vector2 center = new Vector2(x, y) * spacing
                    + new Vector2(((hash >> 12) & 7) - 3.5f, ((hash >> 16) & 7) - 3.5f) * 0.16f;
                if (Mathf.Max(Mathf.Abs(center.x - player.x), Mathf.Abs(center.y - player.y)) > extent)
                    continue;
                if (!seed && !OutsideView(center, player, view, 3.1f))
                    continue;

                int roll = (int)(hash % 100);
                int difficulty = Mathf.Clamp((int)(elapsed / 15), 0, 8);
                int largeChance = introducedLarge ? Mathf.Min(26, 5 + difficulty * 3) : 0;
                int mediumChance = Mathf.Min(38, 19 + difficulty * 3);
                RicochetEnemyKind[] pattern = roll < largeChance ? LargeGroup :
                    roll < largeChance + mediumChance ? MediumPair : SmallRow;
                if (pattern == SmallRow && (hash >> 20) / 4096f < balance.ricochetRowChance)
                    pattern = RicochetRow;
                // Distribute relay routes across the field even after normal enemies turn green.
                if (((uint)(x + 2 * y) + runSeed) % 5 == 0)
                    pattern = Relay;
                else if (pattern == SmallRow && ((hash >> 9) % 4 == 0 || (area > 1 && (hash & 1) == 0)))
                    pattern = Chevron;
                float densityRoll = (hash >> 16) / 65536f;
                if (densityRoll < balance.scatteredChance)
                {
                    pattern = roll < largeChance ? ScatteredLarge :
                        roll < largeChance + mediumChance ? ScatteredMedium : ScatteredSmall;
                }
                else if (densityRoll >= 0.84f && pattern != LargeGroup)
                {
                    pattern = Chevron;
                }
                if ((y == 0 && x == 2) || densityRoll >= 0.91f && densityRoll < 0.97f)
                    pattern = LinkPair;
                if ((y == 0 && x == 3) || densityRoll >= 0.97f)
                    pattern = BaitGroup;
                pattern = SelectLateRoute(pattern, hash, area);
                Layout(center, (hash >> 8 & 7) * 45f, (hash & 128) != 0, pattern);
                if (CanPlace(player, view, pattern, seed))
                    encounters.Add(key, Spawn(center, pattern, elapsed, area));
            }
        }
        return true;
    }

    private RicochetEnemyKind[] SelectLateRoute(RicochetEnemyKind[] pattern, uint hash, int area)
    {
        if (area < 3 || pattern == LinkPair || pattern == BaitGroup || pattern == LargeGroup)
            return pattern;

        float roll = ((hash >> 5) & 1023) / 1024f;
        if (roll < balance.simpleRouteChance)
            return pattern.Length == 2 ? ScatteredSmall : SmallRow;
        float progression = Mathf.Clamp01((area - 2f) / Mathf.Max(1, balance.fullRouteVarietyArea - 2));
        if (roll >= balance.simpleRouteChance + (1f - balance.simpleRouteChance) * balance.lateRouteChance * progression)
            return pattern;
        if (introducedLarge && pattern.Length >= Crossfire.Length && (hash & 16) != 0)
            return Crossfire;
        return pattern.Length >= DoubleArc.Length ? DoubleArc : pattern;
    }

    private void IntroduceLarge(Vector2 player, Vector2 velocity, Vector2 view, double elapsed, int area)
    {
        Vector2 heading = velocity.sqrMagnitude > 0.1f ? velocity.normalized : Vector2.right;
        for (int index = 0; index < 12; index++)
        {
            int offset = index % 2 == 0 ? index / 2 : -(index + 1) / 2;
            float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg + offset * 18f;
            Vector2 direction = Rotate(Vector2.right, angle);
            float distance = Mathf.Min(view.x / Mathf.Max(0.001f, Mathf.Abs(direction.x)),
                view.y / Mathf.Max(0.001f, Mathf.Abs(direction.y))) + 4.4f;
            Vector2 center = player + direction * distance;
            Layout(center, angle, false, LargeGroup);
            if (!CanPlace(player, view, LargeGroup, false))
                continue;
            firstLarge = Spawn(center, LargeGroup, elapsed, area);
            introducedLarge = true;
            return;
        }
    }

    private void Layout(Vector2 center, float degrees, bool flip, RicochetEnemyKind[] pattern)
    {
        if (pattern == DoubleArc)
        {
            points[0] = new Vector2(-0.75f, -0.45f);
            points[1] = new Vector2(0.75f, -0.45f);
            points[2] = new Vector2(0.35f, 2.45f);
        }
        else if (pattern == Crossfire)
        {
            points[0] = new Vector2(-2.2f, -0.7f);
            points[1] = new Vector2(-0.65f, -0.55f);
            points[2] = new Vector2(1.1f, -0.35f);
            points[3] = new Vector2(1.9f, 2.55f);
        }
        else if (pattern == BaitGroup)
        {
            points[0] = Vector2.zero;
            points[1] = new Vector2(2.9f, 0.45f);
            points[2] = new Vector2(-2.9f, -0.45f);
            points[3] = new Vector2(0.5f, 3f);
            points[4] = new Vector2(-0.5f, -3f);
        }
        else if (pattern == LinkPair || pattern == ScatteredSmall || pattern == ScatteredMedium || pattern == ScatteredLarge)
        {
            Vector2 offset = new Vector2((pattern == LinkPair ? balance.linkSpacing : balance.scatteredGap) * 0.5f, 0f);
            points[0] = -offset;
            points[1] = offset;
        }
        else if (pattern == Relay)
        {
            float skew = (balance.playerRadius + SpawnRadius(RicochetEnemyKind.Medium)) * 0.7071068f;
            float half = balance.moveSpeed * balance.pairSpacingSeconds * 0.5f;
            // An eastward entry turns north, east, then south toward the finisher.
            points[0] = new Vector2(-half + skew, -half - skew);
            points[1] = new Vector2(-half - skew, half + skew);
            points[2] = new Vector2(half + skew, half + skew);
            points[3] = new Vector2(half, -half);
        }
        else if (pattern == Chevron)
        {
            for (int i = 0; i < pattern.Length; i++)
                points[i] = new Vector2((i - 2) * 1.28f, 0.8f - Mathf.Abs(i - 2) * 0.85f);
        }
        else if (pattern == MediumPair || pattern == RicochetRow)
        {
            float skew = (balance.playerRadius + SpawnRadius(RicochetEnemyKind.Medium)) * 0.7071068f;
            int firstMedium = pattern.Length - 2;
            Vector2 contact = new Vector2(firstMedium == 0 ? 0f : 1f, -0.9f);
            float gap = balance.moveSpeed * balance.smallSpacingSeconds;
            for (int i = 0; i < firstMedium; i++)
                points[i] = contact - Vector2.right * ((firstMedium - i) * gap);
            points[firstMedium] = contact + new Vector2(skew, -skew);
            points[firstMedium + 1] = contact + Vector2.up * (balance.moveSpeed * balance.pairSpacingSeconds);
        }
        else if (pattern == LargeGroup)
        {
            float side = balance.moveSpeed * balance.smallSpacingSeconds;
            points[0] = Vector2.zero;
            points[1] = new Vector2(-0.35f, -side);
            points[2] = new Vector2(0.35f, side);
        }
        else
        {
            float gap = balance.moveSpeed * balance.smallSpacingSeconds;
            points[0] = new Vector2(-gap, -0.2f);
            points[1] = Vector2.zero;
            points[2] = new Vector2(gap, 0.55f);
        }
        for (int index = 0; index < pattern.Length; index++)
        {
            Vector2 point = points[index];
            if (flip)
                point.y = -point.y;
            points[index] = center + Rotate(point, degrees);
        }
    }

    private bool CanPlace(Vector2 player, Vector2 view, RicochetEnemyKind[] pattern, bool seed)
    {
        for (int index = 0; index < pattern.Length; index++)
        {
            Vector2 point = points[index];
            float radius = SpawnRadius(pattern[index], pattern == Giant);
            if ((point - player).sqrMagnitude < 3.3f * 3.3f ||
                (!seed && !OutsideView(point, player, view, radius + 0.85f)))
                return false;

            for (int other = 0; other < index; other++)
            {
                float clearance = radius + SpawnRadius(pattern[other]) + balance.playerRadius + 0.05f;
                if ((point - points[other]).sqrMagnitude < clearance * clearance)
                    return false;
            }
            foreach (RicochetEnemy enemy in enemies)
            {
                float clearance = radius + enemy.Radius + balance.playerRadius * 2f + 0.1f;
                if ((point - enemy.Position).sqrMagnitude < clearance * clearance)
                    return false;
            }
        }
        return true;
    }

    private Encounter Spawn(Vector2 center, RicochetEnemyKind[] pattern, double elapsed, int area)
    {
        Encounter encounter = new Encounter { Center = center, CreatedAt = elapsed, Enemies = new RicochetEnemy[pattern.Length] };
        for (int index = 0; index < pattern.Length; index++)
        {
            RicochetEnemy enemy = pool.Count > 0 ? pool.Pop() : Object.Instantiate(prefab, root);
            enemy.Initialize(graphics);
            enemy.transform.position = points[index];
            enemy.Spawn(pattern[index], area, balance);
            enemy.SetRadius(SpawnRadius(pattern[index], pattern == Giant));
            enemy.SetFormation(center, elapsed,
                pattern == BaitGroup || pattern == ScatteredSmall || pattern == ScatteredMedium ||
                pattern == ScatteredLarge || pattern == DoubleArc || pattern == Crossfire);
            if (pattern == Relay)
                enemy.SetRelay(spawnAttack, index == pattern.Length - 1);
            encounter.Enemies[index] = enemy;
            enemies.Add(enemy);
        }
        if (pattern == LinkPair)
        {
            encounter.Enemies[0].SetSpecial('L', elapsed, encounter.Enemies[1], true);
            encounter.Enemies[1].SetSpecial('L', elapsed, encounter.Enemies[0]);
            encounter.Enemies[0].UpdateLink();
        }
        else if (pattern == BaitGroup)
            encounter.Enemies[0].SetSpecial('B', elapsed);
        return encounter;
    }

    private void Recycle(Encounter encounter)
    {
        foreach (RicochetEnemy enemy in encounter.Enemies)
        {
            enemy.Detach();
            enemy.gameObject.SetActive(false);
            enemies.Remove(enemy);
            pool.Push(enemy);
        }
    }

    private static bool IsCleared(Encounter encounter)
    {
        foreach (RicochetEnemy enemy in encounter.Enemies)
            if (enemy.IsAlive)
                return false;
        return true;
    }

    private static bool OutsideView(Vector2 point, Vector2 player, Vector2 view, float margin) =>
        Mathf.Abs(point.x - player.x) > view.x + margin || Mathf.Abs(point.y - player.y) > view.y + margin;

    private static Vector2 Rotate(Vector2 point, float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);
        return new Vector2(point.x * cos - point.y * sin, point.x * sin + point.y * cos);
    }

    private uint Hash(Vector2Int key)
    {
        unchecked
        {
            uint value = (uint)key.x * 0x8da6b343u ^ (uint)key.y * 0xd8163841u ^ runSeed;
            value ^= value >> 16;
            value *= 0x7feb352du;
            return value ^ (value >> 15);
        }
    }
}
