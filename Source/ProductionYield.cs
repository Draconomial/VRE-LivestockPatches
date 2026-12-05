using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using VEF.AnimalGenes;
using Verse;

namespace LivestockFeratypes;

// On the tested 1.7 runtime, VEF's registered GetValueUnfinalized postfix
// is bypassed during stat evaluation. Apply production stats through stat parts.
[StaticConstructorOnStartup]
internal static class ProductionYield
{
    private static readonly List<StatDef> productionStats = new();

    static ProductionYield()
    {
        foreach (var name in new[]
        {
            "VRE_MilkYieldFactor", "VRE_WoolYieldFactor",
            "VRE_MilkIntervalOffset", "VRE_WoolIntervalFactor",
            "VRE_EggYieldOffset", "VRE_EggIntervalFactor"
        })
        {
            var stat = DefDatabase<StatDef>.GetNamedSilentFail(name);
            if (stat == null) continue;
            var modifiers = new Dictionary<AnimalGeneDef, (float offset, float factor)>();
            foreach (var gene in DefDatabase<AnimalGeneDef>.AllDefsListForReading)
            {
                var offset = gene.statOffsets.FirstOrDefault(m => m.stat == stat);
                var factor = gene.statFactors.FirstOrDefault(m => m.stat == stat);
                if (offset == null && factor == null) continue;
                modifiers.Add(gene, (offset?.value ?? 0f, factor?.value ?? 1f));

                // Transfer these entries so a build where VEF's hook executes
                // still applies each modifier once. Other gene stats stay in VEF.
                gene.statOffsets.RemoveAll(m => m.stat == stat);
                gene.statFactors.RemoveAll(m => m.stat == stat);
            }

            if (modifiers.Count == 0) continue;
            stat.parts ??= new List<StatPart>();
            stat.parts.Add(new ProductionYieldPart(modifiers) { parentStat = stat });
            productionStats.Add(stat);
        }
        var harmony = new Harmony("Draconomial.VRELivestockFeratypes.ProductionYield");
        var clear = new HarmonyMethod(typeof(ProductionYield), nameof(ClearProductionCache));
        harmony.Patch(AccessTools.Method(typeof(AnimalGeneUtility), nameof(AnimalGeneUtility.AddGene)), postfix: clear);
        harmony.Patch(AccessTools.Method(typeof(AnimalGeneUtility), nameof(AnimalGeneUtility.RemoveGene)), postfix: clear);
    }

    private static void ClearProductionCache(CompAnimalGenes __0)
    {
        if (__0?.parent is not Pawn pawn) return;
        foreach (var stat in productionStats) stat.Worker.ClearCacheForThing(pawn);
    }
}

internal sealed class ProductionYieldPart : StatPart
{
    private readonly Dictionary<AnimalGeneDef, (float offset, float factor)> modifiers;

    internal ProductionYieldPart(Dictionary<AnimalGeneDef, (float offset, float factor)> modifiers)
        => this.modifiers = modifiers;

    public override void TransformValue(StatRequest req, ref float value)
    {
        var genes = (req.Thing as Pawn)?.GetComp<CompAnimalGenes>()?.genes;
        if (genes == null) return;
        foreach (var gene in genes)
            if (gene != null && modifiers.TryGetValue(gene, out var modifier))
                value = (value + modifier.offset) * modifier.factor;
    }

    public override string ExplanationPart(StatRequest req)
    {
        var genes = (req.Thing as Pawn)?.GetComp<CompAnimalGenes>()?.genes;
        if (genes == null) return null;
        var lines = new List<string>();
        foreach (var gene in genes)
        {
            if (gene == null || !modifiers.TryGetValue(gene, out var modifier)) continue;
            if (modifier.offset != 0f) lines.Add($"{gene.LabelCap}: {modifier.offset:+0.##;-0.##}");
            if (modifier.factor != 1f) lines.Add($"{gene.LabelCap}: ×{modifier.factor:0.##}");
        }
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }
}
