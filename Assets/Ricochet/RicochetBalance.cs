using System;
using UnityEngine;

public enum RicochetEnemyKind { Small, Medium, Large }

[CreateAssetMenu(menuName = "Ricochet/Balance")]
public sealed class RicochetBalance : ScriptableObject
{
    [Serializable]
    public struct EnemyStats
    {
        [Min(1)] public int health;
        [Min(0.05f)] public float radius;
        [Min(0f)] public float seconds;
        [Min(0)] public int experience;
        [Range(0f, 1f)] public float experienceChance;
        [Range(0f, 1f)] public float equipmentChance;
    }

    [Header("Movement")]
    [Min(0.1f)] public float moveSpeed = 11f;
    [Min(0.1f)] public float acceleration = 44f;
    [Min(0.1f)] public float deceleration = 24f;
    [Min(0.05f)] public float playerRadius = 0.32f;
    [Range(0.1f, 1f)] public float flickSpeedFraction = 0.84f;
    [Range(0.005f, 0.15f)] public float dragDeadZone = 0.023f;
    [Range(0.01f, 0.25f)] public float flickTravel = 0.045f;
    [Min(0.05f)] public float flickDuration = 0.23f;

    [Header("Time and combat")]
    [Min(0.1f)] public float startingSeconds = 10f;
    [Min(0.1f)] public float maximumSeconds = 20f;
    [Min(0f)] public float softCapSeconds = 10f;
    [Min(0.1f)] public float softCapFalloffSeconds = 3f;

    public double RestoredSeconds(double remaining, double reward)
    {
        double fullRate = Math.Min(reward, Math.Max(0, softCapSeconds - remaining));
        double excess = Math.Max(0, remaining - softCapSeconds);
        double overflowReward = reward - fullRate;
        double falloff = Math.Max(0.1, softCapFalloffSeconds);
        // Above the threshold the next unit of reward is worth 1 / (1 + excess / falloff).
        double resistance = 1 + excess / falloff;
        double softened = 2 * overflowReward / (resistance + Math.Sqrt(resistance * resistance + 2 * overflowReward / falloff));
        return Math.Min(fullRate + softened, Math.Max(0, maximumSeconds - remaining));
    }
    [Min(1)] public int startingAttack = 10;
    [Min(0f)] public float ricochetSeconds = 0.8f;
    [Min(0f)] public float steeringLockSeconds = 0.12f;
    public EnemyStats small = new EnemyStats { health = 8, radius = 0.32f, seconds = 1.5f, experience = 1, experienceChance = 0.8f, equipmentChance = 0.05f };
    public EnemyStats medium = new EnemyStats { health = 18, radius = 0.63f, seconds = 2.5f, experience = 2, experienceChance = 1f, equipmentChance = 0.15f };
    public EnemyStats large = new EnemyStats { health = 32, radius = 0.92f, seconds = 4f, experience = 4, experienceChance = 1f, equipmentChance = 0.35f };

    [Header("Field and difficulty")]
    [Min(6f)] public float encounterSpacing = 7.8f;
    [Range(0f, 1f)] public float scatteredChance = 0.60f;
    [Min(2f)] public float scatteredGap = 4.6f;
    [Range(0f, 1f)] public float ricochetRowChance = 1f / 3f;
    [Min(0.1f)] public float smallSpacingSeconds = 0.17f;
    [Min(0.1f)] public float pairSpacingSeconds = 0.27f;
    [Min(0f)] public float firstLargeSeconds = 29f;
    [Min(1f)] public float secondsPerArea = 35f;
    [Min(1f)] public float areaHealthMultiplier = 1.25f;
    [Min(1f)] public float refillDelay = 12f;

    [Header("Formations and enemy fire")]
    [Min(0f)] public float formationRadius = 0.7f;
    [Min(0.2f)] public float shotInterval = 2.5f;
    [Min(0.1f)] public float shotSpeed = 4.5f;
    [Min(0f)] public float shotPenalty = 1.5f;

    [Min(5f)] public float threadLength = 24f;

    [Header("Progression")]
    [Min(1)] public int levelsPerShrink = 3;
    [Range(0.7f, 0.99f)] public float shrinkFactor = 0.88f;
    [Min(1)] public int firstLevelExperience = 3;
    [Min(0)] public int experienceIncreasePerLevel = 2;
    [Min(0)] public int attackPerLevel = 2;
    [Min(1)] public int coreAttackPerTier = 2;
    [Range(0f, 1f)] public float finSteeringPerTier = 0.12f;
    [Range(0f, 2f)] public float maximumFinSteering = 0.6f;
    [Min(0.05f)] public float rewardTravelSeconds = 0.23f;

    public EnemyStats Stats(RicochetEnemyKind kind) => kind switch
    {
        RicochetEnemyKind.Small => small,
        RicochetEnemyKind.Medium => medium,
        _ => large
    };

    public int SpawnHealth(RicochetEnemyKind kind, int area)
    {
        double value = Stats(kind).health * Math.Pow(areaHealthMultiplier, area - 1);
        return (int)Math.Min(int.MaxValue, Math.Floor(value + 0.5));
    }
}
