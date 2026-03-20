using CrushDeluxe.Units;
using Godot;

namespace CrushRemake.Scripts.Units
{
    /// <summary>
    /// Pure data container for a unit's current stats, using the original
    /// Crush Deluxe stat system: AP, CH, ST, TG, RF, JP, HD, DG.
    ///
    /// This is a plain C# class — not a Node or Resource — so it can be
    /// freely instantiated, cloned, and passed around without Godot overhead.
    /// </summary>
    public class UnitStats
    {
        // ------------------------------------------------------------------ //
        //  Identity
        // ------------------------------------------------------------------ //

        /// <summary>Display name of this individual player.</summary>
        public string PlayerName { get; set; } = "Unknown";

        /// <summary>The species this unit belongs to (for tooltips / UI).</summary>
        public string SpeciesName { get; set; } = "Unknown";

        // ------------------------------------------------------------------ //
        //  Core Stats (Crush Deluxe)
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Action Points — how many actions this unit may take per activation.
        /// Each move, check, throw, or special action costs 1 or more AP.
        /// </summary>
        public int AP { get; set; }

        /// <summary>
        /// Check — skill at blocking or tackling an adjacent opponent.
        ///
        /// Check resolution: (Attacker CH + 1d100) - (Defender CH + 1d100)
        ///   &lt;= -21 : Attacker knocked down
        ///   -20 to -6 : (reserved / glancing)
        ///    -5 to +5 : Both players knocked down
        ///    +6 to +20 : Defender pushed back one tile
        ///   +21 to +40 : Defender knocked down
        ///      >= +41 : Defender knocked back one tile AND knocked down
        ///
        /// Note: A defender may substitute their DG stat for CH when
        /// responding to any check attempt (see DG).
        /// </summary>
        public int CH { get; set; }

        /// <summary>
        /// Strength — used AFTER a player is knocked down to determine injury.
        ///
        /// Injury resolution: (Knocker ST + 1d100) - (Knocked-down TG + 1d100)
        /// The result maps to an injury severity table (to be defined in
        /// CombatResolver). Higher ST on the attacker means worse injuries.
        /// </summary>
        public int ST { get; set; }

        /// <summary>
        /// Toughness — used as the defender's stat in the post-knockdown
        /// injury roll, opposing the attacker's ST.
        ///
        /// Injury resolution: (Knocker ST + 1d100) - (Knocked-down TG + 1d100)
        /// Higher TG means the knocked-down player shrugs off injuries more often.
        /// </summary>
        public int TG { get; set; }

        /// <summary>
        /// Reflex — determines whether this unit gets a free check attempt
        /// when an opponent unit moves into an adjacent tile.
        ///
        /// An RF roll (details TBD in CombatResolver) is made to see if the
        /// reaction fires before the moving unit can complete their step.
        /// </summary>
        public int RF { get; set; }

        /// <summary>
        /// Jump — number of tiles this unit can leap over in a single move action,
        /// bypassing occupied tiles or obstacles without triggering DG rolls.
        /// </summary>
        public int JP { get; set; }

        /// <summary>
        /// Hand — ball-handling skill.
        /// Governs picking up the B.A.L.L. from the ground, catching passes,
        /// and throw accuracy / distance.
        /// </summary>
        public int HD { get; set; }

        /// <summary>
        /// Dodge — evasion stat with two uses:
        ///
        /// 1. Leaving a threat zone: rolled when this unit moves out of a tile
        ///    adjacent to an opponent, to avoid a free check from that opponent.
        ///
        /// 2. Check response: a defender may choose to use DG instead of CH
        ///    when responding to any check attempt — representing ducking or
        ///    slipping the tackle rather than standing firm.
        /// </summary>
        public int DG { get; set; }

        // ------------------------------------------------------------------ //
        //  Runtime AP Tracking
        // ------------------------------------------------------------------ //

        /// <summary>AP remaining this activation. Starts equal to AP each turn.</summary>
        public int CurrentAP { get; set; }

        // ------------------------------------------------------------------ //
        //  Status Flags
        // ------------------------------------------------------------------ //

        /// <summary>
        /// The unit's current prone/ground state.
        ///
        ///   Upright     - standing, can act normally.
        ///   KnockedDown - on the ground; next activation is spent entirely
        ///                 standing up (CurrentAP set to 0), then Upright.
        ///   Stunned     - on the ground and dazed; cannot stand up next
        ///                 activation (it is skipped entirely); transitions
        ///                 to KnockedDown at the start of that skipped turn,
        ///                 so the turn after that they can stand up as normal.
        ///
        /// KO and death are separate flags — a unit removed from the pitch
        /// is neither Stunned nor KnockedDown.
        /// </summary>
        public ProneState ProneState { get; set; } = ProneState.Upright;

        /// <summary>Unit has been removed from the current match.</summary>
        public bool IsKnockedOut { get; set; } = false;

        /// <summary>Unit is permanently removed (dead). Relevant in league play.</summary>
        public bool IsDead { get; set; } = false;

        /// <summary>Unit is currently carrying the B.A.L.L.</summary>
        public bool HasBall { get; set; } = false;

        // Convenience accessors so call sites stay readable
        public bool IsUpright => ProneState == ProneState.Upright;
        public bool IsKnockedDown => ProneState == ProneState.KnockedDown;
        public bool IsStunned => ProneState == ProneState.Stunned;

        // ------------------------------------------------------------------ //
        //  League / Progression
        // ------------------------------------------------------------------ //

        /// <summary>Accumulated experience points for skill unlocks.</summary>
        public int Experience { get; set; } = 0;

        /// <summary>Total matches played in the league.</summary>
        public int MatchesPlayed { get; set; } = 0;

        /// <summary>Total touchdowns scored across all matches.</summary>
        public int TouchdownsScored { get; set; } = 0;

        /// <summary>Total successful checks made across all matches.</summary>
        public int ChecksMade { get; set; } = 0;

        // ------------------------------------------------------------------ //
        //  Derived / Computed Properties
        // ------------------------------------------------------------------ //

        /// <summary>Whether this unit can still act this activation.</summary>
        public bool CanAct => IsUpright && !IsKnockedOut && !IsDead && CurrentAP > 0;

        /// <summary>Whether this unit is alive and on the pitch.</summary>
        public bool IsActive => !IsKnockedOut && !IsDead;

        // ------------------------------------------------------------------ //
        //  Factory / Utility
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Initialises runtime stats from a SpeciesData resource.
        /// Call this when spawning a new unit.
        /// </summary>
        public static UnitStats FromSpeciesData(SpeciesData species, string playerName)
        {
            return new UnitStats
            {
                PlayerName = playerName,
                SpeciesName = species.SpeciesName,
                AP = species.BaseAP,
                CH = species.BaseCH,
                ST = species.BaseST,
                TG = species.BaseTG,
                RF = species.BaseRF,
                JP = species.BaseJP,
                HD = species.BaseHD,
                DG = species.BaseDG,
                CurrentAP = species.BaseAP,
            };
        }

        /// <summary>
        /// Returns a deep copy of these stats.
        /// Useful for preview calculations (e.g. "what happens if I check here?")
        /// without mutating the real unit.
        /// </summary>
        public UnitStats Clone() => (UnitStats)MemberwiseClone();

        /// <summary>
        /// Resets per-activation state at the start of each turn.
        /// Stunned units stand up and lose their full activation.
        /// </summary>
        public void ResetForActivation()
        {
            switch (ProneState)
            {
                case ProneState.Stunned:
                    // Stunned units skip this activation entirely and downgrade
                    // to KnockedDown — they'll be able to stand up next turn.
                    ProneState = ProneState.KnockedDown;
                    CurrentAP = 0;
                    break;

                case ProneState.KnockedDown:
                    // Knocked-down units spend their whole activation standing up.
                    ProneState = ProneState.Upright;
                    CurrentAP = 0;
                    break;

                case ProneState.Upright:
                default:
                    CurrentAP = AP;
                    break;
            }
        }

        public override string ToString()
        {
            return $"[{SpeciesName}] {PlayerName} | "
                 + $"AP:{CurrentAP}/{AP} CH:{CH} ST:{ST} TG:{TG} "
                 + $"RF:{RF} JP:{JP} HD:{HD} DG:{DG} | "
                 + (HasBall ? " [BALL]" : "")
                 + (IsStunned ? " [STUNNED]" : "")
                 + (IsKnockedDown ? " [DOWN]" : "")
                 + (IsKnockedOut ? " [KO]" : "")
                 + (IsDead ? " [DEAD]" : "");
        }
    }
}