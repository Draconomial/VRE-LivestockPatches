using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;

namespace LivestockFeratypes;

public sealed class RegisterFeratypes : PatchOperation
{
    // XmlContainer keeps each entry in VEF's native FeratypeDef format, including
    // future fields such as canBeAlpha. Only the eight shared genes are implicit.
    public XmlContainer feratypes;
    private static readonly string[] generalGenes =
    {
        "VRE_AverageVitality", "VRE_AverageSpeed", "VRE_AverageSize", "VRE_AverageCleanliness",
        "VRE_AverageWildness", "VRE_AverageMetabolism", "VRE_AverageBuild", "VRE_AverageIntelligence"
    };

    protected override bool ApplyWorker(XmlDocument xml)
    {
        var profiles = feratypes.node.ChildNodes.OfType<XmlElement>().ToDictionary(e => e["race"].InnerText);
        var races = new Dictionary<string, XmlElement>();
        var kinds = new HashSet<string>();
        var configured = new HashSet<string>();

        // Index the current XML once per active integration. A different optional
        // mod may already have provided the feratype for one of these pawn kinds.
        foreach (var def in xml.DocumentElement.ChildNodes.OfType<XmlElement>())
        {
            switch (def.Name)
            {
                case "ThingDef":
                    var race = def["defName"]?.InnerText;
                    if (race != null && profiles.ContainsKey(race))
                        races[race] = def;
                    break;
                case "PawnKindDef":
                    var kind = def["race"]?.InnerText;
                    if (kind != null && profiles.ContainsKey(kind) && def["defName"]?.InnerText == kind)
                        kinds.Add(kind);
                    break;
                case "VEF.AnimalGenes.FeratypeDef":
                    configured.Add(def["race"]?.InnerText);
                    break;
            }
        }

        foreach (var pair in profiles)
        {
            if (!kinds.Contains(pair.Key) || !races.TryGetValue(pair.Key, out var race))
                continue;
            EnsureClass(race, "comps", "VEF.AnimalGenes.CompProperties_AnimalGenes");
            EnsureClass(race, "modExtensions", "LivestockFeratypes.BreedWithFamily");
            if (configured.Contains(pair.Key))
                continue;

            var profile = (XmlElement)xml.ImportNode(pair.Value, true);
            var genes = profile["animalGenes"];
            var firstSpecializedGene = genes.FirstChild;
            foreach (var gene in generalGenes)
            {
                var entry = xml.CreateElement("li");
                entry.InnerText = gene;
                genes.InsertBefore(entry, firstSpecializedGene);
            }
            xml.DocumentElement.AppendChild(profile);
        }
        return true;
    }

    private static void EnsureClass(XmlElement race, string field, string className)
    {
        var xml = race.OwnerDocument;
        var list = race[field] ?? (XmlElement)race.AppendChild(xml.CreateElement(field));
        if (list.ChildNodes.OfType<XmlElement>().Any(item => item.GetAttribute("Class") == className))
            return;
        var entry = xml.CreateElement("li");
        entry.SetAttribute("Class", className);
        list.AppendChild(entry);
    }
}
