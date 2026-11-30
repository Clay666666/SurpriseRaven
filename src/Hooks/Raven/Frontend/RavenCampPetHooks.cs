using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Relics;

namespace SurpriseRaven.Hooks.Raven;

// The key survives reconstruction of the player's inventory on reconnect. Two copies
// with identical art occupy separate slots without making other skins depend on order.
internal readonly record struct RavenCampPet(ulong OwnerId, string VisualId, string Skin, string EyeSkin, int Copy);

internal static partial class RavenCampPetHooks
{
    // Byrdine is present only in the public beta. Resolve its saved Hair getter without
    // embedding a beta-only assembly reference in the common DLL.
    private static readonly Lazy<PropertyInfo?> ByrdineHair = new(() =>
        typeof(RelicModel).Assembly.GetType("MegaCrit.Sts2.Core.Models.Relics.Byrdine")?.GetProperty("Hair"));

    internal static IReadOnlyList<RavenCampPet> List(Player player)
    {
        List<RavenCampPet> pets = [];
        bool hasOsty = player.Character is Necrobinder;
        foreach (var relic in player.Relics)
        {
            string visual, skin = "", eyes = "";
            switch (relic)
            {
                case Byrdpip chick:
                    visual = "byrdpip";
                    skin = chick.Skin;
                    break;
                case PaelsLegion soldier:
                    visual = "paels_legion";
                    skin = soldier.Skin;
                    break;
                case BoundPhylactery or PhylacteryUnbound when !hasOsty:
                    hasOsty = true;
                    visual = "osty";
                    break;
                default:
                    switch (relic.Id.Entry)
                    {
                        case "BYRDINE":
                            visual = "byrdine_monster";
                            skin = ByrdineHair.Value?.GetValue(relic) as string ?? "hair/v1";
                            eyes = "eye/" + (player.Character is Necrobinder ? "necro" : player.Character.Id.Entry.ToLowerInvariant());
                            break;
                        case "WUPPY":
                            visual = "wuppy";
                            break;
                        default: continue;
                    }
                    break;
            }
            int copy = pets.Count(p => p.VisualId == visual && p.Skin == skin && p.EyeSkin == eyes);
            pets.Add(new(player.NetId, visual, skin, eyes, copy));
        }
        return pets;
    }
}
