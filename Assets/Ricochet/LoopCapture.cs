using System.Collections.Generic;
using UnityEngine;

internal sealed class LoopCapture
{
    public readonly struct Target
    {
        public readonly Vector2 Position;
        public readonly char Letter;

        public Target(RicochetEnemy enemy)
        {
            Position = enemy.Position;
            Letter = enemy.Letter;
        }
    }

    public readonly Vector2[] Boundary;
    public readonly Target[] Targets;
    public readonly int Varieties;
    public readonly int Links;
    public readonly int Score;

    public LoopCapture(Vector2[] boundary, List<RicochetEnemy> enemies, RicochetBalance balance)
    {
        Boundary = boundary;
        Targets = new Target[enemies.Count];
        var letters = new HashSet<char>();
        for (int i = 0; i < enemies.Count; i++)
        {
            RicochetEnemy enemy = enemies[i];
            Targets[i] = new Target(enemy);
            letters.Add(enemy.Letter);
            if (enemy.LeadsLink && enemy.Partner != null && enemies.Contains(enemy.Partner))
                Links++;
        }
        Varieties = letters.Count;
        Score = balance.capturePoints * Targets.Length +
            balance.varietyPoints * Mathf.Max(0, Varieties - 1) + balance.linkPoints * Links;
    }

    public bool Beats(LoopCapture other) => other == null ||
        Score > other.Score || Score == other.Score && Targets.Length > other.Targets.Length;
}
