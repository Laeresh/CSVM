using System.Linq;
using CSVM.Session.Career;

namespace CSVM.Tests;

/// <summary>Boards of paid commissions only, for a test that reads a rolled job, its employer or its fee. The tips have
/// <see cref="CareerTipTests"/>.</summary>
internal static class PaidBoard
{
    public static readonly CareerTunes Tunes = CareerTunes.Default with { CommissionShares = CareerTunes.AllCommissions };

    /// <summary>Turns every tip on <paramref name="state"/>'s moored board into a commission that pays its haul as a fee.</summary>
    public static void Convert(CareerState state)
    {
        var board = state.Voyage.Board;
        board.Restore(board.NextId, board.Offers.Select(o => o.Tip ? o with { Fee = o.Haul, Haul = 0, Treasure = null } : o).ToList());
    }
}
