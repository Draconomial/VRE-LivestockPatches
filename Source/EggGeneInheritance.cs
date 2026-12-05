using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using VEF.AnimalGenes;
using Verse;

namespace LivestockFeratypes;

[StaticConstructorOnStartup]
internal static class EggGeneInheritance
{
    private static readonly AccessTools.FieldRef<CompAnimalGenes, bool> Inherited;
    private static readonly HashSet<PawnKindDef> eggYieldKinds;

    static EggGeneInheritance()
    {
        // Scope the fallback to supported egg layers with a default egg-yield
        // feratype. Other egg-laying mods keep their own inheritance behavior.
        eggYieldKinds = DefDatabase<FeratypeDef>.AllDefsListForReading
            .Where(f => f.race?.race?.GetCompProperties<CompProperties_EggLayer>() != null
                && f.animalGenes.Any(g => g?.familyTag?.defName == "VRE_EggYield"))
            .Select(f => f.race).ToHashSet();
        if (eggYieldKinds.Count == 0) return;
        var inheritedField = AccessTools.Field(typeof(CompAnimalGenes), "inheritedGenesAssigned");
        if (inheritedField == null) return;
        Inherited = AccessTools.FieldRefAccess<CompAnimalGenes, bool>(inheritedField);
        var harmony = new Harmony("Draconomial.VRELivestockFeratypes.EggGeneInheritance");
        harmony.Patch(AccessTools.Method(typeof(CompEggLayer), nameof(CompEggLayer.ProduceEgg)),
            prefix: new HarmonyMethod(typeof(EggGeneInheritance), nameof(CaptureSire)),
            postfix: new HarmonyMethod(typeof(EggGeneInheritance), nameof(AssignEggGenes)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(CompHatcher), nameof(CompHatcher.Hatch)),
            transpiler: new HarmonyMethod(typeof(EggGeneInheritance), nameof(TransferAtSpawn)));
    }

    private static bool IsSupported(Pawn pawn) => pawn?.kindDef is { } kind && eggYieldKinds.Contains(kind);

    // ProduceEgg clears fertilizedBy. Save the sire before the base method so
    // the inheritance routine can still blend the genes of both parents.
    private static void CaptureSire(CompEggLayer __instance, Pawn ___fertilizedBy, out Pawn __state)
        => __state = IsSupported(__instance.parent as Pawn) && IsSupported(___fertilizedBy) ? ___fertilizedBy : null;

    private static void AssignEggGenes(CompEggLayer __instance, Pawn __state, ref Thing __result)
    {
        if (__state == null || __result?.TryGetComp<CompHatcher>() == null ||
            __result.TryGetComp<CompAnimalGenes>() is not { } genes || Inherited(genes)) return;
        VEF_AnimalGenes_CompEggLayer_ProduceEgg_Patch.ModifyEggs(__instance, __state, ref __result);
    }

    private static IEnumerable<CodeInstruction> TransferAtSpawn(IEnumerable<CodeInstruction> instructions)
    {
        var spawn = AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.TrySpawnHatchedOrBornPawn));
        var transfer = AccessTools.Method(typeof(EggGeneInheritance), nameof(SpawnWithEggGenes));
        foreach (var instruction in instructions)
        {
            // Match the spawn call instead of depending on a compiler local index.
            if (instruction.Calls(spawn))
                yield return new CodeInstruction(OpCodes.Call, transfer).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
            else
                yield return instruction;
        }
    }

    private static bool SpawnWithEggGenes(Pawn chick, Thing egg, IntVec3? positionOverride)
    {
        var hatcher = egg.TryGetComp<CompHatcher>();
        if (hatcher != null && IsSupported(chick) &&
            egg.TryGetComp<CompAnimalGenes>() is { } eggGenes && Inherited(eggGenes) &&
            chick?.GetComp<CompAnimalGenes>() is { } chickGenes && !Inherited(chickGenes))
        {
            chickGenes.genes = eggGenes.genes.Distinct().ToList();
            Inherited(chickGenes) = true;
        }

        return PawnUtility.TrySpawnHatchedOrBornPawn(chick, egg, positionOverride);
    }
}
