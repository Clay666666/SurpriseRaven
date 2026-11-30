using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.TreasureRelicPicking;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

// The public-beta overload includes the index of the relic contested in this round.
internal static class RavenSharedFightHooks
{
    private delegate RelicPickingResult Draw(List<Player> players, RelicModel relic, int index,
        Func<RelicPickingFightMove> move);
    private delegate RelicPickingResult StableDraw(List<Player> players, RelicModel relic,
        Func<RelicPickingFightMove> move);

    private static readonly Lazy<Draw> Native = new(Bind);
    private static readonly RelicPickingFightMove[] Moves = Enum.GetValues<RelicPickingFightMove>();

    private static Draw Bind()
    {
        Type result = typeof(RelicPickingResult);
        const string method = nameof(RelicPickingResult.GenerateRelicFight);
        Type players = typeof(List<Player>), relic = typeof(RelicModel), move = typeof(Func<RelicPickingFightMove>);
        if (result.GetMethod(method, [players, relic, typeof(int), move]) is { } beta)
            return beta.CreateDelegate<Draw>();
        if (result.GetMethod(method, [players, relic, move]) is not { } stable)
            throw new MissingMethodException(result.FullName, method);
        var draw = stable.CreateDelegate<StableDraw>();
        return (contenders, item, _, generate) => draw(contenders, item, generate);
    }

    internal static RelicPickingResult Roll(IReadOnlyList<Player> contenders, RelicModel relic, int index, Rng rng)
    {
        if (contenders.Count < 2) throw new ArgumentException("A contested relic requires at least two players.");
        return Native.Value(contenders.ToList(), relic, index, () => Moves[rng.NextInt(Moves.Length)]);
    }

    internal static string PlayerName(ulong id) =>
        PlatformUtil.GetPlayerName(RunManager.Instance.NetService.Platform, id);

    internal static string Describe(RelicPickingResult result)
    {
        var fight = result.fight!;
        var names = fight.playersInvolved.Select(player => PlayerName(player.NetId)).ToArray();
        var rounds = fight.rounds.Select(round => string.Join("  ", round.moves.Select((move, i) => move switch
        {
            RelicPickingFightMove.Rock => $"{names[i]} 石头",
            RelicPickingFightMove.Paper => $"{names[i]} 布",
            RelicPickingFightMove.Scissors => $"{names[i]} 剪刀",
            _ => null
        }).Where(text => text is not null)));
        return string.Join("\n", rounds.Append($"{PlayerName(result.player!.NetId)} 猜拳获胜"));
    }
}
