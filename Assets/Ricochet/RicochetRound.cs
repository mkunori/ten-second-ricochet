using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class RicochetRound : MonoBehaviour
{
    private const string BestKey = "Ricochet.BestSurvivalSeconds.v1";
    private const float ContactGap = 0.001f;
    private const float ContactRelease = 0.002f;

    [SerializeField] private Camera followCamera;
    [SerializeField] private RicochetEnemy[] enemies;
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private Shader unlitSpriteShader;
    [SerializeField] private Shader trailShader;
    [SerializeField] private RicochetBalance balance;
    [SerializeField] private RicochetEnemy enemyPrefab;
    [SerializeField] private Font uiFont;
    [SerializeField] private AudioClip pierceSound;
    [SerializeField] private AudioClip reflectSound;
    [SerializeField] private AudioClip ricochetSound;
    [SerializeField] private AudioClip areaSound;

    private readonly Queue<Reward> rewards = new Queue<Reward>();
    private readonly System.Random loot = new System.Random();
    private RicochetInput input;
    private RicochetGraphics graphics;
    private RicochetField field;
    private RicochetHud hud;
    private AudioSource audioSource;
    private Vector3 startPosition;
    private float cameraHalfHeight;
    private Vector2 previousPosition;
    private Vector2 position;
    private Vector2 velocity;
    private Vector2 pendingFlick;
    private Vector2 firstMove;
    private double accumulator;
    private double steerAt;
    private double bonusExpiresAt;
    private RicochetEnemy bounceSource;
    private RicochetEnemy contactLock;
    private RicochetState beforePause;
    private bool appFocused = true;
    private bool appPaused;
    private bool targetsDirty;
    private sealed class Shot
    {
        public SpriteRenderer Sprite;
        public Vector2 Velocity;
        public double Expires;
    }
    private readonly List<Shot> shots = new List<Shot>();
    private readonly Stack<Shot> spareShots = new Stack<Shot>();
    private double hitUntil;
    internal bool JustHit => Elapsed < hitUntil;

    private void AdvanceEnemies(float step)
    {
        foreach (RicochetEnemy enemy in field.Enemies)
        {
            if (!enemy.Advance(Elapsed, step, position, balance) || shots.Count >= 32) continue;
            Vector2 direction = (position - enemy.Position).normalized;
            Shot shot = spareShots.Count > 0 ? spareShots.Pop() :
                new Shot { Sprite = graphics.AddSprite(transform.parent, "Enemy pulse", graphics.Ring, 6) };
            shot.Sprite.transform.localScale = Vector3.one * 0.36f;
            shot.Sprite.color = new Color32(255, 94, 162, 255);
            shot.Sprite.transform.position = enemy.Position + direction * (enemy.Radius + 0.18f);
            shot.Sprite.gameObject.SetActive(true);
            shot.Velocity = direction * balance.shotSpeed;
            shot.Expires = Elapsed + 2.5;
            shots.Add(shot);
        }
    }

    private void AdvanceShots(Vector2 oldPlayer, double duration)
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot shot = shots[i];
            Vector2 origin = shot.Sprite.transform.position;
            Vector2 end = origin + shot.Velocity * (float)duration;
            Vector2 offset = origin - oldPlayer;
            Vector2 relative = end - position - offset;
            float t = Mathf.Clamp01(-Vector2.Dot(offset, relative) / Mathf.Max(0.000001f, relative.sqrMagnitude));
            bool hit = (offset + t * relative).magnitude <= balance.playerRadius + 0.18f;
            shot.Sprite.transform.position = end;
            if (hit && !JustHit)
            {
                Remaining = Math.Max(0, Remaining - balance.shotPenalty);
                hitUntil = Elapsed + 0.65;
                graphics.Hit(position, Elapsed);
                Play(reflectSound, 0.75f);
            }
            if (hit || Elapsed >= shot.Expires) ReturnShot(i);
        }
    }

    private void ReturnShot(int index)
    {
        Shot shot = shots[index];
        shot.Sprite.gameObject.SetActive(false);
        spareShots.Push(shot);
        shots.RemoveAt(index);
    }
    private bool trailBoosted;
    private int coreTier;
    private int finTier;
    private string growthNotice;
    private double growthNoticeUntil;
    private double areaNoticeUntil;

    private enum Equipment { None, Core, Fin }

    private struct Reward
    {
        public double CollectAt;
        public int Experience;
        public Equipment Slot;
        public int Tier;
    }

    internal RicochetState State { get; private set; }
    internal double Remaining { get; private set; }
    internal double Elapsed { get; private set; }
    internal double Best { get; private set; }
    internal int Kills { get; private set; }
    internal int RicochetKills { get; private set; }
    internal int Area { get; private set; }
    internal int Level { get; private set; }
    internal int Experience { get; private set; }
    internal int RequiredExperience => balance.firstLevelExperience + (Level - 1) * balance.experienceIncreasePerLevel;
    internal int Attack => balance.startingAttack + (Level - 1) * balance.attackPerLevel + coreTier * balance.coreAttackPerTier;
    internal int Multiplier => balance.ricochetMultiplier;
    internal bool HasBonus => bounceSource != null && Elapsed < bonusExpiresAt;
    internal string GrowthNotice => Elapsed < growthNoticeUntil ? growthNotice : null;
    internal string AreaNotice => Elapsed < areaNoticeUntil ? $"AREA {Area}" : null;

    private float FinBonus => Mathf.Min(finTier * balance.finSteeringPerTier, balance.maximumFinSteering);
    private int BoostedAttack => (int)Math.Min(int.MaxValue, (long)Attack * Multiplier);

    private void Awake()
    {
        startPosition = transform.position;
        cameraHalfHeight = followCamera.orthographicSize;
        Transform root = new GameObject("Ricochet Runtime").transform;
        root.SetParent(transform.parent, false);
        graphics = new RicochetGraphics(unlitSpriteShader, trailShader, transform, root, balance.playerRadius);
        field = new RicochetField(balance, graphics, enemyPrefab, enemies, root);
        hud = new RicochetHud(uiFont);
        input = new RicochetInput(inputActions, balance);
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        Best = PlayerPrefs.GetFloat(BestKey, 0f);
        RicochetBrowserFocus.Initialize();
        ResetRound(RicochetState.Title);
    }

    private void OnEnable() => input?.Enable();

    private void OnDisable() => input?.Disable();

    private void OnDestroy()
    {
        input?.Dispose();
        graphics?.Dispose();
    }

    private void OnApplicationFocus(bool focused)
    {
        appFocused = focused;
        if (!focused)
            Suspend();
    }

    private void OnApplicationPause(bool paused)
    {
        appPaused = paused;
        if (paused)
            Suspend();
    }

    private void Suspend()
    {
        if (State != RicochetState.Ready && State != RicochetState.Playing)
        {
            input?.BlockUntilReleased();
            return;
        }

        beforePause = State;
        State = RicochetState.Paused;
        accumulator = 0;
        pendingFlick = Vector2.zero;
        firstMove = Vector2.zero;
        graphics.Trail.emitting = false;
        audioSource.Stop();
        input.BlockUntilReleased();
    }

    private void Update()
    {
        bool browserLostFocus = RicochetBrowserFocus.LostFocus();
        if (!appFocused || appPaused || browserLostFocus)
        {
            Suspend();
            return;
        }

        bool steer = State == RicochetState.Ready || State == RicochetState.Playing;
        RicochetInput.Sample sample = input.Read(steer, steer || State == RicochetState.Results,
            hud.ButtonPixels(State), Time.unscaledTime);
        if (sample.Confirm || sample.Retry)
        {
            if (State == RicochetState.Paused)
            {
                State = beforePause;
                graphics.Trail.emitting = State == RicochetState.Playing;
                input.BlockUntilReleased();
                return;
            }
            ResetRound(RicochetState.Ready);
            return;
        }

        if (State == RicochetState.Ready && (sample.Move != Vector2.zero || sample.Flick != Vector2.zero))
        {
            State = RicochetState.Playing;
            graphics.Trail.emitting = true;
            pendingFlick = sample.Flick;
            firstMove = sample.Move;
            return;
        }
        if (State != RicochetState.Playing)
            return;

        if (sample.Flick != Vector2.zero && Elapsed >= steerAt)
            pendingFlick = sample.Flick;

        // Own the simulation clock so suspension and resume can discard unsimulated frame time.
        accumulator += Time.unscaledDeltaTime;
        double step = Time.fixedDeltaTime;
        Vector2 view = HalfView();
        while (accumulator >= step && State == RicochetState.Playing)
        {
            accumulator -= step;
            previousPosition = position;
            Vector2 move = sample.Move != Vector2.zero ? sample.Move : firstMove;
            firstMove = Vector2.zero;
            Simulate(step, move);
            if (State == RicochetState.Playing)
                targetsDirty |= field.Stream(position, velocity, view, Elapsed, Area);
        }

        if (State == RicochetState.Playing)
        {
            if (bounceSource != null && !HasBonus)
            {
                bounceSource = null;
                targetsDirty = true;
            }
            if (targetsDirty)
                RefreshTargets();
            graphics.UpdateEffects(Elapsed, position);
        }
    }

    private void Simulate(double step, Vector2 move)
    {
        AdvanceEnemies((float)step);
        if (Elapsed >= steerAt)
        {
            if (pendingFlick != Vector2.zero)
            {
                float speed = Mathf.Max(velocity.magnitude, balance.moveSpeed * balance.flickSpeedFraction);
                velocity = pendingFlick * Mathf.Min(speed, balance.moveSpeed);
            }
            else
            {
                float rate = move == Vector2.zero ? balance.deceleration : balance.acceleration;
                if (move != Vector2.zero)
                    rate *= 1f + FinBonus;
                velocity = Vector2.MoveTowards(velocity, move * balance.moveSpeed, rate * (float)step);
            }
        }
        pendingFlick = Vector2.zero;

        while (step > 0 && Remaining > 0)
        {
            if (contactLock != null)
            {
                float release = balance.playerRadius + contactLock.Radius + ContactRelease;
                if (!contactLock.IsAlive || (position - contactLock.Position).sqrMagnitude > release * release)
                    contactLock = null;
            }

            double duration = Math.Min(step, Remaining);
            // Apply growth at the acquisition time, including before another hit in this step.
            if (rewards.Count > 0)
                duration = Math.Min(duration, rewards.Peek().CollectAt - Elapsed);

            float speed = velocity.magnitude;
            Vector2 direction = speed > 0f ? velocity / speed : Vector2.zero;
            RicochetEnemy enemy = FirstContact(direction, speed * (float)duration, out float distance);
            if (enemy == null)
            {
                Vector2 oldPlayer = position;
                position += velocity * (float)duration;
                AdvanceClock(duration);
                AdvanceShots(oldPlayer, duration);
                step -= duration;
            }
            else
            {
                double travel = Math.Min(duration, (double)distance / speed);
                Vector2 oldPlayer = position;
                position += direction * distance;
                AdvanceClock(travel);
                AdvanceShots(oldPlayer, travel);
                step -= travel;
                if (Remaining > 0)
                    ResolveContact(enemy);
            }
            CollectRewards(false);
        }

        if (Remaining <= 0)
            Finish();
    }

    private RicochetEnemy FirstContact(Vector2 direction, float range, out float distance)
    {
        RicochetEnemy nearest = null;
        distance = range;
        if (range <= 0f)
            return null;

        IReadOnlyList<RicochetEnemy> active = field.Enemies;
        for (int index = 0; index < active.Count; index++)
        {
            RicochetEnemy enemy = active[index];
            if (!enemy.IsAlive || enemy == contactLock)
                continue;
            Vector2 offset = enemy.Position - position;
            float radius = balance.playerRadius + enemy.Radius;
            float projection = Vector2.Dot(offset, direction);
            if (projection <= 0f || projection - radius > distance)
                continue;

            // Sweep the puck center against circles expanded by the puck radius.
            float discriminant = radius * radius - (offset - direction * projection).sqrMagnitude;
            if (discriminant < 0f)
                continue;
            float entry = Mathf.Max(0f, projection - Mathf.Sqrt(discriminant));
            if (entry <= distance)
            {
                nearest = enemy;
                distance = entry;
            }
        }
        return nearest;
    }

    private void ResolveContact(RicochetEnemy enemy)
    {
        bool boosted = HasBonus && enemy != bounceSource;
        if (boosted)
            bounceSource = null;
        enemy.TakeHit(boosted ? BoostedAttack : Attack);
        targetsDirty = true;

        if (!enemy.IsAlive)
        {
            Kills++;
            if (boosted)
                RicochetKills++;
            RicochetBalance.EnemyStats stats = balance.Stats(enemy.Kind);
            float seconds = stats.seconds;
            if (enemy.Kind == RicochetEnemyKind.Small && Remaining >= balance.highTimeThreshold)
                seconds *= balance.highTimeSmallRewardScale;
            if (boosted)
                seconds += balance.ricochetKillSeconds;
            Remaining = Math.Min(balance.maximumSeconds, Remaining + seconds);
            graphics.Burst(enemy.Position, velocity, Elapsed, false, boosted);
            Play(boosted ? ricochetSound : pierceSound, boosted ? 0.67f : 0.42f);
            RollReward(enemy, stats);
            return;
        }

        Vector2 normal = (position - enemy.Position).normalized;
        velocity = Vector2.Reflect(velocity, normal);
        position = enemy.Position + normal * (balance.playerRadius + enemy.Radius + ContactGap);
        contactLock = enemy;
        bounceSource = enemy;
        bonusExpiresAt = Elapsed + balance.ricochetSeconds;
        steerAt = Elapsed + balance.steeringLockSeconds;
        graphics.Burst(position - normal * balance.playerRadius, velocity, Elapsed, true, false);
        Play(reflectSound, 0.58f);
    }

    private void AdvanceClock(double seconds)
    {
        Elapsed += seconds;
        Remaining = Math.Max(0d, Remaining - seconds);
        int area = 1 + (int)(Elapsed / balance.secondsPerArea);
        if (area > Area)
        {
            Area = area;
            areaNoticeUntil = Elapsed + 2.5;
            graphics.SetArea(followCamera, area);
            Play(areaSound, 0.65f);
        }
    }

    private void RollReward(RicochetEnemy enemy, RicochetBalance.EnemyStats stats)
    {
        Reward reward = new Reward { CollectAt = Elapsed + balance.rewardTravelSeconds };
        if (loot.NextDouble() < stats.experienceChance)
            reward.Experience = stats.experience;
        if (loot.NextDouble() < stats.equipmentChance)
        {
            reward.Slot = loot.Next(2) == 0 ? Equipment.Core : Equipment.Fin;
            reward.Tier = enemy.SpawnArea + loot.Next(2);
        }
        if (reward.Experience <= 0 && reward.Slot == Equipment.None)
            return;

        rewards.Enqueue(reward);
        graphics.Reward(enemy.Position, Elapsed, balance.rewardTravelSeconds, reward.Slot != Equipment.None);
    }

    private void CollectRewards(bool finish)
    {
        while (rewards.Count > 0 && (finish || rewards.Peek().CollectAt <= Elapsed + 0.000000001))
        {
            Reward reward = rewards.Dequeue();
            int attackBefore = Attack;
            int levelBefore = Level;
            Experience += reward.Experience;
            while (Experience >= RequiredExperience)
            {
                Experience -= RequiredExperience;
                Level++;
            }

            bool coreUp = reward.Slot == Equipment.Core && reward.Tier > coreTier;
            float oldFinBonus = FinBonus;
            if (reward.Slot == Equipment.Fin && reward.Tier > finTier)
                finTier = Mathf.Min(reward.Tier, Mathf.CeilToInt(balance.maximumFinSteering / Mathf.Max(0.001f, balance.finSteeringPerTier)));

            if (Level > levelBefore)
                ShowGrowth($"LEVEL UP   Lv {Level}");
            if (coreUp)
            {
                int beforeCore = Attack;
                coreTier = reward.Tier;
                ShowGrowth($"コア更新   攻撃力 {beforeCore} → {Attack}");
            }
            else if (FinBonus > oldFinBonus)
            {
                ShowGrowth($"フィン更新   旋回 +{Mathf.RoundToInt(FinBonus * 100f)}%");
            }
            targetsDirty |= Attack != attackBefore;
        }
    }

    private void ShowGrowth(string notice)
    {
        growthNotice = notice;
        growthNoticeUntil = Elapsed + 2.1;
    }

    private void RefreshTargets()
    {
        bool boosted = HasBonus;
        RicochetEnemy source = boosted ? bounceSource : null;
        IReadOnlyList<RicochetEnemy> active = field.Enemies;
        for (int index = 0; index < active.Count; index++)
            active[index].Refresh(Attack, BoostedAttack, source);
        if (trailBoosted != boosted)
        {
            graphics.PaintTrail(boosted);
            trailBoosted = boosted;
        }
        targetsDirty = false;
    }

    private void Finish()
    {
        CollectRewards(true);
        State = RicochetState.Results;
        accumulator = 0;
        velocity = Vector2.zero;
        bounceSource = null;
        graphics.Trail.emitting = false;
        RefreshTargets();
        graphics.ClearEffects();
        input.BlockUntilReleased();
        if (Elapsed > Best)
        {
            Best = Elapsed;
            PlayerPrefs.SetFloat(BestKey, (float)Elapsed);
            PlayerPrefs.Save();
        }
    }

    private void ResetRound(RicochetState next)
    {
        State = next;
        hitUntil = 0;
        for (int i = shots.Count - 1; i >= 0; i--) ReturnShot(i);
        position = startPosition;
        previousPosition = position;
        velocity = pendingFlick = firstMove = Vector2.zero;
        accumulator = Elapsed = steerAt = bonusExpiresAt = growthNoticeUntil = areaNoticeUntil = 0;
        Remaining = balance.startingSeconds;
        bounceSource = contactLock = null;
        coreTier = finTier = Experience = Kills = RicochetKills = 0;
        Level = Area = 1;
        rewards.Clear();
        audioSource.Stop();
        graphics.Trail.emitting = false;
        graphics.ClearEffects();
        graphics.SetArea(followCamera, Area);
        Vector2 view = HalfView();
        field.Reset(position, view);
        RefreshTargets();
        PlacePlayer(position, view);
        graphics.Trail.Clear();
        input.BlockUntilReleased();
    }

    private Vector2 HalfView()
    {
        float aspect = Mathf.Max(0.15f, followCamera.aspect);
        followCamera.orthographicSize = Mathf.Max(cameraHalfHeight, 4.65f / aspect);
        return new Vector2(followCamera.orthographicSize * aspect, followCamera.orthographicSize);
    }

    private void PlacePlayer(Vector2 point, Vector2 view)
    {
        transform.position = new Vector3(point.x, point.y, startPosition.z);
        graphics.Follow(followCamera, point, view);
    }

    private void LateUpdate()
    {
        Vector2 visible = State == RicochetState.Playing
            ? Vector2.Lerp(previousPosition, position, (float)(accumulator / Time.fixedDeltaTime))
            : position;
        PlacePlayer(visible, HalfView());
    }

    private void Play(AudioClip clip, float volume) => audioSource.PlayOneShot(clip, volume);

    private void OnGUI() => hud?.Draw(this);
}
