using System.Linq;
using HarmonyLib;
using VEF.AnimalGenes;
using Verse;

namespace LivestockFeratypes;

[StaticConstructorOnStartup]
internal static class RetiredProductionGenes
{
    static RetiredProductionGenes()
    {
        var harmony = new Harmony("Draconomial.VRELivestockFeratypes.RetiredProductionGenes");
        harmony.Patch(AccessTools.Method(typeof(CompAnimalGenes), nameof(CompAnimalGenes.PostExposeData)),
            postfix: new HarmonyMethod(typeof(RetiredProductionGenes), nameof(MigrateAnimal)));
        harmony.Patch(AccessTools.Method(typeof(HediffComp_GameteGenes), nameof(HediffComp_GameteGenes.CompExposeData)),
            postfix: new HarmonyMethod(typeof(RetiredProductionGenes), nameof(MigrateGametes)));
    }

    private static bool IsRetired(AnimalGeneDef gene) => gene?.familyTag?.defName == "VRELF_RetiredProduction";

    private static void MigrateAnimal(CompAnimalGenes __instance)
    {
        if (Scribe.mode != LoadSaveMode.PostLoadInit || __instance.genes == null) return;
        if (__instance.genes.RemoveAll(IsRetired) == 0) return;

        // The old limits could remove a breed's yield gene when it acquired a
        // specialty product. Restore the breed default if that slot is empty.
        var defaults = __instance.feratype?.animalGenes;
        if (defaults != null)
            foreach (var gene in defaults.Where(g => g.familyTag?.defName is "VRE_AnimalMilkYield" or "VRE_AnimalWoolYield"))
                if (!__instance.genes.Any(g => g?.familyTag == gene.familyTag))
                    AnimalGeneUtility.AddGene(__instance, gene);
    }

    private static void MigrateGametes(HediffComp_GameteGenes __instance)
    {
        if (Scribe.mode == LoadSaveMode.PostLoadInit) __instance.genes?.RemoveAll(IsRetired);
    }
}
