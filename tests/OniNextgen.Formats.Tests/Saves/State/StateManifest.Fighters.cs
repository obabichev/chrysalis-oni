using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Fighters()
    {
        Elsewhere("the rows: Weapon.Allocate", "Weapon.Class", "Weapon.InfiniteAmmo");
        Elsewhere("the rows: StateTables.ItemRow", "WorldItem.Id", "WorldItem.PowerUp");
        Ignore("scratch, filled per call", "HitTest._attacker", "HitTest._victim");
        LookupOnly["HitTest._done"] = "looked up by attacker; its inner set asked Add and Contains";
        CopiedByValue.Add(typeof(HitEvent));
        CopiedByValue.Add(typeof(ShotEvent));
        Values[typeof(HitEvent)] = (typeof(StateCodecs), nameof(StateCodecs.Hit));
        Values[typeof(ShotEvent)] = (typeof(StateCodecs), nameof(StateCodecs.Shot));
        Values[typeof(CharacterEvent)] = (typeof(StateCodecs), nameof(StateCodecs.CharEvent));
        Values[typeof(ItemEvent)] = (typeof(StateCodecs), nameof(StateCodecs.ItemEvent));
        Values[typeof(MeleeContact)] = (typeof(StateCodecs), nameof(StateCodecs.Contact));
    }
}
