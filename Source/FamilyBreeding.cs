using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using VEF.AnimalBehaviours;
using VEF.AnimalGenes;
using Verse;

namespace LivestockFeratypes;

// The optional XML patches mark only races supported by this add-on.
public sealed class BreedWithFamily : DefModExtension { }

[StaticConstructorOnStartup]
internal static class FamilyBreeding
{
    static FamilyBreeding()
    {
        // Wait for XML patches and cross-references. Feratypes refer to pawn kinds,
        // whereas RimWorld's mating lists refer to the pawn kinds' ThingDefs.
        var donkey = DefDatabase<PawnKindDef>.GetNamed("Donkey");
        var mule = DefDatabase<PawnKindDef>.GetNamed("VRE_Mule");
        var families = DefDatabase<FeratypeDef>.AllDefsListForReading
            .Where(f => f.feratypeFamily != null && f.race?.race?.race != null && f.race.race != mule.race)
            .ToLookup(f => f.feratypeFamily, f => f.race);

        foreach (var family in families)
        {
            var members = family.Select(kind => kind.race).Distinct().ToList();
            var additions = members.Where(race => race.HasModExtension<BreedWithFamily>()).ToHashSet();
            if (additions.Count == 0 || members.Count < 2)
                continue;
            // Update each race's list once. Original members only gain opt-in
            // partners; a newly supported member can breed across the family.
            foreach (var race in members)
            {
                IEnumerable<ThingDef> candidates = additions.Contains(race) ? members : additions;
                var partners = race.race.canCrossBreedWith ??= new List<ThingDef>();
                var present = partners.ToHashSet();
                foreach (var partner in candidates)
                    if (partner != race && present.Add(partner))
                        partners.Add(partner);
                EnsureCrossbreedExtension(race);
            }

            // VRE's mule is a sterile offspring. VEF checks the mother's extension,
            // so each new horse and the donkey both need the same offspring rule.
            if (family.Contains(donkey))
            {
                var horses = family.Where(kind => kind != donkey).ToHashSet();
                foreach (var horse in horses.Where(kind => additions.Contains(kind.race)))
                {
                    AddMuleRule(horse, donkey, mule);
                    AddMuleRule(donkey, horse, mule);
                }
                HorseOffspring.Enable(horses, additions);
            }
        }
    }

    private static void AddMuleRule(PawnKindDef parent, PawnKindDef mate, PawnKindDef mule)
    {
        var extension = parent.race.GetModExtension<AnimalCrossbreedExtension>();
        var overrides = extension.specificCombinationsOverride ??= new SpecificCombinations();
        var rules = overrides.combinations ??= new List<SpecificCombination>();
        if (!rules.Any(rule => (rule.firstparent == parent && rule.secondparent == mate) ||
                               (rule.firstparent == mate && rule.secondparent == parent)))
            rules.Add(new SpecificCombination { firstparent = parent, secondparent = mate, offspring = mule });
    }

    private static void EnsureCrossbreedExtension(ThingDef animal)
    {
        // Preserve special offspring rules supplied by the animal's original mod.
        if (!animal.HasModExtension<AnimalCrossbreedExtension>())
        {
            animal.modExtensions ??= new List<DefModExtension>();
            animal.modExtensions.Add(new AnimalCrossbreedExtension
            {
                crossBreedKindDef = FatherOrMother.Random,
                weightForMother = 0.6f
            });
        }
    }
}

internal static class HorseOffspring
{
    private static HashSet<PawnKindDef> horses;
    private static HashSet<ThingDef> additions;

    internal static void Enable(HashSet<PawnKindDef> members, HashSet<ThingDef> addedRaces)
    {
        horses = members;
        additions = addedRaces;
        new Harmony("Draconomial.VRELivestockFeratypes.HorseOffspring").Patch(
            AccessTools.Method(typeof(VanillaExpandedFramework_Hediff_Pregnant_DoBirthSpawn_Patch),
                nameof(VanillaExpandedFramework_Hediff_Pregnant_DoBirthSpawn_Patch.ModifyCrossbreed)),
            prefix: new HarmonyMethod(typeof(HorseOffspring), nameof(ChooseFoal)));
    }

    private static bool ChooseFoal(Pawn mother, Pawn father, ref PawnKindDef __result)
    {
        if (father == null || mother.kindDef == father.kindDef ||
            !horses.Contains(mother.kindDef) || !horses.Contains(father.kindDef) ||
            (!additions.Contains(mother.def) && !additions.Contains(father.def)))
            return true;

        var extension = mother.def.GetModExtension<AnimalCrossbreedExtension>() ??
                        father.def.GetModExtension<AnimalCrossbreedExtension>();
        var rules = extension?.specificCombinationsOverride?.combinations;
        if (rules == null || extension.crossBreedKindDef != FatherOrMother.Random)
            return true;

        // VEF skips its normal weighted roll whenever a special list exists.
        // Keep every explicit pairing (including third-party overrides); restore
        // that roll only for an ordinary horse cross involving one of our breeds.
        if (rules.Any(rule => (rule.firstparent == mother.kindDef && rule.secondparent == father.kindDef) ||
                              (rule.firstparent == father.kindDef && rule.secondparent == mother.kindDef)))
            return true;
        __result = Rand.Chance(extension.weightForMother) ? mother.kindDef : father.kindDef;
        return false;
    }
}
