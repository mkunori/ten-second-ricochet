using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class RicochetRound : MonoBehaviour
{
    private const string BestKey = "Ricochet.BestSurvivalSeconds.Loops.v1";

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
    private readonly System.Random seeds = new System.Random();
    private System.Random loot;
    private int runSeed;
    private const string BestLoopKey = "Ricochet.BestLoop.v1";
    internal LoopCapture BestLoop { get; private set; }
    internal int AllTimeLoop { get; private set; }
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
    private double steerAt;
    private Vector2 firstMove;
    private double accumulator;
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
            enemy.UpdateBait(Elapsed, balance, field.Enemies);
        foreach (RicochetEnemy enemy in field.Enemies)
        {
            if (!enemy.Advance(Elapsed, step, position, balance) || shots.Count >= 32) continue;
            Vector2 direction = (position - enemy.Position).normalized;
            Fire(enemy, direction);
            if (enemy.FanShot && shots.Count <= 30)
            {
                Fire(enemy, Quaternion.Euler(0, 0, 19) * direction);
                Fire(enemy, Quaternion.Euler(0, 0, -19) * direction);
            }
        }
    }

    private void Fire(RicochetEnemy enemy, Vector2 direction)
    {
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
    internal float RemainingFraction => Mathf.Clamp01((float)(Remaining / balance.maximumSeconds));
    internal double Elapsed { get; private set; }
    internal double Best { get; private set; }
    internal int Kills { get; private set; }
    internal int Area { get; private set; }
    internal int Level { get; private set; }
    internal int Experience { get; private set; }
    internal int RequiredExperience => balance.firstLevelExperience + (Level - 1) * balance.experienceIncreasePerLevel;
    internal float ThreadLength => balance.threadLength + (Level - 1) * 0.5f + coreTier * 2f;
    internal string GrowthNotice => Elapsed < growthNoticeUntil ? growthNotice : null;
    internal string AreaNotice => Elapsed >= areaNoticeUntil ? null : Area switch
    {
        2 => "エリア 2 ／ ここから徐々に加速",
        5 => "エリア 5 ／ まとめて囲んで時間を稼ごう",
        9 => "エリア 9 ／ 早めに曲がろう",
        _ => $"エリア {Area}"
    };

#if UNITY_EDITOR
    [SerializeField, Min(1)] private int previewStartArea = 1;
#endif
    private int startArea;
    private double DifficultyTime => Elapsed + (startArea - 1d) * balance.secondsPerArea;
    internal bool PracticeRun => startArea > 1;

    private float FinBonus => Mathf.Min(finTier * balance.finSteeringPerTier, balance.maximumFinSteering);

    private void Awake()
    {
        startPosition = transform.position;
        cameraHalfHeight = followCamera.orthographicSize;
        Transform root = new GameObject("Ricochet Runtime").transform;
        root.SetParent(transform.parent, false);
        graphics = new RicochetGraphics(unlitSpriteShader, trailShader, transform, root, balance.playerRadius);
        thread = new LoopThread(root, graphics.Trail.sharedMaterial);
        loopFlash = new LoopFlash(root, graphics.Trail.sharedMaterial);
        field = new RicochetField(balance, graphics, enemyPrefab, enemies, root);
        hud = new RicochetHud(uiFont);
        input = new RicochetInput(inputActions, balance);
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        Best = PlayerPrefs.GetFloat(BestKey, 0f);
        AllTimeLoop = PlayerPrefs.GetInt(BestLoopKey, 0);
        RicochetBrowserFocus.Initialize();
        ResetRound(RicochetState.Title, true);
    }

    private void OnEnable()
    {
        input?.Enable();
        hud?.SetVisible(true);
    }

    private void OnDisable()
    {
        input?.Disable();
        hud?.SetVisible(false);
    }

    private void OnDestroy()
    {
        hud?.Dispose();
        input?.Dispose();
        graphics?.Dispose();
        loopFlash?.Dispose();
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
            hud.ButtonPixels(State), hud.ButtonPixels(State, true), Time.unscaledTime);
        if (sample.Confirm || sample.Retry || sample.Alternate)
        {
            if (State == RicochetState.Paused)
            {
                State = beforePause;
                graphics.Trail.emitting = State == RicochetState.Playing;
                input.BlockUntilReleased();
                return;
            }
            ResetRound(RicochetState.Ready, sample.Alternate);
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

        if (sample.Flick != Vector2.zero)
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
            foreach (RicochetEnemy enemy in field.Enemies)
                enemy.UpdateLink();
            if (targetsDirty)
                RefreshTargets();
            graphics.UpdateEffects(Elapsed, position);
            loopFlash.Update(Elapsed);
        }
    }

    private void Simulate(double step, Vector2 move)
    {
        AdvanceEnemies((float)step);
        if (Elapsed >= steerAt)
        {
            float speedLimit = balance.moveSpeed * balance.DifficultyAt(DifficultyTime).x;
            if (pendingFlick != Vector2.zero)
            {
                float speed = Mathf.Max(velocity.magnitude, speedLimit * balance.flickSpeedFraction);
                velocity = pendingFlick * Mathf.Min(speed, speedLimit);
            }
            else
            {
                float rate = move == Vector2.zero ? balance.deceleration : balance.acceleration;
                if (move != Vector2.zero)
                    rate *= 1f + FinBonus;
                velocity = Vector2.MoveTowards(velocity, move * speedLimit, rate * (float)step);
            }
        }
        pendingFlick = Vector2.zero;

        // Split the path at each impact so bullets and the capture thread follow the bank.
        int impacts = 0;
        while (step > 0 && Remaining > 0)
        {
            double duration = Math.Min(step, Remaining);
            float speed = velocity.magnitude;
            if (speed > 0f)
                duration = Math.Min(duration, LoopThread.MaxTravelSample / (double)speed);
            Vector2 direction = velocity.normalized;
            RicochetEnemy enemy = FirstImpact(direction, speed * (float)duration, out float distance);
            if (enemy == null)
            {
                Travel(duration);
                step -= duration;
                continue;
            }

            double travel = Math.Min(duration, distance / speed);
            Travel(travel);
            step -= travel;
            if (Remaining <= 0 || !enemy.IsAlive) continue;
            Vector2 normal = (position - enemy.Position).normalized;
            position = enemy.Position + normal * (balance.playerRadius + enemy.Radius + 0.001f);
            velocity = Vector2.Reflect(velocity, normal);
            steerAt = Elapsed + balance.steeringLockSeconds;
            graphics.Burst(position - normal * balance.playerRadius, velocity, Elapsed, true, false);
            Play(reflectSound, 0.55f);
            if (++impacts >= 6)
            {
                velocity = Vector2.zero;
                Travel(Math.Min(step, Remaining));
                break;
            }
        }
        CollectRewards(false);
        if (Remaining <= 0) Finish();
    }

    private RicochetEnemy FirstImpact(Vector2 direction, float range, out float distance)
    {
        RicochetEnemy nearest = null;
        distance = range;
        if (range <= 0f) return null;
        foreach (RicochetEnemy enemy in field.Enemies)
        {
            if (!enemy.IsAlive) continue;
            Vector2 offset = enemy.Position - position;
            float along = Vector2.Dot(offset, direction);
            float radius = balance.playerRadius + enemy.Radius;
            if (along <= 0f || along - radius > distance) continue;
            float chord = radius * radius - (offset - direction * along).sqrMagnitude;
            if (chord <= 0f) continue;
            float entry = Mathf.Max(0f, along - Mathf.Sqrt(chord));
            if (entry > distance) continue;
            distance = entry;
            nearest = enemy;
        }
        return nearest;
    }

    private void Travel(double duration)
    {
        Vector2 oldPlayer = position;
        position += velocity * (float)duration;
        AdvanceClock(duration);
        AdvanceShots(oldPlayer, duration);
        ClearPreview();
        if (Remaining <= 0) return;
        bool closed = thread.Advance(position, ThreadLength);
        if (!thread.HasCandidate) return;

        double seconds = 0;
        foreach (RicochetEnemy enemy in field.Enemies)
        {
            if (!enemy.IsAlive || !thread.Contains(enemy.Position)) continue;
            candidates.Add(enemy);
            seconds += balance.Stats(enemy.Kind).seconds;
        }
        double restoredTime = balance.RestoredSeconds(Remaining, seconds * balance.DifficultyAt(DifficultyTime).y);
        int caught = candidates.Count;
        if (!closed)
        {
            foreach (RicochetEnemy enemy in candidates)
                enemy.SetCapturePreview(true);
            PreviewNotice = $"{caught}体 ／ +{restoredTime:0.0}秒";
            return;
        }

        LoopCapture capture = new LoopCapture(thread.CopyClosedBoundary(), candidates, balance);
        if (caught > 0 && capture.Beats(BestLoop))
            BestLoop = capture;
        if (!PracticeRun && capture.Score > AllTimeLoop)
        {
            AllTimeLoop = capture.Score;
            PlayerPrefs.SetInt(BestLoopKey, AllTimeLoop);
            PlayerPrefs.Save();
        }
        loopFlash.Show(capture, Elapsed);
        foreach (RicochetEnemy enemy in candidates)
            if (enemy.LeadsLink && enemy.Partner != null && candidates.Contains(enemy.Partner))
                graphics.Unlink(enemy.Position, enemy.Partner.Position, Elapsed);

        for (int i = 0; i < candidates.Count; i++)
        {
            RicochetEnemy enemy = candidates[i];
            enemy.TakeHit(enemy.Health);
            graphics.CapturedLetter(enemy.Letter, enemy.Position, enemy.Radius, Elapsed + Mathf.Min(i, 7) * 0.035);
            RollReward(enemy, balance.Stats(enemy.Kind));
        }
        if (caught > 0)
        {
            Kills += caught;
            Remaining += restoredTime;
            if (Elapsed >= nextCaptureSound)
            {
                Play(caught > 1 ? ricochetSound : pierceSound, caught > 1 ? 0.45f : 0.32f);
                nextCaptureSound = Elapsed + 0.12;
            }
        }
        catchNotice = caught > 0 ? $"{caught}体  +{restoredTime:0.0}秒{(capture.Links > 0 ? " LINK" : "")}" : "空振り";
        catchUntil = Elapsed + 1.1;
        ClearPreview();
        thread.Reset(position);
    }

    private readonly List<RicochetEnemy> candidates = new List<RicochetEnemy>();
    internal string PreviewNotice { get; private set; }

    private void ClearPreview()
    {
        foreach (RicochetEnemy enemy in candidates)
            enemy.SetCapturePreview(false);
        candidates.Clear();
        PreviewNotice = null;
    }

    private void AdvanceClock(double seconds)
    {
        Elapsed += seconds;
        Remaining = Math.Max(0d, Remaining - seconds);
        int area = 1 + (int)(DifficultyTime / balance.secondsPerArea);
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

            int levelBefore = Level;
            Experience += reward.Experience;
            while (Experience >= RequiredExperience)
            {
                Experience -= RequiredExperience;
                Level++;
            }

            field.SetSizeTier((Level - 1) / Mathf.Max(1, balance.levelsPerShrink));
            bool coreUp = reward.Slot == Equipment.Core && reward.Tier > coreTier;
            float oldFinBonus = FinBonus;
            if (reward.Slot == Equipment.Fin && reward.Tier > finTier)
                finTier = Mathf.Min(reward.Tier, Mathf.CeilToInt(balance.maximumFinSteering / Mathf.Max(0.001f, balance.finSteeringPerTier)));

            if (Level > levelBefore)
                ShowGrowth($"レベルアップ  Lv {Level}");
            if (coreUp)
            {

                coreTier = reward.Tier;
                ShowGrowth("コア更新");
            }
            else if (FinBonus > oldFinBonus)
            {
                ShowGrowth($"フィン更新   旋回 +{Mathf.RoundToInt(FinBonus * 100f)}%");
            }

        }
    }

    private void ShowGrowth(string notice)
    {
        growthNotice = notice;
        growthNoticeUntil = Elapsed + 2.1;
    }

    private void RefreshTargets()
    {
        foreach (RicochetEnemy enemy in field.Enemies)
            enemy.Refresh();
        targetsDirty = false;
    }

    private void Finish()
    {
        CollectRewards(true);
        State = RicochetState.Results;
        accumulator = 0;
        velocity = Vector2.zero;

        graphics.Trail.emitting = false;
        RefreshTargets();
        graphics.ClearEffects();
        input.BlockUntilReleased();
        if (!PracticeRun && Elapsed > Best)
        {
            Best = Elapsed;
            PlayerPrefs.SetFloat(BestKey, (float)Elapsed);
            PlayerPrefs.Save();
        }
    }

    private LoopThread thread;
    private LoopFlash loopFlash;
    private double nextCaptureSound;
    private string catchNotice;
    private double catchUntil;
    internal string CatchNotice => Elapsed < catchUntil ? catchNotice : null;

    private void ResetRound(RicochetState next, bool newSeed)
    {
        if (newSeed)
        {
            int previous = runSeed;
            do { runSeed = seeds.Next(); } while (runSeed == previous);
        }
        loot = new System.Random(unchecked(runSeed ^ (int)0x9E3779B9));
        BestLoop = null;
        nextCaptureSound = 0;
        loopFlash.Clear();
        State = next;
        ClearPreview();
        catchUntil = 0;
        thread.Reset(startPosition);
        hitUntil = 0;
        for (int i = shots.Count - 1; i >= 0; i--) ReturnShot(i);
        position = startPosition;
        steerAt = 0;
        previousPosition = position;
        velocity = pendingFlick = firstMove = Vector2.zero;
        accumulator = Elapsed = growthNoticeUntil = areaNoticeUntil = 0;
        Remaining = balance.startingSeconds;

        coreTier = finTier = Experience = Kills = 0;
        Level = 1;
        startArea = 1;
#if UNITY_EDITOR
        startArea = Mathf.Max(1, previewStartArea);
#endif
        Area = startArea;
        rewards.Clear();
        audioSource.Stop();
        graphics.Trail.emitting = false;
        graphics.ClearEffects();
        graphics.SetArea(followCamera, Area);
        Vector2 view = HalfView();
        field.Reset(position, view, unchecked(runSeed ^ (int)0x85EBCA6B), startArea);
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
        hud?.Draw(this);
    }

    private void Play(AudioClip clip, float volume) => audioSource.PlayOneShot(clip, volume);

}
