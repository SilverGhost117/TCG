namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Match outcome status defined in GDD Section 2.2 and 7.2.
    /// </summary>
    public enum MatchResult
    {
        /// <summary>Match is currently in progress.</summary>
        Ongoing = 0,

        /// <summary>Player 0 (Player 1 seat) won the match.</summary>
        Player1Win = 1,

        /// <summary>Player 1 (Player 2 seat) won the match.</summary>
        Player2Win = 2,

        /// <summary>Both Leaders reached &lt;= 0 HP in the same atomic resolution wave.</summary>
        Draw = 3
    }
}
