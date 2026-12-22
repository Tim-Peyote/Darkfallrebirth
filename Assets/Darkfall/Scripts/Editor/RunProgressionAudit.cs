#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Globalization;
using Darkfall.Core;
using Darkfall.Gameplay;
using Darkfall.World;
using UnityEditor;
using UnityEngine;

namespace Darkfall.Editor
{
    // Use real run seeds and carry area over each guardian. The topology audit
    // also exercises unrelated seeds, which is deliberately a separate check.
    public static class RunProgressionAudit
    {
        [MenuItem("Darkfall/Validation/Check two campaign cycles")]
        public static void CheckRuns()
        {
            var balance = GameBalance.RuntimeDefault();
            var results = new StringBuilder("run,depth,area,rooms,enemies,hp_scale,damage_scale,encounter\n");
            int failures = 0, pairs = 0;
            try
            {
                foreach (int run in new[] { 73001-DungeonSetPieceFitter.SeedStep, 46215, -878273, 417821, 0, 912940 })
                {
                    int lastArea = 0, lastBudget = 0;
                    float lastHealth = 0, lastDamage = 0, guardianHealth = 0;
                    for (int d=1;d<=100;d++)
                    {
                        var map = DungeonGenerator.Generate(balance,d,unchecked(run+d*DungeonSetPieceFitter.SeedStep),lastArea);
                        bool boss = d%balance.bossEveryLevels == 0;
                        int budget = boss ? 1 : GameManager.EnemyBudgetForDepth(balance,d);
                        var scale = EnemyController.DepthScaling(balance,d,boss);
                        results.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5:F3},{6:F3},{7}\n",
                            run,d,map.FloorCellCount,map.Rooms.Count,budget,scale.health,scale.damage,map.Site?.Count ?? 0);
                        if (boss)
                        {
                            if (scale.health <= guardianHealth || map.Site != null) failures++;
                            guardianHealth = scale.health;
                            continue;
                        }
                        if (lastArea > 0) pairs++;
                        if (map.FloorCellCount <= lastArea || budget < lastBudget ||
                            scale.health <= lastHealth || scale.damage <= lastDamage)
                        {
                            Debug.LogError($"Run {run}, depth {d}: {lastArea}->{map.FloorCellCount} cells, " +
                                $"{lastBudget}->{budget} enemies, HP x{scale.health}, damage x{scale.damage}");
                            failures++;
                        }
                        lastBudget = budget;
                        lastArea = map.FloorCellCount;
                        lastHealth = scale.health;
                        lastDamage = scale.damage;
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(balance);
                Directory.CreateDirectory("work/validation");
                File.WriteAllText("work/validation/run-progression.csv",results.ToString());
            }
            if (failures > 0) throw new InvalidOperationException($"{failures} progression checks failed");
            Debug.Log($"DARKFALL_PROGRESSION_PASS: {pairs} consecutive floor comparisons in 6 runs, 100 depths each");
        }
    }
}
#endif
